using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Causality
{
    // ADR-597. Generic management trace invariants, shared unchanged with headless. Handover ID 없음.
    public sealed class CausalTraceTests
    {
        private static readonly EntityId Subject = NpcRoutineTestContent.FirstNpc;
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private SessionRuntime _session;
        private LoopRuntime Loop => _session.ActiveLoop;
        private CausalTraceStore Trace => Loop.World.Causality;

        private sealed class CommitTraceCommand : ICommandPayload
        {
            public const string TypeName = "Test.CausalTrace.Commit";
            public CommitTraceCommand(Func<long, WorldOperation[]> build) => Build = build;
            public Func<long, WorldOperation[]> Build { get; }
            public string CommandType => TypeName;
        }

        private sealed class CommitTraceHandler : ICommandHandler
        {
            private readonly SimulationCoordinator _simulation;
            public CommitTraceHandler(SimulationCoordinator simulation) => _simulation = simulation;
            public CommandHandlerResult Handle(CommandContext context)
            {
                var command = (CommitTraceCommand)context.Command.Payload;
                var change = context.BeginChange();
                foreach (var operation in command.Build(_simulation.ExecutionSequence)) change.Add(operation);
                return CommandHandlerResult.FromCommit(context.Commit(change.Build()));
            }
        }

        [SetUp]
        public void SetUp()
        {
            _session = SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());
            _session.StartFirstLoop();
            Loop.Simulation.SetTimeScale(1);
            Loop.Simulation.RegisterHandler(CommitTraceCommand.TypeName, new CommitTraceHandler(Loop.Simulation));
        }

        [TearDown]
        public void TearDown() => _session.Dispose();

        private static WorldOperation Record(string occurrence, long execution, params long[] parents) =>
            CausalTraceOperations.Record(occurrence, "Test.Causal.Rule", "Test.Causal.Fact", Subject,
                EntityId.None, "Test.Source." + occurrence, execution, parents);

        private CommandReceipt Execute(Func<long, WorldOperation[]> build, bool success = true)
        {
            var submission = Loop.Simulation.Submit(CommandSource.System, EntityId.None, new CommitTraceCommand(build));
            Assert.That(submission.IsAccepted, Is.True, submission.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(submission.Id, out var receipt), Is.True);
            if (success) Assert.That(receipt.IsCompleted, Is.True, receipt.ToString());
            else Assert.That(receipt.Violation, Is.EqualTo(WorldRuleViolation.InvalidCausalTrace), receipt.ToString());
            return receipt;
        }

        private byte[] WorldBytes() => SaveJson.ToBytes(WorldSnapshot.Capture(Loop.World, _codecs));
        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception exception) { return exception; }
        }

        [Test]
        public void Trace_RecordsCommittedMetadataAndCanonicalDagParents()
        {
            var beforeTransaction = Loop.World.LastTransactionId;
            Execute(execution => new[] { Record("root-a", execution), Record("root-b", execution) });
            var receipt = Execute(execution => new[] { Record("effect", execution, 2, 1) });
            Assert.That(Trace.Nodes.Select(node => node.Id), Is.EqualTo(new long[] { 1, 2, 3 }));
            Assert.That(Trace.Nodes[2].ParentIds, Is.EqualTo(new long[] { 1, 2 }));
            Assert.That(Trace.NextId, Is.EqualTo(4));
            Assert.That(Trace.Nodes[0].TransactionId, Is.EqualTo(beforeTransaction + 1));
            Assert.That(Trace.Nodes[0].TransactionId, Is.EqualTo(Trace.Nodes[1].TransactionId));
            Assert.That(Trace.Nodes[0].Revision, Is.EqualTo(Trace.Nodes[1].Revision));
            Assert.That(Trace.Nodes[2].ExecutionSequence, Is.EqualTo(receipt.ExecutionSequence));
            Assert.That(Trace.Nodes[2].TransactionId, Is.EqualTo(receipt.TransactionId));
            Assert.That(Trace.Nodes[2].Time, Is.EqualTo(receipt.ProcessedTime));
            Assert.That(Trace.Nodes[2].Revision, Is.EqualTo(Loop.World.Revision));
        }

        [Test]
        public void Trace_ClonesCallerParentArrayBeforeTheQueuedChangeRuns()
        {
            Execute(execution => new[] { Record("root", execution) });
            var parents = new long[] { 1 };
            var operation = Record("effect", Loop.Simulation.ExecutionSequence + 1, parents);
            parents[0] = 999;
            Execute(_ => new[] { operation });
            Assert.That(Trace.Nodes[1].ParentIds, Is.EqualTo(new long[] { 1 }));
            var mutableView = Trace.Nodes[1].ParentIds as IList<long>;
            Assert.That(mutableView, Is.Not.Null);
            Assert.That(mutableView.IsReadOnly, Is.True);
            Assert.That(Failure(() => mutableView[0] = 99), Is.TypeOf<NotSupportedException>());
            Assert.That(Trace.Nodes[1].ParentIds[0], Is.EqualTo(1));
        }

        [Test]
        public void SameSemanticOccurrence_ReplayIsNoChangeAndKeepsTheOriginalCommit()
        {
            Execute(execution => new[] { Record("root", execution) });
            var original = Trace.Nodes[0];
            var before = WorldBytes();
            Execute(execution => new[] { Record("root", execution + 100) });
            Assert.That(Trace.Count, Is.EqualTo(1));
            Assert.That(Trace.NextId, Is.EqualTo(2));
            Assert.That(Trace.Nodes[0], Is.SameAs(original));
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test]
        public void ReorderedParentReplay_PreservesOneCanonicalOccurrence()
        {
            Execute(execution => new[] { Record("a", execution), Record("b", execution), Record("effect", execution, 2, 1) });
            var before = WorldBytes();
            Execute(execution => new[] { Record("effect", execution, 1, 2) });
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Trace.NextId, Is.EqualTo(4));
        }

        [Test]
        public void ConflictingOccurrence_RollsBackEarlierNodesAndTheirAllocatorInTheSameChange()
        {
            Execute(execution => new[] { Record("root", execution) });
            var before = WorldBytes();
            Execute(execution => new[]
            {
                Record("would-be-child", execution, 1),
                CausalTraceOperations.Record("root", "Test.OtherRule", "Test.Causal.Fact", Subject,
                    EntityId.None, "Test.Source.root", execution),
            }, success: false);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Trace.NextId, Is.EqualTo(2));
            Assert.That(Trace.TryGetByOccurrence("would-be-child", out _), Is.False);
            Execute(execution => new[] { Record("real-child", execution, 1) });
            Assert.That(Trace.Nodes[1].Id, Is.EqualTo(2));
        }

        [Test]
        public void OneTransaction_WithDifferentExecutionSequences_IsRejectedAndRolledBack()
        {
            var before = WorldBytes();
            Execute(execution => new[] { Record("first", execution), Record("second", execution + 1, 1) }, success: false);
            Assert.That(WorldBytes(), Is.EqualTo(before));
            Assert.That(Trace.Count, Is.Zero);
            Assert.That(Trace.NextId, Is.EqualTo(1));
        }

        [TestCase(-1L)]
        [TestCase(0L)]
        [TestCase(2L)]
        [TestCase(3L)]
        [TestCase(999L)]
        public void Parent_ThatIsInvalidSelfOrFuture_IsRejected(long parent)
        {
            Execute(execution => new[] { Record("root", execution) });
            var before = WorldBytes();
            Execute(execution => new[] { Record("effect", execution, parent) }, success: false);
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test]
        public void DuplicateParents_AreRejectedInsteadOfCountingOneCauseTwice()
        {
            Execute(execution => new[] { Record("root", execution) });
            var before = WorldBytes();
            Execute(execution => new[] { Record("effect", execution, 1, 1) }, success: false);
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test]
        public void RegressingExecutionOrder_IsRejectedWithoutChangingTheTrace()
        {
            Execute(_ => Array.Empty<WorldOperation>());
            Execute(execution => new[] { Record("root", execution) });
            var before = WorldBytes();
            Execute(_ => new[] { Record("regression", 1, 1) }, success: false);
            Assert.That(WorldBytes(), Is.EqualTo(before));
        }

        [Test]
        public void Trace_WithUnknownSubject_IsRejectedWithoutCreatingARecord()
        {
            Execute(execution => new[]
            {
                CausalTraceOperations.Record("bad", "Test.Causal.Rule", "Test.Causal.Fact", new EntityId(999999),
                    EntityId.None, "Test.Source.bad", execution),
            }, success: false);
            Assert.That(Trace.Count, Is.Zero);
        }

        [Test]
        public void SnapshotRoundTrip_RetainsTraceIdentityEdgesAndAllocatorAndDoesNotShareMutableData()
        {
            Execute(execution => new[] { Record("root", execution), Record("child", execution, 1) });
            var snapshot = SessionSnapshots.Capture(_session, _codecs);
            using var loaded = SessionSnapshots.Restore(snapshot, _session.Definition, _codecs);
            var restored = loaded.ActiveLoop.World.Causality;
            Assert.That(restored, Is.Not.SameAs(Trace));
            Assert.That(restored.Nodes[0], Is.Not.SameAs(Trace.Nodes[0]));
            Assert.That(restored.Nodes.Select(node => node.Occurrence), Is.EqualTo(Trace.Nodes.Select(node => node.Occurrence)));
            Assert.That(restored.Nodes[1].ParentIds, Is.EqualTo(new long[] { 1 }));
            Assert.That(restored.Nodes[1].TransactionId, Is.EqualTo(Trace.Nodes[1].TransactionId));
            Assert.That(restored.Nodes[1].ExecutionSequence, Is.EqualTo(Trace.Nodes[1].ExecutionSequence));
            Assert.That(restored.NextId, Is.EqualTo(3));
            snapshot.ActiveLoop.World.Causality.Nodes[1].ParentIds[0] = 999;
            Assert.That(restored.Nodes[1].ParentIds[0], Is.EqualTo(1));
            Assert.That(Trace.Nodes[1].ParentIds[0], Is.EqualTo(1));
        }

        [TestCase("missing-store")]
        [TestCase("missing-nodes")]
        [TestCase("allocator")]
        [TestCase("duplicate-occurrence")]
        [TestCase("duplicate-id")]
        [TestCase("orphan-parent")]
        [TestCase("self-parent")]
        [TestCase("cycle")]
        [TestCase("duplicate-parent")]
        [TestCase("unknown-subject")]
        [TestCase("future-time")]
        [TestCase("future-transaction")]
        [TestCase("future-revision")]
        [TestCase("execution-regression")]
        [TestCase("same-transaction-execution-mismatch")]
        public void Snapshot_WithCorruptTraceIdentityOrderOrEdges_IsRejected(string corruption)
        {
            Execute(execution => new[] { Record("root", execution), Record("child", execution, 1) });
            var snapshot = SessionSnapshots.Capture(_session, _codecs);
            var data = snapshot.ActiveLoop.World.Causality;
            switch (corruption)
            {
                case "missing-store": snapshot.ActiveLoop.World.Causality = null; break;
                case "missing-nodes": data.Nodes = null; break;
                case "allocator": data.NextId++; break;
                case "duplicate-occurrence": data.Nodes[1].Occurrence = data.Nodes[0].Occurrence; break;
                case "duplicate-id": data.Nodes[1].Id = data.Nodes[0].Id; break;
                case "orphan-parent": data.Nodes = new[] { data.Nodes[1] }; break;
                case "self-parent": data.Nodes[1].ParentIds = new long[] { 2 }; break;
                case "cycle": data.Nodes[0].ParentIds = new long[] { 2 }; break;
                case "duplicate-parent": data.Nodes[1].ParentIds = new long[] { 1, 1 }; break;
                case "unknown-subject": data.Nodes[1].Subject = 999999; break;
                case "future-time": data.Nodes[1].Time = snapshot.ActiveLoop.World.LastCommitTime + 1; break;
                case "future-transaction": data.Nodes[1].TransactionId = snapshot.ActiveLoop.World.LastTransactionId + 1; break;
                case "future-revision": data.Nodes[1].Revision = snapshot.ActiveLoop.World.Revision + 1; break;
                case "execution-regression": data.Nodes[0].ExecutionSequence = data.Nodes[1].ExecutionSequence + 1; break;
                case "same-transaction-execution-mismatch": data.Nodes[1].ExecutionSequence++; break;
            }
            Assert.That(Failure(() => SessionSnapshots.Restore(snapshot, _session.Definition, _codecs)), Is.TypeOf<SnapshotException>());
        }
    }
}
