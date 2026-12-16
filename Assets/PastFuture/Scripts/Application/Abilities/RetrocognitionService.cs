using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Spatial;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// AB_003's Command, initial effect and what is visible now (ADR-616). Created by every <see cref="LoopRuntime"/>. Which
    /// past events can leave an afterimage is the loop's <see cref="InvestigationDefinition.Afterimages"/>.
    /// </summary>
    public sealed class RetrocognitionService : ICommandHandler
    {
        private static readonly IReadOnlyList<AfterimageDefinition> None = Array.Empty<AfterimageDefinition>();

        private readonly LoopRuntime _loop;
        private readonly IReadOnlyList<AfterimageDefinition> _afterimages;
        private CommandId _queued;

        public RetrocognitionService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            _afterimages = loop.Definition.Investigation?.Afterimages ?? None;
            CheckSavedRecords();
            loop.Simulation.RegisterHandler(ObserveCommand.TypeName, this);
            if (_afterimages.Count > 0 && loop.Definition.PlayerStart != null && loop.Abilities.TryGetDefinition(RetrocognitionAbility.Id, out _))
            {
                loop.Abilities.RegisterInitialEffect(RetrocognitionAbility.Id, new InitialEffect());
            }
        }

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        /// <summary>True when the protagonist has this ability and its initial effect is done.</summary>
        public bool IsAvailable => IsActive && _loop.World.Abilities.Selected == RetrocognitionAbility.Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;

        /// <summary>Afterimages seen in this loop, the protagonist's own first one included.</summary>
        public int SeenCount => _loop.World.Afterimages.Seen.Count + (_loop.World.Afterimages.InitialSeenAt.HasValue ? 1 : 0);

        /// <summary>What the afterimage seen last shows, or null when only the protagonist's own was seen.</summary>
        public string LatestText
        {
            get
            {
                var seen = _loop.World.Afterimages.Seen;
                var last = seen.Count > 0 ? seen[seen.Count - 1] : null;
                return last == null ? null : _loop.Definition.Investigation.FindAfterimage(last.Npc, last.Step).Text;
            }
        }

        /// <summary>Where (feet) the afterimages visible at this moment stand.</summary>
        public void CollectVisible(List<WorldPosition> places)
        {
            places.Clear();
            if (!IsActive)
            {
                return;
            }

            var now = _loop.Simulation.Now;
            var store = _loop.World.Afterimages;
            if (store.InitialSeenAt.HasValue && RetrocognitionAbility.IsVisible(store.InitialSeenAt.Value, now))
            {
                places.Add(_loop.Definition.PlayerStart.Position);
            }

            foreach (var record in store.Seen)
            {
                if (RetrocognitionAbility.IsVisible(record.SeenAt, now))
                {
                    places.Add(record.Place);
                }
            }
        }

        /// <summary>Looks at the past of the place the actor stands at. A second request while one is queued is not added.</summary>
        public CommandSubmission Observe(EntityId actor)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
            {
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            }

            var result = _loop.Simulation.Submit(CommandSource.Player, actor, new ObserveCommand());
            if (result.IsAccepted && actor == _loop.Protagonist)
            {
                _queued = result.Id;
            }

            return result;
        }

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            if (!(context.Command.Payload is ObserveCommand))
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(RetrocognitionOperations.Observe(context.Command.Actor, _afterimages, context.Command.Id)).Build()));
        }

        private void CheckSavedRecords()
        {
            var store = _loop.World.Afterimages;
            if (store.InitialSeenAt.HasValue && _loop.Definition.PlayerStart == null)
            {
                throw new ArgumentException("A saved own afterimage has no place.");
            }

            foreach (var record in store.Seen)
            {
                if (_loop.Definition.Investigation?.FindAfterimage(record.Npc, record.Step) == null)
                {
                    throw new ArgumentException("A saved afterimage is not defined.");
                }
            }
        }

        /// <summary>GDD 5.2 "거울의 잔상": the mirror shows where the protagonist stood when the loop began. Not a use.</summary>
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext context) =>
                context.Change.Add(RetrocognitionOperations.ShowOwnAfterimage(context.Selector));
        }

        private sealed class ObserveCommand : ICommandPayload
        {
            public const string TypeName = "Retrocognition.Observe";

            public string CommandType => TypeName;
        }
    }
}
