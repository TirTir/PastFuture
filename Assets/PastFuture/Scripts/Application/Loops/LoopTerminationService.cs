using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Health;
using PastFuture.Domain.Loops;

namespace PastFuture.Application.Loops
{
    /// <summary>
    /// How a loop ends (Handover 16-15 LoopTerminationReason, GDD 6.2; ADR-585). One per loop, created by
    /// <see cref="LoopRuntime"/>:
    /// <list type="bullet">
    /// <item><see cref="RestartLoopCommand"/> (<c>Loop.Restart</c>, Player): the protagonist's confirmed restart, checked
    /// against the latest state when it runs (<see cref="LoopOperations.RequestRestart"/>).</item>
    /// <item><see cref="DebugDeathCommand"/> (<c>Debug.Death</c>, Debug source only): confirms a death, for development.</item>
    /// <item>The test-only scheduled event <see cref="TestFatalAccident.EventType"/>: kills its victim when it comes due.</item>
    /// </list>
    /// A protagonist's death or a restart requests the loop's termination; the session then moves to the next loop.
    /// </summary>
    public sealed class LoopTerminationService
    {
        private readonly SimulationCoordinator _simulation;

        public LoopTerminationService(SimulationCoordinator simulation)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            simulation.RegisterHandler(RestartLoopCommand.TypeName, new RestartHandler());
            simulation.RegisterHandler(DebugDeathCommand.TypeName, new DebugDeathHandler());
            simulation.RegisterEventHandler(TestFatalAccident.EventType, new TestFatalAccident());
        }

        /// <summary>The requested termination, or null while the loop goes on.</summary>
        public TerminationContext Termination => _simulation.World.LoopState.Termination;

        public bool IsTerminationRequested => _simulation.World.LoopState.IsTerminationRequested;

        /// <summary>Submits the protagonist's confirmed restart. Call it only after the player confirmed.</summary>
        public CommandSubmission Restart(EntityId actor) => _simulation.Submit(CommandSource.Player, actor, new RestartLoopCommand());

        /// <summary>Development only: submits a debug death of <paramref name="target"/>.</summary>
        public CommandSubmission DebugKill(EntityId target, string causeKey = DebugDeathCommand.DefaultCauseKey) =>
            _simulation.Submit(CommandSource.Debug, EntityId.None, new DebugDeathCommand(target, causeKey));

        public bool IsPending(CommandId command) => _simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        private sealed class RestartHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is RestartLoopCommand))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                var change = context.BeginChange()
                    .Add(LoopOperations.RequestRestart(context.Command.Actor, context.Command.Id))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }

        private sealed class DebugDeathHandler : ICommandHandler
        {
            public CommandHandlerResult Handle(CommandContext context)
            {
                if (!(context.Command.Payload is DebugDeathCommand command))
                {
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                }

                if (context.Command.Source != CommandSource.Debug)
                {
                    return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
                }

                var change = context.BeginChange()
                    .Add(HealthOperations.ConfirmDeath(command.Target, command.CauseKey, CauseRef.FromCommand(context.Command.Id)))
                    .Build();
                return CommandHandlerResult.FromCommit(context.Commit(change));
            }
        }
    }

    /// <summary>
    /// Test-only fatal accident (ADR-585): when it comes due, its victim dies with cause <see cref="CauseKey"/>. If the
    /// victim is already dead the world refuses it and the attempt is recorded (EffectRejected).
    /// </summary>
    public sealed class TestFatalAccident : IScheduledEventHandler
    {
        public const string EventType = "Test.FatalAccident";

        public const string CauseKey = "Test.FatalAccident";

        public void Plan(ScheduledEventContext context)
        {
            if (!(context.Event.Payload is TestFatalAccidentPayload payload))
            {
                throw new InvalidOperationException($"{context.Event} has no {nameof(TestFatalAccidentPayload)}.");
            }

            context.Change.Add(HealthOperations.ConfirmDeath(payload.Victim, CauseKey, CauseRef.FromScheduledEvent(context.Event.Id)));
        }
    }
}
