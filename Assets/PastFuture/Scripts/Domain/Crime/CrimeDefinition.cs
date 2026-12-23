using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Crime
{
    /// <summary>
    /// A test trespass (ADR-632): being inside <see cref="Facility"/> without access is an actual crime whoever sees it.
    /// The facility's keeper witnesses it while inside the same site, and recognises the trespasser within
    /// <see cref="IdentifyDistance"/>. <see cref="Scene"/> is where an officer goes to look (outside the door).
    /// </summary>
    public sealed class TrespassDefinition
    {
        public TrespassDefinition(EntityId facility, WorldPosition scene, float identifyDistance)
        {
            if (!facility.IsValid || !(identifyDistance > 0)) throw new ArgumentException("A trespass needs a facility and a recognition distance.");
            Facility = facility; Scene = scene; IdentifyDistance = identifyDistance;
        }

        public EntityId Facility { get; }
        public WorldPosition Scene { get; }
        public float IdentifyDistance { get; }
    }

    /// <summary>
    /// The test officer (ADR-632): an NPC living <see cref="Life"/> whose post step is its duty. A witness's report reaches
    /// it after <see cref="ReportDelay"/> (a call); while on duty it walks to the scene, looks around for
    /// <see cref="InspectTime"/> and walks back to its post. It notices the protagonist within <see cref="SpotDistance"/>.
    /// </summary>
    public sealed class PoliceDefinition
    {
        public PoliceDefinition(NpcWorkLife life, GameDuration reportDelay, GameDuration inspectTime, float spotDistance)
        {
            if (life == null || reportDelay == GameDuration.Zero || inspectTime == GameDuration.Zero || !(spotDistance > 0))
                throw new ArgumentException("An officer needs a life, a report delay, an inspection time and a sight distance.");
            Life = life; ReportDelay = reportDelay; InspectTime = inspectTime; SpotDistance = spotDistance;
        }

        public NpcWorkLife Life { get; }
        public EntityId Officer => Life.Actor;
        public WorldPosition Post => Life.Post;
        public GameDuration ReportDelay { get; }
        public GameDuration InspectTime { get; }
        public float SpotDistance { get; }

        /// <summary>The working day whose duty step is <paramref name="step"/>, or 0.</summary>
        public int DutyDayOfStep(int step)
        {
            for (var day = Life.FirstDay; day <= Life.LastDay; day++) if (Life.WorkStepOn(day) == step) return day;
            return 0;
        }
    }

    /// <summary>The loop's crimes and police (ADR-632). Witnesses are the facilities' keepers.</summary>
    public sealed class CrimeDefinition
    {
        public CrimeDefinition(IEnumerable<TrespassDefinition> trespasses, PoliceDefinition police)
        {
            var list = new List<TrespassDefinition>(trespasses ?? Array.Empty<TrespassDefinition>());
            var facilities = new HashSet<EntityId>();
            foreach (var trespass in list)
                if (trespass == null || !facilities.Add(trespass.Facility)) throw new ArgumentException("Trespasses must be distinct facilities.", nameof(trespasses));
            list.Sort((a, b) => a.Facility.CompareTo(b.Facility));
            Trespasses = list.AsReadOnly();
            Police = police ?? throw new ArgumentNullException(nameof(police));
        }

        public IReadOnlyList<TrespassDefinition> Trespasses { get; }
        public PoliceDefinition Police { get; }

        public TrespassDefinition FindTrespass(EntityId facility)
        {
            foreach (var trespass in Trespasses) if (trespass.Facility == facility) return trespass;
            return null;
        }
    }
}
