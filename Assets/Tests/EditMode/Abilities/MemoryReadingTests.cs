using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_004 rules, what a memory may contain, inheritance and saves (ADR-615). The same source runs in Unity and headless.
    // No Handover ID.
    public sealed class MemoryReadingTests
    {
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Passerby = TestShopContent.Passerby;
        private static readonly GameTime AtBench = GameTime.At(1, 7, 15);
        private static readonly GameTime BackHome = GameTime.At(1, 7, 32);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private MemoryReadingService Memory => Loop.MemoryReading;
        private EntityId Player => Loop.Protagonist;
        private long Uses => World.Activations.GetUseCount(Player, MemoryReadingAbility.Id);

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureMemory", Guid.NewGuid().ToString("N"));
            Attach(SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()));
            _session.StartFirstLoop();
            Bind();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions)
            {
                session.Dispose();
            }

            _sessions.Clear();
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        [Test]
        public void ChoosingTheBook_GivesItsOldMemory_WithoutCountingAUse()
        {
            Choose();

            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            var known = Known().Single();
            Assert.That((known.Key, known.Value, known.Verification, known.Scope),
                Is.EqualTo((TestMysteryContent.BookMemoryKey, TestMysteryContent.BookMemoryText, KnowledgeVerification.Recalled, KnowledgeTemporalScope.Historical)));
            Assert.That((Uses, Memory.RecalledCount, Memory.LatestText), Is.EqualTo((0L, 1, TestMysteryContent.BookMemoryText)));
            Assert.That(World.Activations.RecentlyEnded, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Read_GivesTheNewestUnreadExperience_OneAtATime()
        {
            Choose();
            RunTo(BackHome);
            MoveNextTo(Resident);

            var first = Memory.Read(Player, Resident);
            Assert.That(Execute(first).IsCompleted, Is.True);
            Assert.That(Memory.LatestText, Is.EqualTo(TestMysteryContent.HomeMemoryText));
            var use = World.Activations.RecentlyEnded.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand, use.EndReason),
                Is.EqualTo((MemoryReadingAbility.Id, Resident, first.Id, AbilityActivationEndReason.InstantUse)));

            Assert.That(Execute(Memory.Read(Player, Resident)).IsCompleted, Is.True);
            Assert.That((Memory.LatestText, Uses), Is.EqualTo((TestMysteryContent.BenchMemoryText, 2L)));
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.NoMemoryToRead));
            Assert.That((Uses, Known().Count), Is.EqualTo((2L, 3)), "Finding nothing is not a use.");
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Memory_IsTheNpcsRecollection_NotAFact_AndHidesTheExactTime()
        {
            Choose();
            RunTo(AtBench);
            MoveNextTo(Resident);
            Execute(Memory.Read(Player, Resident));

            var known = Known().Single(k => k.Key == TestMysteryContent.BenchMemoryKey);
            Assert.That((known.Verification, known.Speaker, known.Scope), Is.EqualTo((KnowledgeVerification.Recalled, Resident, KnowledgeTemporalScope.CurrentLoop)));
            Assert.That(known.OccurrenceTime, Is.EqualTo(GameTime.At(1, 7, 0).Milliseconds), "Arrived at 07:11; only the hour is kept.");
            Assert.That(known.Value, Does.Not.Contain("07"));
        }

        [Test]
        public void OnlyWhatTheNpcHasLivedThrough_CanBeRead()
        {
            Choose();
            MoveNextTo(Resident);
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.NoMemoryToRead), "Still at home at 07:00.");
            RunTo(AtBench);
            MoveNextTo(Resident);
            Execute(Memory.Read(Player, Resident));
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.NoMemoryToRead), "Going home has not happened yet.");

            MoveNextTo(TestShopContent.Keeper);
            Assert.That(Execute(Memory.Read(Player, TestShopContent.Keeper)).Violation, Is.EqualTo(WorldRuleViolation.NoMemoryToRead), "No fragment is written for the keeper.");
            Assert.That(Uses, Is.EqualTo(1));
        }

        [Test]
        public void Read_ChangesNothingForTheNpc_AndItsTestimonyStays()
        {
            Choose();
            RunTo(BackHome);
            MoveNextTo(Resident);
            var before = World.Knowledge.GetKnowledgeOf(Resident).Select(k => k.Id).ToArray();
            World.Npcs.TryGet(Resident, out var state);
            Execute(Memory.Read(Player, Resident));
            Execute(Memory.Read(Player, Resident));
            Assert.That(World.Knowledge.GetKnowledgeOf(Resident).Select(k => k.Id), Is.EqualTo(before));
            World.Npcs.TryGet(Resident, out var after);
            Assert.That(after, Is.SameAs(state));

            Assert.That(Execute(Loop.Investigation.Talk(Resident)).IsCompleted, Is.True);
            var known = Known();
            Assert.That(known.Single(k => k.Key == TestMysteryContent.TestimonyKey).Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(known.Single(k => k.Key == TestMysteryContent.BenchMemoryKey).Verification, Is.EqualTo(KnowledgeVerification.Recalled));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [TestCase(1.99f, true)]
        [TestCase(2.01f, false)]
        public void Read_NeedsToBeWithinReach(float distance, bool expected)
        {
            Choose();
            RunTo(AtBench);
            MoveTo(new WorldPosition(TestMysteryContent.BenchSpot.X - distance, 0.05f, TestMysteryContent.BenchSpot.Z));
            var receipt = Execute(Memory.Read(Player, Resident));
            Assert.That((receipt.IsCompleted, receipt.Violation), Is.EqualTo((expected, expected ? WorldRuleViolation.None : WorldRuleViolation.MemoryOutOfReach)));
            Assert.That(Uses, Is.EqualTo(expected ? 1 : 0));
        }

        [Test]
        public void OtherActors_OtherAbilities_ItemsAndTheDead_AreRefused()
        {
            Assert.That(Execute(Memory.Read(Player, Resident)).IsCompleted, Is.False, "Nothing is chosen yet.");
            Choose();
            RunTo(AtBench);
            MoveNextTo(Resident);
            Assert.That(Execute(Memory.Read(Passerby, Resident)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));
            Assert.That(Execute(Memory.Read(Player, new EntityId(101))).Violation, Is.EqualTo(WorldRuleViolation.UnknownNpc));
            Assert.That(Execute(Loop.Termination.DebugKill(Resident)).IsCompleted, Is.True);
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.ActorDead));

            Attach(SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()));
            _session.StartFirstLoop();
            Bind();
            Choose(103);
            RunTo(AtBench);
            MoveNextTo(Resident);
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That(Known(), Is.Empty);
        }

        [Test]
        public void Hud_ExplainsHowToUseIt()
        {
            Choose();
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.AbilityHint, Is.EqualTo("[F] 기억 탐색 · 사람에게 2 m 이내로"));
        }

        [Test]
        public void File_AndTheNextLoop_KeepTheMemoryAsARecollection()
        {
            Choose();
            RunTo(AtBench);
            MoveNextTo(Resident);
            Execute(Memory.Read(Player, Resident));
            Reload();
            Assert.That((Memory.RecalledCount, Memory.LatestText, Uses), Is.EqualTo((2, TestMysteryContent.BenchMemoryText, 1L)));
            Assert.That(Execute(Memory.Read(Player, Resident)).Violation, Is.EqualTo(WorldRuleViolation.NoMemoryToRead), "It stays read after loading.");
            RunTo(BackHome);
            MoveNextTo(Resident);
            Assert.That(Execute(Memory.Read(Player, Resident)).IsCompleted, Is.True);

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Bind();
            Assert.That((World.MemoryReads.Reads.Count, World.MemoryReads.InitialClaim, Known().Count), Is.EqualTo((0, 0L, 0)));
            var read = new[] { TestMysteryContent.BookMemoryKey, TestMysteryContent.BenchMemoryKey, TestMysteryContent.HomeMemoryKey };
            Assert.That(PastMemories(), Is.EquivalentTo(read));
            Reload();
            Assert.That(PastMemories(), Is.EquivalentTo(read));

            Choose();
            RunTo(AtBench);
            MoveNextTo(Resident);
            Assert.That(Execute(Memory.Read(Player, Resident)).IsCompleted, Is.True, "The new loop's resident has its own memory.");
        }

        [Test]
        public void Journal_CanLinkAMemoryToAHypothesis_AndTheFileKeepsTheSource()
        {
            Choose();
            RunTo(BackHome);
            MoveNextTo(Resident);
            Execute(Memory.Read(Player, Resident));
            Execute(Memory.Read(Player, Resident));
            using (var journal = _session.OpenJournal(Player))
            {
                var memories = journal.Current.Where(i => i.Source.Verification == KnowledgeVerification.Recalled).ToArray();
                Assert.That(memories.Length, Is.EqualTo(3));
                Assert.That(journal.Apply(journal.CreateHypothesis("벤치?", "기억과 증언이 다르다", memories.Take(2), HypothesisStatus.Considering)).Succeeded, Is.True);
            }

            Reload();
            Assert.That(_session.Journal.Entries.Single().Links.Select(l => l.Verification), Is.All.EqualTo(KnowledgeVerification.Recalled));
        }

        [TestCase("missing")]
        [TestCase("missingReads")]
        [TestCase("initialRemoved")]
        [TestCase("initialOther")]
        [TestCase("initialOutcome")]
        [TestCase("removed")]
        [TestCase("npc")]
        [TestCase("step")]
        [TestCase("undefinedStep")]
        [TestCase("observation")]
        [TestCase("claim")]
        [TestCase("duplicate")]
        [TestCase("useCount")]
        [TestCase("target")]
        [TestCase("ability")]
        [TestCase("exactTime")]
        [TestCase("verification")]
        [TestCase("channel")]
        public void CorruptSnapshot_IsRejected(string field)
        {
            Choose();
            RunTo(AtBench);
            MoveNextTo(Resident);
            Execute(Memory.Read(Player, Resident));
            Assert.That(Failure(() => Restore(Snapshot())), Is.Null);
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var reads = world.MemoryReads;
            var read = reads.Reads.Single();
            var known = world.Knowledge.Records.Single(k => k.ClaimId == read.Claim);
            switch (field)
            {
                case "missing": world.MemoryReads = null; break;
                case "missingReads": reads.Reads = null; break;
                case "initialRemoved": reads.InitialClaim = 0; break;
                case "initialOther": reads.InitialClaim = read.Claim; break;
                case "initialOutcome": world.AbilitySelection.InitialEffectOutcome = (int)InitialAbilityEffectOutcome.NoEffectDefined; break;
                case "removed": reads.Reads = new MemoryReadData[0]; break;
                case "npc": read.Npc = Passerby.Value; break;
                case "step": read.Step = 1; break;
                case "undefinedStep": read.Step = 9; break;
                case "observation": read.Observation = world.KnowledgeSources.Observations.First(o => o.Observer != Resident.Value).Id; break;
                case "claim": read.Claim = 1; break;
                case "duplicate": reads.Reads = new[] { read, read }; break;
                case "useCount": world.Activations.Usage.Single().Count++; break;
                case "target": world.Activations.RecentlyEnded.Single().Target = Passerby.Value; break;
                case "ability": world.Activations.RecentlyEnded.Single().Ability = "AB_007"; break;
                case "exactTime": world.KnowledgeSources.Claims.Single(c => c.Id == read.Claim).OccurrenceTime += 660_000; break;
                case "verification": known.Verification = (int)KnowledgeVerification.Reported; break;
                case "channel": known.Channel = (int)KnowledgeChannel.Communication; break;
            }

            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), field);
        }

        [Test]
        public void StrictJson_RequiresTheMemoryStore()
        {
            Choose();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"MemoryReads\"", "\"RemovedMemoryReads\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        [Test]
        public void Definitions_RejectDuplicatesAndInvalidValues()
        {
            var key = new KnowledgeKey("TestMystery.X");
            var memory = new MemoryDefinition(Resident, 0, key, "x");
            Assert.That(Failure(() => new InvestigationDefinition(null, null, null, memories: new[] { memory, memory })), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => new InvestigationDefinition(null, null, null, memories: new[] { memory }, oldMemory: new OldMemoryDefinition(Resident, key, "x", 0))),
                Is.InstanceOf<ArgumentException>(), "One key, one statement.");
            Assert.That(Failure(() => new MemoryDefinition(Resident, -1, key, "x")), Is.InstanceOf<ArgumentException>());
            Assert.That(Failure(() => new OldMemoryDefinition(Resident, key, "x", 1)), Is.InstanceOf<ArgumentException>(), "An old memory is from before the loop.");
        }

        private static Exception Failure(Action action)
        {
            try { action(); return null; }
            catch (Exception error) { return error; }
        }

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;

            public EntityId EntityId { get; }

            public string DebugName => "Memory test";
        }

        private void Attach(SessionRuntime session)
        {
            _session = session;
            _sessions.Add(session);
        }

        private void Bind()
        {
            _registry = new EntityPresentationRegistry();
            _registry.TryBind(Player, new View(Player), out _player);
        }

        private CommandReceipt Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var receipt), Is.True);
            return receipt;
        }

        private void Choose(long item = 104)
        {
            Assert.That(Execute(Loop.Abilities.Select(Player, new EntityId(item))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
        }

        private void MoveNextTo(EntityId npc)
        {
            Assert.That(World.Npcs.TryGet(npc, out NpcState state), Is.True);
            var at = state.PositionAt(Loop.Simulation.Now);
            MoveTo(new WorldPosition(at.X - 1f, 0.05f, at.Z));
        }

        private void MoveTo(WorldPosition position)
        {
            var poses = Loop.PlayerPoses;
            Assert.That(Execute(poses.Observe(new PlayerPoseObservation(poses.Context, _player, poses.IssueSequence(), PlayerPose.At(position)), _registry)).IsCompleted, Is.True);
        }

        private void RunTo(GameTime time)
        {
            while (Loop.Simulation.Now < time)
            {
                Loop.Simulation.Tick(Math.Min(time.Milliseconds - Loop.Simulation.Now.Milliseconds, 20_000) / 20_000.0);
            }
        }

        /// <summary>What the player knows apart from direct sightings, which these tests may make by standing near people.</summary>
        private IReadOnlyList<KnownClaimView> Known() => Loop.Knowledge.ForActor(Player).Reader.GetAll()
            .Where(k => k.Verification != KnowledgeVerification.DirectObservation).ToList();

        private KnowledgeKey[] PastMemories() => Loop.Knowledge.ForActor(Player).Past.GetAll()
            .Where(p => p.Verification == KnowledgeVerification.Recalled).Select(p => p.Key).ToArray();

        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);

        private SessionRuntime Restore(SessionSnapshotData data)
        {
            var session = SessionSnapshots.Restore(data, _session.Definition, _codec);
            _sessions.Add(session);
            return session;
        }

        private void Reload()
        {
            // A new save service follows no earlier generation, so each reload gets its own folder.
            var store = new FileSessionSaveStore(Path.Combine(_folder, _sessions.Count.ToString()), _session.Id);
            var save = new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual);
            Assert.That(save.IsSaved, Is.True, save.ToString());
            var loaded = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            Attach(loaded.Session);
            Bind();
        }
    }
}
