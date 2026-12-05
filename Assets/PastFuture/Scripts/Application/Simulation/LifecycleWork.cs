using System;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Simulation
{
    /// <summary>
    /// Work of phase 0 (Handover 16-3 "Phase 0 lifecycle/무결성", ADR-581): runs at the start of every processing boundary
    /// at which <see cref="HasWork"/> is true, including the frame pass, before Commands. Registered by the owning service
    /// with <see cref="SimulationCoordinator.RegisterLifecycleWork"/>. <see cref="Run"/> must make
    /// <see cref="HasWork"/> false through its commits (otherwise it runs again at the next boundary). An exception is
    /// recorded and thrown with the other faults at the end of the Tick; the work is tried again at the next boundary.
    /// </summary>
    public interface ILifecycleWork
    {
        /// <summary>For diagnostics.</summary>
        string Name { get; }

        /// <summary>Reads the world only.</summary>
        bool HasWork(RuntimeWorldState world);

        void Run(LifecycleContext context);
    }

    /// <summary>What lifecycle work may use while it runs (ADR-581).</summary>
    public sealed class LifecycleContext
    {
        private readonly SimulationCoordinator _simulation;

        internal LifecycleContext(SimulationCoordinator simulation, long executionSequence)
        {
            _simulation = simulation;
            ExecutionSequence = executionSequence;
        }

        public RuntimeWorldState World => _simulation.World;

        /// <summary>Game time of the boundary being processed.</summary>
        public GameTime Now => _simulation.ProcessingTime;

        /// <summary>The ExecutionSequence of this run (16-3).</summary>
        public long ExecutionSequence { get; }

        /// <summary>Starts a change at the boundary time. Add causes and operations, then <see cref="Commit"/>.</summary>
        public WorldChangeSetBuilder BeginChange() => _simulation.World.BeginChange(Now);

        /// <summary>Commits a change; its events are delivered after the boundary like any other.</summary>
        public WorldCommitResult Commit(WorldChangeSet changeSet)
        {
            if (changeSet == null)
            {
                throw new ArgumentNullException(nameof(changeSet));
            }

            return _simulation.CommitForLifecycle(changeSet);
        }

        /// <summary>Records a fault that the work handled itself; it is thrown with the others at the end of the Tick.</summary>
        public void ReportFault(Exception fault) => _simulation.ReportFault(fault);
    }
}
