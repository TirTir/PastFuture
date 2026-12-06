using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;

namespace PastFuture.Domain.Abilities
{
    /// <summary>
    /// Uses of the loop's ability (Handover 16-9 AbilityRuntimeState ActiveEffectRefs/UseHistory/UsageCounters, 16-2
    /// Ability store; ADR-583): the active activations, the most recent ended ones (at most <see cref="HistoryLimit"/>,
    /// 16-17 "로그 무제한 증가 금지"), the next activation id and how many times each actor has used each ability. The use
    /// count is separate from the initial effect of the choice (16-9 "초기 선택 효과와 자발적 사용 카운트 분리"). Part of
    /// <see cref="World.RuntimeWorldState"/>; read here, changed only through <see cref="TelekinesisOperations"/>. Small
    /// immutable snapshots: an operation replaces the snapshot and undo restores the previous one. Not thread-safe.
    /// </summary>
    public sealed class AbilityActivationStore
    {
        /// <summary>Ended activations kept for inspection and tests. Not a game rule.</summary>
        public const int HistoryLimit = 32;

        private State _state = State.Empty;

        internal AbilityActivationStore()
        {
        }

        /// <summary>The id the next activation will get.</summary>
        public long NextActivationId => _state.NextId;

        public IReadOnlyList<AbilityActivation> Active => _state.Active;

        /// <summary>Ended activations, oldest first, at most <see cref="HistoryLimit"/>.</summary>
        public IReadOnlyList<AbilityActivation> RecentlyEnded => _state.Ended;

        public bool TryGetActive(long id, out AbilityActivation activation)
        {
            foreach (var candidate in _state.Active)
            {
                if (candidate.Id == id)
                {
                    activation = candidate;
                    return true;
                }
            }

            activation = null;
            return false;
        }

        /// <summary>The active activation that controls <paramref name="target"/>, if any.</summary>
        public bool TryGetActiveOnTarget(EntityId target, out AbilityActivation activation)
        {
            foreach (var candidate in _state.Active)
            {
                if (candidate.Target == target)
                {
                    activation = candidate;
                    return true;
                }
            }

            activation = null;
            return false;
        }

        /// <summary>The actor's active activations, by id.</summary>
        public IReadOnlyList<AbilityActivation> GetActiveBy(EntityId actor)
        {
            var result = new List<AbilityActivation>();
            foreach (var candidate in _state.Active)
            {
                if (candidate.Actor == actor)
                {
                    result.Add(candidate);
                }
            }

            return result;
        }

        /// <summary>How many activations of <paramref name="ability"/> the actor has started in this loop.</summary>
        public long GetUseCount(EntityId actor, AbilityId ability)
        {
            foreach (var usage in _state.Usage)
            {
                if (usage.Actor == actor && usage.Ability == ability)
                {
                    return usage.Count;
                }
            }

            return 0;
        }

        /// <summary>The ended activation with that id, while it is still in the history.</summary>
        public bool TryGetEnded(long id, out AbilityActivation activation)
        {
            foreach (var candidate in _state.Ended)
            {
                if (candidate.Id == id)
                {
                    activation = candidate;
                    return true;
                }
            }

            activation = null;
            return false;
        }

        internal State Current => _state;

        internal void Set(State state) => _state = state ?? throw new ArgumentNullException(nameof(state));

        internal readonly struct Usage
        {
            internal Usage(EntityId actor, AbilityId ability, long count)
            {
                Actor = actor;
                Ability = ability;
                Count = count;
            }

            internal EntityId Actor { get; }

            internal AbilityId Ability { get; }

            internal long Count { get; }
        }

        internal sealed class State
        {
            internal static readonly State Empty = new State(1, Array.Empty<AbilityActivation>(), Array.Empty<AbilityActivation>(), Array.Empty<Usage>());

            /// <summary>A saved state as it was (restore only, ADR-588).</summary>
            internal static State Restored(long nextId, AbilityActivation[] active, AbilityActivation[] ended, Usage[] usage) =>
                new State(nextId, active, ended, usage);

            private State(long nextId, AbilityActivation[] active, AbilityActivation[] ended, Usage[] usage)
            {
                NextId = nextId;
                Active = active;
                Ended = ended;
                Usage = usage;
            }

            internal long NextId { get; }

            internal AbilityActivation[] Active { get; }

            internal AbilityActivation[] Ended { get; }

            internal Usage[] Usage { get; }

            internal State Started(AbilityActivation activation)
            {
                var active = new AbilityActivation[Active.Length + 1];
                Array.Copy(Active, active, Active.Length);
                active[Active.Length] = activation;

                var usage = new List<Usage>(Usage);
                var found = false;
                for (var i = 0; i < usage.Count; i++)
                {
                    if (usage[i].Actor == activation.Actor && usage[i].Ability == activation.Ability)
                    {
                        usage[i] = new Usage(activation.Actor, activation.Ability, usage[i].Count + 1);
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    usage.Add(new Usage(activation.Actor, activation.Ability, 1));
                }

                return new State(activation.Id + 1, active, Ended, usage.ToArray());
            }

            internal State Finished(AbilityActivation ended)
            {
                var active = new List<AbilityActivation>(Active.Length);
                foreach (var candidate in Active)
                {
                    if (candidate.Id != ended.Id)
                    {
                        active.Add(candidate);
                    }
                }

                var history = new List<AbilityActivation>(Ended) { ended };
                if (history.Count > HistoryLimit)
                {
                    history.RemoveRange(0, history.Count - HistoryLimit);
                }

                return new State(NextId, active.ToArray(), history.ToArray(), Usage);
            }
        }
    }
}
