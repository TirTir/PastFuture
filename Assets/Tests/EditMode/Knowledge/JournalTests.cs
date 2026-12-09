using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Time;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Knowledge
{
    // ADR-604. Shared Unity/headless source. Only LOOP_T022 has a matching Handover ID.
    public sealed class JournalTests
    {
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private SessionRuntime _session;
        private string _folder;
        private static readonly KnowledgeKey Key = new KnowledgeKey("Test.Journal.Fact");
        private EntityId Player => _session.ActiveLoop.Protagonist;
        [SetUp] public void SetUp()
        {
            _session = SessionRuntime.CreateNew(NpcRoutineTestContent.CreateSession());
            _session.StartFirstLoop().Simulation.SetTimeScale(1);
            _folder = Path.Combine(Path.GetTempPath(), "PastFutureJournal", Guid.NewGuid().ToString("N"));
        }
        [TearDown] public void TearDown()
        { _session.Dispose(); if (Directory.Exists(_folder)) Directory.Delete(_folder, true); }
        private JournalWorkspace Open() => _session.OpenJournal(Player);
        private static JournalEntry Add(JournalWorkspace journal, string body = "개인 추측", NotebookInformation source = null)
        {
            var result = journal.Apply(journal.Create("메모", body, source));
            Assert.That(result.Outcome, Is.EqualTo(JournalEditOutcome.Applied)); return result.Entry;
        }
        private void AssertClaim(EntityId actor, string value)
        {
            var loop = _session.ActiveLoop;
            var command = loop.Knowledge.ForActor(actor).Assert(Key, value, KnowledgeTemporalScope.CurrentLoop, loop.Simulation.Now.Milliseconds);
            loop.Simulation.Tick(0);
            Assert.That(loop.Simulation.TryGetReceipt(command.Id, out var receipt) && receipt.IsCompleted, Is.True);
        }
        private void Restart()
        { var l = _session.ActiveLoop; l.Termination.Restart(Player); l.Simulation.Tick(0); Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True); }
        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        [Test] public void Journal_Crud_IsAtomicAndDoesNotChangeWorldKnowledgeOrRevision()
        {
            using var journal = Open(); var before = SaveJson.ToBytes(Snapshot().ActiveLoop.World);
            var first = Add(journal); var oldState = _session.Journal;
            var changed = journal.Apply(journal.Update(first.Id, first.Revision, "수정", "아직 가설"));
            Assert.That(changed.Succeeded, Is.True); Assert.That(changed.Entry.Revision, Is.GreaterThan(first.Revision));
            Assert.That(oldState.Find(first.Id).Body, Is.EqualTo("개인 추측"));
            Assert.That(journal.Apply(journal.Delete(first.Id, changed.Entry.Revision)).Succeeded, Is.True);
            Assert.That(journal.Entries.Count, Is.EqualTo(0));
            Assert.That(SaveJson.ToBytes(Snapshot().ActiveLoop.World), Is.EqualTo(before));
            Assert.That(_session.ActiveLoop.Knowledge.ForActor(Player).Reader.GetAll().Count, Is.EqualTo(0));
        }
        [Test] public void Journal_Delete_DoesNotReuseIds_AndLateUpdateCannotResurrect()
        {
            using var journal = Open(); var first = Add(journal);
            var late = journal.Update(first.Id, first.Revision, "늦은 수정", "옛 callback");
            Assert.That(journal.Apply(journal.Delete(first.Id, first.Revision)).Succeeded, Is.True);
            var next = Add(journal); Assert.That(next.Id, Is.GreaterThan(first.Id));
            Assert.That(journal.Apply(late).Outcome, Is.EqualTo(JournalEditOutcome.Conflict));
            Assert.That(journal.Entries.Count, Is.EqualTo(1));
        }
        [Test] public void Journal_ExpectedRevision_RejectsConcurrentEdits()
        {
            using var a = Open(); using var b = Open(); var entry = Add(a);
            var stale = b.Update(entry.Id, entry.Revision, "덮어쓰기", "stale");
            Assert.That(a.Apply(a.Update(entry.Id, entry.Revision, "갱신", "new")).Succeeded, Is.True);
            Assert.That(b.Apply(stale).Outcome, Is.EqualTo(JournalEditOutcome.Conflict));
            Assert.That(_session.Journal.Find(entry.Id).Body, Is.EqualTo("new"));
        }
        [Test] public void Journal_Request_IsConsumedOnlyOnce_AndCannotBeUsedByAnotherWorkspace()
        {
            using var a = Open(); using var b = Open(); var request = a.Create("", "one");
            Assert.That(b.Apply(request).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(a.Apply(request).Succeeded, Is.True);
            Assert.That(a.Apply(request).Outcome, Is.EqualTo(JournalEditOutcome.Duplicate));
            Assert.That(a.Entries.Count, Is.EqualTo(1));
        }
        [TestCase("title")][TestCase("body")][TestCase("empty")][TestCase("white")][TestCase("null")][TestCase("nullTitle")]
        public void Journal_InvalidText_IsRejectedWithoutChangingState(string kind)
        {
            using var journal = Open(); var before = _session.Journal;
            var title = kind == "title" ? new string('가', 81) : kind == "nullTitle" ? null : "";
            var body = kind == "body" ? new string('가', 2001) : kind == "empty" ? "" : kind == "white" ? " \n " : kind == "null" ? null : "valid";
            Assert.That(journal.Apply(journal.Create(title, body)).Outcome, Is.EqualTo(JournalEditOutcome.Invalid));
            Assert.That(_session.Journal, Is.SameAs(before));
        }
        [Test] public void Journal_TextBounds_PreserveExactKoreanAndLineBreaks()
        {
            using var journal = Open(); var title = new string('가', 80); var body = "한글\n" + new string('나', 1997);
            var result = journal.Apply(journal.Create(title, body));
            Assert.That(result.Succeeded, Is.True); Assert.That((result.Entry.Title, result.Entry.Body), Is.EqualTo((title, body)));
        }
        [Test] public void Journal_EntryLimit_RejectsAdditionAndAllowsDeletionThenNewId()
        {
            using var journal = Open(); for (var i = 0; i < 200; i++) Add(journal);
            Assert.That(journal.Apply(journal.Create("", "overflow")).Outcome, Is.EqualTo(JournalEditOutcome.Limit));
            var first = journal.Entries[0]; journal.Apply(journal.Delete(first.Id, first.Revision));
            Assert.That(Add(journal).Id, Is.EqualTo(201));
        }
        [Test] public void Journal_BusyBoundary_RetainsRequestUntilItCanApply()
        {
            using var journal = Open(); var request = journal.Create("", "wait");
            var loop = _session.ActiveLoop;
            loop.Knowledge.ForActor(Player).Assert(Key, "pending", KnowledgeTemporalScope.CurrentLoop, 0);
            Assert.That(journal.Apply(request).Outcome, Is.EqualTo(JournalEditOutcome.Busy));
            loop.Simulation.Tick(0);
            Assert.That(journal.Apply(request).Succeeded, Is.True);
        }
        [Test] public void Journal_DisposedWorkspace_RejectsOldCallbacks()
        {
            var journal = Open(); var request = journal.Create("", "old"); journal.Dispose();
            Assert.That(journal.Apply(request).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(journal.Entries, Is.Empty);
        }
        [Test] public void Journal_DisposedSession_RejectsOldCallbacks()
        {
            using var journal = Open(); var request = journal.Create("", "old"); _session.Dispose();
            Assert.That(journal.Apply(request).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
        }
        [Test] public void Journal_ForeignThread_CannotApply()
        {
            using var journal = Open(); var request = journal.Create("", "thread");
            Assert.That(Task.Run(() => journal.Apply(request).Outcome).GetAwaiter().GetResult(), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(journal.Entries.Count, Is.EqualTo(0));
        }
        [Test] public void Journal_OtherOwner_CannotOpenThePlayersNotes()
        { Assert.That(Failure(() => _session.OpenJournal(NpcRoutineTestContent.FirstNpc)), Is.TypeOf<ArgumentException>()); }
        [Test] public void Information_Enumeration_IsOwnerScopedAndDoesNotRevealUnreadMessages()
        {
            AssertClaim(NpcRoutineTestContent.FirstNpc, "private");
            var agent = _session.ActiveLoop.Knowledge.ForActor(NpcRoutineTestContent.FirstNpc);
            agent.Send(Player, agent.Reader.GetAll().Single(), GameDuration.FromSeconds(1)); _session.ActiveLoop.Simulation.Tick(0);
            _session.ActiveLoop.Simulation.Tick(2);
            using var journal = Open(); Assert.That(journal.Current.Count, Is.EqualTo(0));
            var player = _session.ActiveLoop.Knowledge.ForActor(Player);
            player.Read(player.Inbox.Messages.Single()); _session.ActiveLoop.Simulation.Tick(0);
            Assert.That(journal.Current.Single().Source.Value, Is.EqualTo("private"));
            Assert.That(journal.Current.Single().Source.Verification, Is.EqualTo(KnowledgeVerification.Reported));
            Assert.That(journal.Current.Single().Source.Speaker, Is.EqualTo(NpcRoutineTestContent.FirstNpc));
            foreach (var hidden in new[] { "RootId", "ParentId", "ObservationId", "ClaimId", "MessageId" })
                Assert.That(typeof(JournalSource).GetProperty(hidden), Is.Null);
        }
        [Test] public void Information_ConflictingStatements_ArePreservedWithoutTruthPromotion()
        {
            AssertClaim(Player, "one"); AssertClaim(Player, "two"); using var journal = Open();
            Assert.That(journal.Current.Select(i => i.Source.Value), Is.EqualTo(new[] { "one", "two" }));
            Assert.That(journal.Current.All(i => i.Source.Verification == KnowledgeVerification.Unverified), Is.True);
        }
        [Test] public void Information_Attachment_AcceptsOnlyItsCurrentWorkspaceViews()
        {
            AssertClaim(Player, "known"); using var a = Open(); using var b = Open();
            Assert.That(b.Apply(b.Create("", "foreign", a.Current.Single())).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            var entry = Add(a, "내 메모", a.Current.Single()); Assert.That(entry.Source.Value, Is.EqualTo("known"));
            Assert.That(entry.Source.Session, Is.EqualTo(_session.Id));
        }
        [Test] public void LOOP_T022_NewLoop_KeepsNotesAndTheirOriginalSource_AndRejectsOldWorkspace()
        {
            AssertClaim(Player, "known"); using var old = Open(); var entry = Add(old, "remember", old.Current.Single());
            var stale = old.Update(entry.Id, entry.Revision, "", "old callback"); Restart();
            using var current = Open();
            Assert.That(current.Entries.Single().Source.Loop.Sequence, Is.EqualTo(1));
            Assert.That(current.Current.Count, Is.EqualTo(0)); Assert.That(current.Past.Single().Source.Value, Is.EqualTo("known"));
            Assert.That(old.Apply(stale).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            var pastNote = Add(current, "past", current.Past.Single()); Assert.That(pastNote.CreatedLoop.Sequence, Is.EqualTo(2));
            Assert.That(pastNote.Source.Loop.Sequence, Is.EqualTo(1));
            Assert.That(_session.ActiveLoop.Knowledge.ForActor(NpcRoutineTestContent.FirstNpc).Past.GetAll().Count, Is.EqualTo(0));
        }
        [Test] public void Journal_FileRoundTrip_RestoresSavedRevisionAndNewExecutionGeneration()
        {
            AssertClaim(Player, "known"); using var journal = Open(); var entry = Add(journal, "saved", journal.Current.Single());
            var store = new FileSessionSaveStore(_folder, _session.Id); var saver = new SessionSaveService(store, _codec);
            Assert.That(saver.Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            journal.Apply(journal.Update(entry.Id, entry.Revision, "", "after save"));
            var load = SessionSaveService.Load(store, _session.Definition, _codec);
            Assert.That(load.Succeeded, Is.True, load.ToString()); using var restored = load.Session;
            Assert.That(restored.Journal.Entries.Single().Body, Is.EqualTo("saved"));
            Assert.That(restored.Journal.NextId, Is.EqualTo(_session.Journal.NextId));
            Assert.That(restored.ActiveLoop.ExecutionGeneration, Is.EqualTo(2));
            var modules = SaveModules.Split(SessionSnapshots.Capture(restored, _codec));
            Assert.That(modules.Single(m => m.Module == "session").SchemaVersion, Is.EqualTo(3));
            Assert.That(modules.Single(m => m.Module == "simulation").SchemaVersion, Is.EqualTo(2));
            Assert.That(modules.Single(m => m.Module == "world").SchemaVersion, Is.EqualTo(10));
        }
        [Test] public void Journal_EndedASnapshotAndStartedC_KeepTheSameNotesExactlyOnce()
        {
            AssertClaim(Player, "known"); using (var journal = Open()) Add(journal, "transition", journal.Current.Single());
            _session.ActiveLoop.Termination.Restart(Player); _session.ActiveLoop.Simulation.Tick(0); _session.PrepareTransition();
            var data = Snapshot(); using var recovered = SessionSnapshots.Restore(data, _session.Definition, _codec);
            Assert.That(recovered.Journal.Entries.Count, Is.EqualTo(1)); Assert.That(recovered.AdvanceToNextLoop().Succeeded, Is.True);
            using var c = SessionSnapshots.Restore(SessionSnapshots.Capture(recovered, _codec), recovered.Definition, _codec);
            Assert.That(c.Journal.Entries.Count, Is.EqualTo(1)); Assert.That(c.Journal.Entries[0].Body, Is.EqualTo("transition"));
            Assert.That(c.Journal.NextId, Is.EqualTo(2));
        }
        [TestCase("missing")][TestCase("entries")][TestCase("nextId")][TestCase("revision")][TestCase("duplicate")]
        [TestCase("owner")][TestCase("futureLoop")][TestCase("futureTime")][TestCase("text")][TestCase("sourceValue")]
        [TestCase("sourceSession")][TestCase("sourceOwner")][TestCase("sourceTime")][TestCase("sourceScope")]
        public void Journal_CorruptSnapshot_IsRejected(string corruption)
        {
            AssertClaim(Player, "known"); using (var journal = Open()) Add(journal, "saved", journal.Current.Single()); var data = Snapshot();
            var entry = data.Journal.Entries[0];
            switch (corruption)
            {
                case "missing": data.Journal = null; break;
                case "entries": data.Journal.Entries = null; break;
                case "nextId": data.Journal.NextId = 1; break;
                case "revision": data.Journal.Revision = 0; break;
                case "duplicate": data.Journal.Entries = new[] { entry, entry }; break;
                case "owner": entry.Owner = NpcRoutineTestContent.FirstNpc.Value; break;
                case "futureLoop": entry.UpdatedLoop = 2; break;
                case "futureTime": entry.UpdatedAt = 1; break;
                case "text": entry.Body = new string('x', 2001); break;
                case "sourceValue": entry.Source.Value = "secret"; break;
                case "sourceSession": entry.Source.Session = Guid.NewGuid().ToString("D"); break;
                case "sourceOwner": entry.Source.Owner = NpcRoutineTestContent.FirstNpc.Value; break;
                case "sourceTime": entry.Source.AcquiredAt = 5; break;
                case "sourceScope": entry.Source.Scope = 99; break;
            }
            Assert.That(Failure(() => SessionSnapshots.Restore(data, _session.Definition, _codec)), Is.TypeOf<SnapshotException>());
        }
        [Test] public void Journal_MissingStrictJsonField_IsRejected()
        {
            using (var journal = Open()) Add(journal);
            var json = System.Text.Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            Assert.That(json, Does.Contain("\"NextId\": 2"));
            json = json.Replace("\"NextId\": 2,", "");
            Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(System.Text.Encoding.UTF8.GetBytes(json))), Is.Not.Null);
        }
        [Test] public void Journal_Prediction_HasNoJournalOrWorldSideEffects()
        {
            using (var journal = Open()) Add(journal); var before = SaveJson.ToBytes(Snapshot());
            new PredictionSandbox(_codec).Predict(_session, GameDuration.FromSeconds(3));
            Assert.That(SaveJson.ToBytes(Snapshot()), Is.EqualTo(before));
        }
        [Test] public void Notebook_Pause_NestsWithHoldAndExternalPause_AndNotesCanApply()
        {
            var fake = new FakePause(); using var notebook = new NotebookService(_session, fake, () => true);
            using var binding = notebook.Bind(() => true); using var hold = _session.ActiveLoop.Simulation.HoldTime("Test.Hold");
            using var external = _session.ActiveLoop.Simulation.Pause("Test.Other");
            Assert.That(binding.RequestOpen(), Is.True); notebook.ProcessOpenRequest(); Assert.That(notebook.IsOpen, Is.True);
            var now = _session.ActiveLoop.Simulation.Now; _session.ActiveLoop.Simulation.Tick(120);
            Assert.That(_session.ActiveLoop.Simulation.Now, Is.EqualTo(now)); Assert.That(_session.ActiveLoop.Simulation.Clock.PendingTimeBudget, Is.EqualTo(0));
            Add(notebook.Journal); Assert.That(fake.IsPaused, Is.True);
            binding.Close(); Assert.That(fake.IsPaused, Is.False);
            Assert.That(_session.ActiveLoop.Simulation.Clock.PauseCount, Is.EqualTo(1));
            Assert.That(_session.ActiveLoop.Simulation.Clock.IsHeld, Is.True);
        }
        [Test] public void Notebook_AloneStopsLogicalClock_AndCloseResumesWithoutCatchUp()
        {
            var fake = new FakePause(); using var notebook = new NotebookService(_session, fake, () => true);
            using var binding = notebook.Bind(() => true); var simulation = _session.ActiveLoop.Simulation;
            Assert.That(simulation.Clock.PauseCount, Is.EqualTo(0)); Assert.That(simulation.Clock.IsHeld, Is.False);
            Assert.That(binding.RequestOpen(), Is.True); notebook.ProcessOpenRequest(); Assert.That(notebook.IsOpen, Is.True);
            Assert.That(simulation.Clock.PauseCount, Is.EqualTo(1));
            var now = simulation.Now; simulation.Tick(120);
            Assert.That(simulation.Now, Is.EqualTo(now)); Assert.That(simulation.Clock.PendingTimeBudget, Is.EqualTo(0));
            binding.Close(); Assert.That(simulation.Clock.PauseCount, Is.EqualTo(0)); Assert.That(fake.IsPaused, Is.False);
            simulation.Tick(1); Assert.That(simulation.Now.Milliseconds - now.Milliseconds, Is.InRange(1, 1000));
        }
        [Test] public void Notebook_BusyThenUnavailable_DoesNotOpenOrLeakTokens()
        {
            var fake = new FakePause(); var available = true; using var notebook = new NotebookService(_session, fake, () => available);
            using var binding = notebook.Bind(() => true); binding.RequestOpen();
            _session.ActiveLoop.Knowledge.ForActor(Player).Assert(Key, "pending", KnowledgeTemporalScope.CurrentLoop, 0);
            notebook.ProcessOpenRequest(); Assert.That(notebook.IsOpen, Is.False);
            _session.ActiveLoop.Simulation.Tick(0); available = false; notebook.ProcessOpenRequest();
            Assert.That(notebook.IsOpen, Is.False); Assert.That(fake.IsPaused, Is.False);
        }
        [Test] public void Notebook_ViewDisposal_ClosesAndOldBindingCannotCloseItsReplacement()
        {
            var fake = new FakePause(); using var notebook = new NotebookService(_session, fake, () => true);
            var old = notebook.Bind(() => true); old.RequestOpen(); notebook.ProcessOpenRequest(); old.Dispose();
            Assert.That(fake.IsPaused, Is.False); using var current = notebook.Bind(() => true);
            current.RequestOpen(); notebook.ProcessOpenRequest(); old.Close(); Assert.That(notebook.IsOpen, Is.True);
            current.Close(); Assert.That(_session.ActiveLoop.Simulation.Clock.PauseCount, Is.EqualTo(0));
        }
        private sealed class FakePause : IGameplayPauseAdapter
        {
            private int _count;
            public bool IsPaused => _count > 0;
            public IDisposable Acquire() { _count++; return new Token(() => _count--); }
            private sealed class Token : IDisposable
            { private Action _release; public Token(Action release) { _release = release; } public void Dispose() { _release?.Invoke(); _release = null; } }
        }
    }
}
