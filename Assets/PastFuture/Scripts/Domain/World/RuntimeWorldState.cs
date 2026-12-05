using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// The actual current world of one loop (Handover 16-2 RuntimeWorldState, ADR-577). Holds the metadata
    /// (SessionId, LoopId, WorldRevision) and the logical stores implemented so far: <see cref="Entities"/>,
    /// <see cref="Items"/>, the <see cref="Ids"/> allocator and the <see cref="Schedule"/> of events (ADR-580). Everyone may read the stores; the only way to
    /// change them is <see cref="Commit"/>, which applies a <see cref="WorldChangeSet"/> atomically:
    /// check loop, expected revision and game time → apply operations in order → on any refusal or exception undo all
    /// of them → if something changed, increase the revision once, assign a transaction ID and seal the events.
    /// Refused, read-only and no-effect calls do not increase the revision.
    /// In the running game the Application SimulationCoordinator is the single caller (Single Writer, ADR-578).
    /// The game clock is not part of the revision: time passing is not a world change. Not thread-safe; main
    /// thread only. ContentVersion and the remaining stores of 16-2 are added when they exist.
    /// </summary>
    public sealed class RuntimeWorldState
    {
        private bool _committing;
        private long _lastEventSequence;

        public RuntimeWorldState(SessionId session, LoopId loop)
        {
            if (!session.IsValid)
            {
                throw new ArgumentException("Session must be valid.", nameof(session));
            }

            if (!loop.IsValid)
            {
                throw new ArgumentException("Loop must be valid.", nameof(loop));
            }

            Session = session;
            Loop = loop;
            Entities = new EntityRegistry();
            Items = new ItemPlacementStore();
            Ids = new IdAllocator();
            Schedule = new EventScheduleStore();
        }

        public SessionId Session { get; }

        public LoopId Loop { get; }

        /// <summary>Increases by one per committed change set. Starts at 0.</summary>
        public long Revision { get; private set; }

        /// <summary>ID of the last committed transaction, 0 before the first.</summary>
        public long LastTransactionId { get; private set; }

        /// <summary>Game time of the last committed transaction; Day 1 07:00 before the first.</summary>
        public GameTime LastCommitTime { get; private set; }

        public EntityRegistry Entities { get; }

        public ItemPlacementStore Items { get; }

        public IdAllocator Ids { get; }

        /// <summary>Scheduled events of this loop (ADR-580).</summary>
        public EventScheduleStore Schedule { get; }

        /// <summary>Sequence number of the last committed world event, 0 before the first.</summary>
        public long LastEventSequence => _lastEventSequence;

        /// <summary>Starts a change plan against the current revision, happening at <paramref name="time"/>.</summary>
        public WorldChangeSetBuilder BeginChange(GameTime time) => new WorldChangeSetBuilder(Loop, Revision, time, Ids.NextValue);

        public WorldCommitResult Commit(WorldChangeSet changeSet)
        {
            if (changeSet == null)
            {
                throw new ArgumentNullException(nameof(changeSet));
            }

            if (_committing)
            {
                // 16-1: no recursive state changes from inside a change.
                throw new InvalidOperationException("Commit called while another commit is being applied.");
            }

            if (changeSet.Loop != Loop)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.WrongLoop, Revision);
            }

            if (changeSet.ExpectedRevision.HasValue && changeSet.ExpectedRevision.Value != Revision)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.RevisionConflict, Revision);
            }

            if (changeSet.Time < LastCommitTime)
            {
                return WorldCommitResult.Refused(WorldCommitStatus.TimeBehindWorld, Revision);
            }

            var context = new WorldOperationContext(changeSet.Time);
            _committing = true;
            try
            {
                var operations = changeSet.Operations;
                for (var i = 0; i < operations.Count; i++)
                {
                    WorldRuleViolation violation;
                    try
                    {
                        violation = operations[i].Apply(this, context);
                    }
                    catch
                    {
                        context.UndoAll();
                        throw;
                    }

                    if (violation != WorldRuleViolation.None)
                    {
                        context.UndoAll();
                        return WorldCommitResult.RejectedAt(i, violation, Revision);
                    }
                }

                if (!context.Changed)
                {
                    return WorldCommitResult.Unchanged(Revision);
                }

                Revision++;
                LastTransactionId++;
                LastCommitTime = changeSet.Time;
                var events = context.SealEvents(LastTransactionId, Revision, changeSet.Time, changeSet.Command, ref _lastEventSequence);
                return WorldCommitResult.Committed(LastTransactionId, Revision, events);
            }
            finally
            {
                _committing = false;
            }
        }

        public override string ToString() => $"World {Session}/{Loop} r{Revision}";
    }
}
