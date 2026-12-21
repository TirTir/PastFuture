using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Devices;
using PastFuture.Application.Entities;
using PastFuture.Application.Items;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Abilities
{
    // AB_005, the breaker and what the test camera records, inheritance and saves (ADR-618). The same source runs in Unity
    // and headless. No Handover ID.
    public sealed class TechnokinesisTests
    {
        private static readonly EntityId RoomLight = TestDeviceContent.RoomLight;
        private static readonly EntityId LaneLight = TestDeviceContent.LaneLight;
        private static readonly EntityId Camera = TestDeviceContent.Camera;
        private static readonly EntityId Breaker = TestDeviceContent.Breaker;
        private static readonly EntityId Resident = TestMysteryContent.Resident;
        private static readonly GameTime BeforeBench = GameTime.At(1, 7, 8);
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
        private DeviceService Devices => Loop.Devices;
        private EntityId Player => Loop.Protagonist;
        private long Uses => World.Activations.GetUseCount(Player, TechnokinesisAbility.Id);

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureDevices", Guid.NewGuid().ToString("N"));
            Restart();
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
        public void TheLoopStartsWithItsDevicesRunning_AndNothingRecorded()
        {
            Assert.That(World.Devices.Devices.Select(d => (d.Id, d.IsOn, d.Switches)),
                Is.EqualTo(new[] { (RoomLight, true, 0L), (LaneLight, true, 0L), (Camera, true, 0L), (Breaker, true, 0L), (TestDeviceContent.Recorder, true, 0L) }));
            foreach (var device in new[] { RoomLight, LaneLight, Camera, Breaker, TestDeviceContent.Recorder })
            {
                Assert.That(EntityIdRanges.Classify(device), Is.EqualTo(EntityIdRange.TestFixture));
                Assert.That(World.Entities.TryGetKind(device, out var kind) && kind == EntityKind.Device, Is.True);
                Assert.That(World.Items.TryGetPlacement(device, out _), Is.False, "A device is not an item.");
                Assert.That(Devices.LooksOn(device), Is.True);
            }

            Assert.That(World.Devices.Recordings, Is.Empty);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void ChoosingTheMonitor_MakesTheRoomLightFlicker_ForAMoment_WithoutAUse()
        {
            Choose();
            Assert.That(World.Abilities.InitialEffectOutcome, Is.EqualTo(InitialAbilityEffectOutcome.Applied));
            Assert.That(World.Devices.FlickerStartedAt, Is.EqualTo(LoopDefinition.StartTime));
            var seen = new List<bool>();
            for (var second = 0; second <= 40; second += 10)
            {
                RunTo(new GameTime(LoopDefinition.StartTime.Milliseconds + second * 1000));
                seen.Add(Devices.LooksOn(RoomLight));
                Assert.That(Devices.IsFlickering, Is.EqualTo(second < 40));
                Assert.That(Devices.LooksOn(LaneLight), Is.True, "Only the room light.");
            }

            Assert.That(seen, Is.EqualTo(new[] { false, true, false, true, true }));
            Assert.That(Devices.IsOn(RoomLight), Is.True, "Its switch was not moved.");
            Assert.That(Uses, Is.Zero);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Light_IsSwitched_AndEachSwitchIsOneUse()
        {
            Choose();
            RunTo(BeforeBench);
            var off = Devices.Use(Player, RoomLight);
            Assert.That(Devices.Use(Player, RoomLight).Status, Is.EqualTo(CommandSubmissionStatus.AlreadyQueued), "One request at a time.");
            Assert.That(Execute(off).IsCompleted, Is.True);
            Assert.That((Devices.IsOn(RoomLight), Devices.LooksOn(RoomLight), Uses), Is.EqualTo((false, false, 1L)));
            var use = World.Activations.RecentlyEnded.Single();
            Assert.That((use.Ability, use.Target, use.StartCommand, use.EndReason),
                Is.EqualTo((TechnokinesisAbility.Id, RoomLight, off.Id, AbilityActivationEndReason.InstantUse)));
            Assert.That(Execute(Devices.Use(Player, RoomLight)).IsCompleted, Is.True);
            Assert.That((Devices.IsOn(RoomLight), Uses), Is.EqualTo((true, 2L)));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [TestCase(7.99f, true)]
        [TestCase(8.01f, false)]
        public void Use_NeedsTheDeviceWithinRange(float distance, bool expected)
        {
            Choose();
            MoveTo(new WorldPosition(-2.9f, 0.05f, -18f + distance));
            Assert.That(Devices.IsWithinRange(LaneLight), Is.EqualTo(expected));
            var receipt = Execute(Devices.Use(Player, LaneLight));
            Assert.That((receipt.IsCompleted, receipt.Violation), Is.EqualTo((expected, expected ? WorldRuleViolation.None : WorldRuleViolation.DeviceOutOfReach)));
            Assert.That((Devices.IsOn(LaneLight), Uses), Is.EqualTo((!expected, expected ? 1L : 0L)));
        }

        [Test]
        public void Camera_ShowsWhatItRecorded_WithItsExactTime_NewestFirst()
        {
            Choose();
            MoveTo(InLane);
            Assert.That(Execute(Devices.Use(Player, Camera)).Violation, Is.EqualTo(WorldRuleViolation.NoRecordingToRead), "Nothing happened yet.");
            RunTo(BackHome);
            Assert.That(World.Devices.Recordings.Select(r => (r.Npc, r.IsRead)), Is.EqualTo(new[] { (TestShopContent.Keeper, false), (Resident, false) }));
            Assert.That(Known(), Is.Empty, "A recording is nobody's knowledge until it is read.");

            Assert.That(Execute(Devices.Use(Player, Camera)).IsCompleted, Is.True);
            var bench = Known().Single();
            Assert.That((bench.Key, bench.Verification, bench.Scope, bench.Speaker),
                Is.EqualTo((TestDeviceContent.BenchRecordKey, KnowledgeVerification.DeviceRecord, KnowledgeTemporalScope.CurrentLoop, Player)));
            Assert.That(bench.OccurrenceTime, Is.EqualTo(World.Devices.Recordings[1].Time.Milliseconds));
            Assert.That(new GameTime(bench.OccurrenceTime), Is.GreaterThanOrEqualTo(GameTime.At(1, 7, 11)).And.LessThan(GameTime.At(1, 7, 12)),
                "It contradicts the resident's \"from 07:10 to 07:30 I was at home\".");
            Assert.That(Devices.LatestText, Is.EqualTo("Day 1 07:11 · " + TestDeviceContent.BenchRecordText));

            Assert.That(Execute(Devices.Use(Player, Camera)).IsCompleted, Is.True);
            Assert.That(Devices.LatestText, Does.EndWith(TestDeviceContent.CounterRecordText));
            Assert.That(Execute(Devices.Use(Player, Camera)).Violation, Is.EqualTo(WorldRuleViolation.NoRecordingToRead));
            Assert.That((Uses, Known().Count, Devices.ReadCount), Is.EqualTo((2L, 2, 2)), "Finding nothing is not a use.");
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void Breaker_NeedsNoAbility_AndTurnsOffOnlyWhatItSupplies()
        {
            Choose(106);
            MoveTo(AtBreaker);
            Assert.That(Execute(Devices.SwitchBreaker(Player, Breaker)).IsCompleted, Is.True);
            Assert.That(new[] { RoomLight, LaneLight, Camera, Breaker }.Select(Devices.LooksOn), Is.EqualTo(new[] { true, false, false, false }));
            Assert.That((Devices.IsOn(LaneLight), Devices.IsPowered(LaneLight)), Is.EqualTo((true, false)), "Its own switch stays as it was.");
            Assert.That(Execute(Devices.Use(Player, LaneLight)).Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That(Execute(Devices.SwitchBreaker(Player, Breaker)).IsCompleted, Is.True);
            Assert.That(Devices.LooksOn(LaneLight), Is.True);
            Assert.That(World.Activations.RecentlyEnded.Any(a => a.Ability == TechnokinesisAbility.Id), Is.False);
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [TestCase(2.49f, true)]
        [TestCase(2.51f, false)]
        public void Breaker_NeedsHandReach(float distance, bool expected)
        {
            Choose();
            MoveTo(new WorldPosition(-2.94f, 0.05f, -20f + distance));
            var receipt = Execute(Devices.SwitchBreaker(Player, Breaker));
            Assert.That((receipt.IsCompleted, receipt.Violation), Is.EqualTo((expected, expected ? WorldRuleViolation.None : WorldRuleViolation.DeviceOutOfReach)));
            Assert.That((Devices.IsOn(Breaker), Uses), Is.EqualTo((!expected, 0L)));
        }

        [Test]
        public void WithoutPower_NothingIsRecorded_AndAB005CannotUseTheDevice()
        {
            Choose();
            RunTo(BeforeBench);
            MoveTo(AtBreaker);
            Execute(Devices.SwitchBreaker(Player, Breaker));
            Assert.That(Execute(Devices.Use(Player, Camera)).Violation, Is.EqualTo(WorldRuleViolation.DeviceWithoutPower), "Its counter recording is kept but cannot be read.");
            Assert.That(Execute(Devices.Use(Player, LaneLight)).Violation, Is.EqualTo(WorldRuleViolation.DeviceWithoutPower));
            RunTo(BackHome);
            Execute(Devices.SwitchBreaker(Player, Breaker));
            RunTo(GameTime.At(1, 7, 40));
            Assert.That(World.Devices.Recordings.Select(r => r.Npc), Is.EqualTo(new[] { TestShopContent.Keeper }), "The bench visit is lost.");
            Assert.That(Uses, Is.Zero);
            Assert.That(Execute(Devices.Use(Player, Camera)).IsCompleted, Is.True);
            Assert.That(Devices.LatestText, Does.EndWith(TestDeviceContent.CounterRecordText));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void PowerBackWhileThePersonIsStillThere_RecordsFromThenOn()
        {
            Choose();
            MoveTo(AtBreaker);
            Execute(Devices.SwitchBreaker(Player, Breaker));
            RunTo(AtBench);
            Assert.That(World.Devices.Recordings, Is.Empty);
            Execute(Devices.SwitchBreaker(Player, Breaker));
            RunTo(GameTime.At(1, 7, 16));
            Assert.That(World.Devices.Recordings.Single(r => r.Npc == Resident).Time, Is.GreaterThanOrEqualTo(AtBench));
            Assert.That(WorldSnapshot.Validate(World), Is.Empty);
        }

        [Test]
        public void TheCameraRecords_WithAnyAbility_ButOnlyTheMonitorReadsIt()
        {
            Choose(106);
            MoveTo(InLane);
            RunTo(BackHome);
            Assert.That(World.Devices.Recordings.Count, Is.EqualTo(2));
            Assert.That(World.Devices.FlickerStartedAt, Is.Null);
            Assert.That(Execute(Devices.Use(Player, Camera)).Violation, Is.EqualTo(WorldRuleViolation.AbilityNotAvailable));
            Assert.That(Known(), Is.Empty);
        }

        [Test]
        public void ACamera_RecordsOnlyWhatIsInItsView()
        {
            // The same bench visit for three cameras: near it, more than 8 m away, and near but behind a wall.
            var near = new EntityId(900_611);
            var far = new EntityId(900_612);
            var behindWall = new EntityId(900_613);
            DeviceDefinition Eye(EntityId id, float x, float z) =>
                new DeviceDefinition(id, "x", DeviceFunction.Camera, EntityId.None, new WorldPosition(x, 2.4f, z), new WorldPosition(0.2f, 0.2f, 0.2f));
            RecordingDefinition Bench(EntityId id) => new RecordingDefinition(id, Resident, 0, new KnowledgeKey("Test.Record" + id.Value), "x");
            var wall = new OccluderBox(new WorldPosition(-3f, 0, -19.1f), new WorldPosition(3f, 3f, -19f));
            var network = new DeviceNetworkDefinition(new[] { Eye(near, -2.85f, -15f), Eye(far, 1.7f, -8.5f), Eye(behindWall, 1.7f, -21f) },
                new[] { Bench(near), Bench(far), Bench(behindWall) }, new PerceptionProfile(8f, 0, 1f, new[] { wall }, 0), EntityId.None);
            Attach(SessionRuntime.CreateNew(new SessionDefinition(new ContentVersion("PastFuture.Test.Cameras", 1),
                new LoopDefinition("Loop.Cameras", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                    new[] { Resident }, new[] { TestMysteryContent.CreateRoutine() }, playerStart: PlayerPose.At(new WorldPosition(0, 0.05f, 0)), devices: network))));
            _session.StartFirstLoop();
            Bind();
            Choose();
            RunTo(BackHome);
            Assert.That(World.Devices.Recordings.Select(r => r.Camera), Is.EqualTo(new[] { near }));
        }

        [Test]
        public void OtherActors_AndWrongDevices_AreRefused()
        {
            Assert.That(Execute(Devices.Use(Player, RoomLight)).IsCompleted, Is.False, "Nothing is chosen yet.");
            Choose();
            MoveTo(AtBreaker);
            Assert.That(Execute(Devices.Use(Resident, LaneLight)).Violation, Is.EqualTo(WorldRuleViolation.NotAbilityOwner));
            Assert.That(Execute(Devices.SwitchBreaker(Resident, Breaker)).Violation, Is.EqualTo(WorldRuleViolation.InvalidActor));
            Assert.That(Execute(Devices.Use(Player, Breaker)).Violation, Is.EqualTo(WorldRuleViolation.InvalidDevice), "A breaker is not electronic.");
            Assert.That(Execute(Devices.SwitchBreaker(Player, LaneLight)).Violation, Is.EqualTo(WorldRuleViolation.InvalidDevice));
            Assert.That(Execute(Devices.Use(Player, new EntityId(105))).Rejection, Is.EqualTo(CommandRejection.InvalidPayload));
            Assert.That(Uses, Is.Zero);
        }

        [Test]
        public void Hud_ShowsWhatCanBeDone_AndNotWhetherSomethingWasRecorded()
        {
            Choose();
            var hud = new PlayerHudReader(Loop, new ItemInteractionService(Loop.Simulation, _registry), new TelekinesisService(Loop.Simulation, _registry));
            Assert.That(hud.AbilityHint, Is.EqualTo("[F] 조준한 전자기기 · 8 m 이내"));
            Assert.That((hud.DeviceHint(RoomLight), hud.DeviceHint(Camera), hud.DeviceHint(Breaker)), Is.EqualTo(("[F] 조명 끄기", (string)null, (string)null)));
            Execute(Devices.Use(Player, RoomLight));
            Assert.That(hud.DeviceHint(RoomLight), Is.EqualTo("[F] 조명 켜기"));
            MoveTo(AtBreaker);
            Assert.That((hud.DeviceHint(Camera), hud.DeviceHint(Breaker)), Is.EqualTo(("[F] CCTV 기록 읽기", "[E] 차단기 내리기")));
            Execute(Devices.SwitchBreaker(Player, Breaker));
            Assert.That((hud.DeviceHint(Camera), hud.DeviceHint(LaneLight), hud.DeviceHint(Breaker)), Is.EqualTo(("전원 없음", "전원 없음", "[E] 차단기 올리기")));
        }

        [Test]
        public void File_KeepsDevicesAndRecordings_AndTheNextLoopOnlyRemembersWhatWasRead()
        {
            Choose();
            RunTo(BackHome);
            Execute(Devices.Use(Player, RoomLight));
            MoveTo(InLane);
            Execute(Devices.Use(Player, Camera));
            Reload();
            Assert.That((Devices.IsOn(RoomLight), Devices.ReadCount, Uses), Is.EqualTo((false, 1, 2L)));
            Assert.That(Devices.LatestText, Does.EndWith(TestDeviceContent.BenchRecordText));
            Assert.That(World.Devices.Recordings.Count(r => !r.IsRead), Is.EqualTo(1), "The unread one is still on the camera.");
            MoveTo(AtBreaker);
            Execute(Devices.SwitchBreaker(Player, Breaker));
            Reload();
            Assert.That((Devices.IsOn(Breaker), Devices.LooksOn(LaneLight)), Is.EqualTo((false, false)));

            Execute(Loop.Termination.Restart(Player));
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            Bind();
            Assert.That(World.Devices.Devices.All(d => d.IsOn && d.Switches == 0), Is.True, "Every device starts again.");
            Assert.That((World.Devices.Recordings.Count, World.Devices.FlickerStartedAt.HasValue, Known().Count), Is.EqualTo((0, false, 0)));
            Assert.That(PastRecords(), Is.EqualTo(new[] { TestDeviceContent.BenchRecordKey }));
            Reload();
            Assert.That(PastRecords(), Is.EqualTo(new[] { TestDeviceContent.BenchRecordKey }));
        }

        [TestCase("missing")]
        [TestCase("missingDevices")]
        [TestCase("missingRecordings")]
        [TestCase("flickerRemoved")]
        [TestCase("flickerFuture")]
        [TestCase("deviceRemoved")]
        [TestCase("deviceTwice")]
        [TestCase("function")]
        [TestCase("power")]
        [TestCase("isOn")]
        [TestCase("wasOn")]
        [TestCase("switches")]
        [TestCase("changedFuture")]
        [TestCase("changedNever")]
        [TestCase("cameraOff")]
        [TestCase("recordingRemoved")]
        [TestCase("recordingTwice")]
        [TestCase("recordingNpc")]
        [TestCase("recordingStep")]
        [TestCase("recordingCamera")]
        [TestCase("recordingEarly")]
        [TestCase("recordingFuture")]
        [TestCase("recordedWithoutPower")]
        [TestCase("claimMissing")]
        [TestCase("claimOther")]
        [TestCase("claimRemoved")]
        [TestCase("claimTime")]
        [TestCase("useCount")]
        [TestCase("useTarget")]
        [TestCase("verification")]
        [TestCase("channel")]
        public void CorruptSnapshot_IsRejected(string field)
        {
            Choose();
            RunTo(BackHome);
            MoveTo(AtBreaker);
            Execute(Devices.Use(Player, LaneLight));
            Execute(Devices.Use(Player, Camera));
            Execute(Devices.SwitchBreaker(Player, Breaker));
            RunTo(GameTime.At(1, 7, 35));
            MoveTo(InLane); // A later commit, so that 07:34 is not simply after the last change.
            Assert.That(Failure(() => Restore(Snapshot())), Is.Null);
            var data = Snapshot();
            var world = data.ActiveLoop.World;
            var store = world.Devices;
            var light = store.Devices.Single(d => d.Id == LaneLight.Value);
            var room = store.Devices.Single(d => d.Id == RoomLight.Value);
            var camera = store.Devices.Single(d => d.Id == Camera.Value);
            var read = store.Recordings.Single(r => r.Claim != 0);
            var unread = store.Recordings.Single(r => r.Claim == 0);
            var known = world.Knowledge.Records.Single(k => k.ClaimId == read.Claim);
            var future = GameTime.At(2, 7, 0).Milliseconds;
            switch (field)
            {
                case "missing": world.Devices = null; break;
                case "missingDevices": store.Devices = null; break;
                case "missingRecordings": store.Recordings = null; break;
                case "flickerRemoved": store.FlickerStartedAt = null; break;
                case "flickerFuture": store.FlickerStartedAt = future; break;
                case "deviceRemoved": store.Devices = store.Devices.Where(d => d != room).ToArray(); break;
                case "deviceTwice": store.Devices = store.Devices.Append(room).ToArray(); break;
                case "function": light.Function = 9; break;
                case "power": light.PowerSource = RoomLight.Value; break;
                case "isOn": room.IsOn = false; break;
                case "wasOn": light.WasOnAtStart = false; light.IsOn = true; break;
                case "switches": light.Switches += 2; break;
                case "changedFuture": light.ChangedAt = future; break;
                case "changedNever": room.ChangedAt += 1000; break;
                case "cameraOff": camera.IsOn = false; camera.Switches = 1; break;
                case "recordingRemoved": store.Recordings = new[] { unread }; break;
                case "recordingTwice": store.Recordings = store.Recordings.Append(unread).ToArray(); break;
                case "recordingNpc": unread.Npc = TestShopContent.Passerby.Value; break;
                case "recordingStep": unread.Step = 1; break;
                case "recordingCamera": unread.Camera = LaneLight.Value; break;
                case "recordingEarly": unread.Time = LoopDefinition.StartTime.Milliseconds; break;
                case "recordingFuture": unread.Time = future; break;
                case "recordedWithoutPower": unread.Time = GameTime.At(1, 7, 34).Milliseconds; break;
                case "claimMissing": read.Claim = 99999; break;
                case "claimOther": read.Claim = world.KnowledgeSources.Claims.First(c => c.Id != read.Claim).Id; break;
                case "claimRemoved": read.Claim = 0; break;
                case "claimTime": read.Time += 1000; break;
                case "useCount": world.Activations.Usage.Single().Count++; break;
                case "useTarget": world.Activations.RecentlyEnded.First(a => a.Target == LaneLight.Value).Target = RoomLight.Value; break;
                case "verification": known.Verification = (int)KnowledgeVerification.Unverified; break;
                case "channel": known.Channel = (int)KnowledgeChannel.Communication; break;
            }

            var error = Failure(() => Restore(data));
            Assert.That(error, Is.InstanceOf<SnapshotException>(), field);
            if (field == "deviceRemoved")
            {
                Assert.That(error.ToString(), Does.Contain("has no state"), "The world itself is refused, not only its content.");
            }
        }

        [Test]
        public void StrictJson_RequiresTheDeviceStore()
        {
            Choose();
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            var changed = json.Replace("\"FlickerStartedAt\"", "\"RemovedFlicker\"");
            Assert.That(changed, Is.Not.EqualTo(json));
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
        }

        [Test]
        public void Definitions_RejectInvalidNetworks()
        {
            var size = new WorldPosition(1, 1, 1);
            DeviceDefinition Device(long id, DeviceFunction function, long source = 0) =>
                new DeviceDefinition(new EntityId(id), "x", function, source == 0 ? EntityId.None : new EntityId(source), default, size);
            var eyes = new PerceptionProfile(8f, 0, 1f, null, 0);
            var record = new RecordingDefinition(new EntityId(900_601), Resident, 0, new KnowledgeKey("Test.Record"), "x");
            DeviceNetworkDefinition Network(DeviceDefinition[] devices, RecordingDefinition[] recordings = null, PerceptionProfile view = null, EntityId light = default) =>
                new DeviceNetworkDefinition(devices, recordings, view, light);

            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Camera) }, new[] { record }, eyes)), Is.Null);
            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Light), Device(900_601, DeviceFunction.Light) })), Is.InstanceOf<ArgumentException>(), "Same id.");
            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Light, 900_602), Device(900_602, DeviceFunction.Light) })), Is.InstanceOf<ArgumentException>(), "Supplied by a light.");
            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Light) }, new[] { record }, eyes)), Is.InstanceOf<ArgumentException>(), "A light records nothing.");
            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Camera) }, new[] { record })), Is.InstanceOf<ArgumentException>(), "No view.");
            Assert.That(Failure(() => Network(new[] { Device(900_601, DeviceFunction.Camera) }, light: new EntityId(900_601))), Is.InstanceOf<ArgumentException>(), "Only a light flickers.");
            Assert.That(Failure(() => new LoopDefinition("Loop.X", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                playerStart: PlayerPose.At(default), devices: Network(new[] { Device(900_601, DeviceFunction.Camera) }, new[] { record }, eyes))), Is.InstanceOf<ArgumentException>(), "No such routine.");
            Assert.That(Failure(() => new LoopDefinition("Loop.X", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(), null,
                playerStart: PlayerPose.At(default), devices: Network(new[] { Device(105, DeviceFunction.Light) }))), Is.InstanceOf<ArgumentException>(), "The monitor is an item.");
        }

        private static WorldPosition InLane => new WorldPosition(0, 0.05f, -15f);

        private static WorldPosition AtBreaker => new WorldPosition(-2f, 0.05f, -20f);

        private void Restart()
        {
            Attach(SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition()));
            _session.StartFirstLoop();
            Bind();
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

            public string DebugName => "Device test";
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

        private void Choose(long item = 105)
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

        private IReadOnlyList<KnownClaimView> Known() => Loop.Knowledge.ForActor(Player).Reader.GetAll()
            .Where(k => k.Verification == KnowledgeVerification.DeviceRecord).ToList();

        private KnowledgeKey[] PastRecords() => Loop.Knowledge.ForActor(Player).Past.GetAll()
            .Where(p => p.Verification == KnowledgeVerification.DeviceRecord).Select(p => p.Key).ToArray();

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
