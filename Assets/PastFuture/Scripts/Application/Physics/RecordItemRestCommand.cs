using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Physics
{
    /// <summary>
    /// Payload of a PhysicsAdapter Command that records where an item came to rest (ADR-575, ADR-579). Submitted by
    /// the <see cref="PhysicsObservationProcessor"/> after it accepted the observation; processed in phase 1.
    /// </summary>
    public sealed class RecordItemRestCommand : ICommandPayload, IEquatable<RecordItemRestCommand>
    {
        public const string TypeName = "Physics.ItemCameToRest";

        public RecordItemRestCommand(EntityBinding source, WorldPosition position, long stepIndex)
        {
            Source = source;
            Position = position;
            StepIndex = stepIndex;
        }

        public string CommandType => TypeName;

        /// <summary>Binding of the item view that reported; re-checked when processed.</summary>
        public EntityBinding Source { get; }

        public WorldPosition Position { get; }

        /// <summary>Fixed physics step of the observation; keeps two reports of the same spot distinct requests.</summary>
        public long StepIndex { get; }

        public bool Equals(RecordItemRestCommand other) =>
            other != null && Source.Equals(other.Source) && Position.Equals(other.Position) && StepIndex == other.StepIndex;

        public override bool Equals(object obj) => Equals(obj as RecordItemRestCommand);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Source.GetHashCode();
                hash = (hash * 397) ^ Position.GetHashCode();
                return (hash * 397) ^ StepIndex.GetHashCode();
            }
        }

        public override string ToString() => $"{TypeName} {Source} at {Position} step {StepIndex}";
    }
}
