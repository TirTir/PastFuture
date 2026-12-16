using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Entities;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Abilities
{
    /// <summary>Opaque capability of one runtime, never saved or accepted by another loop/execution.</summary>
    public sealed class TimeControlContext
    {
        internal TimeControlContext()
        {
        }
    }

    /// <summary>
    /// AB_001's Commands, its expiry at the exact game time and its save checkpoint (ADR-613). Created by every
    /// <see cref="LoopRuntime"/>, so a prediction sandbox expires a copied stop by the same rule. The world decides that
    /// an object is stopped; the physics adapter freezes the body and reports the pose and motion it found.
    /// </summary>
    public sealed class TimeControlService : ICommandHandler, INpcSimulationWork
    {
        /// <summary>Slack (m) between the observed feet and the recorded player pose, as for the other abilities.</summary>
        private const float MaxPoseError = 2.5f;

        private readonly LoopRuntime _loop;
        private CommandId _queued;
        private Action _flush;

        public TimeControlService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            loop.Simulation.RegisterHandler(StopCommand.TypeName, this);
            loop.Simulation.RegisterHandler(ReleaseCommand.TypeName, this);
            loop.Simulation.RegisterHandler(FrozenCommand.TypeName, this);
            loop.Simulation.RegisterNpcWork(this);
            if (loop.Abilities.TryGetDefinition(TimeControlAbility.Id, out _))
            {
                loop.Abilities.RegisterInitialEffect(TimeControlAbility.Id, new InitialEffect());
            }
        }

        public TimeControlContext Context { get; } = new TimeControlContext();

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        /// <summary>True when the protagonist has this ability and its initial effect is done.</summary>
        public bool IsAvailable => IsActive && _loop.World.Abilities.Selected == TimeControlAbility.Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;

        /// <summary>The current stop, or null.</summary>
        public TimeStop Active => IsActive ? _loop.World.TimeStops.Active : null;

        /// <summary>Game time left of the current stop; zero without one.</summary>
        public GameDuration Remaining => Active == null ? GameDuration.Zero
            : new GameDuration(Math.Max(0, Active.ExpiresAt.Milliseconds - _loop.Simulation.Now.Milliseconds));

        /// <summary>Asks to stop the item behind <paramref name="target"/>. A second request while one is queued is not added.</summary>
        public CommandSubmission Stop(EntityBinding actor, WorldPosition feet, EntityBinding target, float observedDistance,
            IEntityPresentationRegistry registry) =>
            SubmitOnce(actor.EntityId, new StopCommand(Context, actor, feet, target, observedDistance, registry));

        /// <summary>Asks to end the protagonist's stop <paramref name="id"/> early.</summary>
        public CommandSubmission Release(EntityId actor, long id) => SubmitOnce(actor, new ReleaseCommand(Context, id));

        /// <summary>The adapter's report: the body is frozen at <paramref name="pose"/>, which holds the motion it had.</summary>
        public CommandSubmission ReportFrozen(long id, EntityBinding target, ItemSpatialPose pose, IEntityPresentationRegistry registry) =>
            _loop.Simulation.Submit(CommandSource.PhysicsAdapter, EntityId.None, new FrozenCommand(Context, id, target, pose, registry));

        /// <summary>Processes queued reports without advancing game time. Only outside processing, at a save.</summary>
        public void CommitReports() => _loop.Simulation.Tick(0);

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        /// <summary>The adapter makes bodies match the world and commits its report here, before a save reads them.</summary>
        public void RegisterFlush(Action flush)
        {
            if (_flush != null)
            {
                throw new InvalidOperationException("Time control already has an adapter.");
            }

            _flush = flush ?? throw new ArgumentNullException(nameof(flush));
        }

        public void PrepareSave()
        {
            if (IsActive)
            {
                _flush?.Invoke();
            }
        }

        public CommandHandlerResult Handle(CommandContext context)
        {
            switch (context.Command.Payload)
            {
                case StopCommand stop: return Handle(context, stop);
                case ReleaseCommand release: return Handle(context, release);
                case FrozenCommand frozen: return Handle(context, frozen);
                default: return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }
        }

        GameTime? INpcSimulationWork.NextBoundaryAfter(GameTime time)
        {
            var stop = _loop.World.TimeStops.Active;
            return stop != null && stop.ExpiresAt > time ? stop.ExpiresAt : (GameTime?)null;
        }

        bool INpcSimulationWork.HasActionCompletions(GameTime time)
        {
            var stop = _loop.World.TimeStops.Active;
            return stop != null && time >= stop.ExpiresAt;
        }

        void INpcSimulationWork.CompleteActions(NpcActionContext context) =>
            context.Commit(context.BeginChange().Add(TimeControlOperations.Expire(_loop.World.TimeStops.Active.Id)).Build());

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

        private CommandHandlerResult Handle(CommandContext context, StopCommand stop)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            if (!ReferenceEquals(stop.Context, Context) || stop.Registry == null || stop.Actor.EntityId != context.Command.Actor
                || float.IsNaN(stop.Distance) || float.IsInfinity(stop.Distance) || stop.Distance < 0f)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            if (!stop.Registry.IsCurrent(stop.Actor) || !stop.Registry.IsCurrent(stop.Target))
            {
                return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
            }

            var pose = context.World.PlayerPose.Current;
            if (stop.Distance > TimeControlAbility.Range || (pose != null && stop.Feet.DistanceTo(pose.Pose.Position) > MaxPoseError))
            {
                return CommandHandlerResult.Rejected(CommandRejection.OutOfReach);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(TimeControlOperations.Begin(context.Command.Actor, stop.Feet, stop.Target.EntityId, context.Command.Id)).Build()));
        }

        private CommandHandlerResult Handle(CommandContext context, ReleaseCommand release)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            if (!ReferenceEquals(release.Context, Context))
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(TimeControlOperations.Release(release.Id, context.Command.Actor, context.Command.Id)).Build()));
        }

        private CommandHandlerResult Handle(CommandContext context, FrozenCommand frozen)
        {
            if (context.Command.Source != CommandSource.PhysicsAdapter)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            var stop = Active;
            if (!ReferenceEquals(frozen.Context, Context) || frozen.Registry == null || frozen.Pose == null
                || stop == null || stop.Id != frozen.Id || stop.Item != frozen.Target.EntityId)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            if (!frozen.Registry.IsCurrent(frozen.Target))
            {
                return CommandHandlerResult.Rejected(CommandRejection.StaleBinding);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(TimeControlOperations.Freeze(stop.Id, frozen.Pose))
                .Add(CausalTraceOperations.Record(TimeStopSnapshots.TraceKey(stop.Id), TimeStopSnapshots.TraceRule, "Frozen", stop.Actor, stop.Item,
                    "TimeStop." + stop.Id, _loop.Simulation.ExecutionSequence))
                .Build()));
        }

        /// <summary>GDD 5.2 "시계의 시간 이상": the chosen clock itself stops for a moment. Not counted as a use.</summary>
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext context) => context.Change.Add(TimeControlOperations.Begin(
                context.Selector, context.World.PlayerPose.Current?.Pose.Position ?? default, context.Ability.SelectionItem, CommandId.None, initial: true));
        }

        private sealed class StopCommand : ICommandPayload
        {
            public const string TypeName = "TimeControl.Stop";

            public StopCommand(TimeControlContext context, EntityBinding actor, WorldPosition feet, EntityBinding target, float distance,
                IEntityPresentationRegistry registry)
            {
                Context = context;
                Actor = actor;
                Feet = feet;
                Target = target;
                Distance = distance;
                Registry = registry;
            }

            public string CommandType => TypeName;
            public TimeControlContext Context { get; }
            public EntityBinding Actor { get; }
            public WorldPosition Feet { get; }
            public EntityBinding Target { get; }
            public float Distance { get; }
            public IEntityPresentationRegistry Registry { get; }
        }

        private sealed class ReleaseCommand : ICommandPayload
        {
            public const string TypeName = "TimeControl.Release";

            public ReleaseCommand(TimeControlContext context, long id)
            {
                Context = context;
                Id = id;
            }

            public string CommandType => TypeName;
            public TimeControlContext Context { get; }
            public long Id { get; }
        }

        private sealed class FrozenCommand : ICommandPayload
        {
            public const string TypeName = "TimeControl.Frozen";

            public FrozenCommand(TimeControlContext context, long id, EntityBinding target, ItemSpatialPose pose, IEntityPresentationRegistry registry)
            {
                Context = context;
                Id = id;
                Target = target;
                Pose = pose;
                Registry = registry;
            }

            public string CommandType => TypeName;
            public TimeControlContext Context { get; }
            public long Id { get; }
            public EntityBinding Target { get; }
            public ItemSpatialPose Pose { get; }
            public IEntityPresentationRegistry Registry { get; }
        }
    }
}
