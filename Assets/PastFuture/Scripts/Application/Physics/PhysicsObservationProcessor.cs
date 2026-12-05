using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.World;

namespace PastFuture.Application.Physics
{
    /// <summary>
    /// Validates and applies physics observations (Handover 16-17: actual collision → observation → Domain;
    /// ADR-502/503 titles, ADR-575). For every observation: both bindings must be current. Contacts are
    /// grouped into episodes per (source, target) so repeated callbacks within one episode are dropped;
    /// the damage rules that will consume episodes come later and stay separate. A rest observation for an
    /// item lying in the world becomes a PhysicsAdapter Command (<see cref="RecordItemRestCommand"/>, ADR-579): the
    /// SimulationCoordinator runs it in phase 1 of the next boundary, where the binding and the placement are checked
    /// again before the resting position is committed. A rest reported for a held item is refused at once.
    /// Accepted observations get an increasing Id and are kept in a bounded log for debugging. Accepting an
    /// observation is not the world change; the Command's receipt says whether the change was made. Registers its
    /// handler with the coordinator when constructed. Main thread only.
    /// </summary>
    public sealed class PhysicsObservationProcessor : IPhysicsObservationSink
    {
        public const int DefaultLogCapacity = 256;

        private readonly SimulationCoordinator _simulation;
        private readonly IEntityPresentationRegistry _presentations;
        private readonly HashSet<EpisodeKey> _openEpisodes = new HashSet<EpisodeKey>();
        private readonly Queue<AcceptedPhysicsObservation> _log = new Queue<AcceptedPhysicsObservation>();
        private readonly int _logCapacity;
        private long _lastId;

        public PhysicsObservationProcessor(SimulationCoordinator simulation, IEntityPresentationRegistry presentations, int logCapacity = DefaultLogCapacity)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _presentations = presentations ?? throw new ArgumentNullException(nameof(presentations));
            if (logCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(logCapacity), logCapacity, "Capacity must be positive.");
            }

            _logCapacity = logCapacity;
            _simulation.RegisterHandler(RecordItemRestCommand.TypeName, new RecordRestHandler(this));
        }

        public int OpenEpisodeCount => _openEpisodes.Count;

        /// <summary>Most recent accepted observations, oldest first, at most the log capacity.</summary>
        public IReadOnlyCollection<AcceptedPhysicsObservation> RecentAccepted => _log;

        public long AcceptedCount => _lastId;

        /// <summary>Command of the last rest observation that was queued, for debugging and tests.</summary>
        public CommandId LastRestCommand { get; private set; }

        public PhysicsObservationStatus Submit(PhysicsObservation observation)
        {
            if (observation.Source.IsNone || !Enum.IsDefined(typeof(PhysicsObservationType), observation.Type))
            {
                return PhysicsObservationStatus.Malformed;
            }

            if (!_presentations.IsCurrent(observation.Source)
                || (!observation.Target.IsNone && !_presentations.IsCurrent(observation.Target)))
            {
                return PhysicsObservationStatus.StaleBinding;
            }

            PruneStaleEpisodes();
            var status = Apply(observation);
            if (status == PhysicsObservationStatus.Accepted)
            {
                Record(observation);
            }

            return status;
        }

        /// <summary>
        /// Drops episodes whose source or target binding is no longer current. A view that is destroyed
        /// mid-contact (scene reload) never reports ContactEnded; its episode must not block the new view.
        /// </summary>
        public int PruneStaleEpisodes()
        {
            if (_openEpisodes.Count == 0)
            {
                return 0;
            }

            return _openEpisodes.RemoveWhere(key =>
                !_presentations.IsCurrent(key.Source) || (!key.Target.IsNone && !_presentations.IsCurrent(key.Target)));
        }

        private PhysicsObservationStatus Apply(PhysicsObservation observation)
        {
            switch (observation.Type)
            {
                case PhysicsObservationType.ContactBegan:
                    return _openEpisodes.Add(EpisodeKey.From(observation))
                        ? PhysicsObservationStatus.Accepted
                        : PhysicsObservationStatus.DuplicateEpisode;

                case PhysicsObservationType.ContactEnded:
                    return _openEpisodes.Remove(EpisodeKey.From(observation))
                        ? PhysicsObservationStatus.Accepted
                        : PhysicsObservationStatus.NoOpenEpisode;

                case PhysicsObservationType.CameToRest:
                    if (!_simulation.World.Items.TryGetPlacement(observation.SourceEntity, out var placement))
                    {
                        // Only items have a Domain resting position so far; other sources are just logged.
                        return PhysicsObservationStatus.Accepted;
                    }

                    if (placement.Kind != ItemPlacementKind.InWorld)
                    {
                        // A held item cannot lie anywhere; the observation describes a state that no longer exists.
                        return PhysicsObservationStatus.RuleRejected;
                    }

                    var submission = _simulation.Submit(
                        CommandSource.PhysicsAdapter,
                        EntityId.None,
                        new RecordItemRestCommand(observation.Source, observation.Position, observation.StepIndex));
                    if (!submission.IsAccepted)
                    {
                        return PhysicsObservationStatus.Malformed;
                    }

                    LastRestCommand = submission.Id;
                    return PhysicsObservationStatus.Accepted;

                default:
                    return PhysicsObservationStatus.Malformed;
            }
        }

        private void Record(PhysicsObservation observation)
        {
            _log.Enqueue(new AcceptedPhysicsObservation(++_lastId, observation));
            while (_log.Count > _logCapacity)
            {
                _log.Dequeue();
            }
        }

        /// <summary>Re-checks the binding at processing time, then records the resting position (NoChange if the same).</summary>
        private sealed class RecordRestHandler : ICommandHandler
        {
            private readonly PhysicsObservationProcessor _processor;

            public RecordRestHandler(PhysicsObservationProcessor processor) => _processor = processor;

            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is RecordItemRestCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (!_processor._presentations.IsCurrent(command.Source))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
                }

                var change = context.BeginChange().Add(ItemOperations.RecordResting(command.Source.EntityId, command.Position)).Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        /// <summary>Episode identity: both bindings including their generations, so a rebind starts fresh.</summary>
        private readonly struct EpisodeKey : IEquatable<EpisodeKey>
        {
            private EpisodeKey(EntityBinding source, EntityBinding target, long targetObjectKey)
            {
                Source = source;
                Target = target;
                TargetObjectKey = targetObjectKey;
            }

            public EntityBinding Source { get; }

            public EntityBinding Target { get; }

            public long TargetObjectKey { get; }

            public static EpisodeKey From(PhysicsObservation observation) =>
                new EpisodeKey(observation.Source, observation.Target, observation.Target.IsNone ? observation.TargetObjectKey : 0);

            public bool Equals(EpisodeKey other) =>
                Source.Equals(other.Source) && Target.Equals(other.Target) && TargetObjectKey == other.TargetObjectKey;

            public override bool Equals(object obj) => obj is EpisodeKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = Source.GetHashCode();
                    hash = (hash * 397) ^ Target.GetHashCode();
                    return (hash * 397) ^ TargetObjectKey.GetHashCode();
                }
            }
        }
    }
}
