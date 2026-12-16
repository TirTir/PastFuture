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
    // AB_003 rules, what an afterimage may show, inheritance and saves (ADR-616). The same source runs in Unity and headless.
    // No Handover ID.
    public sealed class RetrocognitionTests
    {
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly EntityId Passerby = TestShopContent.Passerby;
        private static readonly GameTime AtBench = GameTime.At(1, 7, 15);
        private static readonly GameTime BackHome = GameTime.At(1, 7, 32);
        private static readonly WorldPosition Bench = TestMysteryContent.BenchSpot;

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private SessionRuntime _session;
        private EntityPresentationRegistry _registry;
        private EntityBinding _player;
        private string _folder;

        private LoopRuntime Loop => _session.ActiveLoop;
        private RuntimeWorldState World => Loop.World;
        private RetrocognitionService Past => Loop.Retrocognition;
        private EntityId Player => Loop.Protagonist;
        private long Uses => World.Activations.GetUseCount(Player, RetrocognitionAbility.Id);

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFuturePast", Guid.NewGuid().ToString("N"));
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
        public void ChoosingTheMirror_ShowsWhereTheLoopBegan_ForAMoment_WithoutAUseOrKnowledge()
        {
            Choose();
            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(Visible(), Is.EqualTo(new[] { Loop.Definition.PlayerStart.Position }));
            Assert.That((Uses, Past.SeenCount, Past.LatestText, Known().Count), Is.EqualTo((0L, 1, (string)null, 0)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
            Assert.That(World.Afterimages.InitialSeenAt, Is.EqualTo(LoopDefinition.StartTime));
            Assert.That((RetrocognitionAbility.IsVisible(new GameTime(0), new GameTime(119_999)), RetrocognitionAbility.IsVisible(new GameTime(0), new GameTime(120_000))),
                Is.EqualTo((true, false)));
            RunTo(new GameTime(119_000));
            Assert.That(Visible().Count, Is.EqualTo(1));
            RunTo(new GameTime(120_000));
            Assert.That(Visible(), Is.Empty);
        }

        [Test]
        public void Observe_ShowsWhoWasHere_AfterTheyLeft_WhereTheyStood()
        {
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            var command = Past.Observe(Player);
            Assert.That(Execute(command).IsCompleted, Is.True);

            Assert.That(Past.LatestText, Is.EqualTo(TestMysteryContent.BenchAfterimageText));
            Assert.That(Visible(), Is.EqualTo(new[] { Bench }));
            var known = Known().Single();
            Assert.That((known.Key, known.Verification, known.Scope, known.Speaker),
                Is.EqualTo((TestMysteryContent.BenchAfterimageKey, KnowledgeVerification.Afterimage, KnowledgeTemporalScope.CurrentLoop, Player)));
            Assert.That(known.OccurrenceTime, Is.EqualTo(GameTime.At(1, 7, 0).Milliseconds), "Only the hour is kept.");
            var use = World.Activations.RecentlyEnded.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand, use.EndReason),
                Is.EqualTo((RetrocognitionAbility.Id, Player, command.Id, AbilityActivationEndReason.InstantUse)));

            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere));
            Assert.That((Uses, Known().Count), Is.EqualTo((1L, 1)), "Finding nothing is not a use.");
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
            RunTo(new GameTime(BackHome.Milliseconds + 120_000));
            Assert.That(Visible(), Is.Empty);
            Assert.That(Known().Count, Is.EqualTo(1), "The notebook keeps it.");
        }

        [Test]
        public void APlaceHasNoAfterimage_BeforeTheEvent_OrWhileThePersonIsStillThere()
        {
            Choose();
            MoveTo(Near(Bench, 1f));
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere), "Nobody came yet.");
            RunTo(AtBench);
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere), "The resident is standing there.");
            RunTo(BackHome);
            Assert.That(Execute(Past.Observe(Player)).IsCompleted, Is.True);
            MoveTo(Near(TestMysteryContent.Home, 1f));
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere), "The resident is at home now.");
            Assert.That(Uses, Is.EqualTo(1));
        }

        [TestCase(2.99f, true)]
        [TestCase(3.01f, false)]
        public void Observe_NeedsToBeWithinReachOfThePlace(float distance, bool expected)
        {
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, distance));
            var receipt = Execute(Past.Observe(Player));
            Assert.That((receipt.IsCompleted, receipt.Violation), Is.EqualTo((expected, expected ? WorldRuleViolation.None : WorldRuleViolation.NoAfterimageHere)));
            Assert.That(Uses, Is.EqualTo(expected ? 1 : 0));
        }

        [Test]
        public void TheNewestEventComesFirst()
        {
            // A second resident event at the same bench, defined with the wait itself: the newer arrival is shown first.
            var steps = new[]
            {
                new NpcRoutineStep("Test.First", GameTime.At(1, 7, 1), Bench, new GameDuration(60_000), new GameDuration(60_000)),
                new NpcRoutineStep("Test.Second", GameTime.At(1, 7, 5), Near(Bench, 1f), new GameDuration(60_000), new GameDuration(60_000)),
                new NpcRoutineStep("Test.Away", GameTime.At(1, 7, 10), TestMysteryContent.Home, new GameDuration(60_000), new GameDuration(60_000)),
            };
            Attach(SessionRuntime.CreateNew(TwoEvents(new NpcRoutineDefinition("Test.TwoEvents", Resident, TestMysteryContent.Home, steps))));
            _session.StartFirstLoop();
            Bind();
            Choose();
            RunTo(GameTime.At(1, 7, 12));
            MoveTo(Near(Bench, 1f));
            Execute(Past.Observe(Player));
            Assert.That(Past.LatestText, Is.EqualTo("second"));
            Execute(Past.Observe(Player));
            Assert.That((Past.LatestText, Uses), Is.EqualTo(("first", 2L)));
            Assert.That(Visible(), Is.EqualTo(new[] { Near(Bench, 1f), Bench }));
        }

        [Test]
        public void Observe_LeavesThePastAndThePeopleUnchanged_AndIsNotASighting()
        {
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            var sightings = World.Investigation.Sightings.Count;
            var before = World.Knowledge.GetKnowledgeOf(Resident).Select(k => k.Id).ToArray();
            var observations = Recorded();
            World.Npcs.TryGet(Resident, out var state);
            Execute(Past.Observe(Player));

            Assert.That(World.Knowledge.GetKnowledgeOf(Resident).Select(k => k.Id), Is.EqualTo(before));
            Assert.That(Recorded(), Is.EqualTo(observations));
            World.Npcs.TryGet(Resident, out var after);
            Assert.That(after, Is.SameAs(state));
            Assert.That(World.Investigation.Sightings.Count, Is.EqualTo(sightings));
        }

        [Test]
        public void OtherActors_AndOtherAbilities_AreRefused()
        {
            Assert.That(Execute(Past.Observe(Player)).IsCompleted, Is.False, "Nothing is chosen yet.");
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            Assert.That(Execute(Past.Observe(Passerby)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));

            Attach(SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()));
            _session.StartFirstLoop();
            Bind();
            Choose(106);
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That(Known(), Is.Empty);
        }

        [Test]
        public void Hud_ExplainsHowToUseIt()
        {
            Choose();
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.AbilityHint, Is.EqualTo("[F] 과거 관찰 · 3 m 안에 남은 과거"));
        }

        [Test]
        public void File_KeepsWhatIsStillVisible_AndTheNextLoopOnlyRemembersIt()
        {
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            Execute(Past.Observe(Player));
            Reload();
            Assert.That(Visible(), Is.EqualTo(new[] { Bench }));
            Assert.That((Past.SeenCount, Past.LatestText, Uses), Is.EqualTo((2, TestMysteryContent.BenchAfterimageText, 1L)));
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere), "It stays seen after loading.");

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Bind();
            Assert.That((World.Afterimages.Seen.Count, World.Afterimages.InitialSeenAt.HasValue, Known().Count), Is.EqualTo((0, false, 0)));
            Assert.That(PastAfterimages(), Is.EqualTo(new[] { TestMysteryContent.BenchAfterimageKey }));
            Reload();
            Assert.That(PastAfterimages(), Is.EqualTo(new[] { TestMysteryContent.BenchAfterimageKey }));
            Choose();
            MoveTo(Near(Bench, 1f));
            Assert.That(Execute(Past.Observe(Player)).Violation, Is.EqualTo(WorldRuleViolation.NoAfterimageHere), "It has not happened in the new loop yet.");
        }

        [TestCase("missing")]
        [TestCase("missingSeen")]
        [TestCase("initialRemoved")]
        [TestCase("initialFuture")]
        [TestCase("removed")]
        [TestCase("npc")]
        [TestCase("step")]
        [TestCase("observation")]
        [TestCase("noObservation")]
        [TestCase("claim")]
        [TestCase("duplicate")]
        [TestCase("useCount")]
        [TestCase("useTime")]
        [TestCase("exactTime")]
        [TestCase("verification")]
        [TestCase("channel")]
        public void CorruptSnapshot_IsRejected(string field)
        {
            Choose();
            RunTo(BackHome);
            MoveTo(Near(Bench, 1f));
            Execute(Past.Observe(Player));
            RunTo(new GameTime(BackHome.Milliseconds + 20_000));
            Assert.That(Failure(() => Restore(Snapshot())), Is.Null);
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var store = world.Afterimages;
            var seen = store.Seen.Single();
            var known = world.Knowledge.Records.Single(k => k.ClaimId == seen.Claim);
            switch (field)
            {
                case "missing": world.Afterimages = null; break;
                case "missingSeen": store.Seen = null; break;
                case "initialRemoved": store.InitialSeenAt = null; break;
                case "initialFuture": store.InitialSeenAt = GameTime.At(2, 7, 0).Milliseconds; break;
                case "removed": store.Seen = new AfterimageData[0]; break;
                case "npc": seen.Npc = Passerby.Value; break;
                case "step": seen.Step = 1; break;
                case "observation": seen.Observation = world.KnowledgeSources.Observations.First(o => o.Observer != Resident.Value).Id; break;
                case "noObservation": seen.Observation = 99999; break;
                case "claim": seen.Claim = 1; break;
                case "duplicate": store.Seen = new[] { seen, seen }; break;
                case "useCount": world.Activations.Usage.Single().Count++; break;
                case "useTime":
                    var use = world.Activations.RecentlyEnded.Single();
                    use.StartTime -= 1000;
                    use.EndTime = use.StartTime;
                    break;
                case "exactTime": world.KnowledgeSources.Claims.Single(c => c.Id == seen.Claim).OccurrenceTime += 660_000; break;
                case "verification": known.Verification = (int)KnowledgeVerification.Unverified; break;
                case "channel": known.Channel = (int)KnowledgeChannel.Communication; break;
            }

            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), field);
        }

        [Test]
        public void StrictJson_RequiresTheAfterimageStore()
        {
            Choose();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"Afterimages\"", "\"RemovedAfterimages\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        [Test]
        public void Definitions_RejectDuplicatesAndInvalidValues()
        {
            var key = new KnowledgeKey("TestMystery.X");
            var afterimage = new AfterimageDefinition(Resident, 0, key, "x");
            Assert.That(Failure(() => new InvestigationDefinition(null, null, null, afterimages: new[] { afterimage, new AfterimageDefinition(Resident, 0, new KnowledgeKey("TestMystery.Y"), "y") })),
                Is.InstanceOf<ArgumentException>(), "One event, one afterimage.");
            Assert.That(Failure(() => new InvestigationDefinition(null, null, null, memories: new[] { new MemoryDefinition(Resident, 0, key, "x") }, afterimages: new[] { afterimage })),
                Is.InstanceOf<ArgumentException>(), "One key, one statement.");
            Assert.That(Failure(() => new AfterimageDefinition(Resident, -1, key, "x")), Is.InstanceOf<ArgumentException>());
        }

        private static SessionDefinition TwoEvents(NpcRoutineDefinition routine) => new SessionDefinition(
            new ContentVersion("PastFuture.Test.TwoEvents", 1),
            new LoopDefinition("Loop.TwoEvents", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(),
                null, new[] { Resident }, new[] { routine }, playerStart: PlayerPose.At(new WorldPosition(0, 0.05f, 0)),
                investigation: new InvestigationDefinition(null, null, null, afterimages: new[]
                {
                    new AfterimageDefinition(Resident, 0, new KnowledgeKey("Test.First"), "first"),
                    new AfterimageDefinition(Resident, 1, new KnowledgeKey("Test.Second"), "second"),
                })));

        private static WorldPosition Near(WorldPosition place, float distance) => new WorldPosition(place.X - distance, 0.05f, place.Z);

        /// <summary>Everything that was observed in the world so far, as a save would hold it.</summary>
        private string Recorded() => Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot().ActiveLoop.World.KnowledgeSources.Observations));

        private IReadOnlyList<WorldPosition> Visible()
        {
            var places = new List<WorldPosition>();
            Past.CollectVisible(places);
            return places;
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

            public string DebugName => "Past test";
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

        private void Choose(long item = 103)
        {
            Assert.That(Execute(Loop.Abilities.Select(Player, new EntityId(item))).IsCompleted, Is.True);
            Loop.Simulation.Tick(0);
            Assert.That(World.Abilities.Status, Is.EqualTo(AbilitySelectionStatus.Completed));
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

        private KnowledgeKey[] PastAfterimages() => Loop.Knowledge.ForActor(Player).Past.GetAll()
            .Where(p => p.Verification == KnowledgeVerification.Afterimage).Select(p => p.Key).ToArray();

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
