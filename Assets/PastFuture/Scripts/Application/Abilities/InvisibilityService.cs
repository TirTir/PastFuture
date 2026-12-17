using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// AB_006's Commands and its expiry at the exact game time (ADR-617). Created by every <see cref="LoopRuntime"/>, so a
    /// prediction sandbox uses the same rule. Who notices the protagonist is the investigation's rule
    /// (<see cref="Domain.Investigation.InvestigationOperations.NoticesNobody"/>).
    /// </summary>
    public sealed class InvisibilityService : ICommandHandler, INpcSimulationWork
    {
        private readonly LoopRuntime _loop;
        private CommandId _queued;

        public InvisibilityService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            loop.Simulation.RegisterHandler(BeginCommand.TypeName, this);
            loop.Simulation.RegisterHandler(StopCommand.TypeName, this);
            loop.Simulation.RegisterNpcWork(this);
            if (loop.Abilities.TryGetDefinition(InvisibilityAbility.Id, out _))
            {
                loop.Abilities.RegisterInitialEffect(InvisibilityAbility.Id, new InitialEffect());
            }
        }

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        /// <summary>True when the protagonist has this ability and its initial effect is done.</summary>
        public bool IsAvailable => IsActive && _loop.World.Abilities.Selected == InvisibilityAbility.Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;

        /// <summary>The running invisibility, or null.</summary>
        public InvisibilityState Active => IsActive ? _loop.World.Invisibility.Active : null;

        /// <summary>Game time left of the running invisibility; zero without one.</summary>
        public GameDuration Remaining => Active == null ? GameDuration.Zero
            : new GameDuration(Math.Max(0, Active.ExpiresAt.Milliseconds - _loop.Simulation.Now.Milliseconds));

        /// <summary>Starts a use. A second request while one is queued is not added.</summary>
        public CommandSubmission Begin(EntityId actor) => SubmitOnce(actor, new BeginCommand());

        /// <summary>Ends the actor's use <paramref name="id"/> early.</summary>
        public CommandSubmission Stop(EntityId actor, long id) => SubmitOnce(actor, new StopCommand(id));

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        /// <summary>The protagonist's steps can be heard nearby now.</summary>
        public bool IsMakingSteps => IsActive && _loop.World.PlayerPose.Current is { } pose && pose.Actor == _loop.Protagonist
            && Footsteps.AreMade(pose.Pose);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            switch (context.Command.Payload)
            {
                case BeginCommand _:
                    return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                        .Add(InvisibilityOperations.Begin(context.Command.Actor, context.Command.Id)).Build()));
                case StopCommand stop:
                    return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                        .Add(InvisibilityOperations.Stop(stop.Id, context.Command.Actor, context.Command.Id)).Build()));
                default:
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }
        }

        GameTime? INpcSimulationWork.NextBoundaryAfter(GameTime time)
        {
            var state = _loop.World.Invisibility.Active;
            return state != null && state.ExpiresAt > time ? state.ExpiresAt : (GameTime?)null;
        }

        bool INpcSimulationWork.HasActionCompletions(GameTime time)
        {
            var state = _loop.World.Invisibility.Active;
            return state != null && time >= state.ExpiresAt;
        }

        void INpcSimulationWork.CompleteActions(NpcActionContext context) =>
            context.Commit(context.BeginChange().Add(InvisibilityOperations.Expire(_loop.World.Invisibility.Active.Id)).Build());

        bool INpcSimulationWork.HasDecisions(GameTime time) => false;

        void INpcSimulationWork.Decide(GameTime time)
        {
        }

        private CommandSubmission SubmitOnce(EntityId actor, ICommandPayload payload)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
            {
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            }

            var result = _loop.Simulation.Submit(CommandSource.Player, actor, payload);
            if (result.IsAccepted && actor == _loop.Protagonist)
            {
                _queued = result.Id;
            }

            return result;
        }

        /// <summary>GDD 5.2: the chosen curtain hides the protagonist for a moment. Not counted as a use.</summary>
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext context) =>
                context.Change.Add(InvisibilityOperations.Begin(context.Selector, CommandId.None, initial: true));
        }

        private sealed class BeginCommand : ICommandPayload
        {
            public const string TypeName = "Invisibility.Begin";

            public string CommandType => TypeName;
        }

        private sealed class StopCommand : ICommandPayload
        {
            public const string TypeName = "Invisibility.Stop";

            public StopCommand(long id) => Id = id;

            public string CommandType => TypeName;
            public long Id { get; }
        }
    }
}
