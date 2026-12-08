using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// Payload of a Command that starts telekinetic control (ADR-583). The actor is the envelope's. Carries what the adapter
    /// observed: the target view's binding and the measured distance, both re-checked when the Command runs.
    /// </summary>
    public sealed class BeginTelekinesisCommand : ICommandPayload, IEquatable<BeginTelekinesisCommand>
    {
        public const string TypeName = "Ability.Telekinesis.Begin";

        public BeginTelekinesisCommand(EntityBinding targetBinding, float observedDistance, WorldPosition? observedActorPosition = null)
        {
            TargetBinding = targetBinding;
            ObservedDistance = observedDistance;
            ObservedActorPosition = observedActorPosition;
        }

        public string CommandType => TypeName;

        public EntityBinding TargetBinding { get; }

        public float ObservedDistance { get; }

        public EntityId Target => TargetBinding.EntityId;

        /// <summary>Where the adapter saw the actor (feet) when it asked; lets witnesses see who stood there (ADR-600).</summary>
        public WorldPosition? ObservedActorPosition { get; }

        public bool Equals(BeginTelekinesisCommand other) =>
            other != null && TargetBinding.Equals(other.TargetBinding) && ObservedDistance.Equals(other.ObservedDistance)
            && Nullable.Equals(ObservedActorPosition, other.ObservedActorPosition);

        public override bool Equals(object obj) => Equals(obj as BeginTelekinesisCommand);

        public override int GetHashCode() => (TargetBinding.GetHashCode() * 397) ^ ObservedDistance.GetHashCode();

        public override string ToString() => $"{TypeName} {TargetBinding} d={ObservedDistance:0.##}";
    }

    /// <summary>
    /// Payload of a Command that ends telekinetic control (ADR-583): the actor let go (Released) or the adapter saw the
    /// target beyond the range (OutOfRange). The actor is the envelope's.
    /// </summary>
    public sealed class EndTelekinesisCommand : ICommandPayload, IEquatable<EndTelekinesisCommand>
    {
        public const string TypeName = "Ability.Telekinesis.End";

        public EndTelekinesisCommand(long activationId, AbilityActivationEndReason reason)
        {
            ActivationId = activationId;
            Reason = reason;
        }

        public string CommandType => TypeName;

        public long ActivationId { get; }

        public AbilityActivationEndReason Reason { get; }

        public bool Equals(EndTelekinesisCommand other) => other != null && ActivationId == other.ActivationId && Reason == other.Reason;

        public override bool Equals(object obj) => Equals(obj as EndTelekinesisCommand);

        public override int GetHashCode() => (ActivationId.GetHashCode() * 397) ^ (int)Reason;

        public override string ToString() => $"{TypeName} {ActivationId} {Reason}";
    }
}
