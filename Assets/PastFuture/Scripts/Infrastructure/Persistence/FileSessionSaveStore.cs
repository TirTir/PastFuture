using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Persistence;
using Newtonsoft.Json.Linq;

namespace PastFuture.Infrastructure.Persistence
{
    /// <summary>Points of a commit where <see cref="FileSaveStoreOptions.Fault"/> is called (fault injection, ADR-589).</summary>
    public enum SaveCommitStep
    {
        /// <summary>A module file is written and flushed in staging.</summary>
        PayloadWritten = 1,

        /// <summary>The manifest is written and flushed in staging.</summary>
        ManifestWritten = 2,

        /// <summary>The COMMIT record is written and flushed in staging; the generation is complete.</summary>
        CommitRecordWritten = 3,

        /// <summary>The complete generation is moved into Generations; HEAD still names the previous one.</summary>
        GenerationPublished = 4,

        /// <summary>The new HEAD is written and flushed beside HEAD; HEAD still names the previous generation.</summary>
        HeadTempWritten = 5,

        /// <summary>HEAD names the new generation; the commit is done.</summary>
        HeadReplaced = 6,
    }

    public sealed class FileSaveStoreOptions
    {
        /// <summary>Committed generations kept before the current one (16-16 "N세대 보존"); older ones are deleted.</summary>
        public int KeepPreviousGenerations { get; set; } = 3;

        /// <summary>Clock for the manifest's SavedAtUtc. Never part of the game state.</summary>
        public Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        /// <summary>
        /// Called after each step of a commit with the file or folder concerned. Tests throw from here to stop a commit
        /// at that point: an <see cref="IOException"/> is a failed write the store handles, any other exception passes
        /// through and leaves the files as they are, like a process that ended there.
        /// </summary>
        public Action<SaveCommitStep, string> Fault { get; set; }
    }

    /// <summary>
    /// Save generations of one session in folders (Handover 16-16 IAtomicStorageBackend, ADR-589).
    /// <code>
    /// &lt;root&gt;/Sessions/&lt;SessionId&gt;/HEAD                      commit record of the current generation
    ///                                  /Generations/GEN-0000000007/  manifest.json, COMMIT, session/simulation/world.json
    ///                                  /Staging/GEN-0000000008/      a generation being written
    /// </code>
    /// A commit writes the whole generation in staging (each file flushed), its manifest with the length and SHA-256 of
    /// every file, then the COMMIT record with the manifest's hash; moves the finished folder into Generations; then
    /// writes HEAD beside itself and replaces it in one rename. No committed file is ever overwritten: until HEAD is
    /// replaced the previous generation stays current, and a stop at any point leaves either the old or the new one.
    /// <para>
    /// Reading trusts HEAD. If HEAD is missing or damaged, the highest generation whose COMMIT and manifest are valid
    /// is current (by number, not file time). If the current generation then fails its checks, loading fails: the store
    /// never returns an older generation by itself (SAVE_T039). A newer format or schema is neither read nor
    /// overwritten (SAVE_T047). Synchronous, one writer per session folder; folder renames are not flushed to the disk
    /// (no fsync of directories in .NET), so power loss is not covered (NotRun, ADR-589).
    /// </para>
    /// </summary>
    public sealed class FileSessionSaveStore : ISessionSaveStore
    {
        private readonly SessionId _session;
        private readonly string _sessionText;
        private readonly FileSaveStoreOptions _options;

        /// <param name="savesRoot">The profile's save folder; the session's folder is Sessions/&lt;id&gt; below it.</param>
        public FileSessionSaveStore(string savesRoot, SessionId session, FileSaveStoreOptions options = null)
        {
            if (string.IsNullOrEmpty(savesRoot))
            {
                throw new ArgumentException("A save folder is required.", nameof(savesRoot));
            }

            if (!session.IsValid)
            {
                throw new ArgumentException("A valid session is required.", nameof(session));
            }

            _session = session;
            _sessionText = SessionRecordsSnapshot.ToData(session);
            _options = options ?? new FileSaveStoreOptions();
            if (_options.KeepPreviousGenerations < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), _options.KeepPreviousGenerations, "KeepPreviousGenerations is not negative.");
            }

