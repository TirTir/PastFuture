using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Physics
{
    /// <summary>What the physics adapter is asked to do once (ADR-584). Stored values; never renumber.</summary>
    public enum PhysicalEffectKind
    {
        /// <summary>A short telekinetic lift: the item rises a little and falls back (AB_009 initial effect, GDD 5.2).</summary>
        TelekineticLift = 1,
    }

    public enum PhysicalEffectStatus
    {
        /// <summary>Approved by the Domain and waiting for the physics adapter.</summary>
        Requested = 1,

        /// <summary>The adapter applied it to the bound item; what happened next arrives as physics observations.</summary>
        Applied = 2,

        /// <summary>The adapter could not apply it (the item was no longer free to move). Nothing moved.</summary>
        TargetUnavailable = 3,
    }

    /// <summary>
    /// A one-time physical effect the Domain approved and the physics adapter carries out (Handover 16-17 "Domain 승인 →
    /// adapter 힘/제약 → 실제 충돌 → observation"; ADR-584). Keyed by an occurrence key so that it is requested once and,
    /// once completed, never applied again (a scene reload or a loaded save does not repeat it, 16-9). The force itself is
    /// the adapter's presentation of the kind; the Domain stores no physics numbers. Immutable.
    /// </summary>
    public sealed class PhysicalEffectRequest
    {
        internal PhysicalEffectRequest(
            long id,
            PhysicalEffectKind kind,
            EntityId target,
            string occurrenceKey,
            GameTime requestTime,
            PhysicalEffectStatus status,
            GameTime completedTime)
        {
            Id = id;
            Kind = kind;
            Target = target;
            OccurrenceKey = occurrenceKey;
            RequestTime = requestTime;
            Status = status;
            CompletedTime = completedTime;
        }

        /// <summary>Increasing per loop, from 1.</summary>
        public long Id { get; }

        public PhysicalEffectKind Kind { get; }

        public EntityId Target { get; }

        /// <summary>Unique in the loop; the same key is never requested twice.</summary>
        public string OccurrenceKey { get; }

        public GameTime RequestTime { get; }

        public PhysicalEffectStatus Status { get; }

        public bool IsPending => Status == PhysicalEffectStatus.Requested;

        /// <summary>Meaningful only when completed.</summary>
        public GameTime CompletedTime { get; }

        internal PhysicalEffectRequest Completed(PhysicalEffectStatus status, GameTime time) =>
            new PhysicalEffectRequest(Id, Kind, Target, OccurrenceKey, RequestTime, status, time);

        public override string ToString() => $"PhysicalEffect {Id} {Kind} {Target} [{OccurrenceKey}] {Status}";
    }
}
