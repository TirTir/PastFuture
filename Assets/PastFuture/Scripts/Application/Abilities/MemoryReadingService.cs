using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;

namespace PastFuture.Application.Abilities
{
    /// <summary>
    /// AB_004's Command and initial effect (ADR-615). Created by every <see cref="LoopRuntime"/>. Which experiences have a
    /// readable fragment is the loop's <see cref="InvestigationDefinition.Memories"/>.
    /// </summary>
    public sealed class MemoryReadingService : ICommandHandler
    {
        private readonly LoopRuntime _loop;
        private readonly InvestigationDefinition _definition;
        private CommandId _queued;

        public MemoryReadingService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            _definition = loop.Definition.Investigation;
            CheckSavedReads();
            loop.Simulation.RegisterHandler(ReadCommand.TypeName, this);
            if (_definition?.OldMemory != null && loop.Abilities.TryGetDefinition(MemoryReadingAbility.Id, out _))
            {
                loop.Abilities.RegisterInitialEffect(MemoryReadingAbility.Id, new InitialEffect(_definition.OldMemory));
            }
        }

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        /// <summary>True when the protagonist has this ability and its initial effect is done.</summary>
        public bool IsAvailable => IsActive && _loop.World.Abilities.Selected == MemoryReadingAbility.Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;

        /// <summary>Fragments recalled in this loop, the first one of the book included.</summary>
        public int RecalledCount => _loop.World.MemoryReads.Reads.Count + (_loop.World.MemoryReads.InitialClaim != 0 ? 1 : 0);

        /// <summary>The text of the fragment recalled last, or null.</summary>
        public string LatestText
        {
            get
            {
                var store = _loop.World.MemoryReads;
                var id = store.Reads.Count > 0 ? store.Reads[store.Reads.Count - 1].Claim : store.InitialClaim;
                foreach (var known in _loop.Knowledge.ForActor(_loop.Protagonist).Reader.GetAll())
                {
                    if (id != 0 && known.ClaimId == id)
                    {
                        return known.Value;
                    }
                }

                return null;
            }
        }

        public bool IsNpc(EntityId id) => _loop.World.Npcs.TryGet(id, out _);

        /// <summary>Reads the newest unread memory of <paramref name="npc"/>. A second request while one is queued is not added.</summary>
        public CommandSubmission Read(EntityId actor, EntityId npc)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
            {
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            }

            var result = _loop.Simulation.Submit(CommandSource.Player, actor, new ReadCommand(npc));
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

            if (!(context.Command.Payload is ReadCommand read) || _definition == null)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(MemoryReadingOperations.Read(context.Command.Actor, read.Npc, _definition.Memories, context.Command.Id)).Build()));
        }

        private void CheckSavedReads()
        {
            foreach (var read in _loop.World.MemoryReads.Reads)
            {
                if (_definition?.FindMemory(read.Npc, read.Step) == null)
                {
                    throw new ArgumentException("A saved memory read is not defined.");
                }
            }
        }

        /// <summary>GDD 5.2 "책의 오래된 기억": the chosen book gives one old fragment. Not counted as a use.</summary>
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            private readonly OldMemoryDefinition _memory;

            public InitialEffect(OldMemoryDefinition memory) => _memory = memory;

            public void Plan(InitialAbilityEffectContext context) =>
                context.Change.Add(MemoryReadingOperations.RecallOldMemory(context.Selector, _memory));
        }

        private sealed class ReadCommand : ICommandPayload
        {
            public const string TypeName = "Memory.Read";

            public ReadCommand(EntityId npc) => Npc = npc;

            public string CommandType => TypeName;
            public EntityId Npc { get; }
        }
    }
}
