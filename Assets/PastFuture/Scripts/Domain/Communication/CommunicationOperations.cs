using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;
using PastFuture.Domain.Npcs;

namespace PastFuture.Domain.Communication
{
    public static class CommunicationOperations
    {
        public static WorldOperation Send(EntityId sender, EntityId recipient, long claim, GameDuration delay, long replyToMessageId = 0) => new SendOperation(sender, recipient, claim, delay, replyToMessageId);

        /// <summary>
        /// The sender notes something about its own situation now (<see cref="ClaimOperations.RememberEvent"/>) and sends exactly
        /// that, as one change (ADR-648).
        /// </summary>
        public static WorldOperation SendNews(EntityId sender, EntityId recipient, KnowledgeKey key, string value, GameDuration delay, string occurrence) =>
            new SendNewsOperation(sender, recipient, key, value, delay, occurrence);
        public static WorldOperation Deliver(long message) => new DeliverOperation(message);
        public static WorldOperation Read(EntityId reader, long message) => new ReadOperation(reader, message);

        private sealed class SendOperation : WorldOperation
        {
            private readonly EntityId _sender, _recipient;
            private readonly long _claim;
            private readonly GameDuration _delay;
            private readonly long _replyTo;
            public SendOperation(EntityId sender, EntityId recipient, long claim, GameDuration delay, long replyTo)
            { if (delay == GameDuration.Zero) throw new ArgumentException("Delivery must be in the future.", nameof(delay)); _sender = sender; _recipient = recipient; _claim = claim; _delay = delay; _replyTo = replyTo; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_sender, out var senderKind) || senderKind != EntityKind.Actor
                    || !world.Entities.TryGetKind(_recipient, out var recipientKind) || recipientKind != EntityKind.Actor) return WorldRuleViolation.InvalidActor;
                if (world.Health.IsDead(_sender) || world.Health.IsDead(_recipient)) return WorldRuleViolation.ActorDead;
                if (!world.Knowledge.KnowsClaim(_sender, _claim)) return WorldRuleViolation.ClaimNotKnown;
                if (_replyTo != 0 && (!world.Communication.TryGet(_replyTo,out var request) || request.Sender != _recipient || request.Recipient != _sender
                    || request.Status != MessageStatus.Read || request.ReadAt > context.Time)) return WorldRuleViolation.InvalidReply;
                var id = world.Communication.NextId;
                var message = new MessageRecord(id, _sender, _recipient, _claim, context.Time, context.Time + _delay, MessageStatus.Sent, replyToMessageId: _replyTo);
                var violation = ScheduleOperations.Schedule(MessageDelivery.EventType, MessageDelivery.Occurrence(id), message.DueAt, 0, new MessageDeliveryPayload(id)).Apply(world, context);
                if (violation != WorldRuleViolation.None) return violation;
                world.Communication.Add(message);
                context.RecordUndo(() => world.Communication.Remove(id));
                context.Emit(WorldEventType.MessageSent, _sender, _recipient);
                return WorldRuleViolation.None;
            }
        }

        private sealed class SendNewsOperation : WorldOperation
        {
            private readonly EntityId _sender, _recipient;
            private readonly WorldOperation _remember;
            private readonly GameDuration _delay;
            public SendNewsOperation(EntityId sender, EntityId recipient, KnowledgeKey key, string value, GameDuration delay, string occurrence)
            { _sender = sender; _recipient = recipient; _delay = delay; _remember = ClaimOperations.RememberEvent(new[] { sender }, key, value, occurrence); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var claim = world.KnowledgeSources.NextClaimId;
                var violation = _remember.Apply(world, context);
                return violation != WorldRuleViolation.None ? violation : Send(_sender, _recipient, claim, _delay).Apply(world, context);
            }
        }

        private sealed class DeliverOperation : WorldOperation
        {
            private readonly long _message;
            public DeliverOperation(long message) => _message = message;
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Communication.TryGet(_message, out var message)) return WorldRuleViolation.UnknownMessage;
                if (message.Status != MessageStatus.Sent) return WorldRuleViolation.None;
                if (context.Time != message.DueAt) return WorldRuleViolation.MessageNotDue;
                var failed = world.Health.IsDead(message.Recipient);
                var after = new MessageRecord(message.Id, message.Sender, message.Recipient, message.ClaimId, message.SentAt, message.DueAt,
                    failed ? MessageStatus.Failed : MessageStatus.Delivered, failed ? (GameTime?)null : context.Time, replyToMessageId: message.ReplyToMessageId);
                world.Communication.Set(after);
                context.RecordUndo(() => world.Communication.Set(message));
                context.Emit(failed ? WorldEventType.MessageDeliveryFailed : WorldEventType.MessageDelivered, message.Recipient, message.Sender);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ReadOperation : WorldOperation
        {
            private readonly EntityId _reader;
            private readonly long _message;
            public ReadOperation(EntityId reader, long message) { _reader = reader; _message = message; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Communication.TryGet(_message, out var message)) return WorldRuleViolation.UnknownMessage;
                if (message.Recipient != _reader) return WorldRuleViolation.NotMessageRecipient;
                if (world.Health.IsDead(_reader)) return WorldRuleViolation.ActorDead;
                if (message.Status == MessageStatus.Read) return WorldRuleViolation.None;
                if (message.Status != MessageStatus.Delivered) return WorldRuleViolation.MessageNotDelivered;
                if (!world.KnowledgeSources.TryGetClaim(message.ClaimId, out var parent)) return WorldRuleViolation.InvalidClaim;
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, parent.Key, parent.Value, message.Sender, message.SentAt, parent.Scope, parent.OccurrenceTime, 0, parent.Id, parent.RootId, message.Id);
                ClaimOperations.AddClaim(world, context, claim);
                ClaimOperations.LearnClaim(world, context, _reader, claim, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                world.Communication.Set(new MessageRecord(message.Id, message.Sender, message.Recipient, message.ClaimId, message.SentAt, message.DueAt,
                    MessageStatus.Read, message.DeliveredAt, context.Time, claim.Id, message.ReplyToMessageId));
                context.RecordUndo(() => world.Communication.Set(message));
                NpcSocialOperations.RecordRead(world, context, _reader, message, claim);
                context.Emit(WorldEventType.MessageRead, _reader, message.Sender);
                return WorldRuleViolation.None;
            }
        }
    }
}
