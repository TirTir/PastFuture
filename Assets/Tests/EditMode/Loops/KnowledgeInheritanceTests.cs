using System;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Loops;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Tests.EditMode.Loops
{
    // Protagonist knowledge and its inheritance (ADR-586). LOOP_T021 and LOOP_T032 are Handover IDs; the others have no
    // Handover ID. Keys are Test.* only: real acquisition comes with M3.
    [Category("Loops")]
    public sealed class KnowledgeInheritanceTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("55555555-0000-0000-0000-000000000002"));
        private static readonly EntityId Player = new EntityId(900001);
        private static readonly EntityId Npc = new EntityId(900002);
        private static readonly KnowledgeKey Door = new KnowledgeKey("Test.Fact.DoorCode");
        private static readonly KnowledgeKey Witness = new KnowledgeKey("Test.Fact.Witness");

        [Test]
        public void LOOP_T021_WhatTheProtagonistLearned_IsKeptWithItsOrigin_AndTheNewWorldKnowsNothing()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            loop.Simulation.Tick(5.0);
            var learnedAt = loop.Simulation.Now;
            Assert.That(Commit(loop, Learn(Player, Door, KnowledgeClassification.Historical)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(Commit(loop, Learn(Npc, Witness, KnowledgeClassification.LoopSpecific)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(loop.InheritedKnowledge.Count, Is.EqualTo(0));

            End(loop);
            session.AdvanceToNextLoop();

            var next = session.ActiveLoop;
            var record = next.InheritedKnowledge.Records.Single();
            Assert.That((record.OriginSession, record.OriginLoop, record.AcquiredTime, record.Key, record.Channel, record.Classification),
                Is.EqualTo((FixedSession, LoopId.First, learnedAt, Door, KnowledgeChannel.Observation, KnowledgeClassification.Historical)));
            Assert.That(next.InheritedKnowledge.Contains(Witness), Is.False, "Only the protagonist's knowledge is inherited (1절).");
            Assert.That(session.PersistentKnowledge, Is.SameAs(next.InheritedKnowledge));
            Assert.That(session.Archive.Single().KnowledgeAcquired, Is.EqualTo(1));
            // 이전 미래의 확인은 현재 확인이 아님: the new world has learned nothing yet.
            Assert.That((next.World.Knowledge.Count, next.World.Knowledge.Knows(Player, Door)), Is.EqualTo((0, false)));
        }

        [Test]
        public void LOOP_T032_TheSameClaimFromDifferentLoops_KeepsEachOrigin()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var first = session.StartFirstLoop();
            Commit(first, Learn(Player, Door, KnowledgeClassification.Predictive));
            End(first);
            session.AdvanceToNextLoop();

            var second = session.ActiveLoop;
            second.Simulation.Tick(2.0);
            Commit(second, Learn(Player, Witness, KnowledgeClassification.Conditional));
            Commit(second, Learn(Player, Door, KnowledgeClassification.Predictive));
            End(second);
            session.AdvanceToNextLoop();

            var third = session.ActiveLoop;
            End(third);
            session.AdvanceToNextLoop();

            var inherited = session.ActiveLoop.InheritedKnowledge;
            Assert.That(inherited.Records.Select(r => (r.OriginLoop.Sequence, r.Key)),
                Is.EqualTo(new[] { (1, Door), (2, Witness), (2, Door) }), "One record per origin loop, in loop order.");
            Assert.That(inherited.GetByKey(Door).Select(r => r.OriginLoop), Is.EqualTo(new[] { new LoopId(1), new LoopId(2) }));
            Assert.That(inherited.GetByKey(Door)[1].AcquiredTime, Is.EqualTo(second.World.Knowledge.GetKnowledgeOf(Player).Last().AcquiredTime));
            Assert.That(session.Archive.Select(r => r.KnowledgeAcquired), Is.EqualTo(new[] { 1, 2, 0 }));
        }

        [Test]
        public void Merge_IsImmutable_AndIgnoresARepeatOfTheSameLoopAndKey()
        {
            var a = new PersistentKnowledgeRecord(FixedSession, new LoopId(1), GameTime.Start, Door, KnowledgeChannel.Observation, KnowledgeClassification.Historical);
            var repeat = new PersistentKnowledgeRecord(FixedSession, new LoopId(1), GameTime.Start + GameDuration.FromSeconds(9), Door, KnowledgeChannel.Document, KnowledgeClassification.Hypothesis);
            var older = new PersistentKnowledgeRecord(FixedSession, new LoopId(1), GameTime.Start, Witness, KnowledgeChannel.Communication, KnowledgeClassification.LoopSpecific);
            var later = new PersistentKnowledgeRecord(FixedSession, new LoopId(3), GameTime.Start, Witness, KnowledgeChannel.Communication, KnowledgeClassification.LoopSpecific);

            var once = PersistentKnowledgeStore.Empty.Merged(new[] { later, a });
            var twice = once.Merged(new[] { repeat, older });

            Assert.That(PersistentKnowledgeStore.Empty.Count, Is.EqualTo(0));
            Assert.That(once.Records, Is.EqualTo(new[] { a, later }));
            Assert.That(twice.Records, Is.EqualTo(new[] { a, older, later }), "The first record of (loop, key) is kept.");
            Assert.Throws<ArgumentException>(() => once.Merged(new PersistentKnowledgeRecord[] { null }));
        }

        [Test]
        public void Learning_IsForLivingActors_AndOncePerKeyInALoop()
        {
            var session = new SessionRuntime(FixedSession, TestDefinition());
            var loop = session.StartFirstLoop();
            var events = new System.Collections.Generic.List<WorldEvent>();
            loop.Simulation.SubscribeWorldEvents(events.Add);

            Assert.That(Commit(loop, Learn(Player, Door, KnowledgeClassification.Historical)), Is.EqualTo(WorldRuleViolation.None));
            loop.Simulation.Tick(3.0);
            Assert.That(Commit(loop, Learn(Player, Door, KnowledgeClassification.Hypothesis)), Is.EqualTo(WorldRuleViolation.None));
            Assert.That(Commit(loop, Learn(new EntityId(123456), Door, KnowledgeClassification.Historical)), Is.EqualTo(WorldRuleViolation.InvalidActor));
            Commit(loop, HealthOperations.ConfirmDeath(Npc, "Test.Death", CauseRef.FromCommand(new CommandId(1))));
            Assert.That(Commit(loop, Learn(Npc, Door, KnowledgeClassification.Historical)), Is.EqualTo(WorldRuleViolation.ActorDead));

            Assert.That(loop.World.Knowledge.TryGet(Player, Door, out var record), Is.True);
            Assert.That((record.Id, record.AcquiredTime, record.Classification), Is.EqualTo((1L, GameTime.Start, KnowledgeClassification.Historical)),
                "The first acquisition is kept.");
            Assert.That(loop.World.Knowledge.Count, Is.EqualTo(1));
            Assert.That(events.Count(e => e.Type == WorldEventType.KnowledgeAcquired), Is.EqualTo(1));
            Assert.Throws<ArgumentException>(() => KnowledgeOperations.Learn(Player, default, KnowledgeChannel.Observation, KnowledgeClassification.Historical));
            Assert.Throws<ArgumentOutOfRangeException>(() => KnowledgeOperations.Learn(Player, Door, (KnowledgeChannel)99, KnowledgeClassification.Historical));
        }

        [Test]
        public void FailedTransition_DoesNotMergeKnowledge_AndTheRetryMergesItOnce()
        {
            var factory = new FailingOnceFactory();
            var session = new SessionRuntime(FixedSession, TestDefinition(), factory);
            var loop = session.StartFirstLoop();
            Commit(loop, Learn(Player, Door, KnowledgeClassification.Historical));
            End(loop);

            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.False);
            Assert.That(session.PersistentKnowledge.Count, Is.EqualTo(0));
            Assert.That(session.AdvanceToNextLoop().Succeeded, Is.True);
            Assert.That(session.PersistentKnowledge.Records.Select(r => (r.OriginLoop, r.Key)), Is.EqualTo(new[] { (LoopId.First, Door) }));
        }

        private static SessionDefinition TestDefinition() =>
            new SessionDefinition(
                new ContentVersion("PastFuture.Test.Knowledge", 1),
                new LoopDefinition("Loop.Test.Knowledge", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, null, new[] { Npc }));

        private static WorldOperation Learn(EntityId owner, KnowledgeKey key, KnowledgeClassification classification) =>
            KnowledgeOperations.Learn(owner, key, KnowledgeChannel.Observation, classification);

        private static WorldRuleViolation Commit(LoopRuntime loop, WorldOperation operation) =>
            loop.Simulation.Commit(loop.Simulation.BeginChange().Add(operation).Build()).Violation;

        private static void End(LoopRuntime loop)
        {
            loop.Termination.Restart(Player);
            loop.Simulation.Tick(0);
            Assume.That(loop.IsTerminationRequested, Is.True);
        }

        private sealed class FailingOnceFactory : ILoopWorldFactory
        {
            private bool _failed;

            public RuntimeWorldState Build(SessionId session, LoopId loop, SessionDefinition definition)
            {
                if (!_failed && loop.Sequence > 1)
                {
                    _failed = true;
                    throw new InvalidOperationException("Test: no world");
                }

                return InitialWorldBuilder.Build(session, loop, definition);
            }
        }
    }
}
