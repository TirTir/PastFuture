using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
namespace PastFuture.Domain.Health
{
    public sealed class InjuryRecovery
    {
        internal InjuryRecovery(EntityId actor,EntityId hazard,GameTime time){Actor=actor;Hazard=hazard;Time=time;}
        public EntityId Actor { get; }
        public EntityId Hazard { get; }
        public GameTime Time { get; }
    }
}
