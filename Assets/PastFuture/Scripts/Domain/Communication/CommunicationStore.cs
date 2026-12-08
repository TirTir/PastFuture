using System;
using System.Collections.Generic;
using System.Globalization;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Scheduling;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Communication
{
    public enum MessageStatus { Sent = 1, Delivered = 2, Read = 3, Failed = 4 }
    public sealed class MessageRecord
    {
        public MessageRecord(long id, EntityId sender, EntityId recipient, long claimId, GameTime sentAt, GameTime dueAt,
            MessageStatus status, GameTime? deliveredAt = null, GameTime? readAt = null, long readClaimId = 0, long replyToMessageId = 0)
        {
            if (id <= 0 || !sender.IsValid || !recipient.IsValid || claimId <= 0 || dueAt <= sentAt || !Enum.IsDefined(typeof(MessageStatus), status)
                || ((status == MessageStatus.Delivered || status == MessageStatus.Read) != deliveredAt.HasValue)
                || (deliveredAt.HasValue && deliveredAt.Value != dueAt)
                || ((status == MessageStatus.Read) != readAt.HasValue) || ((status == MessageStatus.Read) != (readClaimId > 0))
                || (readAt.HasValue && readAt.Value < deliveredAt.Value) || readClaimId < 0 || replyToMessageId < 0 || replyToMessageId >= id) throw new ArgumentException("Invalid message state.");
            Id = id; Sender = sender; Recipient = recipient; ClaimId = claimId; SentAt = sentAt; DueAt = dueAt;
            Status = status; DeliveredAt = deliveredAt; ReadAt = readAt; ReadClaimId = readClaimId;
            ReplyToMessageId = replyToMessageId;
        }
        public long Id { get; }
        public EntityId Sender { get; }
        public EntityId Recipient { get; }
        public long ClaimId { get; }
        public GameTime SentAt { get; }
        public GameTime DueAt { get; }
        public MessageStatus Status { get; }
        public GameTime? DeliveredAt { get; }
        public GameTime? ReadAt { get; }
        public long ReadClaimId { get; }
        public long ReplyToMessageId { get; }
    }

    public static class MessageDelivery
    {
        public const string EventType = "Communication.Deliver";
        public static string Occurrence(long id) => "message/" + id.ToString(CultureInfo.InvariantCulture);
    }
    public sealed class MessageDeliveryPayload : IScheduledEventPayload
    {
        public MessageDeliveryPayload(long messageId) { if (messageId <= 0) throw new ArgumentOutOfRangeException(nameof(messageId)); MessageId = messageId; }
        public long MessageId { get; }
    }

    /// <summary>Envelope metadata only. An unread body cannot leak a claim through an inbox query.</summary>
    public sealed class MessageView
    {
        internal MessageView(CommunicationStore source, MessageRecord message)
        { Source = source; Id = message.Id; Sender = message.Sender; Recipient = message.Recipient; Status = message.Status; SentAt = message.SentAt; DeliveredAt = message.DeliveredAt; ReplyToMessageId = message.ReplyToMessageId; }
        internal CommunicationStore Source { get; }
        public long Id { get; }
        public EntityId Sender { get; }
        public EntityId Recipient { get; }
        public MessageStatus Status { get; }
        public GameTime SentAt { get; }
        public GameTime? DeliveredAt { get; }
        public long ReplyToMessageId { get; }
    }

    public sealed class CommunicationStore
    {
        private readonly SortedDictionary<long, MessageRecord> _messages = new SortedDictionary<long, MessageRecord>();
        internal CommunicationStore() { }
        public long NextId { get; private set; } = 1;
        internal IReadOnlyList<MessageRecord> GetAll() => new List<MessageRecord>(_messages.Values);
        internal bool TryGet(long id, out MessageRecord message) => _messages.TryGetValue(id, out message);
        internal void Add(MessageRecord message) { _messages.Add(message.Id, message); NextId = message.Id + 1; }
        internal void Set(MessageRecord message) => _messages[message.Id] = message;
        internal void Remove(long id) { _messages.Remove(id); NextId = id; }
        internal void RestoreNextId(long id) => NextId = id;
        public ObserverInbox ForObserver(EntityId owner) => new ObserverInbox(owner, this);
    }

    public sealed class ObserverInbox
    {
        private readonly CommunicationStore _store;
        internal ObserverInbox(EntityId owner, CommunicationStore store) { Owner = owner; _store = store; }
        public EntityId Owner { get; }
        public bool Owns(MessageView view) => view != null && ReferenceEquals(view.Source, _store) && view.Recipient == Owner;
        public IReadOnlyList<MessageView> Messages
        {
            get
            {
                var result = new List<MessageView>();
                foreach (var message in _store.GetAll()) if (message.Recipient == Owner) result.Add(new MessageView(_store, message));
                return result.AsReadOnly();
            }
        }
    }
}
