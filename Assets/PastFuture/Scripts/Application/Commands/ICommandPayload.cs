namespace PastFuture.Application.Commands
{
    /// <summary>
    /// The request-specific part of a Command (Handover 16-4 CommandEnvelope.Payload, ADR-579). Implementations are
    /// immutable and compare by value: two payloads that are <c>Equals</c> are the same request. That equality is the
    /// payload fingerprint for duplicate detection (16-4 "동일 ID+같은 payload는 이전 receipt, 다른 payload면 충돌").
    /// </summary>
    public interface ICommandPayload
    {
        /// <summary>Stable type name, also the handler key, e.g. "Item.PickUp".</summary>
        string CommandType { get; }
    }
}
