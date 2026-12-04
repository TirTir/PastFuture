namespace PastFuture.Application.Physics
{
    /// <summary>An accepted observation with the sequence number the processor assigned (16-17 Id).</summary>
    public readonly struct AcceptedPhysicsObservation
    {
        public AcceptedPhysicsObservation(long id, PhysicsObservation observation)
        {
            Id = id;
            Observation = observation;
        }

        public long Id { get; }

        public PhysicsObservation Observation { get; }

        public override string ToString() => $"#{Id} {Observation}";
    }
}
