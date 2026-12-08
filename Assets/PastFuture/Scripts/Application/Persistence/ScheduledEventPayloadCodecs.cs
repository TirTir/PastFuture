using System;
using System.Collections.Generic;
using System.Globalization;
using PastFuture.Application.Loops;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Physics;
using PastFuture.Domain.Persistence;
using PastFuture.Domain.Scheduling;

namespace PastFuture.Application.Persistence
{
    /// <summary>
    /// Payload codecs per event type (ADR-588). An event type without a codec can still be saved if its events carry no
    /// payload; a payload nobody can encode makes the capture fail (16-16 SAVE_T021 "Capture 실패 → 기존 저장 유지").
    /// </summary>
    public sealed class ScheduledEventPayloadCodecs : IScheduledEventPayloadCodec
    {
        private readonly Dictionary<string, Entry> _codecs = new Dictionary<string, Entry>(StringComparer.Ordinal);

        /// <summary>Codecs of every payload type the game has (now: the test accident).</summary>
        public static ScheduledEventPayloadCodecs CreateDefault()
        {
            var codecs = new ScheduledEventPayloadCodecs();
            codecs.Register<TestFatalAccidentPayload>(
                TestFatalAccident.EventType,
                payload => payload.Victim.Value.ToString(CultureInfo.InvariantCulture),
                data => new TestFatalAccidentPayload(new EntityId(long.Parse(data, NumberStyles.None, CultureInfo.InvariantCulture))));
            codecs.Register<MessageDeliveryPayload>(MessageDelivery.EventType,
                payload => payload.MessageId.ToString(CultureInfo.InvariantCulture),
                data => new MessageDeliveryPayload(long.Parse(data, NumberStyles.None, CultureInfo.InvariantCulture)));
            codecs.Register<FallingHazardReleasePayload>(FallingHazardDefinition.EventType,
                payload => payload.Item.Value.ToString(CultureInfo.InvariantCulture),
                data => new FallingHazardReleasePayload(new EntityId(long.Parse(data, NumberStyles.None, CultureInfo.InvariantCulture))));
            return codecs;
        }

        public void Register<TPayload>(string eventType, Func<TPayload, string> encode, Func<string, TPayload> decode)
            where TPayload : class, IScheduledEventPayload
        {
            if (string.IsNullOrEmpty(eventType))
            {
                throw new ArgumentException("Event type must not be empty.", nameof(eventType));
            }

            if (encode == null || decode == null)
            {
                throw new ArgumentNullException(encode == null ? nameof(encode) : nameof(decode));
            }

            _codecs.Add(eventType, new Entry(typeof(TPayload), p => encode((TPayload)p), d => decode(d)));
        }

        public bool TryEncode(string eventType, IScheduledEventPayload payload, out string data)
        {
            data = null;
            if (payload == null || eventType == null || !_codecs.TryGetValue(eventType, out var entry) || entry.Type != payload.GetType())
            {
                return false;
            }

            data = entry.Encode(payload);
            return data != null;
        }

        public bool TryDecode(string eventType, string data, out IScheduledEventPayload payload)
        {
            payload = null;
            if (data == null || eventType == null || !_codecs.TryGetValue(eventType, out var entry))
            {
                return false;
            }

            try
            {
                payload = entry.Decode(data);
            }
            catch (Exception e) when (e is FormatException || e is OverflowException || e is ArgumentException)
            {
                return false;
            }

            return payload != null && payload.GetType() == entry.Type;
        }

        private sealed class Entry
        {
            public Entry(Type type, Func<IScheduledEventPayload, string> encode, Func<string, IScheduledEventPayload> decode)
            {
                Type = type;
                Encode = encode;
                Decode = decode;
            }

            public Type Type { get; }

            public Func<IScheduledEventPayload, string> Encode { get; }

            public Func<string, IScheduledEventPayload> Decode { get; }
        }
    }
}
