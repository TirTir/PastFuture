using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Streaming;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Events
{
    // ADR-647 (M7 step 4-1): EVT_003, 004, 005 and 007 with the days of 한재욱 and the reporter. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class FormalMeetingsTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Han = FormalMeetingsContent.HanJaewook, Reporter = FormalMeetingsContent.Reporter,
            Kang = WestCityContent.KangTaeseok, Jeongheon = MedicalEstateContent.BaekJeongheon, Seojin = MedicalEstateContent.BaekSeojin, Dohyeon = OuterCityContent.BaekDohyeon;
        private static readonly EntityId[] People = { Han, Reporter };
        private static readonly GameTime End = GameTime.At(2, 9, 30);
        private readonly ScheduledEventPayloadCodecs _codecs = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private string _folder;

        private sealed class View : IEntityPresentation
        {
            public View(EntityId id) => EntityId = id;
            public EntityId EntityId { get; }
            public string DebugName => EntityId.ToString();
        }

        [SetUp]
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureFormalMeetings", Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions) session.Dispose();
            _sessions.Clear();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }

        private static void Execute(LoopRuntime loop, CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString());
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True, receipt?.ToString());
        }

        private static void Choose(LoopRuntime loop)
        {
            loop.Simulation.SetTimeScale(1);
            Execute(loop, loop.Abilities.Select(Player, new EntityId(109)));
            loop.Simulation.Tick(0);
        }

        private SessionRuntime Running(WorldPosition? player = null)
        {
            var session = SessionRuntime.CreateNew(MainScenarioContent.CreateSessionDefinition());
            _sessions.Add(session);
            session.StartFirstLoop();
            var loop = session.ActiveLoop;
            Choose(loop);
            if (player.HasValue)
            {
                var views = new EntityPresentationRegistry();
                Assert.That(views.TryBind(Player, new View(Player), out var binding), Is.EqualTo(BindResult.Bound));
                var poses = loop.PlayerPoses;
                Execute(loop, poses.Observe(new PlayerPoseObservation(poses.Context, binding, poses.IssueSequence(), PlayerPose.At(player.Value)), views));
            }

            return session;
        }

        private static void AdvanceTo(LoopRuntime loop, GameTime time)
        {
            var ms = time.Milliseconds - loop.Simulation.Now.Milliseconds;
            Assert.That(ms, Is.GreaterThanOrEqualTo(0));
            while (ms > 0)
            {
                var step = Math.Min(ms, 60_000);
                loop.Simulation.Tick(step / 1000.0);
                ms -= step;
            }
        }

        private static NpcState State(LoopRuntime loop, EntityId npc)
        {
            Assert.That(loop.World.Npcs.TryGet(npc, out var state), Is.True, npc.ToString());
            return state;
        }

        private static string Fingerprint(LoopRuntime loop, IEnumerable<EntityId> npcs) => string.Join("\n", npcs.Select(id =>
        {
            var s = State(loop, id);
            return $"{id} {s.StepIndex} {s.Status} {s.StartedAt} {s.EndsAt} {s.Origin} {s.Destination} [{string.Join(";", s.Via)}] {s.PositionAt(loop.Simulation.Now)}";
        }));

        private static WorldPosition At(LoopRuntime loop, EntityId npc) => State(loop, npc).PositionAt(loop.Simulation.Now);

        private static double Distance(WorldPosition a, WorldPosition b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

        private static AppointmentState Meeting(LoopRuntime loop, string id)
        {
            Assert.That(loop.World.Appointments.TryGet(id, out var state), Is.True, id);
            return state;
        }

        private static ScheduledEvent Event(LoopRuntime loop, string id) => loop.World.Schedule.GetAll().Single(e => e.EventType == id);

        private static void Kill(LoopRuntime loop, EntityId actor) => Execute(loop, loop.Termination.DebugKill(actor));

        /// <summary>Everything anybody knows of these events, as "owner key speaker verification".</summary>
        private static List<string> Known(LoopRuntime loop) => loop.Definition.InitialActors.Concat(new[] { Player })
            .SelectMany(actor => loop.Knowledge.ForActor(actor).Reader.GetAll().Where(v => v.Key.Value.StartsWith("Main.Facility.") || v.Key.Value.StartsWith("Main.Event."))
                .Select(v => $"{actor.Value} {v.Key.Value.Substring(5)} {v.Speaker.Value} {v.Verification}")).OrderBy(x => x, StringComparer.Ordinal).ToList();

        private static readonly string[] AtTheStart = { "7 Facility.DisclosurePrepared 7 Unverified", "7 Facility.RecordsDiffer 7 Unverified" };
        private static readonly string[] AtTheEnd = AtTheStart.Concat(new[]
        {
            "8 Facility.RecordsDiffer 7 Reported", "301 Facility.DisclosurePrepared 7 Reported",
            "3 Event.EVT_005 3 DirectObservation", "6 Event.EVT_005 6 DirectObservation",
            "3 Event.EVT_007 3 DirectObservation", "6 Event.EVT_007 6 DirectObservation", "11 Event.EVT_007 11 DirectObservation",
        }).OrderBy(x => x, StringComparer.Ordinal).ToArray();

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheFourApprovedEvents_WithTheApprovedPeople()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(Han, Is.EqualTo(MainScenarioCast.HanJaewook.Entity));
            Assert.That(Reporter.Value, Is.EqualTo(301));
            Assert.That(EntityIdRanges.Classify(Reporter), Is.EqualTo(EntityIdRange.ContentFixed));
            Assert.That(MainScenarioCast.TryFind(Reporter, out _), Is.False, "the reporter is nobody of GDD 4");
            Assert.That(loop.InitialActors.Skip(17), Is.EqualTo(People));
            Assert.That(loop.Appointments.Select(a => (a.Id, a.Sender, a.Recipient, a.OpensAt)), Is.EqualTo(new[]
            {
                ("EVT_003", Han, Kang, GameTime.At(1, 11, 0)), ("EVT_004", Han, Reporter, GameTime.At(1, 14, 0)),
            }));
            Assert.That(loop.InitialEvents.Where(e => e.EventType != "Test.Accident").Select(e => (e.EventType, e.Time)), Is.EquivalentTo(new[]
            {
                ("EVT_005", GameTime.At(1, 17, 0)), ("EVT_007", GameTime.At(2, 8, 0)),
            }));
            Assert.That(loop.InitialEvents.Single(e => e.EventType == "EVT_005").Conditions.Participants.Select(p => p.Actor), Is.EqualTo(new[] { Jeongheon, Seojin }));
            Assert.That(loop.InitialEvents.Single(e => e.EventType == "EVT_007").Conditions.Participants.Select(p => p.Actor), Is.EqualTo(new[] { Jeongheon, Seojin, Dohyeon }));
            foreach (var row in MainScenarioEvents.All())
                Assert.That(row.Authoring == FormalEventAuthoring.Authored, Is.EqualTo(loop.Appointments.Any(a => a.Id == row.Id) || loop.InitialEvents.Any(e => e.EventType == row.Id)), row.Id);
            foreach (var later in new[] { MainScenarioCast.YoonHaewon, MainScenarioCast.ParkJinsu })
                Assert.That(loop.InitialActors, Has.None.EqualTo(later.Entity), later.ContentId + " comes in 4-2 or 4-3");
        }

        [Test]
        public void Content_GivesThePlayerNothingToReadOrAsk_AndNamesNoSecretInIds()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var involved = new[] { Han, Reporter, Kang, Jeongheon, Seojin, Dohyeon };
            Assert.That(loop.Investigation.Testimonies.Any(t => involved.Contains(t.Npc)), Is.False);
            Assert.That(loop.Investigation.Memories.Any(m => involved.Contains(m.Npc)), Is.False);
            Assert.That(loop.Investigation.Afterimages.Any(a => involved.Contains(a.Npc)), Is.False);
            Assert.That(loop.Investigation.Sightings.Any(s => involved.Contains(s.Npc)), Is.False);
            Assert.That(loop.Npcs.Where(n => People.Contains(n.Actor)).SelectMany(n => n.Steps).Select(s => s.Activity).Distinct(),
                Is.EquivalentTo(new[] { "Police.Visit", "Cafe.Visit", "Home", "Road.Stop", "Station.Stay", "Newspaper.Work" }));
            Assert.That(loop.InitialClaims.Select(c => c.Owner), Is.All.EqualTo(Han));
            foreach (var word in new[] { "주인공", "윤해원", "서이현", "백정헌", "증인" })
                Assert.That(loop.InitialClaims.Any(c => c.Value.Contains(word)), Is.False, word);
            var ids = new[] { FormalMeetingsContent.HouseSite, FormalMeetingsContent.StationSite, FormalMeetingsContent.NewspaperSite, FormalMeetingsContent.HouseDoor, FormalMeetingsContent.StationDoor, FormalMeetingsContent.NewspaperDoor };
            foreach (var word in new[] { "Han", "Jaewook", "Hide", "Secret" })
                Assert.That(ids.Any(id => id.IndexOf(word, StringComparison.Ordinal) >= 0), Is.False, word);
        }

        [Test]
        public void ThreeClosedBuildings_AreEachBehindOneDoor()
        {
            var city = MainCityContent.Create();
            foreach (var (place, site, door) in new[]
                     {
                         (FormalMeetingsContent.House, FormalMeetingsContent.HouseSite, FormalMeetingsContent.HouseDoor),
                         (FormalMeetingsContent.Newspaper, FormalMeetingsContent.NewspaperSite, FormalMeetingsContent.NewspaperDoor),
                         (FormalMeetingsContent.Station, FormalMeetingsContent.StationSite, FormalMeetingsContent.StationDoor),
                     })
            {
                Assert.That(city.TryLocate(place, out var at) && at.Site == site, Is.True, site);
                Assert.That(city.Portals.Where(p => p.Joins(site)).Select(p => p.Id), Is.EqualTo(new[] { door }));
            }
        }

        // --- Days ------------------------------------------------------------------------------------------------------

        [Test]
        public void Han_IsWhereTheSourceSays_ThenAtTheStation_ToTheLastDay()
        {
            var loop = Running().ActiveLoop;
            void Expect(int day, int hour, int minute, WorldPosition han, WorldPosition reporter)
            {
                AdvanceTo(loop, GameTime.At(day, hour, minute));
                Assert.That(At(loop, Han), Is.EqualTo(han), $"7 on day {day} {hour}:{minute:00}");
                Assert.That(At(loop, Reporter), Is.EqualTo(reporter), $"301 on day {day} {hour}:{minute:00}");
            }

            Expect(1, 7, 30, FormalMeetingsContent.House, FormalMeetingsContent.Newspaper);
            Expect(1, 9, 0, FormalMeetingsContent.House, FormalMeetingsContent.Newspaper);
            Expect(1, 11, 1, FormalMeetingsContent.PoliceVisitor, FormalMeetingsContent.Newspaper);
            Expect(1, 14, 1, FormalMeetingsContent.CafeGuest, FormalMeetingsContent.CafeReporter);
            Expect(1, 14, 28, FormalMeetingsContent.CafeGuest, FormalMeetingsContent.CafeReporter);
            Expect(1, 17, 0, FormalMeetingsContent.House, FormalMeetingsContent.Newspaper);
            Expect(1, 20, 58, FormalMeetingsContent.House, FormalMeetingsContent.Newspaper);
            AdvanceTo(loop, GameTime.At(1, 21, 5));
            Assert.That(State(loop, Han).Status, Is.EqualTo(NpcRoutineStatus.Moving), "gone at 21:00");
            Expect(1, 23, 33, FormalMeetingsContent.Station, FormalMeetingsContent.Newspaper);
            for (var day = 2; day <= 7; day++) Expect(day, 12, 0, FormalMeetingsContent.Station, FormalMeetingsContent.Newspaper);
        }

        [Test]
        public void TheFamily_ComesOnDay2_AndKeepsItsOtherDays()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(2, 7, 57));
            Assert.That(At(loop, Jeongheon), Is.EqualTo(MedicalEstateContent.Mansion));
            Assert.That(At(loop, Seojin), Is.EqualTo(MedicalEstateContent.MansionGuest));
            Assert.That(At(loop, Dohyeon), Is.EqualTo(FormalMeetingsContent.MansionSecondGuest));
            AdvanceTo(loop, GameTime.At(2, 11, 48));
            Assert.That(At(loop, Seojin), Is.EqualTo(MedicalEstateContent.WildlifePost));
            Assert.That(At(loop, Dohyeon), Is.EqualTo(OuterCityContent.ShippingPost));
            AdvanceTo(loop, GameTime.At(3, 8, 0));
            Assert.That(At(loop, Seojin), Is.EqualTo(MedicalEstateContent.SeojinHome));
            Assert.That(State(loop, Dohyeon).Status, Is.EqualTo(NpcRoutineStatus.Moving), "to work as on other days");
        }

        [Test]
        public void Nobody_StandsOrWalksInsideThem()
        {
            var loop = Running().ActiveLoop;
            var everyone = loop.Definition.Npcs.Select(n => n.Actor).ToList();
            var close = new SortedSet<string>();
            for (var time = GameTime.At(1, 7, 30); time <= GameTime.At(2, 12, 0); time += GameDuration.FromSeconds(15))
            {
                AdvanceTo(loop, time);
                foreach (var person in new[] { Han, Reporter, Seojin, Dohyeon })
                    foreach (var other in everyone)
                        if (other != person && Distance(At(loop, person), At(loop, other)) < 0.7) close.Add($"{person} {other} {time}");
            }

            Assert.That(close, Is.Empty, string.Join("\n", close.Take(20)));
        }

        // --- Events ----------------------------------------------------------------------------------------------------

        [Test]
        public void EachEvent_TellsOnlyItsPeople_AtItsTime()
        {
            var loop = Running().ActiveLoop;
            Assert.That(Known(loop), Is.EqualTo(AtTheStart));
            AdvanceTo(loop, GameTime.At(1, 10, 58));
            Assert.That(Known(loop), Is.EqualTo(AtTheStart));
            Assert.That(FormalMeetingsContent.InvestigationLevel(loop), Is.Zero);
            AdvanceTo(loop, GameTime.At(1, 11, 5));
            Assert.That(Known(loop).Except(AtTheStart), Is.EqualTo(new[] { "8 Facility.RecordsDiffer 7 Reported" }));
            Assert.That(FormalMeetingsContent.InvestigationLevel(loop), Is.EqualTo(1));
            Assert.That(Meeting(loop, "EVT_003").HeldAt.Value, Is.LessThan(GameTime.At(1, 11, 2)));
            AdvanceTo(loop, GameTime.At(1, 13, 58));
            Assert.That(Known(loop).Count, Is.EqualTo(3));
            AdvanceTo(loop, GameTime.At(1, 14, 5));
            Assert.That(Known(loop).Count, Is.EqualTo(4));
            Assert.That(Meeting(loop, "EVT_004").HeldAt.Value, Is.LessThan(GameTime.At(1, 14, 2)));
            AdvanceTo(loop, GameTime.At(1, 16, 59));
            Assert.That(Known(loop).Count, Is.EqualTo(4));
            AdvanceTo(loop, GameTime.At(1, 17, 5));
            Assert.That(Known(loop).Count(k => k.Contains("EVT_005")), Is.EqualTo(2));
            Assert.That(Event(loop, "EVT_005").Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));
            AdvanceTo(loop, End);
            Assert.That(Known(loop), Is.EqualTo(AtTheEnd));
            Assert.That(Event(loop, "EVT_007").Outcome, Is.EqualTo(ScheduledEventOutcome.Executed));
            Assert.That(Event(loop, "EVT_007").LastEvaluation.Time, Is.EqualTo(GameTime.At(2, 8, 0)));
            Assert.That(loop.World.Causality.Nodes.Count(n => n.Kind == "EventHeld"), Is.EqualTo(2));
            Assert.That(loop.World.Causality.Nodes.Any(n => n.SourceKey.Contains("EVT_006")), Is.False, "his going is not recorded as an event yet");
        }

        [Test]
        public void WithoutHan_NobodyIsTold_AndTheInvestigationDoesNotBegin()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 10, 0));
            Kill(loop, Han);
            AdvanceTo(loop, GameTime.At(1, 15, 0));
            Assert.That(Meeting(loop, "EVT_003").Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Meeting(loop, "EVT_004").Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Known(loop), Is.EqualTo(AtTheStart));
            Assert.That(FormalMeetingsContent.InvestigationLevel(loop), Is.Zero);
        }

        [Test]
        public void WithoutKang_TheReportFails_ButTheContactStillHappens()
        {
            var loop = Running().ActiveLoop;
            Kill(loop, Kang);
            AdvanceTo(loop, GameTime.At(1, 15, 0));
            Assert.That(Meeting(loop, "EVT_003").Status, Is.EqualTo(AppointmentStatus.Missed));
            Assert.That(Known(loop).Except(AtTheStart), Is.EqualTo(new[] { "301 Facility.DisclosurePrepared 7 Reported" }));
            Assert.That(FormalMeetingsContent.InvestigationLevel(loop), Is.Zero);
        }

        [Test]
        public void WithoutSeojin_NeitherFamilyEventHappens_AndNobodyRemembersOne()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            Kill(loop, Seojin);
            AdvanceTo(loop, End);
            foreach (var id in new[] { "EVT_005", "EVT_007" }) Assert.That(Event(loop, id).LastEvaluation.Decision, Is.EqualTo(EventEvaluationDecision.Cancelled), id);
            Assert.That(Known(loop).Any(k => k.Contains("Event.")), Is.False);
        }

        [Test]
        public void APersonNotThere_KeepsTheEventWaiting_AndThenItNeverHappened()
        {
            // The same rule with a place where nobody is: the window is half an hour.
            var policy = MainScenarioContent.CreateSessionDefinition().Loop.InitialEvents.Single(e => e.EventType == "EVT_007").Conditions;
            Assert.That(policy.Window, Is.EqualTo(GameDuration.FromMinutes(30)));
            Assert.That(policy.Preconditions.Count(c => c.Kind == EventConditionKind.ParticipantWithin), Is.EqualTo(3));
            Assert.That(policy.Preconditions.Count(c => c.Kind == EventConditionKind.ParticipantCapable), Is.EqualTo(3));
            var loop = Running().ActiveLoop;
            foreach (var condition in policy.Preconditions.Where(c => c.Kind == EventConditionKind.ParticipantWithin))
            {
                var actor = policy.Participants.Single(p => p.Role == condition.Role).Actor;
                Assert.That(condition.Evaluate(loop.World, policy.Participants, loop.Simulation.Now).Result,
                    Is.EqualTo(actor == Jeongheon ? EventConditionResult.Satisfied : EventConditionResult.Unsatisfied), condition.Id + " at the start");
            }
        }

        // --- The player, saves and loops -------------------------------------------------------------------------------

        [Test]
        public void ThePlayer_LearnsNothing_EvenStandingThere_AndInheritsNothing()
        {
            var session = Running(new WorldPosition(-318, 0.05f, -71));
            var loop = session.ActiveLoop;
            AdvanceTo(loop, End);
            Assert.That(Known(loop), Is.EqualTo(AtTheEnd));
            Assert.That(loop.Knowledge.ForActor(Player).Reader.GetAll().Any(v => v.Key.Value.StartsWith("Main.Facility.") || v.Key.Value.StartsWith("Main.Event.")), Is.False);
            Execute(loop, loop.Termination.Restart(Player));
            var saves = new SessionSaveService(new FileSessionSaveStore(_folder, session.Id), _codecs);
            Assert.That(saves.AdvanceToNextLoop(session).Succeeded, Is.True);
            Assert.That(session.PersistentKnowledge.Records.Any(r => r.Key.Value.StartsWith("Main.Facility.") || r.Key.Value.StartsWith("Main.Event.")), Is.False);
            Choose(session.ActiveLoop);
            Assert.That(Known(session.ActiveLoop), Is.EqualTo(AtTheStart), "a new loop starts over");
            Assert.That(FormalMeetingsContent.InvestigationLevel(session.ActiveLoop), Is.Zero);
            AdvanceTo(session.ActiveLoop, End);
            Assert.That(Known(session.ActiveLoop), Is.EqualTo(AtTheEnd), "and goes the same way");
        }

        [Test]
        public void TheSame_AfterASaveBeforeAndAfterAnyOfThem()
        {
            foreach (var time in new[] { GameTime.At(1, 7, 10), GameTime.At(1, 10, 40), GameTime.At(1, 11, 30), GameTime.At(1, 14, 10), GameTime.At(1, 17, 10), GameTime.At(1, 22, 15), GameTime.At(2, 8, 10) })
            {
                var session = Running();
                AdvanceTo(session.ActiveLoop, time);
                for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
                var known = Known(session.ActiveLoop);
                var people = Fingerprint(session.ActiveLoop, People);
                var store = new FileSessionSaveStore(_folder, session.Id);
                Assert.That(new SessionSaveService(store, _codecs).Save(session, SaveReasons.Manual).IsSaved, Is.True, time + " " + session.IsAtSafePoint);
                var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
                Assert.That(load.Succeeded, Is.True, time + " " + load);
                _sessions.Add(load.Session);
                var loaded = load.Session.ActiveLoop;
                loaded.Simulation.SetTimeScale(1);
                Assert.That(Known(loaded), Is.EqualTo(known), time.ToString());
                Assert.That(Fingerprint(loaded, People), Is.EqualTo(people), time.ToString());
                AdvanceTo(loaded, End);
                Assert.That(Known(loaded), Is.EqualTo(AtTheEnd), time.ToString());
            }
        }

        // --- Rules -----------------------------------------------------------------------------------------------------

        [Test]
        public void InitialClaims_BelongToOthers_Once()
        {
            var ability = MainScenarioContent.CreateAbilities();
            var key = new KnowledgeKey("Test.Past");
            LoopDefinition With(params InitialClaimDefinition[] claims) =>
                new LoopDefinition("Loop.Test.Claims", Player, AbilitySelectionPolicy.ChooseOne, ability, null, new[] { Han }, initialClaims: claims);
            Assert.That(With(new InitialClaimDefinition(Han, key, "x")).InitialClaims.Count, Is.EqualTo(1));
            foreach (var wrong in new[]
                     {
                         new[] { new InitialClaimDefinition(Player, key, "x") }, new[] { new InitialClaimDefinition(Kang, key, "x") },
                         new[] { new InitialClaimDefinition(Han, key, "x"), new InitialClaimDefinition(Han, key, "y") },
                     })
            {
                Exception thrown = null;
                try { With(wrong); } catch (Exception exception) { thrown = exception; }
                Assert.That(thrown, Is.TypeOf<ArgumentException>());
            }
        }
    }
}
