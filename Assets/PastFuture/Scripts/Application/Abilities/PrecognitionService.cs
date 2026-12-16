using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.World;

namespace PastFuture.Application.Abilities
{
    public sealed class PrecognitionCommand : ICommandPayload, IEquatable<PrecognitionCommand>
    {
        public const string TypeName = "Precognition.Activate";
        public string CommandType => TypeName;
        public bool Equals(PrecognitionCommand other) => other != null;
        public override bool Equals(object obj) => obj is PrecognitionCommand;
        public override int GetHashCode() => 7;
    }

    /// <summary>Loop-owned activation and ephemeral result request. Registered in every LoopRuntime (ADR-610).</summary>
    public sealed class PrecognitionService : ICommandHandler, IDisposable
    {
        private readonly LoopRuntime _loop;
        private readonly IDisposable _subscription;
        private bool _disposed;
        private bool? _pendingInitial;
        private CommandId _queued;
        private long _lastUseBoundary = -1;
        public static AbilityId Id => PrecognitionOperations.Ability;

        public PrecognitionService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            loop.Simulation.RegisterHandler(PrecognitionCommand.TypeName, this);
            if (loop.Abilities.TryGetDefinition(Id, out _)) loop.Abilities.RegisterInitialEffect(Id, new InitialEffect());
            _subscription = loop.Simulation.SubscribeWorldEvents(Observe);
        }

        public bool IsAvailable => !_disposed && _loop.IsActive && !_loop.IsTerminationRequested
            && _loop.World.Abilities.Selector == _loop.Protagonist && _loop.World.Abilities.Selected == Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;
        public bool HasPending => IsAvailable && _pendingInitial.HasValue;
        public CommandSubmission Activate(EntityId actor)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            var request = _loop.Simulation.Submit(CommandSource.Player, actor, new PrecognitionCommand());
            if (actor == _loop.Protagonist && request.IsAccepted) _queued = request.Id;
            return request;
        }
        public bool TryGetReceipt(CommandId id, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(id, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if (!(context.Command.Payload is PrecognitionCommand) || _pendingInitial.HasValue
                || _lastUseBoundary == _loop.Simulation.BoundaryCount)
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            var commit = context.Commit(context.BeginChange().Add(PrecognitionOperations.Activate(context.Command.Actor, context.Command.Id)).Build());
            if (commit.IsCommitted) _lastUseBoundary = _loop.Simulation.BoundaryCount;
            return CommandHandlerResult.FromCommit(commit);
        }

        internal bool TakeRequest(out bool initial)
        {
            initial = _pendingInitial == true;
            if (!HasPending) return false;
            _pendingInitial = null;
            return true;
        }

        private void Observe(WorldEvent e)
        {
            if (!IsAvailable) return;
            if (e.Type == WorldEventType.AbilityInitialEffectCompleted && e.Related == _loop.Protagonist
                && _loop.World.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied)
                _pendingInitial = true;
            else if (e.Type == WorldEventType.AbilityActivationEnded && e.Subject == _loop.Protagonist)
                foreach (var use in _loop.World.Activations.RecentlyEnded)
                    if (use.Ability == Id && use.EndCommand == e.Command && use.EndReason == AbilityActivationEndReason.InstantUse)
                    { _pendingInitial = false; break; }
        }

        public void Dispose() { _disposed = true; _pendingInitial = null; _subscription.Dispose(); }

        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext context)
            {
                // The existing atomic completion is the durable one-time request. Its committed event queues the
                // scoped computation; no use count or prediction-world fact is written during choice lifecycle work.
                if (context.Ability.Id != Id) throw new InvalidOperationException("Wrong initial ability effect.");
            }
        }
    }
}