            SessionDirectory = Path.Combine(Path.GetFullPath(savesRoot), "Sessions", _sessionText);
        }

        public string SessionDirectory { get; }

        public string HeadPath => Path.Combine(SessionDirectory, SaveFileFormat.HeadFile);

        public string GenerationsDirectory => Path.Combine(SessionDirectory, SaveFileFormat.GenerationsFolder);

        public string StagingDirectory => Path.Combine(SessionDirectory, SaveFileFormat.StagingFolder);

        public string GenerationDirectory(long generation) => Path.Combine(GenerationsDirectory, SaveFileFormat.GenerationFolderName(generation));

        public long ReadHeadGeneration()
        {
            var current = ResolveCurrent();
            return current.Status == SaveLoadStatus.Loaded ? current.Generation : 0;
        }

        public SaveLoadResult LoadCurrent()
        {
            var current = ResolveCurrent();
            if (current.Status != SaveLoadStatus.Loaded)
            {
                return new SaveLoadResult(current.Status, null, current.Generation, current.Recovered, current.Error);
            }

            try
            {
                var snapshot = ReadPayload(current);
                return new SaveLoadResult(SaveLoadStatus.Loaded, snapshot, current.Generation, current.Recovered, null);
            }
            catch (GenerationException e)
            {
                return new SaveLoadResult(e.Status, null, current.Generation, current.Recovered, e.Message);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return new SaveLoadResult(SaveLoadStatus.Failed, null, current.Generation, current.Recovered, e.Message);
            }
        }

        public SaveCommitResult Commit(SessionSnapshotData snapshot, string reason, long expectedParentGeneration)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("A save needs a reason.", nameof(reason));
            }

            if (snapshot.Session != _sessionText)
            {
                throw new ArgumentException($"The snapshot is of session {snapshot.Session}, the store of {_sessionText}.", nameof(snapshot));
            }

            var current = ResolveCurrent();
            long parent;
            switch (current.Status)
            {
                case SaveLoadStatus.Loaded:
                    parent = current.Generation;
                    break;
                case SaveLoadStatus.NoSave:
                    parent = 0;
                    break;
                case SaveLoadStatus.Unsupported:
                    return new SaveCommitResult(SaveCommitStatus.Unsupported, current.Generation, current.Error);
                default:
                    return new SaveCommitResult(SaveCommitStatus.Failed, current.Generation, $"The current save cannot be read ({current.Status}): {current.Error}");
            }

            if (parent != expectedParentGeneration)
            {
                return new SaveCommitResult(
                    SaveCommitStatus.Conflict,
                    parent,
                    $"The store is at generation {parent}, the save follows generation {expectedParentGeneration}.");
            }

            string staging = null;
            try
            {
                var generation = Math.Max(parent, HighestGenerationFolder()) + 1;
                var files = SaveModules.Split(snapshot);
                staging = Path.Combine(StagingDirectory, SaveFileFormat.GenerationFolderName(generation));
                ClearStaging();
                Directory.CreateDirectory(staging);

                var entries = new List<SaveFileEntryData>();
                foreach (var file in files)
                {
                    var path = Path.Combine(staging, file.Path);
                    WriteDurably(path, file.Bytes);
                    Step(SaveCommitStep.PayloadWritten, path);
                    entries.Add(new SaveFileEntryData
                    {
                        Path = file.Path,
                        Module = file.Module,
                        SchemaVersion = file.SchemaVersion,
                        Required = true,
                        Length = file.Bytes.LongLength,
                        Sha256 = SaveJson.Sha256(file.Bytes),
                    });
                }

                var loop = snapshot.ActiveLoop;
                var manifest = SaveJson.ToBytes(new SaveManifestData
                {
                    Magic = SaveFileFormat.Magic,
                    FormatVersion = SaveFileFormat.FormatVersion,
                    Session = _sessionText,
                    Generation = generation,
                    ParentGeneration = parent,
                    Loop = loop.Loop,
                    ExecutionGeneration = loop.ExecutionGeneration,
                    WorldRevision = loop.World.Revision,
                    GameTime = loop.Clock?.CommittedTime ?? 0,
                    Content = snapshot.Content,
                    Reason = reason,
                    SavedAtUtc = _options.UtcNow().ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                    Files = entries.ToArray(),
                });
                var manifestPath = Path.Combine(staging, SaveFileFormat.ManifestFile);
                WriteDurably(manifestPath, manifest);
                Step(SaveCommitStep.ManifestWritten, manifestPath);

                var record = SaveJson.ToBytes(new SaveCommitRecordData
                {
                    Magic = SaveFileFormat.Magic,
                    FormatVersion = SaveFileFormat.FormatVersion,
                    Generation = generation,
                    ParentGeneration = parent,
                    ManifestSha256 = SaveJson.Sha256(manifest),
                });
                var recordPath = Path.Combine(staging, SaveFileFormat.CommitRecordFile);
                WriteDurably(recordPath, record);
                Step(SaveCommitStep.CommitRecordWritten, recordPath);

                Directory.CreateDirectory(GenerationsDirectory);
                var published = GenerationDirectory(generation);
                Directory.Move(staging, published);
                staging = null;
                Step(SaveCommitStep.GenerationPublished, published);

                var headTemp = HeadPath + ".tmp";
                if (File.Exists(headTemp))
                {
                    // Left by a commit that stopped before replacing HEAD; never read.
                    File.Delete(headTemp);
                }

                WriteDurably(headTemp, record);
                Step(SaveCommitStep.HeadTempWritten, headTemp);
                if (File.Exists(HeadPath))
                {
                    File.Replace(headTemp, HeadPath, null);
                }
                else
                {
                    File.Move(headTemp, HeadPath);
                }

                Step(SaveCommitStep.HeadReplaced, HeadPath);
                PruneGenerations(generation);
                return new SaveCommitResult(SaveCommitStatus.Committed, generation, null);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                if (staging != null)
                {
                    TryDeleteDirectory(staging);
                }

                return new SaveCommitResult(SaveCommitStatus.Failed, parent, e.Message);
            }
        }

        private static void WriteDurably(string path, byte[] bytes)
        {
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Left for the next commit's ClearStaging; never part of a generation.
            }
        }

        private static bool TryParseGenerationFolder(string name, out long generation)
        {
            generation = 0;
            return name.StartsWith("GEN-", StringComparison.Ordinal)
                   && name.Length == 14
                   && long.TryParse(name.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out generation)
                   && generation > 0;
        }

        /// <summary>The format version a JSON object says it has, read before the strict parse so a newer one is recognized.</summary>
        private static int ProbeFormatVersion(byte[] bytes, string what)
        {
            try
            {
                var token = JObject.Parse(new System.Text.UTF8Encoding(false, true).GetString(bytes))["FormatVersion"];
                if (token == null || token.Type != JTokenType.Integer)
                {
                    throw new GenerationException(SaveLoadStatus.Corrupt, $"{what} has no FormatVersion.");
                }

                return token.Value<int>();
            }
            catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is System.Text.DecoderFallbackException || e is OverflowException || e is InvalidCastException)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{what} is not valid JSON: {e.Message}");
            }
        }

        private void Step(SaveCommitStep step, string path) => _options.Fault?.Invoke(step, path);

        private void ClearStaging()
        {
            if (Directory.Exists(StagingDirectory))
            {
                foreach (var leftover in Directory.GetDirectories(StagingDirectory))
                {
                    Directory.Delete(leftover, true);
                }

                foreach (var leftover in Directory.GetFiles(StagingDirectory))
                {
                    File.Delete(leftover);
                }
            }
        }

        private long HighestGenerationFolder()
        {
            long highest = 0;
            foreach (var generation in GenerationFolders())
            {
                highest = Math.Max(highest, generation);
            }

            return highest;
        }

        private List<long> GenerationFolders()
        {
            var generations = new List<long>();
            if (Directory.Exists(GenerationsDirectory))
            {
                foreach (var folder in Directory.GetDirectories(GenerationsDirectory))
                {
                    if (TryParseGenerationFolder(Path.GetFileName(folder), out var generation))
                    {
                        generations.Add(generation);
                    }
                }
            }

            generations.Sort();
            return generations;
        }

        /// <summary>
        /// Keeps <paramref name="current"/> and up to <see cref="FileSaveStoreOptions.KeepPreviousGenerations"/> of its
        /// ancestors; deletes every other generation below it (older ones and generations whose commit never reached HEAD).
        /// Best effort: the commit is already done.
        /// </summary>
        private void PruneGenerations(long current)
        {
            try
            {
                var keep = new HashSet<long> { current };
                var generation = current;
                for (var i = 0; i < _options.KeepPreviousGenerations; i++)
                {
                    var manifest = TryReadManifestParent(generation);
                    if (manifest <= 0 || keep.Contains(manifest))
                    {
                        break;
                    }

                    keep.Add(manifest);
                    generation = manifest;
                }

                foreach (var folder in GenerationFolders())
                {
                    if (folder < current && !keep.Contains(folder))
                    {
                        TryDeleteDirectory(GenerationDirectory(folder));
                    }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Old generations stay until a later commit; they are never read while HEAD is valid.
            }
        }

        private long TryReadManifestParent(long generation)
        {
            try
            {
                return ReadCommittedGeneration(generation, null).Manifest.ParentGeneration;
            }
            catch (GenerationException)
            {
                return 0;
            }
        }

        private Resolution ResolveCurrent()
        {
            try
            {
                if (File.Exists(HeadPath))
                {
                    SaveCommitRecordData head;
                    try
                    {
                        head = ReadCommitRecord(File.ReadAllBytes(HeadPath), "HEAD");
                    }
                    catch (GenerationException e) when (e.Status == SaveLoadStatus.Corrupt)
                    {
                        return Recover($"HEAD is damaged: {e.Message}");
                    }

                    try
                    {
                        var committed = ReadCommittedGeneration(head.Generation, head);
                        return Resolution.Found(committed, false);
                    }
                    catch (GenerationException e)
                    {
                        return Resolution.Failed(e.Status, head.Generation, false, e.Message);
                    }
                }

                return Recover(null);
            }
            catch (GenerationException e)
            {
                return Resolution.Failed(e.Status, 0, false, e.Message);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Resolution.Failed(SaveLoadStatus.Failed, 0, false, e.Message);
            }
        }

        /// <summary>HEAD is missing or damaged: the highest generation with a valid COMMIT and manifest is current (16-16).</summary>
        private Resolution Recover(string headProblem)
        {
            var folders = GenerationFolders();
            string lastProblem = null;
            for (var i = folders.Count - 1; i >= 0; i--)
            {
                try
                {
                    return Resolution.Found(ReadCommittedGeneration(folders[i], null), true);
                }
                catch (GenerationException e) when (e.Status == SaveLoadStatus.Unsupported)
                {
                    return Resolution.Failed(e.Status, folders[i], true, e.Message);
                }
                catch (GenerationException e)
                {
                    // Not committed: no valid COMMIT record or manifest. Look further down.
                    lastProblem ??= $"{SaveFileFormat.GenerationFolderName(folders[i])}: {e.Message}";
                }
            }

            if (headProblem == null && folders.Count == 0)
            {
                return Resolution.Failed(SaveLoadStatus.NoSave, 0, false, null);
            }

            return Resolution.Failed(SaveLoadStatus.Corrupt, 0, true, headProblem ?? $"HEAD is missing and no generation is committed ({lastProblem}).");
        }

        private SaveCommitRecordData ReadCommitRecord(byte[] bytes, string what)
        {
            var format = ProbeFormatVersion(bytes, what);
            if (format > SaveFileFormat.FormatVersion)
            {
                throw new GenerationException(SaveLoadStatus.Unsupported, $"{what} is of save format {format}; this build reads up to {SaveFileFormat.FormatVersion}.");
            }

            SaveCommitRecordData record;
            try
            {
                record = SaveJson.FromBytes<SaveCommitRecordData>(bytes);
            }
            catch (SaveFormatException e)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{what}: {e.Message}");
            }

            if (record.Magic != SaveFileFormat.Magic || record.FormatVersion != SaveFileFormat.FormatVersion || record.Generation <= 0
                || record.ParentGeneration < 0 || record.ParentGeneration >= record.Generation || string.IsNullOrEmpty(record.ManifestSha256))
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{what} is not a commit record of this save format.");
            }

            return record;
        }

        /// <summary>
        /// The COMMIT record and manifest of <paramref name="generation"/>, checked against each other and, if given, against
        /// HEAD. The module files are checked by <see cref="ReadPayload"/>.
        /// </summary>
        private CommittedGeneration ReadCommittedGeneration(long generation, SaveCommitRecordData head)
        {
            var directory = GenerationDirectory(generation);
            var name = SaveFileFormat.GenerationFolderName(generation);
            if (!Directory.Exists(directory))
            {
                throw new GenerationException(SaveLoadStatus.MissingFile, $"{name} is missing.");
            }

            var recordPath = Path.Combine(directory, SaveFileFormat.CommitRecordFile);
            var manifestPath = Path.Combine(directory, SaveFileFormat.ManifestFile);
            if (!File.Exists(recordPath))
            {
                throw new GenerationException(SaveLoadStatus.MissingFile, $"{name} has no COMMIT record.");
            }

            if (!File.Exists(manifestPath))
            {
                throw new GenerationException(SaveLoadStatus.MissingFile, $"{name} has no manifest.");
            }

            var record = ReadCommitRecord(File.ReadAllBytes(recordPath), $"{name}/COMMIT");
            if (record.Generation != generation)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/COMMIT names generation {record.Generation}.");
            }

            if (head != null && (head.Generation != record.Generation || head.ParentGeneration != record.ParentGeneration || head.ManifestSha256 != record.ManifestSha256))
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"HEAD and {name}/COMMIT differ.");
            }

            var manifestBytes = File.ReadAllBytes(manifestPath);
            if (SaveJson.Sha256(manifestBytes) != record.ManifestSha256)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/manifest.json does not match its commit record.");
            }

            var format = ProbeFormatVersion(manifestBytes, $"{name}/manifest.json");
            if (format > SaveFileFormat.FormatVersion)
            {
                throw new GenerationException(SaveLoadStatus.Unsupported, $"{name} is of save format {format}; this build reads up to {SaveFileFormat.FormatVersion}.");
            }

            SaveManifestData manifest;
            try
            {
                manifest = SaveJson.FromBytes<SaveManifestData>(manifestBytes);
            }
            catch (SaveFormatException e)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/manifest.json: {e.Message}");
            }

            if (manifest.Magic != SaveFileFormat.Magic || manifest.FormatVersion != SaveFileFormat.FormatVersion
                || manifest.Generation != generation || manifest.ParentGeneration != record.ParentGeneration
                || manifest.Session != _sessionText || manifest.Files == null || manifest.Content == null)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/manifest.json does not describe this generation of {_sessionText}.");
            }

            return new CommittedGeneration(generation, directory, manifest);
        }

        private SessionSnapshotData ReadPayload(Resolution current)
        {
            var name = SaveFileFormat.GenerationFolderName(current.Generation);
            var modules = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var entry in current.Manifest.Files)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Path) || entry.Path != Path.GetFileName(entry.Path)
                    || entry.Path == SaveFileFormat.ManifestFile || entry.Path == SaveFileFormat.CommitRecordFile
                    || string.IsNullOrEmpty(entry.Module) || modules.ContainsKey(entry.Module))
                {
                    throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/manifest.json lists an invalid file.");
                }

                var supported = SaveModules.SupportedSchema(entry.Module);
                if (supported == 0 || entry.SchemaVersion != supported)
                {
                    // No migration in M2 (ADR-589): another schema, older or newer, is not read.
                    throw new GenerationException(
                        SaveLoadStatus.Unsupported,
                        $"{name}/{entry.Path} is module '{entry.Module}' schema {entry.SchemaVersion}; this build reads schema {supported}.");
                }

                var path = Path.Combine(current.Directory, entry.Path);
                if (!File.Exists(path))
                {
                    throw new GenerationException(SaveLoadStatus.MissingFile, $"{name}/{entry.Path} is missing.");
                }

                var bytes = File.ReadAllBytes(path);
                if (bytes.LongLength != entry.Length || SaveJson.Sha256(bytes) != entry.Sha256)
                {
                    throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}/{entry.Path} does not match the manifest.");
                }

                modules.Add(entry.Module, bytes);
            }

            if (!modules.TryGetValue(SaveFileFormat.SessionModule, out var session)
                || !modules.TryGetValue(SaveFileFormat.SimulationModule, out var simulation)
                || !modules.TryGetValue(SaveFileFormat.WorldModule, out var world))
            {
                throw new GenerationException(SaveLoadStatus.MissingFile, $"{name}/manifest.json does not list every module.");
            }

            SessionSnapshotData snapshot;
            try
            {
                snapshot = SaveModules.Join(session, simulation, world);
            }
            catch (SaveFormatException e)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}: {e.Message}");
            }

            var manifest = current.Manifest;
            var loop = snapshot.ActiveLoop;
            if (snapshot.Session != _sessionText || loop.Loop != manifest.Loop || loop.ExecutionGeneration != manifest.ExecutionGeneration
                || loop.World.Revision != manifest.WorldRevision || snapshot.Content == null
                || snapshot.Content.ScenarioId != manifest.Content.ScenarioId || snapshot.Content.Version != manifest.Content.Version)
            {
                throw new GenerationException(SaveLoadStatus.Corrupt, $"{name}: the modules do not match the manifest.");
            }

            return snapshot;
        }

        private sealed class CommittedGeneration
        {
            public CommittedGeneration(long generation, string directory, SaveManifestData manifest)
            {
                Generation = generation;
                Directory = directory;
                Manifest = manifest;
            }

            public long Generation { get; }

            public string Directory { get; }

            public SaveManifestData Manifest { get; }
        }

        private sealed class Resolution
        {
            private Resolution(SaveLoadStatus status, long generation, string directory, SaveManifestData manifest, bool recovered, string error)
            {
                Status = status;
                Generation = generation;
                Directory = directory;
                Manifest = manifest;
                Recovered = recovered;
                Error = error;
            }

            public SaveLoadStatus Status { get; }

            public long Generation { get; }

            public string Directory { get; }

            public SaveManifestData Manifest { get; }

            public bool Recovered { get; }

            public string Error { get; }

            public static Resolution Found(CommittedGeneration committed, bool recovered) =>
                new Resolution(SaveLoadStatus.Loaded, committed.Generation, committed.Directory, committed.Manifest, recovered, null);

            public static Resolution Failed(SaveLoadStatus status, long generation, bool recovered, string error) =>
                new Resolution(status, generation, null, null, recovered, error);
        }

        private sealed class GenerationException : Exception
        {
            public GenerationException(SaveLoadStatus status, string message)
                : base(message)
            {
                Status = status;
            }

            public SaveLoadStatus Status { get; }
        }
    }
}
