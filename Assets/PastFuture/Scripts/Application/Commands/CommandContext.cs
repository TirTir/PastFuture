using System;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Commands
{
    /// <summary>
    /// What a handler may use while one Command is processed (ADR-579): the envelope, the world for reading, and one
    /// world commit at the processing time. The change set is stamped with the CommandId and the Command's causes, so the
    /// receipt and the transaction refer to each other (16-4 "명령·효과·receipt를 같은 변경 단위로").
    /// </summary>
    public sealed class CommandContext
    {
        private readonly SimulationCoordinator _simulation;

        internal CommandContext(SimulationCoordinator simulation, CommandEnvelope command)
        {
            _simulation = simulation;
            Command = command;
        }

        public CommandEnvelope Command { get; }

        public RuntimeWorldState World => _simulation.World;

        /// <summary>Game time at which this Command takes effect.</summary>
        public GameTime Now => _simulation.ProcessingTime;

        /// <summary>The result of this handler's commit, if it made one.</summary>
        public WorldCommitResult? CommitResult { get; private set; }

        /// <summary>Starts the change for this Command: current processing time, CommandId and causes attached.</summary>
        public WorldChangeSetBuilder BeginChange()
        {
            var builder = _simulation.World.BeginChange(Now).ForCommand(Command.Id);
            foreach (var cause in Command.Causes)
            {
                builder.CausedBy(cause);
            }

            return builder;
        }

        /// <summary>Commits this Command's change. Only one commit per Command; the set must be for this Command.</summary>
        public WorldCommitResult Commit(WorldChangeSet changeSet)
        {
            if (changeSet == null)
            {
                throw new ArgumentNullException(nameof(changeSet));
            }

            if (changeSet.Command != Command.Id)
            {
                throw new InvalidOperationException($"The change set is for {changeSet.Command}, not {Command.Id}.");
            }

            if (CommitResult.HasValue)
            {
                throw new InvalidOperationException($"{Command.Id} already committed; a Command makes at most one world commit.");
            }

            var result = _simulation.CommitForCommand(changeSet);
            CommitResult = result;
            return result;
        }
    }
}
