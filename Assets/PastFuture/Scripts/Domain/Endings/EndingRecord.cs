using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Endings
{
    /// <summary>
    /// The M4 test endings (ADR-607). Not GDD END_001~012: those keep their ids and conditions (Handover 1절, 16-14);
    /// the one that can happen so far is in <see cref="FormalEndings"/>. Every test ending id starts with <see cref="Prefix"/>.
    /// </summary>
    public static class TestEndings
    {
        public const string Prefix = "TestEnding.";

        /// <summary>The protagonist died in the test accident itself. Another death never records it (cf. END_T002).</summary>
        public const string AccidentDeath = "TestEnding.AccidentDeath";

        /// <summary>The test accident's time passed with the protagonist alive and the accident not carried out.</summary>
        public const string SurvivedAccident = "TestEnding.SurvivedAccident";

        public static bool IsKnown(string id) => id == AccidentDeath || id == SurvivedAccident;

        /// <summary>Korean display name for views. Shows only the outcome the player actually had.</summary>
        public static string DisplayName(string id) =>
            id == AccidentDeath ? "테스트 사고로 사망" : id == SurvivedAccident ? "테스트 사고 시각을 살아서 넘김" : id;
    }

    /// <summary>The formal endings that can be recorded so far (GDD 12.2, ADR-649).</summary>
    public static class FormalEndings
    {
        /// <summary>END_001: the protagonist died in the planned accident itself. Another death never records it (END_T002).</summary>
        public const string PredestinedDeath = "END_001";

        /// <summary>GDD id of the planned accident, the only cause of <see cref="PredestinedDeath"/>.</summary>
        public const string AccidentEvent = "EVT_010";
    }

    /// <summary>Every ending a loop can record: test endings (ADR-607) and formal ones (ADR-649).</summary>
    public static class EndingCatalog
    {
        public static bool IsKnown(string id) => TestEndings.IsKnown(id) || id == FormalEndings.PredestinedDeath;

        /// <summary>The ending is the protagonist's death by its cause.</summary>
        public static bool IsAccidentDeath(string id) => id == TestEndings.AccidentDeath || id == FormalEndings.PredestinedDeath;

        /// <summary>Korean display name for views.</summary>
        public static string DisplayName(string id) => id == FormalEndings.PredestinedDeath ? "예정된 죽음" : TestEndings.DisplayName(id);
    }

    /// <summary>
    /// One meaningful outcome of a loop (Handover 1절 "엔딩은 의미 있는 결과 기록", 16-14 EndingRecord subset, ADR-607):
    /// which ending, in which loop, when, for whom and what caused it. A record never ends the loop by itself. Immutable.
    /// </summary>
    public sealed class EndingRecord : IEquatable<EndingRecord>
    {
        public EndingRecord(string id, LoopId loop, GameTime time, EntityId actor, CauseRef cause)
        {
            if (!EndingCatalog.IsKnown(id)) throw new ArgumentException($"Unknown ending {id}.", nameof(id));
            if (!loop.IsValid) throw new ArgumentException("An ending belongs to a loop.", nameof(loop));
            if (!actor.IsValid) throw new ArgumentException("An ending needs its actor.", nameof(actor));
            Id = id;
            Loop = loop;
            Time = time;
            Actor = actor;
            Cause = cause;
        }

        public string Id { get; }
        public LoopId Loop { get; }
        public GameTime Time { get; }
        public EntityId Actor { get; }

        /// <summary>The scheduled event whose evaluation or effect recorded it.</summary>
        public CauseRef Cause { get; }

        public bool Equals(EndingRecord other) =>
            other != null && Id == other.Id && Loop == other.Loop && Time == other.Time && Actor == other.Actor && Cause.Equals(other.Cause);

        public override bool Equals(object obj) => Equals(obj as EndingRecord);
        public override int GetHashCode() => HashCode.Combine(Id, Loop, Time, Actor, Cause);
        public override string ToString() => $"{Id} {Loop} @{Time} {Actor} ({Cause})";
    }

    /// <summary>The endings recorded in this loop, in commit order (ADR-607). Changes only through <see cref="EndingOperations"/>.</summary>
    public sealed class EndingStore
    {
        private readonly List<EndingRecord> _records = new List<EndingRecord>();
        internal EndingStore() { }

        public IReadOnlyList<EndingRecord> Records => _records.AsReadOnly();

        public bool Has(string id)
        {
            foreach (var record in _records) if (record.Id == id) return true;
            return false;
        }

        internal void Add(EndingRecord record) => _records.Add(record);
        internal void RemoveLast() => _records.RemoveAt(_records.Count - 1);
    }

    /// <summary>Change-set operations of ending records (ADR-607). One record per ending id per loop.</summary>
    public static class EndingOperations
    {
        public static WorldOperation Record(string id, EntityId actor, CauseRef cause) => new RecordOperation(id, actor, cause);

        private sealed class RecordOperation : WorldOperation
        {
            private readonly string _id;
            private readonly EntityId _actor;
            private readonly CauseRef _cause;

            public RecordOperation(string id, EntityId actor, CauseRef cause)
            {
                _id = id;
                _actor = actor;
                _cause = cause;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!EndingCatalog.IsKnown(_id) || _actor != world.LoopState.Protagonist) return WorldRuleViolation.InvalidEnding;
                var store = world.Endings;
                if (store.Has(_id)) return WorldRuleViolation.EndingAlreadyRecorded;
                store.Add(new EndingRecord(_id, world.Loop, context.Time, _actor, _cause));
                context.RecordUndo(store.RemoveLast);
                context.Emit(WorldEventType.EndingRecorded, _actor);
                return WorldRuleViolation.None;
            }
        }
    }
}
