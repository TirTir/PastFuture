using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Facilities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Crime
{
    /// <summary>
    /// Crimes and police of a loop (M6 step 6, ADR-632). A phase 3 state reaction records the actual trespass while the
    /// protagonist is inside a facility without access, lets the facility's keeper see it from inside the same site and
    /// report it by a delayed call, lets the officer read a delivered report and open a case, and sends the officer from its
    /// post during duty. The officer's trip legs end in phase 1 like other NPC actions. Created by every
    /// <see cref="LoopRuntime"/>, so a prediction sandbox runs the same rules. A loop without crimes registers nothing.
    /// <para>
    /// M6 step 7 (ADR-633): when the officer, looking around, sees the suspect the report named, it walks to where it saw it;
    /// if the suspect is still within the arrest distance on arrival it is arrested, fined and put in the cell, and released
    /// at its planned time. Otherwise the officer walks back. No chase, wanted level, trial or prison exists here.
    /// </para>
    /// </summary>
    public sealed class CrimeService : IStateReactionWork, INpcSimulationWork
    {
        private readonly LoopRuntime _loop;

        public CrimeService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Definition = loop.Definition.Crime;
            CheckSaved();
            if (Definition == null) return;
            loop.Simulation.RegisterStateReactionWork(this);
            loop.Simulation.RegisterNpcWork(this);
        }

        /// <summary>The loop's crimes and police, or null.</summary>
        public CrimeDefinition Definition { get; }

        private RuntimeWorldState World => _loop.World;
        private CityDefinition City => _loop.Definition.City;
        private EntityId Officer => Definition.Police.Officer;

        public IReadOnlyList<CrimeRecord> Crimes => World.Crime.Crimes;
        public IReadOnlyList<PoliceCase> Cases => World.Crime.Cases;
        public IReadOnlyList<CustodyRecord> Custodies => World.Crime.Custodies;

        /// <summary>The protagonist's custody going on now, or null (ADR-633).</summary>
        public CustodyRecord HeldCustody => World.Crime.HeldCustody(_loop.Protagonist);

        /// <summary>The cell door is shut while anyone is held (ADR-633).</summary>
        public bool IsCellDoorOpen
        {
            get
            {
                foreach (var custody in World.Crime.Custodies) if (custody.IsHeld) return false;
                return true;
            }
        }

        /// <summary>The trespass going on now, or null.</summary>
        public CrimeRecord OngoingCrime
        {
            get
            {
                if (Definition == null) return null;
                foreach (var trespass in Definition.Trespasses)
                {
                    var open = World.Crime.OpenCrime(_loop.Protagonist, trespass.Facility);
                    if (open != null) return open;
                }

                return null;
            }
        }

        string IStateReactionWork.Name => "Crime.Reactions";

        bool IStateReactionWork.HasWork(RuntimeWorldState world, GameTime time) => Work(time, null);

        void IStateReactionWork.React(StateReactionContext context)
        {
            var change = context.BeginChange();
            if (!Work(context.Now, change)) return;
            var result = context.Commit(change.Build());
            if (!result.IsCommitted) throw new InvalidOperationException($"Crime reaction failed: {result}.");
        }

        /// <summary>Finds (and with <paramref name="change"/> adds) every crime, witness, case, dispatch, sighting and abort due now.</summary>
        private bool Work(GameTime now, WorldChangeSetBuilder change)
        {
            var found = false;
            void Add(WorldOperation operation) { found = true; change?.Add(operation); }

            var protagonist = _loop.Protagonist;
            var hasPosition = InvestigationOperations.TryGetPlayerPosition(World, protagonist, out var player);
            foreach (var trespass in Definition.Trespasses)
            {
                var facility = _loop.Definition.FindFacility(trespass.Facility);
                var site = City.FindSite(facility.Site);
                var inside = FacilityOperations.IsInside(World, protagonist, site)
                    && FacilityOperations.Access(World, facility, protagonist) == FacilityAccess.NotAllowed;
                var open = World.Crime.OpenCrime(protagonist, trespass.Facility);
                if (inside && open == null) Add(CrimeOperations.Begin(protagonist, trespass.Facility));
                else if (!inside && open != null) Add(CrimeOperations.End(open.Id));
                else if (inside && hasPosition && facility.Keeper.IsValid && !World.Crime.HasWitnessed(open.Id, facility.Keeper)
                    && TryGetAbleNpc(facility.Keeper, out var keeper))
                {
                    var eye = keeper.PositionAt(now);
                    if (site.Contains(eye))
                    {
                        var perceived = Horizontal(eye, player) <= trespass.IdentifyDistance ? protagonist : EntityId.None;
                        Add(CrimeOperations.Witness(open.Id, facility.Keeper, perceived, player, Officer, Definition.Police.ReportDelay));
                    }
                }
            }

            var held = World.Crime.HeldCustody(protagonist);
            if (held != null && now >= held.ReleaseAt) Add(CrimeOperations.Release(held.Id));

            var delivered = CrimeOperations.DeliveredReport(World, Officer);
            if (delivered != 0 && Able(Officer)) Add(CrimeOperations.OpenCase(Officer, delivered));

            var dispatch = World.Crime.ActiveDispatch(Officer);
            if (dispatch != null)
            {
                var record = World.Crime.FindCase(dispatch.Case);
                if (!World.Npcs.TryGet(Officer, out var officer) || officer.Status != NpcRoutineStatus.Responding) Add(CrimeOperations.Abort(dispatch.Case));
                else if (dispatch.Phase == DispatchPhase.Inspecting && !record.Spotted.IsValid && hasPosition && Able(Officer)
                    && Horizontal(officer.PositionAt(now), player) <= Definition.Police.SpotDistance && SameSite(officer.PositionAt(now), player))
                {
                    Add(CrimeOperations.Spot(dispatch.Case, protagonist, player));
                    // ADR-633: only the person the report named is followed; a sighting alone makes nobody a suspect.
                    var stop = CrimeOperations.StopShort(dispatch.Scene, player);
                    if (Definition.Custody != null && record.Suspect == protagonist && World.Crime.HeldCustody(protagonist) == null
                        && TryRoute(dispatch.Scene, stop, out var via, out var travel))
                        Add(CrimeOperations.Approach(dispatch.Case, stop, via, travel));
                }
            }
            else if (TryGetAbleNpc(Officer, out var officer) && officer.Status == NpcRoutineStatus.Acting && officer.EndsAt > now
                && Definition.Police.DutyDayOfStep(officer.StepIndex) > 0)
            {
                foreach (var record in World.Crime.Cases)
                {
                    if (record.Status != CaseStatus.Open) continue;
                    var scene = Definition.FindTrespass(record.Place).Scene;
                    Route(officer.Origin, scene, out var via, out var travel);
                    Add(CrimeOperations.BeginDispatch(record.Id, officer.StepIndex, scene, via, travel));
                    break;
                }
            }

            return found;
        }

        public GameTime? NextBoundaryAfter(GameTime time)
        {
            GameTime? next = null;
            var held = World.Crime.HeldCustody(_loop.Protagonist);
            if (held != null && held.ReleaseAt > time) next = held.ReleaseAt;
            var dispatch = World.Crime.ActiveDispatch(Officer);
            if (dispatch == null || !World.Npcs.TryGet(Officer, out var officer) || officer.Status != NpcRoutineStatus.Responding) return next;
            if (officer.EndsAt > time && (next == null || officer.EndsAt < next.Value)) next = officer.EndsAt;
            return next;
        }

        public bool HasActionCompletions(GameTime time)
        {
            var dispatch = World.Crime.ActiveDispatch(Officer);
            return dispatch != null && World.Npcs.TryGet(Officer, out var officer) && officer.Status == NpcRoutineStatus.Responding
                && officer.EndsAt <= time && Able(Officer);
        }

        public void CompleteActions(NpcActionContext context)
        {
            var dispatch = World.Crime.ActiveDispatch(Officer);
            var via = (IReadOnlyList<WorldPosition>)Array.Empty<WorldPosition>();
            var next = GameDuration.Zero;
            if (dispatch.Phase == DispatchPhase.ToScene) next = Definition.Police.InspectTime;
            else if (dispatch.Phase == DispatchPhase.Inspecting || dispatch.Phase == DispatchPhase.Approaching) Route(dispatch.ReturnFrom, dispatch.Post, out via, out next);
            var operation = dispatch.Phase == DispatchPhase.Approaching && CanArrest(dispatch)
                ? CrimeOperations.Arrest(dispatch.Case, Definition.Custody, via, next)
                : CrimeOperations.Advance(dispatch.Case, via, next);
            var result = context.Commit(context.BeginChange().Add(operation).Build());
            if (!result.IsCommitted) throw new InvalidOperationException($"Dispatch leg failed: {result}.");
        }

        public bool HasDecisions(GameTime time) => false;

        public void Decide(GameTime time) { }

        /// <summary>The named suspect it walked to is the living protagonist, not held, standing within the arrest distance (ADR-633).</summary>
        private bool CanArrest(DispatchRecord dispatch)
        {
            var record = World.Crime.FindCase(dispatch.Case);
            var protagonist = _loop.Protagonist;
            return Definition.Custody != null && record.Suspect == protagonist && record.Spotted == protagonist && !World.Health.IsDead(protagonist)
                && World.Crime.HeldCustody(protagonist) == null && World.Transit.RideOf(protagonist) == null && InvestigationOperations.TryGetPlayerPosition(World, protagonist, out var player)
                && Horizontal(player, dispatch.Target) <= Definition.Custody.ArrestDistance;
        }

        private bool TryRoute(WorldPosition from, WorldPosition to, out IReadOnlyList<WorldPosition> via, out GameDuration travel)
        {
            via = Array.Empty<WorldPosition>(); travel = GameDuration.Zero;
            if (!City.TryFindWalkingRoute(from, to, out var route)) return false;
            via = route.Waypoints;
            travel = _loop.Definition.NpcPace.WholeMinutes(route);
            return true;
        }

        private void Route(WorldPosition from, WorldPosition to, out IReadOnlyList<WorldPosition> via, out GameDuration travel)
        {
            if (!City.TryFindWalkingRoute(from, to, out var route)) throw new InvalidOperationException($"No walking route joins {from} and {to}.");
            via = route.Waypoints;
            travel = _loop.Definition.NpcPace.WholeMinutes(route);
        }

        private bool SameSite(WorldPosition a, WorldPosition b) =>
            City.TryLocate(a, out var first) && City.TryLocate(b, out var second) && first.Site == second.Site;

        private bool Able(EntityId actor) => !World.Health.IsDead(actor) && !World.Health.IsIncapacitated(actor);

        private bool TryGetAbleNpc(EntityId actor, out NpcState state)
        {
            state = null;
            return Able(actor) && World.Npcs.TryGet(actor, out state);
        }

        private static double Horizontal(WorldPosition a, WorldPosition b) => CrimeOperations.Horizontal(a, b);

        /// <summary>
        /// A loaded world holds only crimes this loop defines: trespasses by the protagonist, witnessed by the keeper and
        /// reported to the officer after the defined delay, and dispatch legs that the routes, the pace and the inspection
        /// time give, leaving a duty step as it was planned.
        /// </summary>
        private void CheckSaved()
        {
            var store = World.Crime;
            if (Definition == null)
            {
                if (store.Crimes.Count + store.Witnesses.Count + store.Cases.Count + store.Dispatches.Count + store.Custodies.Count != 0)
                    throw new ArgumentException("Saved crimes exist in a loop without crimes.");
                return;
            }

            foreach (var crime in store.Crimes)
                if (crime.Actor != _loop.Protagonist || Definition.FindTrespass(crime.Facility) == null)
                    throw new ArgumentException($"Crime {crime.Id} is not a defined trespass.");
            foreach (var witness in store.Witnesses)
            {
                var crime = store.Crimes[(int)witness.Crime - 1];
                if (_loop.Definition.FindFacility(crime.Facility).Keeper != witness.Witness)
                    throw new ArgumentException($"Crime {crime.Id} was seen by someone else than its keeper.");
                if (witness.Message != 0 && (!CrimeOperations.TryGetReportRoute(World, witness.Message, out var recipient, out var delay) || recipient != Officer
                    || delay != Definition.Police.ReportDelay))
                    throw new ArgumentException($"Crime {crime.Id} was reported another way.");
            }

            foreach (var record in store.Cases)
                if (record.Officer != Officer || Definition.FindTrespass(record.Place) == null)
                    throw new ArgumentException($"Case {record.Id} is not the officer's.");

            NpcRoutineDefinition routine = null;
            foreach (var npc in _loop.Definition.Npcs) if (npc.Actor == Officer) routine = npc;
            foreach (var dispatch in store.Dispatches)
            {
                var record = store.FindCase(dispatch.Case);
                var scene = Definition.FindTrespass(record.Place).Scene;
                if (routine == null || Definition.Police.DutyDayOfStep(dispatch.ResumeStep) == 0 || !dispatch.Post.Equals(Definition.Police.Post)
                    || !dispatch.Scene.Equals(scene) || dispatch.ResumeEndsAt - dispatch.ResumeStartedAt != routine.Steps[dispatch.ResumeStep].ActivityTime
                    || dispatch.ResumeStartedAt < routine.Steps[dispatch.ResumeStep].NotBefore)
                    throw new ArgumentException($"Dispatch for case {dispatch.Case} left another duty.");
                if (!dispatch.IsActive || !World.Npcs.TryGet(Officer, out var officer)) continue;
                var leg = officer.EndsAt - officer.StartedAt;
                IReadOnlyList<WorldPosition> via;
                GameDuration expected;
                if (dispatch.Phase == DispatchPhase.Inspecting) { via = Array.Empty<WorldPosition>(); expected = Definition.Police.InspectTime; }
                else if (dispatch.Phase == DispatchPhase.ToScene) Route(dispatch.Post, dispatch.Scene, out via, out expected);
                else if (dispatch.Phase == DispatchPhase.Approaching) Route(dispatch.Scene, dispatch.Target, out via, out expected);
                else Route(dispatch.ReturnFrom, dispatch.Post, out via, out expected);
                if (leg != expected || !SameCorners(officer.Via, via))
                    throw new ArgumentException($"Dispatch for case {dispatch.Case} walks another way.");
            }

            CheckCustodies();
        }

        private void CheckCustodies()
        {
            var custody = Definition.Custody;
            foreach (var record in World.Crime.Custodies)
                if (custody == null || record.Actor != _loop.Protagonist || record.Officer != Officer || record.ReleaseAt - record.Start != custody.Duration
                    || record.Fine != custody.Fine
                    || (record.FinePaid && (!World.Commerce.TryGetTransaction(CrimeOperations.FineKey(record.Case), out var fine)
                        || fine.AmountOn(custody.FineAccount) != custody.Fine)))
                    throw new ArgumentException($"Custody {record.Id} is not the defined arrest.");
        }

        private static bool SameCorners(IReadOnlyList<WorldPosition> a, IReadOnlyList<WorldPosition> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }
    }
}
