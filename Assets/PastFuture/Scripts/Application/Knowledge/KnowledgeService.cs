using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Application.Knowledge
{
    public sealed class AssertClaimCommand : ICommandPayload, IEquatable<AssertClaimCommand>
    {
        public const string TypeName = "Knowledge.Assert";
        public AssertClaimCommand(KnowledgeKey key, string value, KnowledgeTemporalScope scope, long occurrenceTime)
        { Key = key; Value = value; Scope = scope; OccurrenceTime = occurrenceTime; }
        public string CommandType => TypeName;
        public KnowledgeKey Key { get; }
        public string Value { get; }
        public KnowledgeTemporalScope Scope { get; }
        public long OccurrenceTime { get; }
        public bool Equals(AssertClaimCommand other) => other != null && Key == other.Key && Value == other.Value && Scope == other.Scope && OccurrenceTime == other.OccurrenceTime;
        public override bool Equals(object obj) => Equals(obj as AssertClaimCommand);
        public override int GetHashCode() => Key.GetHashCode() ^ (Value?.GetHashCode() ?? 0) ^ (int)Scope ^ OccurrenceTime.GetHashCode();
    }
    public sealed class SendClaimCommand : ICommandPayload, IEquatable<SendClaimCommand>
    {
        public const string TypeName = "Communication.Send";
        public SendClaimCommand(EntityId recipient, long claimId, GameDuration delay) { Recipient = recipient; ClaimId = claimId; Delay = delay; }
        public string CommandType => TypeName;
        public EntityId Recipient { get; }
        public long ClaimId { get; }
        public GameDuration Delay { get; }
        public bool Equals(SendClaimCommand other) => other != null && Recipient == other.Recipient && ClaimId == other.ClaimId && Delay == other.Delay;
        public override bool Equals(object obj) => Equals(obj as SendClaimCommand);
        public override int GetHashCode() => Recipient.GetHashCode() ^ ClaimId.GetHashCode() ^ Delay.GetHashCode();
    }
    public sealed class ReadMessageCommand : ICommandPayload, IEquatable<ReadMessageCommand>
    {
        public const string TypeName = "Communication.Read";
        public ReadMessageCommand(long messageId) => MessageId = messageId;
        public string CommandType => TypeName;
        public long MessageId { get; }
        public bool Equals(ReadMessageCommand other) => other != null && MessageId == other.MessageId;
        public override bool Equals(object obj) => Equals(obj as ReadMessageCommand);
        public override int GetHashCode() => MessageId.GetHashCode();
    }

    /// <summary>Loop-owned rules. The actor-facing facade has an observer-bound reader and inbox, not a truth catalog.</summary>
    public sealed class KnowledgeService : ICommandHandler, IScheduledEventHandler
    {
        private readonly SimulationCoordinator _simulation;
        private readonly PersistentKnowledgeStore _inherited;
        public KnowledgeService(SimulationCoordinator simulation, PersistentKnowledgeStore inherited = null)
        {
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _inherited = inherited ?? PersistentKnowledgeStore.Empty;
            simulation.RegisterHandler(AssertClaimCommand.TypeName, this);
            simulation.RegisterHandler(SendClaimCommand.TypeName, this);
            simulation.RegisterHandler(ReadMessageCommand.TypeName, this);
            simulation.RegisterEventHandler(MessageDelivery.EventType, this);
        }
        public KnowledgeAgent ForActor(EntityId actor)
        {
            if (!_simulation.World.Entities.TryGetKind(actor, out var kind) || kind != EntityKind.Actor) throw new ArgumentException("Knowledge owner must be an actor.", nameof(actor));
            return new KnowledgeAgent(_simulation, actor, _inherited);
        }

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player && context.Command.Source != CommandSource.Npc) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            var actor = context.Command.Actor;
            var change = context.BeginChange();
            switch (context.Command.Payload)
            {
                case AssertClaimCommand assertion:
                    if (!assertion.Key.IsValid || string.IsNullOrEmpty(assertion.Value) || !Enum.IsDefined(typeof(KnowledgeTemporalScope), assertion.Scope))
                        return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    change.Add(ClaimOperations.Assert(actor, assertion.Key, assertion.Value, assertion.Scope, assertion.OccurrenceTime));
                    break;
                case SendClaimCommand send:
                    if (send.Delay == GameDuration.Zero) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    change.Add(CommunicationOperations.Send(actor, send.Recipient, send.ClaimId, send.Delay));
                    break;
                case ReadMessageCommand read:
                    change.Add(CommunicationOperations.Read(actor, read.MessageId));
                    break;
                default: return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }
            return CommandHandlerResult.FromCommit(context.Commit(change.Build()));
        }

        public void Plan(ScheduledEventContext context)
        {
            if (!(context.Event.Payload is MessageDeliveryPayload payload) || context.Event.OccurrenceIdentity != MessageDelivery.Occurrence(payload.MessageId))
                throw new InvalidOperationException("Message delivery has an invalid payload or occurrence.");
            context.Change.Add(CommunicationOperations.Deliver(payload.MessageId));
        }
    }

    public sealed class KnowledgeAgent
    {
        private readonly SimulationCoordinator _simulation;
        private readonly CommandSource _source;
        internal KnowledgeAgent(SimulationCoordinator simulation, EntityId actor, PersistentKnowledgeStore inherited)
        {
            _simulation = simulation; Actor = actor;
            _source = actor == simulation.World.LoopState.Protagonist ? CommandSource.Player : CommandSource.Npc;
            Reader = simulation.World.Knowledge.ForObserver(actor, simulation.World.KnowledgeSources);
            Inbox = simulation.World.Communication.ForObserver(actor);
            Past = inherited.ForObserver(actor, simulation.World.LoopState.Protagonist);
        }
        public EntityId Actor { get; }
        public ObserverKnowledgeReader Reader { get; }
        public ObserverInbox Inbox { get; }
        public InheritedKnowledgeReader Past { get; }
        public CommandSubmission Assert(KnowledgeKey key, string value, KnowledgeTemporalScope scope, long occurrenceTime) =>
            _simulation.Submit(_source, Actor, new AssertClaimCommand(key, value, scope, occurrenceTime));
        public CommandSubmission Send(EntityId recipient, KnownClaimView claim, GameDuration delay) => Reader.Owns(claim)
            ? _simulation.Submit(_source, Actor, new SendClaimCommand(recipient, claim.ClaimId, delay)) : StaleView();
        public CommandSubmission Read(MessageView message) => Inbox.Owns(message)
            ? _simulation.Submit(_source, Actor, new ReadMessageCommand(message.Id)) : StaleView();
        private static CommandSubmission StaleView() => new CommandSubmission(CommandSubmissionStatus.Rejected, CommandId.None, CommandRejection.InvalidPayload);
    }
}
