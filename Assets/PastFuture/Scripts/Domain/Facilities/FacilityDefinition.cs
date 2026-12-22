using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Facilities
{
    /// <summary>Whether the facility does business now (Handover 16-11 OperatingStatus). Not whether its door is locked.</summary>
    public enum FacilityOperatingStatus
    {
        Closed = 1,
        Open = 2,
    }

    /// <summary>
    /// Whether an actor may be inside by the facility's access policy at that moment (Handover 16-11 "법적 권한").
    /// Derived, never stored, and independent of the lock: an unlocked door does not make entering allowed.
    /// </summary>
    public enum FacilityAccess
    {
        Allowed = 1,
        NotAllowed = 2,
    }

    /// <summary>The door of a facility: where it is, its greybox body, and the portal of the city it stands in.</summary>
    public sealed class FacilityEntranceDefinition
    {
        public FacilityEntranceDefinition(string portal, WorldPosition centre, WorldPosition size)
        {
            if (string.IsNullOrEmpty(portal) || size.X <= 0 || size.Y <= 0 || size.Z <= 0)
            {
                throw new ArgumentException("An entrance needs a portal and a positive size.");
            }

            Portal = portal;
            Centre = centre;
            Size = size;
        }

        public string Portal { get; }

        /// <summary>Centre of the closed door body.</summary>
        public WorldPosition Centre { get; }
        public WorldPosition Size { get; }
    }

    /// <summary>
    /// One facility (M6 step 3, ADR-629; Handover 16-11 FacilityDefinition, a subset). Its business, its lock and who may
    /// be inside are three separate things:
    /// <list type="bullet">
    /// <item>Business follows the hours: it opens and closes by scheduled events at the exact times (<see cref="Transitions"/>).</item>
    /// <item>The lock changes only when its keeper really is at the door in an unlock or lock step of its routine, or when
    /// someone inside turns the lock to get out. The hours never move it.</item>
    /// <item>Access is derived: anyone while it is open, only the keeper while it is closed.</item>
    /// </list>
    /// Hours are the same on each day from <see cref="FirstDay"/> to <see cref="LastDay"/>; it stays closed afterwards,
    /// like the routines, which are finite (ADR-593).
    /// </summary>
    public sealed class FacilityDefinition
    {
        public const string OpenEventType = "Facility.Open";
        public const string CloseEventType = "Facility.Close";

        /// <summary>Horizontal metres from the door centre within which the door can be worked by hand (provisional).</summary>
        public const float HandReach = 2f;

        private readonly int[] _unlockSteps;
        private readonly int[] _lockSteps;

        public FacilityDefinition(EntityId id, string name, string site, FacilityEntranceDefinition entrance, int firstDay, int lastDay,
            int opensAtMinute, int closesAtMinute, EntityId keeper, IEnumerable<int> unlockSteps, IEnumerable<int> lockSteps)
        {
            if (!id.IsValid || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(site) || entrance == null || !keeper.IsValid || keeper == id)
            {
                throw new ArgumentException("A facility needs an id, a name, a site, an entrance and a keeper.");
            }

            if (firstDay < 1 || lastDay < firstDay || opensAtMinute < 0 || closesAtMinute <= opensAtMinute || closesAtMinute > 24 * 60)
            {
                throw new ArgumentException("Opening days and hours must be ordered within one day.");
            }

            _unlockSteps = Steps(unlockSteps, nameof(unlockSteps));
            _lockSteps = Steps(lockSteps, nameof(lockSteps));
            foreach (var step in _unlockSteps)
            {
                if (Array.IndexOf(_lockSteps, step) >= 0)
                {
                    throw new ArgumentException("A step cannot both unlock and lock.");
                }
            }

            Id = id;
            Name = name;
            Site = site;
            Entrance = entrance;
            FirstDay = firstDay;
            LastDay = lastDay;
            OpensAtMinute = opensAtMinute;
            ClosesAtMinute = closesAtMinute;
            Keeper = keeper;
        }

        public EntityId Id { get; }
        public string Name { get; }

        /// <summary>The city site that is its inside.</summary>
        public string Site { get; }
        public FacilityEntranceDefinition Entrance { get; }
        public int FirstDay { get; }
        public int LastDay { get; }

        /// <summary>Minutes after midnight.</summary>
        public int OpensAtMinute { get; }
        public int ClosesAtMinute { get; }

        /// <summary>The NPC who unlocks and locks it, and the only one allowed inside while it is closed.</summary>
        public EntityId Keeper { get; }

        /// <summary>Steps of the keeper's routine at the door that unlock it (and open the door).</summary>
        public IReadOnlyList<int> UnlockSteps => _unlockSteps;

        /// <summary>Steps of the keeper's routine at the door that close the door and lock it.</summary>
        public IReadOnlyList<int> LockSteps => _lockSteps;

        /// <summary>The loop starts with the door closed and locked.</summary>
        public bool InitiallyLocked => true;

        public GameTime OpensOn(int day) => GameTime.At(day, OpensAtMinute / 60, OpensAtMinute % 60);

        public GameTime ClosesOn(int day) => ClosesAtMinute == 24 * 60 ? GameTime.At(day + 1, 0, 0) : GameTime.At(day, ClosesAtMinute / 60, ClosesAtMinute % 60);

        public string Occurrence(int day, bool open) =>
            Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".D" + day.ToString(System.Globalization.CultureInfo.InvariantCulture) + (open ? ".Open" : ".Close");

        /// <summary>Every opening and closing, in time order.</summary>
        public IReadOnlyList<FacilityTransition> Transitions
        {
            get
            {
                var list = new List<FacilityTransition>();
                for (var day = FirstDay; day <= LastDay; day++)
                {
                    list.Add(new FacilityTransition(this, day, true));
                    list.Add(new FacilityTransition(this, day, false));
                }

                return list.AsReadOnly();
            }
        }

        /// <summary>The hours say it is open at <paramref name="time"/> (start included, end excluded).</summary>
        public bool IsWithinHours(GameTime time)
        {
            for (var day = FirstDay; day <= LastDay; day++)
            {
                if (time >= OpensOn(day) && time < ClosesOn(day))
                {
                    return true;
                }
            }

            return false;
        }

        public bool IsUnlockStep(int step) => Array.IndexOf(_unlockSteps, step) >= 0;

        public bool IsLockStep(int step) => Array.IndexOf(_lockSteps, step) >= 0;

        private static int[] Steps(IEnumerable<int> steps, string name)
        {
            var list = new List<int>(steps ?? throw new ArgumentNullException(name));
            if (list.Count == 0 || list.Exists(s => s < 0) || new HashSet<int>(list).Count != list.Count)
            {
                throw new ArgumentException("Steps must be distinct and not negative.", name);
            }

            list.Sort();
            return list.ToArray();
        }
    }

    /// <summary>One scheduled opening or closing of a facility.</summary>
    public sealed class FacilityTransition
    {
        internal FacilityTransition(FacilityDefinition facility, int day, bool open)
        {
            Facility = facility;
            Day = day;
            Open = open;
        }

        public FacilityDefinition Facility { get; }
        public int Day { get; }
        public bool Open { get; }
        public GameTime Time => Open ? Facility.OpensOn(Day) : Facility.ClosesOn(Day);
        public string EventType => Open ? FacilityDefinition.OpenEventType : FacilityDefinition.CloseEventType;
        public string Occurrence => Facility.Occurrence(Day, Open);
    }
}
