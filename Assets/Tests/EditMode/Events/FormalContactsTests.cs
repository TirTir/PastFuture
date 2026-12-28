using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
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
    // ADR-648 (M7 step 4-2): 윤해원 in the guest house, EVT_006, her calls in vain and EVT_008. Handover ID 없음.
    // Same source is linked by Unity and headless.
    public sealed class FormalContactsTests
    {
        private static readonly EntityId Player = MainScenarioContent.Protagonist, Haewon = FormalContactsContent.YoonHaewon,
            Han = FormalMeetingsContent.HanJaewook, Misuk = OldTownCoastContent.JeongMisuk;
        private static readonly GameTime End = GameTime.At(2, 12, 30);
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
        public void SetUp() => _folder = Path.Combine(Path.GetTempPath(), "PastFutureFormalContacts", Guid.NewGuid().ToString("N"));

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

        private static void Choose(LoopRuntime loop, long ability = 109)
        {
            loop.Simulation.SetTimeScale(1);
            Execute(loop, loop.Abilities.Select(Player, new EntityId(ability)));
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

        private static WorldPosition At(LoopRuntime loop, EntityId npc)
        {
            Assert.That(loop.World.Npcs.TryGet(npc, out var state), Is.True, npc.ToString());
            return state.PositionAt(loop.Simulation.Now);
        }

        private static ScheduledEvent Event(LoopRuntime loop, string id) => loop.World.Schedule.GetAll().Single(e => e.EventType == id);
        private static EventEvaluationDecision Decision(LoopRuntime loop, string id) => Event(loop, id).LastEvaluation.Decision;
        private static void Kill(LoopRuntime loop, EntityId actor) => Execute(loop, loop.Termination.DebugKill(actor));

        /// <summary>
        /// Test only: an injury put straight into the store, by reflection because the headless build has no internals access.
        /// Nothing in the main scenario can injure these people yet. Such a world is never saved here.
        /// </summary>
        private static object Injure(LoopRuntime loop, EntityId actor)
        {
            var now = loop.Simulation.Now;
            var injury = typeof(InjuryRecord).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single()
                .Invoke(new object[] { actor, new EntityId(900999), 1L, 1L, now, now, 7f, default(WorldPosition) });
            Store(loop, "AddInjury", injury);
            Assert.That(loop.World.Health.IsIncapacitated(actor), Is.True);
            return injury;
        }

        private static void Heal(LoopRuntime loop, object injury) => Store(loop, "RemoveInjury", injury);

        private static void Store(LoopRuntime loop, string method, object injury) =>
            typeof(HealthStore).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(loop.World.Health, new[] { injury });

        private static bool Ours(KnowledgeKey key) => key.Value.StartsWith("Main.Call.") || key == FormalContactsContent.News || key == FormalContactsContent.OutOfContactMemory;

        /// <summary>Everything anybody knows of this step, as "owner key speaker verification".</summary>
        private static List<string> Known(LoopRuntime loop) => loop.Definition.InitialActors.Concat(new[] { Player })
            .SelectMany(actor => loop.Knowledge.ForActor(actor).Reader.GetAll().Where(v => Ours(v.Key))
                .Select(v => $"{actor.Value} {v.Key.Value.Substring(5)} {v.Speaker.Value} {v.Verification}")).OrderBy(x => x, StringComparer.Ordinal).ToList();

        private static int Mail(LoopRuntime loop) => loop.Knowledge.ForActor(Misuk).Inbox.Messages.Count(m => m.Sender == Haewon);

        private const string Call1 = "2 Call.1 2 DirectObservation", Call2 = "2 Call.2 2 DirectObservation", Call3 = "2 Call.3 2 DirectObservation", Call4 = "2 Call.4 2 DirectObservation",
            Gone = "7 Event.EVT_006 7 DirectObservation", Sent = "2 Event.EVT_008 2 DirectObservation", Read = "10 Event.EVT_008 2 Reported";
        private static readonly string[] AtTheEnd = Sorted(Call1, Call2, Call3, Call4, Gone, Sent, Read);
        private static string[] Sorted(params string[] lines) => lines.OrderBy(x => x, StringComparer.Ordinal).ToArray();

        // --- Content ---------------------------------------------------------------------------------------------------

        [Test]
        public void Content_IsTheApprovedEvents_AtTheApprovedTimes()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            Assert.That(Haewon, Is.EqualTo(MainScenarioCast.YoonHaewon.Entity));
            Assert.That(loop.InitialActors.Last(), Is.EqualTo(Haewon));
            Assert.That(loop.InitialActors, Has.None.EqualTo(MainScenarioCast.ParkJinsu.Entity), "comes in 4-3");
            Assert.That(loop.InitialEvents.Where(e => e.EventType.StartsWith("Main.Call.") || e.EventType == "EVT_006" || e.EventType == "EVT_008").Select(e => (e.EventType, e.Time)), Is.EqualTo(new[]
            {
                ("Main.Call.1", GameTime.At(1, 11, 0)), ("Main.Call.2", GameTime.At(1, 14, 0)), ("EVT_006", GameTime.At(1, 21, 0)),
                ("Main.Call.3", GameTime.At(1, 21, 5)), ("Main.Call.4", GameTime.At(2, 9, 0)), ("EVT_008", GameTime.At(2, 12, 0)),
            }));
            foreach (var id in new[] { "EVT_006", "EVT_008" }) Assert.That(MainScenarioEvents.Find(id).Authoring, Is.EqualTo(FormalEventAuthoring.Authored), id);
            foreach (var id in new[] { "EVT_002", "EVT_009", "EVT_010" }) Assert.That(MainScenarioEvents.Find(id).Authoring, Is.EqualTo(FormalEventAuthoring.Unauthored), id);
            var news = loop.InitialEvents.Single(e => e.EventType == "EVT_008").Conditions.Message;
            Assert.That(news.Value, Is.EqualTo("윤해원은 무사하며 해안에 머물고 있다."));
            Assert.That(news.Value, Does.Not.Contain("민박"));
        }

        [Test]
        public void Content_GivesThePlayerNothingToReadOrAsk_AndNamesHerInNoPlace()
        {
            var loop = MainScenarioContent.CreateSessionDefinition().Loop;
            var involved = new[] { Haewon, Han, Misuk };
            Assert.That(loop.Investigation.Testimonies.Any(t => involved.Contains(t.Npc)), Is.False);
            Assert.That(loop.Investigation.Memories.Any(m => involved.Contains(m.Npc)), Is.False);
            Assert.That(loop.Investigation.Afterimages.Any(a => involved.Contains(a.Npc)), Is.False);
            Assert.That(loop.Investigation.Sightings.Any(s => involved.Contains(s.Npc)), Is.False);
            Assert.That(loop.InitialClaims.Any(c => c.Owner == Haewon), Is.False);
            Assert.That(loop.Npcs.Single(n => n.Actor == Haewon).Steps.Select(s => s.Activity), Is.EqualTo(new[] { "GuestHouse.Stay" }));
            foreach (var word in new[] { "Haewon", "Yoon", "Hide", "Secret" })
                foreach (var id in new[] { FormalContactsContent.GuestHouseSite, FormalContactsContent.GuestHouseDoor })
                    Assert.That(id.IndexOf(word, StringComparison.Ordinal), Is.Negative, word);
        }

        [Test]
        public void TheGuestHouse_IsOneClosedPlace_AndSheNeverLeavesIt()
        {
            var city = MainCityContent.Create();
            Assert.That(city.TryLocate(FormalContactsContent.GuestHouse, out var at) && at.Site == FormalContactsContent.GuestHouseSite && at.District == MainCityContent.Seaside, Is.True);
            Assert.That(city.Portals.Where(p => p.Joins(FormalContactsContent.GuestHouseSite)).Select(p => p.Id), Is.EqualTo(new[] { FormalContactsContent.GuestHouseDoor }));
            var loop = Running().ActiveLoop;
            foreach (var (day, hour, minute) in new[] { (1, 7, 30), (1, 14, 5), (1, 21, 10), (2, 3, 0), (2, 3, 1), (2, 12, 5), (3, 12, 0), (5, 12, 0), (7, 23, 0) })
            {
                AdvanceTo(loop, GameTime.At(day, hour, minute));
                Assert.That(At(loop, Haewon), Is.EqualTo(FormalContactsContent.GuestHouse), $"day {day} {hour}:{minute:00}");
            }
        }

        // --- Events ----------------------------------------------------------------------------------------------------

        [Test]
        public void EachStep_IsKnownOnlyToItsPeople_AtItsTime()
        {
            var loop = Running().ActiveLoop;
            var expected = new List<string>();
            foreach (var (day, hour, minute, line) in new[]
                     { (1, 11, 0, Call1), (1, 14, 0, Call2), (1, 21, 0, Gone), (1, 21, 5, Call3), (2, 9, 0, Call4), (2, 12, 0, Sent) })
            {
                AdvanceTo(loop, new GameTime(GameTime.At(day, hour, minute).Milliseconds - 1000));
                Assert.That(Known(loop), Is.EqualTo(Sorted(expected.ToArray())), $"before day {day} {hour}:{minute:00}");
                AdvanceTo(loop, new GameTime(GameTime.At(day, hour, minute).Milliseconds + 1000));
                expected.Add(line);
                Assert.That(Known(loop), Is.EqualTo(Sorted(expected.ToArray())), $"after day {day} {hour}:{minute:00}");
            }

            var mail = loop.Knowledge.ForActor(Misuk).Inbox.Messages.Single(m => m.Sender == Haewon);
            Assert.That(mail.Status, Is.EqualTo(MessageStatus.Sent), "it takes a minute");
            AdvanceTo(loop, GameTime.At(2, 12, 3));
            mail = loop.Knowledge.ForActor(Misuk).Inbox.Messages.Single(m => m.Sender == Haewon);
            Assert.That(mail.Status, Is.EqualTo(MessageStatus.Read));
            Assert.That(mail.DeliveredAt, Is.EqualTo(GameTime.At(2, 12, 1)));
            Assert.That(Known(loop), Is.EqualTo(AtTheEnd));
            Assert.That(loop.Knowledge.ForActor(Misuk).Reader.GetClaims(FormalContactsContent.News).Single().Value, Is.EqualTo("윤해원은 무사하며 해안에 머물고 있다."));
            AdvanceTo(loop, GameTime.At(3, 12, 30));
            Assert.That(Known(loop), Is.EqualTo(AtTheEnd), "once");
            Assert.That(Mail(loop), Is.EqualTo(1));
        }

        [Test]
        public void WithoutHan_ItIsADeath_NotADisappearance_AndHerCallsStillReachNobody()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 20, 0));
            Kill(loop, Han);
            AdvanceTo(loop, End);
            Assert.That(Decision(loop, "EVT_006"), Is.EqualTo(EventEvaluationDecision.Cancelled));
            Assert.That(Event(loop, "Main.Call.3").LastEvaluation.Checks.Single(c => c.ConditionId == "called.unreachable").Reason, Is.EqualTo("Dead"));
            Assert.That(Known(loop), Is.EqualTo(AtTheEnd.Where(l => l != Gone)), "she knows only that nobody answers");
        }

        [Test]
        public void WhenHanIsHurtAndRecovers_HeWasUnreachableOnlyThen_AndTheLaterCallIsNotInVain()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, new GameTime(GameTime.At(1, 20, 59).Milliseconds + 30_000)); // between two of his steps: the shortcut interrupts none
            var injury = Injure(loop, Han);
            AdvanceTo(loop, GameTime.At(1, 21, 10));
            Assert.That(Decision(loop, "EVT_006"), Is.EqualTo(EventEvaluationDecision.Waiting));
            Assert.That(Event(loop, "Main.Call.3").LastEvaluation.Checks.Single(c => c.ConditionId == "called.unreachable").Reason, Is.EqualTo("Incapacitated"));
            AdvanceTo(loop, GameTime.At(1, 21, 31));
            Assert.That(Decision(loop, "EVT_006"), Is.EqualTo(EventEvaluationDecision.Expired));
            Heal(loop, injury);
            AdvanceTo(loop, GameTime.At(2, 9, 5));
            Assert.That(Decision(loop, "Main.Call.4"), Is.EqualTo(EventEvaluationDecision.Expired), "he can be reached: nothing to remember");
            Assert.That(Event(loop, "Main.Call.4").LastEvaluation.Checks.Single(c => c.ConditionId == "called.unreachable").Reason, Is.EqualTo("Reachable"));
            Assert.That(Known(loop), Is.EqualTo(Sorted(Call1, Call2, Call3)));
        }

        [Test]
        public void WithoutHer_NobodyCallsOrWrites()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(1, 12, 0));
            Kill(loop, Haewon);
            AdvanceTo(loop, GameTime.At(2, 13, 5));
            foreach (var id in new[] { "Main.Call.2", "Main.Call.3", "Main.Call.4", "EVT_008" }) Assert.That(Decision(loop, id), Is.EqualTo(EventEvaluationDecision.Cancelled), id);
            Assert.That(Known(loop), Is.EqualTo(Sorted(Call1, Gone)));
            Assert.That(Mail(loop), Is.Zero);
        }

        [Test]
        public void WhenSheCannot_TheNewsWaitsAnHour_AndThenItNeverHappened()
        {
            foreach (var recovers in new[] { true, false })
            {
                var loop = Running().ActiveLoop;
                AdvanceTo(loop, GameTime.At(2, 11, 50));
                var injury = Injure(loop, Haewon);
                AdvanceTo(loop, GameTime.At(2, 12, 40));
                Assert.That(Decision(loop, "EVT_008"), Is.EqualTo(EventEvaluationDecision.Waiting));
                Assert.That(Mail(loop), Is.Zero);
                if (recovers) Heal(loop, injury);
                AdvanceTo(loop, GameTime.At(2, 13, 5));
                Assert.That(Decision(loop, "EVT_008"), Is.EqualTo(recovers ? EventEvaluationDecision.Proceed : EventEvaluationDecision.Expired));
                Assert.That(Known(loop).Contains(Read), Is.EqualTo(recovers));
            }
        }

        [Test]
        public void WithoutMisuk_NothingIsSent_AndAMessageOnItsWayFails()
        {
            var before = Running().ActiveLoop;
            AdvanceTo(before, GameTime.At(2, 11, 0));
            Kill(before, Misuk);
            AdvanceTo(before, End);
            Assert.That(Decision(before, "EVT_008"), Is.EqualTo(EventEvaluationDecision.Cancelled));
            Assert.That(Mail(before), Is.Zero);

            var during = Running().ActiveLoop;
            AdvanceTo(during, new GameTime(GameTime.At(2, 12, 0).Milliseconds + 20_000));
            Kill(during, Misuk);
            AdvanceTo(during, End);
            Assert.That(during.Knowledge.ForActor(Misuk).Inbox.Messages.Single(m => m.Sender == Haewon).Status, Is.EqualTo(MessageStatus.Failed));
            Assert.That(Known(during), Is.EqualTo(AtTheEnd.Where(l => l != Read)));
        }

        [Test]
        public void WhenMisukCannotRead_TheNewsWaitsForHer()
        {
            var loop = Running().ActiveLoop;
            AdvanceTo(loop, GameTime.At(2, 11, 59));
            var injury = Injure(loop, Misuk);
            AdvanceTo(loop, GameTime.At(2, 12, 20));
            Assert.That(loop.Knowledge.ForActor(Misuk).Inbox.Messages.Single(m => m.Sender == Haewon).Status, Is.EqualTo(MessageStatus.Delivered));
            Assert.That(Known(loop), Has.None.EqualTo(Read), "arrived is not read");
            Heal(loop, injury);
            AdvanceTo(loop, GameTime.At(2, 12, 22));
            Assert.That(Known(loop), Has.Member(Read));
        }

        // --- The player, saves and loops -------------------------------------------------------------------------------

        [Test]
        public void ThePlayer_LearnsNothing_EvenAtTheirDoors_AndInheritsNothing()
        {
            foreach (var place in new[] { new WorldPosition(-303, 0.05f, -236.5f), new WorldPosition(-492, 0.05f, -124.5f) })
            {
                var session = Running(place);
                var loop = session.ActiveLoop;
                AdvanceTo(loop, End);
                Assert.That(Known(loop), Is.EqualTo(AtTheEnd), "the same wherever the player is");
                Assert.That(loop.Knowledge.ForActor(Player).Inbox.Messages, Is.Empty);
                Execute(loop, loop.Termination.Restart(Player));
                var saves = new SessionSaveService(new FileSessionSaveStore(_folder, session.Id), _codecs);
                Assert.That(saves.AdvanceToNextLoop(session).Succeeded, Is.True);
                Assert.That(session.PersistentKnowledge.Records.Any(r => Ours(r.Key)), Is.False);
                Choose(session.ActiveLoop);
                Assert.That(Known(session.ActiveLoop), Is.Empty, "a new loop starts over");
                Assert.That(Mail(session.ActiveLoop), Is.Zero);
                AdvanceTo(session.ActiveLoop, End);
                Assert.That(Known(session.ActiveLoop), Is.EqualTo(AtTheEnd), "and goes the same way");
            }
        }

        [Test]
        public void AForecastAcrossTheNews_TellsThePlayerNothingOfIt_AndChangesNothing()
        {
            var session = Running(new WorldPosition(-303, 0.05f, -236.5f));
            var loop = session.ActiveLoop;
            AdvanceTo(loop, GameTime.At(2, 11, 55));
            for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) loop.Simulation.Tick(1);
            var before = Known(loop);
            var result = new PredictionSandbox(_codecs).PredictForProtagonist(session, GameDuration.FromMinutes(10));
            Assert.That(result.Status, Is.EqualTo(PredictionStatus.Completed), result.Refusal.ToString());
            Assert.That(result.Fragments, Is.Empty);
            Assert.That(Known(loop), Is.EqualTo(before));
            Assert.That(Mail(loop), Is.Zero);
        }

        [Test]
        public void TheSame_AfterASaveBeforeBetweenAndAfterAnyOfThem()
        {
            foreach (var time in new[] { GameTime.At(1, 10, 40), GameTime.At(1, 11, 30), GameTime.At(1, 21, 2), GameTime.At(1, 22, 15), GameTime.At(2, 9, 10), new GameTime(GameTime.At(2, 12, 0).Milliseconds + 20_000), GameTime.At(2, 12, 10) })
            {
                var session = Running();
                AdvanceTo(session.ActiveLoop, time);
                for (var i = 0; i < 10 && !session.IsAtSafePoint; i++) session.ActiveLoop.Simulation.Tick(1);
                var known = Known(session.ActiveLoop);
                var store = new FileSessionSaveStore(_folder, session.Id);
                Assert.That(new SessionSaveService(store, _codecs).Save(session, SaveReasons.Manual).IsSaved, Is.True, time + " " + session.IsAtSafePoint);
                var load = SessionSaveService.Load(store, MainScenarioContent.CreateSessionDefinition(), _codecs);
                Assert.That(load.Succeeded, Is.True, time + " " + load);
                _sessions.Add(load.Session);
                var loaded = load.Session.ActiveLoop;
                loaded.Simulation.SetTimeScale(1);
                Assert.That(Known(loaded), Is.EqualTo(known), time.ToString());
                AdvanceTo(loaded, End);
                Assert.That(Known(loaded), Is.EqualTo(AtTheEnd), time.ToString());
                Assert.That(Mail(loaded), Is.EqualTo(1), time.ToString());
            }
        }

        // --- Rules -----------------------------------------------------------------------------------------------------

        [Test]
        public void ADefinition_RejectsAnUnknownEvent_AMessageToThePlayer_AndTwoEffects()
        {
            var one = GameDuration.FromMinutes(1);
            var key = new KnowledgeKey("Test.News");
            var han = new EventParticipant("a", Han);
            void Throws(Action action, string what)
            {
                Exception thrown = null;
                try { action(); } catch (Exception exception) { thrown = exception; }
                Assert.That(thrown, Is.InstanceOf<ArgumentException>(), what);
            }

            LoopDefinition Loop(EventConditionPolicy policy) => new LoopDefinition("Loop.Test.Contacts", Player, AbilitySelectionPolicy.ChooseOne, MainScenarioContent.CreateAbilities(),
                new[] { new ScheduledEventDefinition("Test.Event", GameTime.At(1, 8, 0), conditions: policy) }, new[] { Han },
                new[] { new NpcRoutineDefinition("Test.Routine", Han, default, new[] { new NpcRoutineStep("Stay", GameTime.At(1, 9, 0), default, one, one) }) });
            EventConditionPolicy Needs(string named) => new EventConditionPolicy(new[] { han }, new[] { EventConditionDefinition.Unreachable("c", "a", named) }, null, one, one, memory: new EventMemory(key, "x"));
            Assert.That(Loop(Needs("Test.Event")).InitialEvents.Count, Is.EqualTo(1));
            Throws(() => Loop(Needs("Test.Other")), "an event that is not there");
            Throws(() => EventConditionDefinition.Unreachable("c", "a", null), "no event");
            var message = new EventMessage("a", "b", key, "x", one);
            Throws(() => Loop(new EventConditionPolicy(new[] { han, new EventParticipant("b", Player) }, null, null, one, one, message: message)), "to the player");
            Throws(() => new EventConditionPolicy(new[] { han }, null, null, one, one, message: message), "an unknown role");
            Throws(() => new EventConditionPolicy(new[] { han }, null, null, one, one, memory: new EventMemory(key, "x", "b")), "a memory of nobody");
            Throws(() => new EventConditionPolicy(new[] { han, new EventParticipant("b", Misuk) }, null, null, one, one, memory: new EventMemory(key, "x"), message: message), "two effects");
            Throws(() => new EventMessage("a", "a", key, "x", one), "to oneself");
            Throws(() => new EventMessage("a", "b", key, "x", GameDuration.Zero), "at once");
        }
    }
}
