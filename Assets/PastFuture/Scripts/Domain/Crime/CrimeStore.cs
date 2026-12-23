using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Crime
{
    public enum CaseStatus
    {
        /// <summary>Known to the officer, nobody has gone yet.</summary>
        Open = 1,

        /// <summary>The officer is on its way, looking or coming back.</summary>
        Responding = 2,

        /// <summary>The officer has looked at the scene and is back at its post.</summary>
        Inspected = 3,

        /// <summary>The officer arrested the suspect (ADR-633). Final.</summary>
        Arrested = 4,
    }

    public enum DispatchPhase
    {
        ToScene = 1,
        Inspecting = 2,
        Returning = 3,
        Done = 4,

        /// <summary>The officer died or was incapacitated on the way; the case stays open.</summary>
        Aborted = 5,

        /// <summary>The officer walks to where it saw the named suspect (ADR-633).</summary>
        Approaching = 6,
    }

    public enum CustodyStatus
    {
        Held = 1,
        Released = 2,
    }

    /// <summary>
    /// A person held after an arrest (Handover 16-13 CustodyRecord candidate, ADR-633): who, by which officer for which case,
    /// from when until the planned release, and the fine charged at the arrest (paid from the wallet, or recorded unpaid).
    /// </summary>
    public sealed class CustodyRecord
    {
        public CustodyRecord(long id, EntityId actor, EntityId officer, long @case, GameTime start, GameTime releaseAt, CustodyStatus status,
            GameTime releasedAt, long fine, bool finePaid)
        {
            if (id <= 0 || !actor.IsValid || !officer.IsValid || @case <= 0 || releaseAt <= start || !Enum.IsDefined(typeof(CustodyStatus), status)
                || (status == CustodyStatus.Held ? releasedAt != default(GameTime) : releasedAt < releaseAt) || fine <= 0)
                throw new ArgumentException("Invalid custody.");
            Id = id; Actor = actor; Officer = officer; Case = @case; Start = start; ReleaseAt = releaseAt; Status = status; ReleasedAt = releasedAt;
            Fine = fine; FinePaid = finePaid;
        }

        public long Id { get; }
        public EntityId Actor { get; }
        public EntityId Officer { get; }
        public long Case { get; }
        public GameTime Start { get; }
        public GameTime ReleaseAt { get; }
        public CustodyStatus Status { get; }
        public GameTime ReleasedAt { get; }
        public long Fine { get; }
        public bool FinePaid { get; }
        public bool IsHeld => Status == CustodyStatus.Held;
        public CustodyRecord Released(GameTime time) => new CustodyRecord(Id, Actor, Officer, Case, Start, ReleaseAt, CustodyStatus.Released, time, Fine, FinePaid);
    }

    /// <summary>
    /// An actual crime (Handover 16-13 CrimeInstance candidate, ADR-632): who actually did it, where and when. It exists
    /// whether or not anyone saw it; the police never change it. An open record is still going on.
    /// </summary>
    public sealed class CrimeRecord
    {
        public CrimeRecord(long id, EntityId actor, EntityId facility, GameTime start, GameTime end, bool isOpen)
        {
            if (id <= 0 || !actor.IsValid || !facility.IsValid || (isOpen ? end != default(GameTime) : end < start))
                throw new ArgumentException("A crime needs an id, an actor, a place and ordered times.");
            Id = id; Actor = actor; Facility = facility; Start = start; End = end; IsOpen = isOpen;
        }

        public long Id { get; }
        public EntityId Actor { get; }
        public EntityId Facility { get; }
        public GameTime Start { get; }
        public GameTime End { get; }
        public bool IsOpen { get; }
        public CrimeRecord Closed(GameTime end) => new CrimeRecord(Id, Actor, Facility, Start, end, false);
    }

    /// <summary>
    /// What one witness saw of a crime (ADR-632): <see cref="Perceived"/> is the actor it recognised, or None for "someone".
    /// <see cref="Claim"/> is the witness's own direct claim, <see cref="Message"/> the report it sent (0 if it could not).
    /// </summary>
    public sealed class CrimeWitnessRecord
    {
        public CrimeWitnessRecord(long crime, EntityId witness, GameTime time, EntityId perceived, long observation, long claim, long message)
        {
            if (crime <= 0 || !witness.IsValid || observation <= 0 || claim <= 0 || message < 0) throw new ArgumentException("Invalid witness record.");
            Crime = crime; Witness = witness; Time = time; Perceived = perceived; Observation = observation; Claim = claim; Message = message;
        }

        public long Crime { get; }
        public EntityId Witness { get; }
        public GameTime Time { get; }
        public EntityId Perceived { get; }
        public long Observation { get; }
        public long Claim { get; }
        public long Message { get; }
    }

    /// <summary>
    /// The police's case (Handover 16-13 InvestigationCase/SuspectAssessment candidates, ADR-632). It holds only what the
    /// officer learned: the report's message, the reported place, the suspect it names (None if unknown), the last known
    /// position and whom the officer saw near the scene. It never names the actual crime.
    /// </summary>
    public sealed class PoliceCase
    {
        public PoliceCase(long id, EntityId officer, long message, EntityId place, EntityId suspect, WorldPosition lastKnown, GameTime lastKnownAt,
            CaseStatus status, GameTime openedAt, EntityId spotted, GameTime spottedAt)
        {
            if (id <= 0 || !officer.IsValid || message <= 0 || !place.IsValid || !Enum.IsDefined(typeof(CaseStatus), status)
                || (spotted.IsValid != (spottedAt != default(GameTime)))) throw new ArgumentException("Invalid police case.");
            Id = id; Officer = officer; Message = message; Place = place; Suspect = suspect; LastKnown = lastKnown; LastKnownAt = lastKnownAt; Status = status;
            OpenedAt = openedAt; Spotted = spotted; SpottedAt = spottedAt;
        }

        public long Id { get; }
        public EntityId Officer { get; }
        public long Message { get; }

        /// <summary>The facility the report names.</summary>
        public EntityId Place { get; }
        public EntityId Suspect { get; }
        public WorldPosition LastKnown { get; }
        public GameTime LastKnownAt { get; }
        public CaseStatus Status { get; }
        public GameTime OpenedAt { get; }

        /// <summary>The person the officer saw near the scene while looking, or None. Not a suspect by itself.</summary>
        public EntityId Spotted { get; }
        public GameTime SpottedAt { get; }

        public PoliceCase With(CaseStatus status) => new PoliceCase(Id, Officer, Message, Place, Suspect, LastKnown, LastKnownAt, status, OpenedAt, Spotted, SpottedAt);

        /// <summary>The officer saw <paramref name="spotted"/> at <paramref name="at"/>: the last known position moves only when it is the named suspect.</summary>
        public PoliceCase WithSighting(EntityId spotted, WorldPosition at, GameTime time) =>
            new PoliceCase(Id, Officer, Message, Place, Suspect, spotted == Suspect ? at : LastKnown, spotted == Suspect ? time : LastKnownAt, Status, OpenedAt, spotted, time);
    }

    /// <summary>
    /// An officer's trip for a case (Handover 16-13 ResponseAssignment candidate, ADR-632). The officer left the duty step
    /// <see cref="ResumeStep"/> (acting at its post from <see cref="ResumeStartedAt"/> to <see cref="ResumeEndsAt"/>) and
    /// returns to it when back at the post.
    /// </summary>
    public sealed class DispatchRecord
    {
        public DispatchRecord(long @case, EntityId officer, DispatchPhase phase, int resumeStep, GameTime resumeStartedAt, GameTime resumeEndsAt,
            WorldPosition post, WorldPosition scene, GameTime startedAt, bool approached = false, WorldPosition target = default)
        {
            if (@case <= 0 || !officer.IsValid || !Enum.IsDefined(typeof(DispatchPhase), phase) || resumeStep < 0 || resumeEndsAt <= resumeStartedAt)
                throw new ArgumentException("Invalid dispatch.");
            Case = @case; Officer = officer; Phase = phase; ResumeStep = resumeStep; ResumeStartedAt = resumeStartedAt; ResumeEndsAt = resumeEndsAt;
            if (phase == DispatchPhase.Approaching && !approached) throw new ArgumentException("An approach needs a target.");
            Post = post; Scene = scene; StartedAt = startedAt; Approached = approached; Target = approached ? target : default;
        }

        public long Case { get; }
        public EntityId Officer { get; }
        public DispatchPhase Phase { get; }
        public int ResumeStep { get; }
        public GameTime ResumeStartedAt { get; }
        public GameTime ResumeEndsAt { get; }
        public WorldPosition Post { get; }
        public WorldPosition Scene { get; }
        public GameTime StartedAt { get; }

        /// <summary>The officer went from the scene towards the suspect it saw (ADR-633); <see cref="Target"/> is where it went.</summary>
        public bool Approached { get; }
        public WorldPosition Target { get; }

        /// <summary>Where the walk back to the post starts.</summary>
        public WorldPosition ReturnFrom => Approached ? Target : Scene;

        public bool IsActive => Phase == DispatchPhase.ToScene || Phase == DispatchPhase.Inspecting || Phase == DispatchPhase.Approaching
            || Phase == DispatchPhase.Returning;
        public DispatchRecord With(DispatchPhase phase) =>
            new DispatchRecord(Case, Officer, phase, ResumeStep, ResumeStartedAt, ResumeEndsAt, Post, Scene, StartedAt, Approached, Target);
        public DispatchRecord Approach(WorldPosition target) =>
            new DispatchRecord(Case, Officer, DispatchPhase.Approaching, ResumeStep, ResumeStartedAt, ResumeEndsAt, Post, Scene, StartedAt, true, target);
    }

    /// <summary>
    /// Loop-scoped actual crimes, witnesses, police cases, dispatches (ADR-632) and custodies (ADR-633). Changes only through
    /// <see cref="CrimeOperations"/>.
    /// </summary>
    public sealed class CrimeStore
    {
        private readonly List<CrimeRecord> _crimes = new List<CrimeRecord>();
        private readonly List<CrimeWitnessRecord> _witnesses = new List<CrimeWitnessRecord>();
        private readonly List<PoliceCase> _cases = new List<PoliceCase>();
        private readonly List<DispatchRecord> _dispatches = new List<DispatchRecord>();
        private readonly List<CustodyRecord> _custodies = new List<CustodyRecord>();
        internal CrimeStore() { }

        public IReadOnlyList<CrimeRecord> Crimes => _crimes.AsReadOnly();
        public IReadOnlyList<CrimeWitnessRecord> Witnesses => _witnesses.AsReadOnly();
        public IReadOnlyList<PoliceCase> Cases => _cases.AsReadOnly();
        public IReadOnlyList<DispatchRecord> Dispatches => _dispatches.AsReadOnly();
        public IReadOnlyList<CustodyRecord> Custodies => _custodies.AsReadOnly();

        /// <summary><paramref name="actor"/>'s custody going on now, or null.</summary>
        public CustodyRecord HeldCustody(EntityId actor)
        {
            foreach (var record in _custodies) if (record.Actor == actor && record.IsHeld) return record;
            return null;
        }

        public CustodyRecord CustodyOfCase(long @case)
        {
            foreach (var record in _custodies) if (record.Case == @case) return record;
            return null;
        }

        public CrimeRecord OpenCrime(EntityId actor, EntityId facility)
        {
            for (var i = _crimes.Count - 1; i >= 0; i--)
                if (_crimes[i].Actor == actor && _crimes[i].Facility == facility) return _crimes[i].IsOpen ? _crimes[i] : null;
            return null;
        }

        public bool HasWitnessed(long crime, EntityId witness)
        {
            foreach (var record in _witnesses) if (record.Crime == crime && record.Witness == witness) return true;
            return false;
        }

        public PoliceCase FindCaseOfMessage(long message)
        {
            foreach (var record in _cases) if (record.Message == message) return record;
            return null;
        }

        public PoliceCase FindCase(long id) => id > 0 && id <= _cases.Count ? _cases[(int)id - 1] : null;

        /// <summary>The officer's dispatch under way, or null.</summary>
        public DispatchRecord ActiveDispatch(EntityId officer)
        {
            foreach (var record in _dispatches) if (record.Officer == officer && record.IsActive) return record;
            return null;
        }

        public DispatchRecord FindDispatch(long @case)
        {
            for (var i = _dispatches.Count - 1; i >= 0; i--) if (_dispatches[i].Case == @case) return _dispatches[i];
            return null;
        }

        internal void Append(CrimeRecord crime) => _crimes.Add(crime);
        internal void RemoveLastCrime() => _crimes.RemoveAt(_crimes.Count - 1);
        internal void ReplaceCrime(int index, CrimeRecord crime) => _crimes[index] = crime;
        internal int IndexOf(CrimeRecord crime) => _crimes.IndexOf(crime);
        internal void Append(CrimeWitnessRecord witness) => _witnesses.Add(witness);
        internal void RemoveLastWitness() => _witnesses.RemoveAt(_witnesses.Count - 1);
        internal void Append(PoliceCase @case) => _cases.Add(@case);
        internal void RemoveLastCase() => _cases.RemoveAt(_cases.Count - 1);
        internal void ReplaceCase(PoliceCase @case) => _cases[(int)@case.Id - 1] = @case;
        internal void Append(DispatchRecord dispatch) => _dispatches.Add(dispatch);
        internal void RemoveLastDispatch() => _dispatches.RemoveAt(_dispatches.Count - 1);
        internal int IndexOf(DispatchRecord dispatch) => _dispatches.IndexOf(dispatch);
        internal void ReplaceDispatch(int index, DispatchRecord dispatch) => _dispatches[index] = dispatch;
        internal void Append(CustodyRecord custody) => _custodies.Add(custody);
        internal void RemoveLastCustody() => _custodies.RemoveAt(_custodies.Count - 1);
        internal void ReplaceCustody(CustodyRecord custody) => _custodies[(int)custody.Id - 1] = custody;
    }
}
