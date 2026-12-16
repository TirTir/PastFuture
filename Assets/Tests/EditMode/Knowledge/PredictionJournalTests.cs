using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Content;
using PastFuture.Application.Entities;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Application.Player;
using PastFuture.Application.Prediction;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Player;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Knowledge
{
    // ADR-611, shared with headless. Handover ID 없음: saves are synchronous stable-boundary checks.
    public sealed class PredictionJournalTests
    {
        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private readonly List<SessionRuntime> _sessions = new List<SessionRuntime>();
        private readonly List<PrecognitionPreviewService> _previews = new List<PrecognitionPreviewService>();
        private SessionRuntime _session;
        private string _folder;
        private LoopRuntime Loop => _session.ActiveLoop;
        private JournalWorkspace Open() => _session.OpenJournal(Loop.Protagonist);
        [SetUp] public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "PastFuturePredictionNotes", Guid.NewGuid().ToString("N"));
            _session = Start(MainScenarioContent.CreateSessionDefinition()); Choose();
        }
        [TearDown] public void TearDown()
        {
            foreach (var p in _previews) p.Dispose();
            foreach (var s in _sessions) s.Dispose();
            if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
        }
        private SessionRuntime Start(SessionDefinition definition)
        {
            var s = SessionRuntime.CreateNew(definition); _sessions.Add(s);
            s.StartFirstLoop().Simulation.SetTimeScale(1); return s;
        }
        private void Choose()
        {
            Execute(Loop.Abilities.Select(Loop.Protagonist, new EntityId(107)));
            for (var i = 0; i < 4 && Loop.World.Abilities.Status != AbilitySelectionStatus.Completed; i++) Loop.Simulation.Tick(0);
        }
        private void Execute(CommandSubmission command)
        {
            Assert.That(command.IsAccepted, Is.True, command.ToString()); Loop.Simulation.Tick(0);
            Assert.That(Loop.Simulation.TryGetReceipt(command.Id, out var r) && r.IsCompleted, Is.True);
        }
        private void RunTo(GameTime target)
        {
            for (var i = 0; Loop.Simulation.Now < target && i < 3000; i++)
                Loop.Simulation.Tick(Math.Min(60, (target - Loop.Simulation.Now).Milliseconds / 1000.0));
            Assert.That(Loop.Simulation.Now, Is.EqualTo(target));
        }
        private sealed class View : IEntityPresentation
        { public EntityId EntityId => MainScenarioContent.Protagonist; public string DebugName => "Prediction journal player"; }
        private void Move(float z)
        {
            var registry = new EntityPresentationRegistry(); registry.TryBind(Loop.Protagonist, new View(), out var binding);
            Execute(Loop.PlayerPoses.Observe(new PlayerPoseObservation(Loop.PlayerPoses.Context, binding,
                Loop.PlayerPoses.IssueSequence(), PlayerPose.At(new WorldPosition(0, 0, z))), registry));
        }
        private PrecognitionPreviewService Preview()
        { var p = new PrecognitionPreviewService(_session, _codec); _previews.Add(p); return p; }
        private PrecognitionPreviewService Sighting()
        {
            var p = Preview(); p.Process(); RunTo(GameTime.At(1, 7, 2)); Move(-10);
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); Assert.That(p.Process(), Is.True);
            Assert.That(p.Result.Fragments.Count, Is.EqualTo(1)); return p;
        }
        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);
        private SessionRuntime Restore(SessionSnapshotData data)
        { var s = SessionSnapshots.Restore(data, _session.Definition, _codec); _sessions.Add(s); return s; }
        private void AddLinks(JournalWorkspace j)
        {
            var fragment = j.Predictions[0].Fragments[0];
            Assert.That(j.Apply(j.Create("예지 메모", "실제 확인 전\n한글 기록", fragment)).Succeeded, Is.True);
            Execute(Loop.Knowledge.ForActor(Loop.Protagonist).Assert(new KnowledgeKey("Test.PredictionNote.Guess"),
                "별도 추측", KnowledgeTemporalScope.CurrentLoop, Loop.Simulation.Now.Milliseconds));
            Assert.That(j.Apply(j.CreateHypothesis("예지 가설", "두 정보 연결", new[] { fragment, j.Current.Single() }, HypothesisStatus.Supported)).Succeeded, Is.True);
        }
        private static Exception Failure(Action action) { try { action(); return null; } catch (Exception e) { return e; } }

        [Test] public void ActualUse_RecordsImmutablePredictiveFragments_WithoutChangingActualKnowledgeOrWorld()
        {
            var p = Preview(); p.Process(); RunTo(GameTime.At(1, 7, 2)); Move(-10);
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); var before = SaveJson.ToBytes(Snapshot().ActiveLoop.World);
            Assert.That(p.Process(), Is.True); using var j = Open(); var note = j.Predictions.Single(); var source = note.Fragments.Single().Source;
            Assert.That(p.NoteOutcome, Is.EqualTo(JournalEditOutcome.Applied));
            Assert.That(SaveJson.ToBytes(Snapshot().ActiveLoop.World), Is.EqualTo(before));
            Assert.That((j.Current.Count, j.Past.Count, j.Entries.Count), Is.EqualTo((0, 0, 0)));
            Assert.That(Loop.Knowledge.ForActor(TestMysteryContent.Resident).Reader.GetAll().Any(v => v.Key == source.Key), Is.False);
            Assert.That((source.Scope, source.Verification, source.PredictionNoteId, source.PredictionFragmentIndex),
                Is.EqualTo(((KnowledgeTemporalScope?)KnowledgeTemporalScope.Predictive, KnowledgeVerification.Unverified, 1L, 0)));
            Assert.That(source.Value, Is.EqualTo(TestMysteryContent.SightingText));
            Assert.That(source.OccurrenceTime, Is.GreaterThan(source.AcquiredAt.Milliseconds));
            Assert.That((note.Note.Generation, note.Note.WorldRevision, note.Note.SourceTime),
                Is.EqualTo((Loop.ExecutionGeneration, Loop.World.Revision, Loop.Simulation.Now)));
            Assert.That(note.Note.Assumptions, Is.EquivalentTo(p.Result.Assumptions));
            Assert.That(j.RecordPrediction(p), Is.EqualTo(JournalEditOutcome.Duplicate));
            Assert.That(_session.PredictionNotes.Notes.Count, Is.EqualTo(1));
        }
        [Test] public void EmptyOrFailedPreview_DoesNotCreateAnEmptyRecord()
        {
            var p = Preview(); p.Process(); Assert.That(p.NoteOutcome, Is.Null);
            Assert.That(_session.PredictionNotes.Notes, Is.Empty);
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); p.Process(() => throw new InvalidOperationException("private"));
            Assert.That(_session.PredictionNotes.Notes, Is.Empty);
            using var j = Open(); Assert.That(j.RecordPrediction(p), Is.EqualTo(JournalEditOutcome.Invalid));
        }
        [Test] public void RawSandboxCalls_DoNotWriteNotes_EvenWhenAnActualNoteAlreadyExists()
        {
            Sighting(); var before = SaveJson.ToBytes(Snapshot()); var sandbox = new PredictionSandbox(_codec);
            Assert.That(sandbox.Predict(_session, GameDuration.FromSeconds(600)).Status, Is.EqualTo(PredictionStatus.Completed));
            Assert.That(sandbox.PredictForProtagonist(_session, GameDuration.FromSeconds(600)).Fragments, Is.Not.Empty);
            Assert.That(SaveJson.ToBytes(Snapshot()), Is.EqualTo(before));
        }
        [Test] public void ActualObservationOfTheSameEvent_DoesNotPromoteOrRewriteTheEarlierPrediction()
        {
            Sighting(); var before = SaveJson.ToBytes(Snapshot().PredictionNotes); RunTo(_session.PredictionNotes.Notes[0].Fragments[0].Time + GameDuration.FromSeconds(1));
            using var j = Open(); Assert.That(j.Current.Any(x => x.Source.Value == TestMysteryContent.SightingText), Is.True);
            Assert.That(j.Current.All(x => x.Source.PredictionNoteId == 0), Is.True);
            Assert.That(j.Predictions.Single().Freshness, Is.Not.EqualTo(PredictionFreshness.Current));
            Assert.That(j.Predictions.Single().Fragments[0].Source.Verification, Is.EqualTo(KnowledgeVerification.Unverified));
            Assert.That(SaveJson.ToBytes(Snapshot().PredictionNotes), Is.EqualTo(before));
        }
        [Test] public void MemoAndHypothesis_ReferenceThePrediction_WithoutChangingItsVerification()
        {
            var preview = Sighting(); using var j = Open(); AddLinks(j);
            Assert.That(j.Entries[0].Source.PredictionNoteId, Is.EqualTo(1));
            Assert.That(j.Entries[1].Links.Count(s => s.PredictionNoteId == 1), Is.EqualTo(1));
            Assert.That(j.Entries[1].Status, Is.EqualTo(HypothesisStatus.Supported));
            Assert.That(j.DeletePrediction(j.Predictions[0]), Is.EqualTo(JournalEditOutcome.Referenced));
            foreach (var entry in j.Entries.ToArray()) Assert.That(j.Apply(j.Delete(entry.Id, entry.Revision)).Succeeded, Is.True);
            var old = j.Predictions[0]; Assert.That(j.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Applied));
            Assert.That(j.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(j.RecordPrediction(preview), Is.EqualTo(JournalEditOutcome.Stale));
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); Preview().Process();
            Assert.That(j.Predictions[0].Note.Id, Is.EqualTo(2));
        }
        [Test] public void ForeignWorkspace_Thread_SessionAndDisposedViews_CannotWriteOrDeleteRecords()
        {
            var p = Sighting(); using var a = Open(); using var b = Open(); var old = a.Predictions[0];
            Assert.That(b.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(b.Apply(b.Create("", "foreign", old.Fragments[0])).Outcome, Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(Task.Run(() => a.DeletePrediction(old)).GetAwaiter().GetResult(), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(Task.Run(() => a.RecordPrediction(p)).GetAwaiter().GetResult(), Is.EqualTo(JournalEditOutcome.Stale));
            var other = Start(MainScenarioContent.CreateSessionDefinition()); using var foreign = other.OpenJournal(other.ActiveLoop.Protagonist);
            Assert.That(foreign.RecordPrediction(p), Is.EqualTo(JournalEditOutcome.Stale));
            a.Dispose(); Assert.That(old.Fragments, Is.Empty); Assert.That(a.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Stale));
        }
        [Test] public void DeletedFreshRecord_CannotBeResurrectedByTheOldPreviewCallback()
        {
            var preview = Sighting(); using var j = Open(); var old = j.Predictions[0];
            Assert.That(j.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Applied));
            Assert.That(preview.Freshness, Is.EqualTo(PredictionFreshness.Current));
            Assert.That(j.RecordPrediction(preview), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(j.Predictions, Is.Empty);
            Assert.That(_session.PredictionNotes.NextId, Is.EqualTo(2));
        }
        [Test] public void BusyBoundary_DoesNotDeleteARecordOrConsumeItsCapability()
        {
            var p = Sighting(); using var j = Open(); var old = j.Predictions[0];
            Loop.Knowledge.ForActor(Loop.Protagonist).Assert(new KnowledgeKey("Test.PredictionNote.Pending"), "pending", KnowledgeTemporalScope.CurrentLoop, 0);
            Assert.That(j.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Busy));
            Assert.That(j.RecordPrediction(p), Is.EqualTo(JournalEditOutcome.Busy));
            Loop.Simulation.Tick(0); Assert.That(j.DeletePrediction(old), Is.EqualTo(JournalEditOutcome.Applied));
        }
        [Test] public void Reduced_FileRoundTrip_PreservesNotesAndReferences_WithoutReplayingThePreview()
        {
            Sighting(); using var j = Open(); AddLinks(j); var before = SaveJson.ToBytes(Snapshot().PredictionNotes);
            var store = new FileSessionSaveStore(_folder, _session.Id);
            Assert.That(new SessionSaveService(store, _codec).Save(_session, SaveReasons.Manual).IsSaved, Is.True);
            var loaded = SessionSaveService.Load(store, _session.Definition, _codec); Assert.That(loaded.Succeeded, Is.True, loaded.ToString());
            _sessions.Add(loaded.Session); _session.Dispose(); _session = loaded.Session;
            using var current = Open(); Assert.That(current.Predictions[0].Freshness, Is.EqualTo(PredictionFreshness.OtherExecutionGeneration));
            Assert.That(current.Entries[0].Source.Equals(current.Predictions[0].Fragments[0].Source), Is.True);
            Assert.That(current.Entries[1].Links[0].PredictionNoteId, Is.EqualTo(1));
            Assert.That(SaveJson.ToBytes(Snapshot().PredictionNotes), Is.EqualTo(before));
            Assert.That(Preview().Process(), Is.False); Assert.That(Loop.Precognition.HasPending, Is.False);
            Assert.That(j.IsActive, Is.False); Assert.That(current.Entries[0].Body, Is.EqualTo("실제 확인 전\n한글 기록"));
        }
        [TestCase(false)][TestCase(true)] public void Reduced_TransitionAAndC_PreserveFutureFragmentsAndLinksExactlyOnce(bool resumeA)
        {
            var p = Sighting(); using var old = Open(); AddLinks(old); var oldNote = old.Predictions[0];
            var before = SaveJson.ToBytes(Snapshot().PredictionNotes);
            Execute(Loop.Termination.Restart(Loop.Protagonist)); _session.PrepareTransition();
            Assert.That(oldNote.Note.Fragments[0].Time, Is.GreaterThan(Loop.Simulation.Now));
            if (resumeA) { var restored = Restore(Snapshot()); _session.Dispose(); _session = restored; }
            Assert.That(_session.AdvanceToNextLoop().Succeeded, Is.True);
            var c = Restore(Snapshot()); _session.Dispose(); _session = c;
            using var j = Open(); Assert.That(j.Predictions[0].Note.Loop.Sequence, Is.EqualTo(1));
            Assert.That(j.Predictions[0].Freshness, Is.EqualTo(PredictionFreshness.OtherLoop));
            Assert.That(j.Current, Is.Empty); Assert.That(j.Past.All(x => x.Source.PredictionNoteId == 0), Is.True);
            Assert.That(j.Entries.Count, Is.EqualTo(2)); Assert.That(j.Entries[1].Links[0].PredictionNoteId, Is.EqualTo(1));
            Assert.That(SaveJson.ToBytes(Snapshot().PredictionNotes), Is.EqualTo(before));
            Assert.That(old.DeletePrediction(oldNote), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(j.RecordPrediction(p), Is.EqualTo(JournalEditOutcome.Stale));
            Assert.That(Loop.Knowledge.ForActor(TestMysteryContent.Resident).Past.GetAll(), Is.Empty);
        }
        [Test] public void InitialOwnDeathAtAnExactEventTime_IsRecordedWithoutKillingTheActualPlayer()
        {
            _session = Start(new SessionDefinition(new ContentVersion("PastFuture.Test.PredictionNote.Death", 1),
                new LoopDefinition("Loop.Test.PredictionNote.Death", MainScenarioContent.Protagonist, AbilitySelectionPolicy.ChooseOne,
                    MainScenarioContent.CreateAbilities(), new[] { new ScheduledEventDefinition(TestFatalAccident.EventType,
                        new GameTime(2500), 0, new TestFatalAccidentPayload(MainScenarioContent.Protagonist), "Test.PredictionNote.Death") })));
            Choose(); var p = Preview(); p.Process(); using var j = Open(); var note = j.Predictions.Single().Note;
            Assert.That((note.IsInitial, note.Status, note.Fragments[0].Kind, note.Fragments[0].Time),
                Is.EqualTo((true, PredictionNoteStatus.LoopEnded, PredictionFragmentKind.OwnDeath, new GameTime(2500))));
            Assert.That(note.Fragments[0].Time, Is.GreaterThan(note.ReachedTime));
            Assert.That(j.Predictions[0].Fragments[0].Source.Value, Does.Contain("사망"));
            Assert.That(Loop.World.Health.IsDead(Loop.Protagonist), Is.False); Assert.That(_session.AllEndings, Is.Empty);
            using var restored = Restore(Snapshot()); Assert.That(restored.PredictionNotes.Notes.Count, Is.EqualTo(1));
        }
        [Test] public void RecordLimit_IsExplicit_AndDeletionNeverReusesIdsOrEvictsOtherRecords()
        {
            var p = Sighting(); var data = Snapshot(); var template = data.PredictionNotes.Notes[0];
            data.PredictionNotes.Notes = Enumerable.Range(1, 200).Select(i =>
            { var n = SaveJson.FromBytes<PredictionNoteData>(SaveJson.ToBytes(template)); n.Id = i; n.SourceTime -= i; n.ReachedTime -= i; return n; }).ToArray();
            data.PredictionNotes.NextId = 201; data.PredictionNotes.Revision = 200;
            var restored = Restore(data); _session.Dispose(); _session = restored;
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); var current = Preview(); current.Process();
            Assert.That(current.NoteOutcome, Is.EqualTo(JournalEditOutcome.Limit));
            Assert.That(_session.PredictionNotes.Notes.Count, Is.EqualTo(200)); using var j = Open();
            Assert.That(j.DeletePrediction(j.Predictions[0]), Is.EqualTo(JournalEditOutcome.Applied));
            Execute(Loop.Precognition.Activate(Loop.Protagonist)); current.Process();
            Assert.That(current.NoteOutcome, Is.EqualTo(JournalEditOutcome.Applied));
            Assert.That(_session.PredictionNotes.Notes.Last().Id, Is.EqualTo(201));
        }
        [TestCase("missing")][TestCase("notes")][TestCase("nextId")][TestCase("revision")][TestCase("id")][TestCase("duplicate")]
        [TestCase("sourceDuplicate")][TestCase("session")][TestCase("owner")][TestCase("loop")][TestCase("generation")][TestCase("futureGeneration")]
        [TestCase("worldRevision")][TestCase("sourceTime")][TestCase("recordedAt")][TestCase("horizon")][TestCase("reached")][TestCase("status")]
        [TestCase("assumptions")][TestCase("fragments")][TestCase("empty")][TestCase("count")][TestCase("kind")][TestCase("key")]
        [TestCase("value")][TestCase("longValue")][TestCase("time")][TestCase("deathShape")][TestCase("deathStatus")]
        public void CorruptPredictionSnapshot_IsRejectedWithoutChangingTheRunningSession(string field)
        {
            Sighting(); var data = Snapshot(); var state = data.PredictionNotes; var n = state.Notes[0]; var f = n.Fragments[0];
            var before = SaveJson.ToBytes(Snapshot());
            switch (field)
            {
                case "missing": data.PredictionNotes = null; break;
                case "notes": state.Notes = null; break;
                case "nextId": state.NextId = 1; break;
                case "revision": state.Revision = 0; break;
                case "id": n.Id = 0; break;
                case "duplicate": state.Notes = new[] { n, n }; break;
                case "sourceDuplicate": var copy = SaveJson.FromBytes<PredictionNoteData>(SaveJson.ToBytes(n)); copy.Id = 2; state.Notes = new[] { n, copy }; state.NextId = 3; state.Revision = 2; break;
                case "session": n.Session = Guid.NewGuid().ToString("N"); break;
                case "owner": n.Owner = TestMysteryContent.Resident.Value; break;
                case "loop": n.Loop = 2; break;
                case "generation": n.Generation = 0; break;
                case "futureGeneration": n.Generation = data.ActiveLoop.ExecutionGeneration + 1; break;
                case "worldRevision": n.WorldRevision = data.ActiveLoop.World.Revision + 1; break;
                case "sourceTime": n.SourceTime = n.RecordedAt + 1; break;
                case "recordedAt": n.RecordedAt++; break;
                case "horizon": n.Horizon = 600001; break;
                case "reached": n.ReachedTime--; break;
                case "status": n.Status = (int)PredictionStatus.Faulted; break;
                case "assumptions": n.Assumptions = new[] { "NoPhysics" }; break;
                case "fragments": n.Fragments = null; break;
                case "empty": n.Fragments = Array.Empty<PredictionFragmentData>(); break;
                case "count": n.Fragments = Enumerable.Repeat(f, 65).ToArray(); break;
                case "kind": f.Kind = 999; break;
                case "key": f.Key = null; break;
                case "value": f.Value = null; break;
                case "longValue": f.Value = new string('가', 2001); break;
                case "time": f.Time = n.SourceTime + n.Horizon + 1; break;
                case "deathShape": f.Kind = (int)PredictionFragmentKind.OwnDeath; break;
                case "deathStatus": f.Kind = (int)PredictionFragmentKind.OwnDeath; f.Key = null; f.Value = null; break;
            }
            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>(), field);
            Assert.That(SaveJson.ToBytes(Snapshot()), Is.EqualTo(before));
        }
        [TestCase("id")][TestCase("index")][TestCase("value")][TestCase("verification")][TestCase("scope")][TestCase("missingNote")]
        public void CorruptPredictionReference_InMemoOrHypothesis_IsRejected(string field)
        {
            Sighting(); using var j = Open(); AddLinks(j); var data = Snapshot();
            var source = data.Journal.Entries[field == "index" ? 1 : 0];
            var s = source.Source ?? source.Links[0];
            switch (field)
            {
                case "id": s.PredictionNoteId = 2; break;
                case "index": s.PredictionFragmentIndex = 1; break;
                case "value": s.Value = "改変"; break;
                case "verification": s.Verification = (int)KnowledgeVerification.DirectObservation; break;
                case "scope": s.Scope = (int)KnowledgeTemporalScope.CurrentLoop; break;
                case "missingNote": data.PredictionNotes.Notes = Array.Empty<PredictionNoteData>(); break;
            }
            Assert.That(Failure(() => Restore(data)), Is.InstanceOf<SnapshotException>());
        }
        [Test] public void StrictJson_RequiresPredictionFieldsAndReferenceFields()
        {
            Sighting(); using var j = Open(); AddLinks(j);
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot()));
            foreach (var field in new[] { "PredictionNoteId", "PredictionFragmentIndex", "Assumptions" })
            {
                var changed = System.Text.RegularExpressions.Regex.Replace(json, "\\s*\\\"" + field + "\\\": (?:-?[0-9]+|\\[[^\\]]*\\]),?", "");
                Assert.That(changed, Is.Not.EqualTo(json));
                Assert.That(Failure(() => SaveJson.FromBytes<SessionSnapshotData>(Encoding.UTF8.GetBytes(changed))), Is.TypeOf<SaveFormatException>());
            }
        }
        [TestCase(PredictionNoteStatus.BudgetExceeded)][TestCase(PredictionNoteStatus.PhysicsUnavailable)]
        public void PartialRecords_KeepTheirStatusAndExactPublicValues(PredictionNoteStatus status)
        {
            Sighting(); var data = Snapshot(); var n = data.PredictionNotes.Notes[0]; n.Status = (int)status;
            if (status == PredictionNoteStatus.BudgetExceeded) n.ReachedTime = n.Fragments[0].Time;
            using var restored = Restore(data); var note = restored.PredictionNotes.Notes.Single();
            Assert.That(note.Status, Is.EqualTo(status)); Assert.That(note.Fragments[0].Value, Is.EqualTo(TestMysteryContent.SightingText));
            Assert.That(note.ReachedTime.Milliseconds, Is.EqualTo(n.ReachedTime));
        }
        [Test] public void DomainRecords_CopyCollectionsAndAllowExactBounds()
        {
            Sighting(); var original = _session.PredictionNotes.Notes.Single();
            var values = Enumerable.Range(0, 64).Select(i => new PredictionNoteFragment(PredictionFragmentKind.DirectExperience,
                original.SourceTime, new KnowledgeKey("Test.PredictionNote." + i), new string('가', 2000))).ToList();
            var flags = original.Assumptions.ToList(); var note = new PredictionNote(1, original.Session, original.Loop, original.Owner,
                original.Generation, original.WorldRevision, original.SourceTime, original.RecordedAt, original.Horizon, original.ReachedTime,
                false, PredictionNoteStatus.Completed, flags, values); flags.Clear(); values.Clear();
            Assert.That((note.Assumptions.Count, note.Fragments.Count, note.Fragments[0].Value.Length), Is.EqualTo((3, 64, 2000)));
        }
    }
}
