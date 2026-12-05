using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// One step of a <see cref="WorldChangeSet"/> (Handover 16-2 "operations"). Created through the owning
    /// store's factory (<see cref="EntityOperations"/>, <see cref="Items.ItemOperations"/>) and applied only by
    /// <see cref="RuntimeWorldState.Commit"/>.
    /// Contract for implementations: validate against the current state (which includes the earlier
    /// operations of the same set) and return a violation without touching anything, or mutate and record
    /// an undo for every mutation through <see cref="WorldOperationContext.RecordUndo"/>. An operation that
    /// finds nothing to change records nothing and is a no-op.
    /// </summary>
    public abstract class WorldOperation
    {
        internal WorldOperation()
        {
        }

        internal abstract WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context);
    }

    /// <summary>Undo log and pending events of one commit. Only <see cref="RuntimeWorldState"/> creates it.</summary>
    public sealed class WorldOperationContext
    {
        private readonly List<Action> _undo = new List<Action>();
        private readonly List<(WorldEventType Type, EntityId Subject, EntityId Related)> _events =
            new List<(WorldEventType, EntityId, EntityId)>();

        internal WorldOperationContext(GameTime time)
        {
            Time = time;
        }

        /// <summary>Game time of the change set being applied.</summary>
        internal GameTime Time { get; }

        /// <summary>True once any operation actually changed state.</summary>
        internal bool Changed => _undo.Count > 0;

        internal int PendingEventCount => _events.Count;

        internal void RecordUndo(Action undo) => _undo.Add(undo ?? throw new ArgumentNullException(nameof(undo)));

        internal void Emit(WorldEventType type, EntityId subject, EntityId related = default) => _events.Add((type, subject, related));

        /// <summary>Reverts every recorded mutation, newest first.</summary>
        internal void UndoAll()
        {
            for (var i = _undo.Count - 1; i >= 0; i--)
            {
                _undo[i]();
            }

            _undo.Clear();
            _events.Clear();
        }

        internal WorldEvent[] SealEvents(long transactionId, long revision, GameTime time, CommandId command, ref long lastSequence)
        {
            var sealedEvents = new WorldEvent[_events.Count];
            for (var i = 0; i < _events.Count; i++)
            {
                var pending = _events[i];
                sealedEvents[i] = new WorldEvent(++lastSequence, transactionId, revision, time, command, pending.Type, pending.Subject, pending.Related);
            }

            return sealedEvents;
        }
    }
}
