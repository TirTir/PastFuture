using System;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Scheduling;
namespace PastFuture.Domain.Physics
{
    public sealed class FallingHazardReleasePayload : IScheduledEventPayload
    {
        public FallingHazardReleasePayload(EntityId item)
        { if(!item.IsValid)throw new ArgumentException("An item is required.",nameof(item)); Item=item; }
        public EntityId Item { get; }
    }
}
