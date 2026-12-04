using PastFuture.Application.Entities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Physics
{
    public enum PhysicsObservationType
    {
        /// <summary>A contact episode between the source and a target started.</summary>
        ContactBegan = 1,

        /// <summary>The contact episode ended.</summary>
        ContactEnded = 2,

        /// <summary>The source stopped moving after it had been moving (or at its first settle).</summary>
        CameToRest = 3,
    }

    /// <summary>
    /// What the physics adapter saw (Handover 16-17 <c>PhysicsObservation</c>, M1 subset; ADR-502 title, ADR-575).
    /// Kept: Source/Target (as binding tokens, so generations can be checked), StepIndex, Type, Position,
    /// relative speed (RelativeMotion reduced to its magnitude). Not yet: Id (assigned on acceptance),
    /// Loop/ExecutionGeneration and ObservedGameTime (M2 Loop and GameClock), Causes (M3 Causality).
    /// An observation is a report, not a decision: the processor validates it before anything changes.
    /// </summary>
    public readonly struct PhysicsObservation
    {
        public PhysicsObservation(
            PhysicsObservationType type,
            EntityBinding source,
            EntityBinding target,
            long targetObjectKey,
            long stepIndex,
            WorldPosition position,
            float relativeSpeed)
        {
            Type = type;
            Source = source;
            Target = target;
            TargetObjectKey = targetObjectKey;
            StepIndex = stepIndex;
            Position = position;
            RelativeSpeed = relativeSpeed;
        }

        public PhysicsObservationType Type { get; }

        /// <summary>Binding of the entity that reported.</summary>
        public EntityBinding Source { get; }

        /// <summary>Binding of the other entity, or <c>default</c> when the other side is not an entity (floor, wall).</summary>
        public EntityBinding Target { get; }

        /// <summary>Presentation-side key of a non-entity target (e.g. collider instance), 0 for entities or rest.</summary>
        public long TargetObjectKey { get; }

        /// <summary>Fixed physics step in which the adapter saw it.</summary>
        public long StepIndex { get; }

        public WorldPosition Position { get; }

        public float RelativeSpeed { get; }

        public EntityId SourceEntity => Source.EntityId;

        public override string ToString() =>
            $"{Type} {Source} -> {(Target.IsNone ? $"object#{TargetObjectKey}" : Target.ToString())} step {StepIndex} at {Position} v={RelativeSpeed:0.##}";
    }

    public enum PhysicsObservationStatus
    {
        Accepted = 0,

        /// <summary>The source or target binding is not current (old scene, destroyed or duplicate view).</summary>
        StaleBinding = 1,

        /// <summary>ContactBegan for an episode that is already open (ADR-503 title: no duplicate contact episodes).</summary>
        DuplicateEpisode = 2,

        /// <summary>ContactEnded without an open episode.</summary>
        NoOpenEpisode = 3,

        /// <summary>The Domain refused the result (e.g. rest reported for an item that is now held).</summary>
        RuleRejected = 4,

        Malformed = 5,
    }
}
