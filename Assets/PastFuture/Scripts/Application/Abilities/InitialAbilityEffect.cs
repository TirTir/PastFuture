using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// Plans the initial effect of one ability right after it is chosen (GDD 5.2, Handover 16-9 InitialEffectDefinition,
    /// 16-15 "실제 자유 행동 전에 초기 효과 및 필수 인과 처리"; ADR-582). Add effect operations to
    /// <see cref="InitialAbilityEffectContext.Change"/>; the service appends the completion and commits both together.
    /// If the world refuses the effect, only the completion is committed (EffectRejected). Effects stay within real
    /// space, information and physics links (16-9: no automatic global change). None exist yet; AB_009 comes in step 5.
    /// </summary>
    public interface IInitialAbilityEffectHandler
    {
        void Plan(InitialAbilityEffectContext context);
    }

    /// <summary>What an initial effect handler may use (ADR-582).</summary>
    public sealed class InitialAbilityEffectContext
    {
        internal InitialAbilityEffectContext(AbilityDefinition ability, RuntimeWorldState world, GameTime now, WorldChangeSetBuilder change)
        {
            Ability = ability;
            World = world;
            Now = now;
            Change = change;
        }

        public AbilityDefinition Ability { get; }

        /// <summary>The actor who chose (the protagonist).</summary>
        public EntityId Selector => World.Abilities.Selector;

        public RuntimeWorldState World { get; }

        public GameTime Now { get; }

        /// <summary>The effect's change: time and the selection Command as cause are attached. Only add operations.</summary>
        public WorldChangeSetBuilder Change { get; }
    }
}
