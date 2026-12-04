namespace PastFuture.Application.Physics
{
    /// <summary>
    /// Where physics adapters submit what they observed (Handover 16-17 IPhysicsObservationSink).
    /// Main thread only, called from FixedUpdate/collision callbacks.
    /// </summary>
    public interface IPhysicsObservationSink
    {
        PhysicsObservationStatus Submit(PhysicsObservation observation);
    }
}
