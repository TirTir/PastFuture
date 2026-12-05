using System;
using System.Collections.Generic;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.World
{
    /// <summary>
    /// A change plan for the loop's world that commits completely or not at all (Handover 16-2 WorldChangeSet,
    /// ADR-577 subset). Kept: LoopId, ExpectedRevision, GameTime (ADR-578), the CommandId that asked for the change and
    /// its causes (ADR-579), operations; the TransactionId is assigned on commit and the domain events come from the
    /// operations. Not yet: per-store versions.
    /// </summary>
    public sealed class WorldChangeSet
    {
        private readonly WorldOperation[] _operations;
        private readonly CauseRef[] _causes;

        /// <param name="expectedRevision">The revision the plan was made against, or null to skip the check.</param>
        /// <param name="time">The game time at which the change happens; not earlier than the world's last commit.</param>
        public WorldChangeSet(LoopId loop, long? expectedRevision, GameTime time, IEnumerable<WorldOperation> operations)
            : this(loop, expectedRevision, time, CommandId.None, null, operations)
        {
        }

        /// <param name="command">The Command this change carries out, or <see cref="CommandId.None"/> (system change).</param>
        /// <param name="causes">What led to the change; null means none.</param>
        public WorldChangeSet(
            LoopId loop,
            long? expectedRevision,
            GameTime time,
            CommandId command,
            IEnumerable<CauseRef> causes,
            IEnumerable<WorldOperation> operations)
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
            Command = command;
            _causes = causes == null ? Array.Empty<CauseRef>() : new List<CauseRef>(causes).ToArray();
            _operations = list.ToArray();
        }

        public LoopId Loop { get; }

        public long? ExpectedRevision { get; }

        public GameTime Time { get; }

        /// <summary>The Command this change carries out; None for system changes.</summary>
        public CommandId Command { get; }

        public IReadOnlyList<CauseRef> Causes => _causes;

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
        private readonly List<CauseRef> _causes = new List<CauseRef>();
        private readonly LoopId _loop;
        private readonly long _revision;
        private readonly GameTime _time;
        private readonly long _allocatorStart;
        private long _allocatorNext;
        private CommandId _command;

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

        /// <summary>
        /// Marks the change as carrying out <paramref name="command"/> and adds the command as a cause. Normally set by
        /// the SimulationCoordinator while it processes that command.
        /// </summary>
        public WorldChangeSetBuilder ForCommand(CommandId command)
        {
            if (!command.IsValid)
            {
                throw new ArgumentException("Command must be valid.", nameof(command));
            }

            if (_command.IsValid && _command != command)
            {
                throw new InvalidOperationException($"The change already carries out {_command}.");
            }

            _command = command;
            return CausedBy(CauseRef.FromCommand(command));
        }

        /// <summary>Adds a cause. Adding the same cause twice keeps one.</summary>
        public WorldChangeSetBuilder CausedBy(CauseRef cause)
        {
            if (cause.Id <= 0)
            {
                throw new ArgumentException("Cause must be valid.", nameof(cause));
            }

            if (!_causes.Contains(cause))
            {
                _causes.Add(cause);
            }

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
            return new WorldChangeSet(_loop, _revision, _time, _command, _causes, operations);
        }
    }
}
