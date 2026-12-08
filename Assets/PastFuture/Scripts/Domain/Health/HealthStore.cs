using System.Collections.Generic;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Health
{
    /// <summary>
    /// Health of the loop's actors (Handover 16-2 Actor/Health, 16-8; ADR-585 minimal subset). Sparse: an actor is alive
    /// unless a death was confirmed for it. Disabling contact injuries are separate records (ADR-596); treatment and unconsciousness are not modelled.
    /// Read here; changed only through <see cref="HealthOperations"/> in a committed change set.
    /// </summary>
    public sealed class HealthStore
    {
        private readonly SortedDictionary<(long,long), InjuryRecovery> _recoveries = new SortedDictionary<(long,long), InjuryRecovery>();

        private readonly SortedDictionary<(long,long), InjuryRecord> _injuries = new SortedDictionary<(long,long), InjuryRecord>();

        private readonly SortedDictionary<long, DeathRecord> _deaths = new SortedDictionary<long, DeathRecord>();

        internal HealthStore()
        {
        }

        public int DeathCount => _deaths.Count;

        public bool IsDead(EntityId actor) => _deaths.ContainsKey(actor.Value);

        public bool TryGetDeath(EntityId actor, out DeathRecord death) => _deaths.TryGetValue(actor.Value, out death);

        /// <summary>Confirmed deaths in entity order.</summary>
        public IReadOnlyList<DeathRecord> GetDeaths() => new List<DeathRecord>(_deaths.Values);

        public int InjuryCount => _injuries.Count;
        public bool TryGetRecovery(EntityId actor,EntityId hazard,out InjuryRecovery recovery)=>_recoveries.TryGetValue((actor.Value,hazard.Value),out recovery);
        public IReadOnlyList<InjuryRecovery> GetRecoveries()=>new List<InjuryRecovery>(_recoveries.Values).AsReadOnly();
        internal void AddRecovery(InjuryRecovery recovery)=>_recoveries.Add((recovery.Actor.Value,recovery.Hazard.Value),recovery);
        internal void RemoveRecovery(InjuryRecovery recovery)=>_recoveries.Remove((recovery.Actor.Value,recovery.Hazard.Value));
        public bool IsIncapacitated(EntityId actor)
        {
            foreach (var injury in _injuries.Values) if (injury.Actor == actor && !TryGetRecovery(actor,injury.Hazard,out _)) return true;
            return false;
        }
        public bool TryGetInjury(EntityId actor, EntityId hazard, out InjuryRecord injury) => _injuries.TryGetValue((actor.Value,hazard.Value),out injury);
        public IReadOnlyList<InjuryRecord> GetInjuries() => new List<InjuryRecord>(_injuries.Values).AsReadOnly();
        internal void AddInjury(InjuryRecord injury) => _injuries.Add((injury.Actor.Value,injury.Hazard.Value),injury);
        internal void RemoveInjury(InjuryRecord injury) => _injuries.Remove((injury.Actor.Value,injury.Hazard.Value));

        internal void Add(DeathRecord death) => _deaths.Add(death.Actor.Value, death);

        internal void Remove(EntityId actor) => _deaths.Remove(actor.Value);
    }
}
