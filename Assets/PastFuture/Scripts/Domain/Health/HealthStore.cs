using System.Collections.Generic;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Health
{
    /// <summary>
    /// Health of the loop's actors (Handover 16-2 Actor/Health, 16-8; ADR-585 minimal subset). Sparse: an actor is alive
    /// unless a death was confirmed for it. Injury, unconsciousness and treatment are not modelled yet (no source values).
    /// Read here; changed only through <see cref="HealthOperations"/> in a committed change set.
    /// </summary>
    public sealed class HealthStore
    {
        private readonly SortedDictionary<long, DeathRecord> _deaths = new SortedDictionary<long, DeathRecord>();

        internal HealthStore()
        {
        }

        public int DeathCount => _deaths.Count;

        public bool IsDead(EntityId actor) => _deaths.ContainsKey(actor.Value);

        public bool TryGetDeath(EntityId actor, out DeathRecord death) => _deaths.TryGetValue(actor.Value, out death);

        /// <summary>Confirmed deaths in entity order.</summary>
        public IReadOnlyList<DeathRecord> GetDeaths() => new List<DeathRecord>(_deaths.Values);

        internal void Add(DeathRecord death) => _deaths.Add(death.Actor.Value, death);

        internal void Remove(EntityId actor) => _deaths.Remove(actor.Value);
    }
}
