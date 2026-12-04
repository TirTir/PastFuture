using System;
using PastFuture.Domain.Loops;

namespace PastFuture.Domain.Entities
{
    /// <summary>
    /// A reference to an entity as it existed in one loop (Handover 16-2 "(SessionId, LoopId, EntityId)",
    /// 16-15 LoopEntityRef). Records and archives keep these; they are never used to address the
    /// current actual entity, even when the numeric EntityId is the same.
    /// </summary>
    public readonly struct LoopEntityRef : IEquatable<LoopEntityRef>
    {
        public LoopEntityRef(SessionId session, LoopId loop, EntityId entity)
        {
            if (!session.IsValid || !loop.IsValid || !entity.IsValid)
            {
                throw new ArgumentException("Session, loop and entity must all be valid.");
            }

            Session = session;
            Loop = loop;
            Entity = entity;
        }

        public SessionId Session { get; }

        public LoopId Loop { get; }

        public EntityId Entity { get; }

        public bool Equals(LoopEntityRef other) => Session == other.Session && Loop == other.Loop && Entity == other.Entity;

        public override bool Equals(object obj) => obj is LoopEntityRef other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Session.GetHashCode();
                hash = (hash * 397) ^ Loop.GetHashCode();
                return (hash * 397) ^ Entity.GetHashCode();
            }
        }

        public override string ToString() => $"{Session}/{Loop}/{Entity}";
    }
}
