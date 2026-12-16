using System.Collections.Generic;
using PastFuture.Application.Persistence;
using PastFuture.Domain.Persistence;

namespace PastFuture.Infrastructure.Persistence
{
    /// <summary>One file of a generation before it is written: its module, schema and bytes.</summary>
    public sealed class SaveModuleFile
    {
        public SaveModuleFile(string module, string path, int schemaVersion, byte[] bytes)
        {
            Module = module;
            Path = path;
            SchemaVersion = schemaVersion;
            Bytes = bytes;
        }

        public string Module { get; }

        public string Path { get; }

        public int SchemaVersion { get; }

        public byte[] Bytes { get; }
    }

    /// <summary>
    /// Splits a session snapshot into its module files and joins them again (Handover 16-16 SaveEnvelope: session,
    /// simulation, world; ADR-589). The session file holds the session without its loop, the simulation file the loop
    /// without its world. Each module carries its own schema version in the manifest.
    /// </summary>
    public static class SaveModules
    {
        public const string SessionPath = SaveFileFormat.SessionModule + ".json";
        public const string SimulationPath = SaveFileFormat.SimulationModule + ".json";
        public const string WorldPath = SaveFileFormat.WorldModule + ".json";

        /// <summary>The schema version this build writes and reads for <paramref name="module"/>, 0 if it is unknown.</summary>
        public static int SupportedSchema(string module)
        {
            switch (module)
            {
                case SaveFileFormat.SessionModule:
                    return SessionSnapshots.SchemaVersion;
                case SaveFileFormat.SimulationModule:
                    return SessionSnapshots.SimulationSchemaVersion;
                case SaveFileFormat.WorldModule:
                    return WorldSnapshot.SchemaVersion;
                default:
                    return 0;
            }
        }

        public static IReadOnlyList<SaveModuleFile> Split(SessionSnapshotData snapshot)
        {
            var loop = snapshot.ActiveLoop ?? throw new SaveFormatException("The snapshot has no active loop.");
            var world = loop.World ?? throw new SaveFormatException("The snapshot's loop has no world.");
            var session = new SessionSnapshotData
            {
                Session = snapshot.Session,
                Content = snapshot.Content,
                NextLoopSequence = snapshot.NextLoopSequence,
                NextTransitionId = snapshot.NextTransitionId,
                Archive = snapshot.Archive,
                PersistentKnowledge = snapshot.PersistentKnowledge,
                Journal = snapshot.Journal,
                PredictionNotes = snapshot.PredictionNotes,
                Endings = snapshot.Endings,
                PendingTransition = snapshot.PendingTransition,
                LastTransition = snapshot.LastTransition,
                ActiveLoop = null,
            };
            var simulation = new LoopSnapshotData
            {
                Loop = loop.Loop,
                ExecutionGeneration = loop.ExecutionGeneration,
                Clock = loop.Clock,
                ExecutionSequence = loop.ExecutionSequence,
                BoundaryCount = loop.BoundaryCount,
                LastIssuedCommandId = loop.LastIssuedCommandId,
                LastCommandSequence = loop.LastCommandSequence,
                World = null,
            };

            return new[]
            {
                new SaveModuleFile(SaveFileFormat.SessionModule, SessionPath, SupportedSchema(SaveFileFormat.SessionModule), SaveJson.ToBytes(session)),
                new SaveModuleFile(SaveFileFormat.SimulationModule, SimulationPath, SupportedSchema(SaveFileFormat.SimulationModule), SaveJson.ToBytes(simulation)),
                new SaveModuleFile(SaveFileFormat.WorldModule, WorldPath, SupportedSchema(SaveFileFormat.WorldModule), SaveJson.ToBytes(world)),
            };
        }

        /// <summary>The snapshot from checked module bytes, or a <see cref="SaveFormatException"/>.</summary>
        public static SessionSnapshotData Join(byte[] sessionBytes, byte[] simulationBytes, byte[] worldBytes)
        {
            var session = SaveJson.FromBytes<SessionSnapshotData>(sessionBytes);
            var simulation = SaveJson.FromBytes<LoopSnapshotData>(simulationBytes);
            var world = SaveJson.FromBytes<WorldSnapshotData>(worldBytes);
            if (session.ActiveLoop != null)
            {
                throw new SaveFormatException("The session module must not contain the loop.");
            }

            if (simulation.World != null)
            {
                throw new SaveFormatException("The simulation module must not contain the world.");
            }

            simulation.World = world;
            session.ActiveLoop = simulation;
            return session;
        }
    }
}
