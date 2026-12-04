using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// A change plan for the loop's world that commits completely or not at all (Handover 16-2 WorldChangeSet,
    /// ADR-577 subset). Kept: LoopId, ExpectedRevision, GameTime (ADR-578), operations; the TransactionId is assigned
    /// on commit and the domain events come from the operations. Not yet: CommandId and causes (Command pipeline,
    /// M2 step 3), per-store versions.
    /// </summary>
    public sealed class WorldChangeSet
    {
        private readonly WorldOperation[] _operations;

        /// <param name="expectedRevision">The revision the plan was made against, or null to skip the check.</param>
        /// <param name="time">The game time at which the change happens; not earlier than the world's last commit.</param>
        public WorldChangeSet(LoopId loop, long? expectedRevision, GameTime time, IEnumerable<WorldOperation> operations)
        {
            if (!loop.IsValid)
            {
                throw new ArgumentException("Loop must be valid.", nameof(loop));
            }

            if (operations == null)
            {
                throw new ArgumentNullException(nameof(operations));
            }

            var list = new List<WorldOperation>(operations);
            if (list.Contains(null))
            {
                throw new ArgumentException("Operations must not contain null.", nameof(operations));
            }

            Loop = loop;
            ExpectedRevision = expectedRevision;
            Time = time;
            _operations = list.ToArray();
        }

        public LoopId Loop { get; }

        public long? ExpectedRevision { get; }

        public GameTime Time { get; }

        public IReadOnlyList<WorldOperation> Operations => _operations;
    }

    /// <summary>
    /// Builds a <see cref="WorldChangeSet"/> against the world's current revision and reserves dynamic IDs.
    /// Reserved IDs become real only if the set commits: the builder puts an allocator step first, and the
    /// revision check refuses a set built before another commit. Get one from <see cref="RuntimeWorldState.BeginChange"/>
    /// (in the running game, from the SimulationCoordinator, which supplies its current time).
    /// </summary>
    public sealed class WorldChangeSetBuilder
    {
        private readonly List<WorldOperation> _operations = new List<WorldOperation>();
        private readonly LoopId _loop;
        private readonly long _revision;
        private readonly GameTime _time;
        private readonly long _allocatorStart;
        private long _allocatorNext;

        internal WorldChangeSetBuilder(LoopId loop, long revision, GameTime time, long allocatorNext)
        {
            _loop = loop;
            _revision = revision;
            _time = time;
            _allocatorStart = allocatorNext;
            _allocatorNext = allocatorNext;
        }

        public WorldChangeSetBuilder Add(WorldOperation operation)
        {
            _operations.Add(operation ?? throw new ArgumentNullException(nameof(operation)));
            return this;
        }

        /// <summary>Reserves the next dynamic ID of this loop for use in this change set.</summary>
        public EntityId AllocateDynamicId() => new EntityId(checked(_allocatorNext++));

        public WorldChangeSet Build()
        {
            var operations = new List<WorldOperation>(_operations.Count + 1);
            if (_allocatorNext != _allocatorStart)
            {
                operations.Add(EntityOperations.AdvanceAllocator(_allocatorStart, _allocatorNext));
            }

            operations.AddRange(_operations);
            return new WorldChangeSet(_loop, _revision, _time, operations);
        }
    }
}
