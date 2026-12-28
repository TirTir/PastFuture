using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using PastFuture.Application.Loops;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.World;
using PastFuture.Infrastructure.Persistence;

namespace PastFuture.Tests.EditMode.Persistence
{
    // The file store of save generations and its fault injection (ADR-589). SAVE_T022~T030 and SAVE_T047 are Handover
    // IDs; the others have no Handover ID. A stop of the process is an exception the store does not handle, thrown from
    // the commit step; power loss is not covered (NotRun).
    [Category("Persistence")]
    public sealed class SaveStoreTests
    {
        private static readonly SessionId FixedSession = new SessionId(new Guid("88888888-0000-0000-0000-000000000002"));
        private static readonly EntityId Player = new EntityId(900001);

        private readonly ScheduledEventPayloadCodecs _codec = ScheduledEventPayloadCodecs.CreateDefault();
        private string _root;
        private SessionRuntime _session;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "PastFutureSaveTests", Guid.NewGuid().ToString("N"));
            _session = new SessionRuntime(FixedSession, new SessionDefinition(
                new ContentVersion("PastFuture.Test.Saves", 1),
                new LoopDefinition("Loop.Test.Saves", Player, AbilitySelectionPolicy.NotOfferedTestOnly, null, Array.Empty<ScheduledEventDefinition>(), new[] { new EntityId(900002) })));
            _session.StartFirstLoop();
        }

        [TearDown]
        public void TearDown()
        {
            _session.Dispose();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [Test]
        public void SAVE_T022_ASnapshotThatCannotBeWritten_KeepsTheLastSave()
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            var broken = Snapshot();
            broken.ActiveLoop.World = null;

            var result = store.Commit(broken, SaveReasons.Manual, 1);

            Assert.That((result.Status, result.Generation), Is.EqualTo((SaveCommitStatus.Failed, 1L)), result.ToString());
            AssertCurrent(1);
            AssertNoLeftovers(store);
        }

        [Test]
        public void SAVE_T023_AWriteError_IsReported_AndTheLastSaveIsKept([Values(SaveCommitStep.PayloadWritten, SaveCommitStep.ManifestWritten, SaveCommitStep.CommitRecordWritten)] SaveCommitStep step)
        {
            Assert.That(Commit(Store(), 0).IsCommitted, Is.True);
            var failing = Store(new FileSaveStoreOptions { Fault = (s, _) => ThrowAt(s, step, new IOException("Test: disk full")) });

            var result = Commit(failing, 1);

            Assert.That((result.Status, result.Error), Is.EqualTo((SaveCommitStatus.Failed, "Test: disk full")));
            AssertCurrent(1);
            AssertNoLeftovers(failing);
        }

        [Test]
        public void SAVE_T024_SAVE_T025_SAVE_T026_StoppedBeforeHeadIsReplaced_ThePreviousGenerationIsCurrent(
            [Values(SaveCommitStep.PayloadWritten, SaveCommitStep.ManifestWritten, SaveCommitStep.CommitRecordWritten, SaveCommitStep.GenerationPublished, SaveCommitStep.HeadTempWritten)]
            SaveCommitStep step)
        {
            Assert.That(Commit(Store(), 0).IsCommitted, Is.True);
            var stopping = Store(new FileSaveStoreOptions { Fault = (s, _) => ThrowAt(s, step, new ProcessStopped()) });

            Assert.Throws<ProcessStopped>(() => Commit(stopping, 1));

            AssertCurrent(1);
            var next = Commit(Store(), 1);
            Assert.That(next.IsCommitted, Is.True, next.ToString());
            AssertCurrent(next.Generation);
            AssertNoLeftovers(Store());
            Assert.That(Directory.GetDirectories(Store().GenerationsDirectory).Length, Is.EqualTo(2), "An unpublished generation is removed by the next commit.");
        }

        [Test]
        public void SAVE_T027_StoppedRightAfterHeadIsReplaced_TheNewGenerationIsCurrent()
        {
            Assert.That(Commit(Store(), 0).IsCommitted, Is.True);
            var stopping = Store(new FileSaveStoreOptions { Fault = (s, _) => ThrowAt(s, SaveCommitStep.HeadReplaced, new ProcessStopped()) });

            Assert.Throws<ProcessStopped>(() => Commit(stopping, 1));

            AssertCurrent(2);
        }

        [Test]
        public void SAVE_T028_ADamagedFile_FailsItsHash_AndIsNotLoaded([Values("session.json", "simulation.json", "world.json", "manifest.json", "COMMIT")] string file)
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            Assert.That(Commit(store, 1).IsCommitted, Is.True);
            Damage(Path.Combine(store.GenerationDirectory(2), file));

            var read = Store().LoadCurrent();

            Assert.That((read.Status, read.Generation, read.Snapshot), Is.EqualTo((SaveLoadStatus.Corrupt, 2L, (SessionSnapshotData)null)), read.ToString());
        }

        [Test]
        public void SAVE_T029_AMissingRequiredFile_BlocksTheLoad([Values("session.json", "simulation.json", "world.json")] string file)
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            File.Delete(Path.Combine(store.GenerationDirectory(1), file));

            var read = Store().LoadCurrent();

            Assert.That((read.Status, read.Snapshot), Is.EqualTo((SaveLoadStatus.MissingFile, (SessionSnapshotData)null)), read.ToString());
        }

        [Test]
        public void SAVE_T030_ADamagedHead_IsRecovered_FromTheHighestCommittedGeneration_NotTheNewestFile([Values(true, false)] bool headMissing)
        {
            var store = Store();
            for (var parent = 0L; parent < 3; parent++)
            {
                Assert.That(Commit(store, parent).IsCommitted, Is.True);
            }

            // A higher folder without a commit record (never committed) and an older generation touched last.
            var unfinished = store.GenerationDirectory(4);
            Directory.CreateDirectory(unfinished);
            File.Copy(Path.Combine(store.GenerationDirectory(3), "world.json"), Path.Combine(unfinished, "world.json"));
            Directory.SetLastWriteTimeUtc(store.GenerationDirectory(2), DateTime.UtcNow.AddHours(1));
            if (headMissing)
            {
                File.Delete(store.HeadPath);
            }
            else
            {
                File.WriteAllText(store.HeadPath, "{ \"Magic\": \"PastFuture.Save\", ");
            }

            var read = Store().LoadCurrent();

            Assert.That((read.Status, read.Generation, read.RecoveredWithoutHead), Is.EqualTo((SaveLoadStatus.Loaded, 3L, true)), read.ToString());
            var next = Commit(Store(), 3);
            Assert.That((next.Status, next.Generation), Is.EqualTo((SaveCommitStatus.Committed, 5L)), next.ToString());
            AssertCurrent(5);
            Assert.That(Directory.Exists(unfinished), Is.False);
        }

        [Test]
        public void DamagedHead_AndADamagedHighestGeneration_DoNotFallBackToAnOlderOne()
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            Assert.That(Commit(store, 1).IsCommitted, Is.True);
            File.Delete(store.HeadPath);
            Damage(Path.Combine(store.GenerationDirectory(2), "world.json"));

            var read = Store().LoadCurrent();

            Assert.That((read.Status, read.Generation, read.RecoveredWithoutHead), Is.EqualTo((SaveLoadStatus.Corrupt, 2L, true)), read.ToString());
        }

        [Test]
        public void SAVE_T047_ANewerSaveFormat_IsNeitherLoadedNorOverwritten([Values("HEAD", "COMMIT", "manifest")] string where)
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            switch (where)
            {
                case "HEAD":
                    Rewrite(store.HeadPath, "\"FormatVersion\": 1", "\"FormatVersion\": 2, \"Extra\": true");
                    break;
                case "COMMIT":
                    Rewrite(Path.Combine(store.GenerationDirectory(1), "COMMIT"), "\"FormatVersion\": 1", "\"FormatVersion\": 2");
                    File.Delete(store.HeadPath);
                    break;
                default:
                    RecommitManifest(store, 1, m => m.Replace("\"FormatVersion\": 1", "\"FormatVersion\": 2, \"NewField\": {}"));
                    break;
            }

            var files = Snapshot(store.SessionDirectory);

            var read = Store().LoadCurrent();
            var commit = Commit(Store(), 1);

            Assert.That((read.Status, read.Snapshot), Is.EqualTo((SaveLoadStatus.Unsupported, (SessionSnapshotData)null)), read.ToString());
            Assert.That(commit.Status, Is.EqualTo(SaveCommitStatus.Unsupported), commit.ToString());
            Assert.That(Snapshot(store.SessionDirectory), Is.EqualTo(files), "Nothing of the newer save is changed.");
        }

        [TestCase("world", 1)]
        [TestCase("world", 2)]
        [TestCase("world", 3)]
        [TestCase("world", 4)]
        [TestCase("world", 5)]
        [TestCase("world", 6)]
        [TestCase("world", 7)]
        [TestCase("world", 8)]
        [TestCase("world", 9)]
        [TestCase("world", 10)]
        [TestCase("world", 11)]
        [TestCase("world", 12)]
        [TestCase("world", 13)]
        [TestCase("world", 14)]
        [TestCase("world", 15)]
        [TestCase("world", 16)]
        [TestCase("world", 17)]
        [TestCase("world", 18)]
        [TestCase("world", 19)]
        [TestCase("world", 20)]
        [TestCase("world", 21)]
        [TestCase("world", 22)]
        [TestCase("world", 23)]
        [TestCase("world", 24)]
        [TestCase("world", 25)]
        [TestCase("world", 26)]
        [TestCase("world", 27)]
        [TestCase("world", 28)]
        [TestCase("world", 29)]
        [TestCase("world", 30)]
        [TestCase("world", 31)]
        [TestCase("world", 33)]
        [TestCase("session", 1)]
        [TestCase("session", 2)]
        [TestCase("session", 3)]
        [TestCase("session", 4)]
        [TestCase("session", 5)]
        [TestCase("session", 7)]
        public void SAVE_T047_AModuleOfAnotherSchema_IsNotLoaded(string module, int schema)
        {
            var store = Store();
            Assert.That(Commit(store, 0).IsCommitted, Is.True);
            var currentSchema = module == "world" ? WorldSnapshot.SchemaVersion : SessionSnapshots.SchemaVersion;
            RecommitManifest(store, 1, m => m.Replace($"\"Module\": \"{module}\",\n      \"SchemaVersion\": {currentSchema}", $"\"Module\": \"{module}\",\n      \"SchemaVersion\": {schema}"));

            var read = Store().LoadCurrent();

            Assert.That(read.Status, Is.EqualTo(SaveLoadStatus.Unsupported), read.ToString());
            Assert.That(read.Error, Does.Contain(module));
        }

        [Test]
        public void StrictJson_RefusesMissingAndUnknownFields_InsteadOfGuessing()
        {
            var json = Encoding.UTF8.GetString(SaveJson.ToBytes(Snapshot().ActiveLoop.World));
            Assume.That(json, Does.Contain("\"NextDynamicId\": "));

            var missing = RemoveProperty(json, "NextDynamicId");
            var unknown = json.Replace("\"NextDynamicId\": ", "\"Surprise\": 1,\n  \"NextDynamicId\": ");
            var wrongType = json.Replace("\"NextDynamicId\": ", "\"NextDynamicId\": \"many\", \"Ignored\": ");

            Assert.Throws<SaveFormatException>(() => SaveJson.FromBytes<WorldSnapshotData>(Encoding.UTF8.GetBytes(missing)));
            Assert.Throws<SaveFormatException>(() => SaveJson.FromBytes<WorldSnapshotData>(Encoding.UTF8.GetBytes(unknown)));
            Assert.Throws<SaveFormatException>(() => SaveJson.FromBytes<WorldSnapshotData>(Encoding.UTF8.GetBytes(wrongType)));
            Assert.Throws<SaveFormatException>(() => SaveJson.FromBytes<WorldSnapshotData>(new byte[] { 0xC3, 0x28 }));
            Assert.That(SaveJson.ToBytes(SaveJson.FromBytes<WorldSnapshotData>(Encoding.UTF8.GetBytes(json))), Is.EqualTo(Encoding.UTF8.GetBytes(json)));
        }

        [Test]
        public void ThreePreviousGenerations_AreKept()
        {
            var store = Store();
            for (var parent = 0L; parent < 6; parent++)
            {
                Assert.That(Commit(store, parent).IsCommitted, Is.True);
            }

            Assert.That(Directory.GetDirectories(store.GenerationsDirectory).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal),
                Is.EqualTo(new[] { 3L, 4L, 5L, 6L }.Select(SaveFileFormat.GenerationFolderName)));
            Assert.That(store.ReadHeadGeneration(), Is.EqualTo(6));
        }

        [Test]
        public void NoSave_IsNotAnError()
        {
            var read = Store().LoadCurrent();

            Assert.That((read.Status, read.Generation), Is.EqualTo((SaveLoadStatus.NoSave, 0L)));
            Assert.That(Store().ReadHeadGeneration(), Is.EqualTo(0));
        }

        [Test]
        public void ASnapshotOfAnotherSession_IsRefused()
        {
            var other = new FileSessionSaveStore(_root, new SessionId(new Guid("88888888-0000-0000-0000-0000000000ff")));

            Assert.Throws<ArgumentException>(() => other.Commit(Snapshot(), SaveReasons.Manual, 0));
            Assert.That(Directory.Exists(other.SessionDirectory), Is.False);
        }

        private static void ThrowAt(SaveCommitStep step, SaveCommitStep at, Exception exception)
        {
            if (step == at)
            {
                throw exception;
            }
        }

        /// <summary>
        /// Changes the last digit of the file: still valid JSON of the same length, so only the integrity checks (length,
        /// SHA-256, commit record) can tell, not the parser.
        /// </summary>
        private static void Damage(string path)
        {
            var bytes = File.ReadAllBytes(path);
            var index = Array.FindLastIndex(bytes, b => b >= (byte)'0' && b <= (byte)'9');
            Assume.That(index, Is.GreaterThanOrEqualTo(0), path);
            bytes[index] = (byte)('0' + ((bytes[index] - '0' + 1) % 10));
            File.WriteAllBytes(path, bytes);
        }

        private static void Rewrite(string path, string from, string to)
        {
            var text = File.ReadAllText(path);
            Assume.That(text, Does.Contain(from), path);
            File.WriteAllText(path, text.Replace(from, to));
        }

        private static string RemoveProperty(string json, string name)
        {
            var lines = json.Split('\n').Where(l => !l.TrimStart().StartsWith("\"" + name + "\":", StringComparison.Ordinal));
            return string.Join("\n", lines);
        }

        /// <summary>Changes a committed manifest and seals it again (COMMIT and HEAD), like a later build would write it.</summary>
        private static void RecommitManifest(FileSessionSaveStore store, long generation, Func<string, string> change)
        {
            var directory = store.GenerationDirectory(generation);
            var manifestPath = Path.Combine(directory, "manifest.json");
            var oldHash = SaveJson.Sha256(File.ReadAllBytes(manifestPath));
            var manifest = change(File.ReadAllText(manifestPath));
            Assume.That(manifest, Is.Not.EqualTo(File.ReadAllText(manifestPath)), "The test did not change the manifest.");
            File.WriteAllText(manifestPath, manifest);
            var newHash = SaveJson.Sha256(File.ReadAllBytes(manifestPath));
            Rewrite(Path.Combine(directory, "COMMIT"), oldHash, newHash);
            Rewrite(store.HeadPath, oldHash, newHash);
        }

        private static string[] Snapshot(string directory) =>
            Directory.GetFiles(directory, "*", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(p => p + ":" + SaveJson.Sha256(File.ReadAllBytes(p)))
                .ToArray();

        private static void AssertNoLeftovers(FileSessionSaveStore store)
        {
            Assert.That(Directory.Exists(store.StagingDirectory) ? Directory.GetFileSystemEntries(store.StagingDirectory) : Array.Empty<string>(), Is.Empty);
            Assert.That(File.Exists(store.HeadPath + ".tmp"), Is.False);
        }

        private void AssertCurrent(long generation)
        {
            var read = Store().LoadCurrent();
            Assert.That((read.Status, read.Generation, read.RecoveredWithoutHead), Is.EqualTo((SaveLoadStatus.Loaded, generation, false)), read.ToString());
            Assert.That(read.Snapshot.Session, Is.EqualTo(SessionRecordsSnapshot.ToData(FixedSession)));
        }

        private FileSessionSaveStore Store(FileSaveStoreOptions options = null) => new FileSessionSaveStore(_root, FixedSession, options);

        private SessionSnapshotData Snapshot() => SessionSnapshots.Capture(_session, _codec);

        private SaveCommitResult Commit(FileSessionSaveStore store, long parent) => store.Commit(Snapshot(), SaveReasons.Manual, parent);

        private sealed class ProcessStopped : Exception
        {
        }
    }
}
