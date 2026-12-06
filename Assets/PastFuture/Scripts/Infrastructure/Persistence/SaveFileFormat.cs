using PastFuture.Domain.Persistence;

namespace PastFuture.Infrastructure.Persistence
{
    /// <summary>Names and versions of the save files (Handover 16-16 SaveHeader/SaveManifest, ADR-589).</summary>
    public static class SaveFileFormat
    {
        public const string Magic = "PastFuture.Save";

        /// <summary>Container format this build writes and the newest it reads (SAVE_T047).</summary>
        public const int FormatVersion = 1;

        public const string HeadFile = "HEAD";
        public const string GenerationsFolder = "Generations";
        public const string StagingFolder = "Staging";
        public const string ManifestFile = "manifest.json";
        public const string CommitRecordFile = "COMMIT";

        public const string SessionModule = "session";
        public const string SimulationModule = "simulation";
        public const string WorldModule = "world";

        public static string GenerationFolderName(long generation) => "GEN-" + generation.ToString("D10", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Manifest of one generation: what was saved, by whom it follows, and the hash of every file.</summary>
    public sealed class SaveManifestData
    {
        public string Magic { get; set; }

        public int FormatVersion { get; set; }

        public string Session { get; set; }

        public long Generation { get; set; }

        public long ParentGeneration { get; set; }

        public int Loop { get; set; }

        public long ExecutionGeneration { get; set; }

        public long WorldRevision { get; set; }

        public long GameTime { get; set; }

        public ContentVersionData Content { get; set; }

        public string Reason { get; set; }

        public string SavedAtUtc { get; set; }

        public SaveFileEntryData[] Files { get; set; }
    }

    public sealed class SaveFileEntryData
    {
        public string Path { get; set; }

        public string Module { get; set; }

        public int SchemaVersion { get; set; }

        public bool Required { get; set; }

        public long Length { get; set; }

        public string Sha256 { get; set; }
    }

    /// <summary>
    /// The commit record: written last into a complete generation (COMMIT) and, as the commit itself, into HEAD. It names
    /// the generation and the hash of its manifest, so a generation is only trusted with the manifest it was committed with.
    /// </summary>
    public sealed class SaveCommitRecordData
    {
        public string Magic { get; set; }

        public int FormatVersion { get; set; }

        public long Generation { get; set; }

        public long ParentGeneration { get; set; }

        public string ManifestSha256 { get; set; }
    }
}
