using System;
using System.Collections.Generic;
using System.Globalization;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Crime
{
    /// <summary>
    /// The actual crime, its witness, the report, the police case and the officer's dispatch (ADR-632, Handover 16-13 복원
    /// 요약). Each is its own record: the actual crime never changes because of what anyone saw, and the case holds only what
    /// the officer learned from the report and its own eyes. Since ADR-633 the officer also walks to the suspect a report named
    /// when it sees that suspect itself, and arrests it there: custody, the fine (in the same change, through the ledger) and
    /// moving the person into the cell. Trials, sentences and prison are not here.
    /// </summary>
    public static class CrimeOperations
    {
        public static WorldOperation Begin(EntityId actor, EntityId facility) => new BeginOperation(actor, facility);
        public static WorldOperation End(long crime) => new EndOperation(crime);

        /// <summary>
        /// <paramref name="witness"/> sees crime <paramref name="crime"/>, recognising <paramref name="perceived"/> (None for
        /// "someone") at <paramref name="at"/>, and reports it to <paramref name="officer"/> after <paramref name="delay"/>
        /// unless the officer is dead (then nobody is told).
        /// </summary>
        public static WorldOperation Witness(long crime, EntityId witness, EntityId perceived, WorldPosition at, EntityId officer, GameDuration delay) =>
            new WitnessOperation(crime, witness, perceived, at, officer, delay);

        /// <summary>The officer reads a delivered report and opens a case from what it says.</summary>
        public static WorldOperation OpenCase(EntityId officer, long message) => new OpenCaseOperation(officer, message);

        /// <summary>The officer leaves duty step <paramref name="resumeStep"/> and walks to <paramref name="scene"/>.</summary>
        public static WorldOperation BeginDispatch(long @case, int resumeStep, WorldPosition scene, IReadOnlyList<WorldPosition> via, GameDuration travel) =>
            new DispatchOperation(@case, resumeStep, scene, via, travel);

        /// <summary>
        /// Ends the officer's current leg: arrived at the scene → looks around for <paramref name="next"/>; looked → walks
        /// back along <paramref name="via"/> for <paramref name="next"/>; back at the post → resumes its duty step.
        /// </summary>
        public static WorldOperation Advance(long @case, IReadOnlyList<WorldPosition> via, GameDuration next) => new AdvanceOperation(@case, via, next);

        /// <summary>While looking around, the officer sees <paramref name="actor"/> at <paramref name="at"/>.</summary>
        public static WorldOperation Spot(long @case, EntityId actor, WorldPosition at) => new SpotOperation(@case, actor, at);

        /// <summary>The officer stopped responding (died or hurt): the trip ends and the case is open again (unless it arrested).</summary>
        public static WorldOperation Abort(long @case) => new AbortOperation(@case);

        /// <summary>
        /// While looking around, the officer saw the suspect the report named and walks along <paramref name="via"/> towards where it
        /// saw it, stopping at <paramref name="target"/> (<see cref="StopShort"/>), for <paramref name="travel"/> (ADR-633).
        /// </summary>
        public static WorldOperation Approach(long @case, WorldPosition target, IReadOnlyList<WorldPosition> via, GameDuration travel) =>
            new ApproachOperation(@case, target, via, travel);

        /// <summary>
        /// Having reached <see cref="DispatchRecord.Target"/>, the officer arrests the suspect standing within the arrest distance
        /// (ADR-633): custody until <see cref="CustodyDefinition.Duration"/> later, the fine paid from the wallet if it can
        /// (recorded unpaid otherwise), the person put in the cell, and the officer walks back along <paramref name="via"/>.
        /// </summary>
        public static WorldOperation Arrest(long @case, CustodyDefinition custody, IReadOnlyList<WorldPosition> via, GameDuration travel) =>
            new ArrestOperation(@case, custody, via, travel);

        /// <summary>The held person's planned release time has come: custody ends and the cell door opens (ADR-633).</summary>
        public static WorldOperation Release(long custody) => new ReleaseOperation(custody);

        /// <summary>The ledger key of the fine charged for a case (ADR-633).</summary>
        public static string FineKey(long @case) => "Fine:Case" + @case.ToString(CultureInfo.InvariantCulture);
        public static string FineCause(long @case) => "Crime.Arrest:Case" + @case.ToString(CultureInfo.InvariantCulture);

        /// <summary>How far short of the seen suspect the officer stops, so it does not walk into the person (ADR-633).</summary>
        public const float ApproachStandOff = 1f;

        /// <summary>Where an officer walking from <paramref name="from"/> towards <paramref name="seen"/> stops: <see cref="ApproachStandOff"/> short of it.</summary>
        public static WorldPosition StopShort(WorldPosition from, WorldPosition seen)
        {
            var d = Horizontal(from, seen);
            if (d <= ApproachStandOff) return from;
            var t = (float)((d - ApproachStandOff) / d);
            return new WorldPosition(from.X + (seen.X - from.X) * t, from.Y + (seen.Y - from.Y) * t, from.Z + (seen.Z - from.Z) * t);
        }

        /// <summary>Horizontal distance in metres.</summary>
        public static double Horizontal(WorldPosition a, WorldPosition b)
        {
            var dx = (double)a.X - b.X;
            var dz = (double)a.Z - b.Z;
            return Math.Sqrt((dx * dx) + (dz * dz));
        }

        public static KnowledgeKey ReportKey(EntityId facility, long crime) =>
            new KnowledgeKey("Crime.Trespass." + Id(facility) + "." + crime.ToString(CultureInfo.InvariantCulture));

        public static string WitnessOccurrence(long crime, EntityId witness) => "Crime." + crime.ToString(CultureInfo.InvariantCulture) + ".Witness." + Id(witness);

        /// <summary>What a witness says: whom it recognised (0 for someone) and where.</summary>
        public static string ReportValue(EntityId perceived, WorldPosition at) =>
            perceived.Value.ToString(CultureInfo.InvariantCulture) + "|" + at.X.ToString("R", CultureInfo.InvariantCulture) + ","
            + at.Y.ToString("R", CultureInfo.InvariantCulture) + "," + at.Z.ToString("R", CultureInfo.InvariantCulture);

        public static bool TryParseReport(KnowledgeKey key, string value, out EntityId place, out EntityId suspect, out WorldPosition at)
        {
            place = EntityId.None; suspect = EntityId.None; at = default;
            var k = key.Value.Split('.');
            if (k.Length != 4 || k[0] != "Crime" || k[1] != "Trespass" || !long.TryParse(k[2], NumberStyles.None, CultureInfo.InvariantCulture, out var facility)
                || facility <= 0 || value == null) return false;
            var parts = value.Split('|');
            if (parts.Length != 2 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var who)) return false;
            var xyz = parts[1].Split(',');
            if (xyz.Length != 3 || !float.TryParse(xyz[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !float.TryParse(xyz[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                || !float.TryParse(xyz[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) return false;
            place = new EntityId(facility);
            suspect = who == 0 ? EntityId.None : new EntityId(who);
            at = new WorldPosition(x, y, z);
            return true;
        }

        /// <summary>The witness record whose report is <paramref name="message"/>, or null.</summary>
        public static CrimeWitnessRecord ReportOf(RuntimeWorldState world, long message)
        {
            if (message <= 0) return null;
            foreach (var record in world.Crime.Witnesses) if (record.Message == message) return record;
            return null;
        }

        /// <summary>The first report delivered to <paramref name="officer"/> that no case was opened from yet, or 0.</summary>
        public static long DeliveredReport(RuntimeWorldState world, EntityId officer)
        {
            foreach (var record in world.Crime.Witnesses)
                if (record.Message != 0 && world.Crime.FindCaseOfMessage(record.Message) == null && world.Communication.TryGet(record.Message, out var message)
                    && message.Status == MessageStatus.Delivered && message.Recipient == officer) return record.Message;
            return 0;
        }

        /// <summary>Who a report was sent to and how long its delivery took.</summary>
        public static bool TryGetReportRoute(RuntimeWorldState world, long message, out EntityId recipient, out GameDuration delay)
        {
            recipient = EntityId.None; delay = GameDuration.Zero;
            if (!world.Communication.TryGet(message, out var record)) return false;
            recipient = record.Recipient;
            delay = record.DueAt - record.SentAt;
            return true;
        }

        private static string Id(EntityId id) => id.Value.ToString(CultureInfo.InvariantCulture);

        private static bool Able(RuntimeWorldState world, EntityId actor) => !world.Health.IsDead(actor) && !world.Health.IsIncapacitated(actor);

        private static void SetNpc(RuntimeWorldState world, WorldOperationContext context, NpcState before, NpcState after, WorldEventType type)
        {
            world.Npcs.Set(after);
            context.RecordUndo(() => world.Npcs.Set(before));
            context.Emit(type, after.Actor);
        }

        private static void SetCase(RuntimeWorldState world, WorldOperationContext context, PoliceCase before, PoliceCase after)
        {
            world.Crime.ReplaceCase(after);
            context.RecordUndo(() => world.Crime.ReplaceCase(before));
            context.Emit(WorldEventType.PoliceCaseChanged, after.Officer, after.Suspect);
        }

        private static void SetDispatch(RuntimeWorldState world, WorldOperationContext context, DispatchRecord before, DispatchRecord after)
        {
            var index = world.Crime.IndexOf(before);
            world.Crime.ReplaceDispatch(index, after);
            context.RecordUndo(() => world.Crime.ReplaceDispatch(index, before));
        }

        private static bool Active(RuntimeWorldState world, long @case, out PoliceCase record, out DispatchRecord dispatch, out NpcState officer)
        {
            record = world.Crime.FindCase(@case);
            dispatch = record == null ? null : world.Crime.FindDispatch(@case);
            officer = null;
            return dispatch != null && dispatch.IsActive && world.Npcs.TryGet(dispatch.Officer, out officer);
        }

        private sealed class BeginOperation : WorldOperation
        {
            private readonly EntityId _actor, _facility;
            public BeginOperation(EntityId actor, EntityId facility) { _actor = actor; _facility = facility; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!world.Entities.TryGetKind(_actor, out var kind) || kind != EntityKind.Actor || !world.Facilities.TryGet(_facility, out _)
                    || world.Crime.OpenCrime(_actor, _facility) != null) return WorldRuleViolation.InvalidCrime;
                var crime = new CrimeRecord(world.Crime.Crimes.Count + 1, _actor, _facility, context.Time, default, true);
                world.Crime.Append(crime);
                context.RecordUndo(() => world.Crime.RemoveLastCrime());
                context.Emit(WorldEventType.CrimeChanged, _actor, _facility);
                return WorldRuleViolation.None;
            }
        }

        private sealed class EndOperation : WorldOperation
        {
            private readonly long _crime;
            public EndOperation(long crime) => _crime = crime;
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_crime <= 0 || _crime > world.Crime.Crimes.Count) return WorldRuleViolation.InvalidCrime;
                var before = world.Crime.Crimes[(int)_crime - 1];
                if (!before.IsOpen) return WorldRuleViolation.InvalidCrime;
                var index = (int)_crime - 1;
                world.Crime.ReplaceCrime(index, before.Closed(context.Time));
                context.RecordUndo(() => world.Crime.ReplaceCrime(index, before));
                context.Emit(WorldEventType.CrimeChanged, before.Actor, before.Facility);
                return WorldRuleViolation.None;
            }
        }

        private sealed class WitnessOperation : WorldOperation
        {
            private readonly long _crime;
            private readonly EntityId _witness, _perceived, _officer;
            private readonly WorldPosition _at;
            private readonly GameDuration _delay;
            public WitnessOperation(long crime, EntityId witness, EntityId perceived, WorldPosition at, EntityId officer, GameDuration delay)
            { _crime = crime; _witness = witness; _perceived = perceived; _at = at; _officer = officer; _delay = delay; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_crime <= 0 || _crime > world.Crime.Crimes.Count || _delay == GameDuration.Zero) return WorldRuleViolation.InvalidCrime;
                var crime = world.Crime.Crimes[(int)_crime - 1];
                if (!crime.IsOpen || world.Crime.HasWitnessed(_crime, _witness) || !world.Npcs.TryGet(_witness, out var npc) || !Able(world, _witness)
                    || (_perceived.IsValid && _perceived != crime.Actor)) return WorldRuleViolation.InvalidCrime;

                var key = ReportKey(crime.Facility, crime.Id);
                var value = ReportValue(_perceived, _at);
                var observation = new ObservationRecord(world.KnowledgeSources.NextObservationId, _witness, key, value, context.Time, npc.PositionAt(context.Time),
                    WitnessOccurrence(crime.Id, _witness));
                world.KnowledgeSources.Add(observation);
                context.RecordUndo(() => world.KnowledgeSources.RemoveObservation(observation.Id));
                context.Emit(WorldEventType.ObservationRecorded, _witness);
                var claimId = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(claimId, key, value, _witness, context.Time, KnowledgeTemporalScope.CurrentLoop, context.Time.Milliseconds, observation.Id, 0, claimId);
                ClaimOperations.AddClaim(world, context, claim);
                ClaimOperations.LearnClaim(world, context, _witness, claim, KnowledgeChannel.Observation, KnowledgeVerification.DirectObservation);

                long message = 0;
                if (_officer.IsValid && _officer != _witness && world.Npcs.TryGet(_officer, out _) && !world.Health.IsDead(_officer))
                {
                    message = world.Communication.NextId;
                    var violation = CommunicationOperations.Send(_witness, _officer, claimId, _delay).Apply(world, context);
                    if (violation != WorldRuleViolation.None) return violation;
                }

                var record = new CrimeWitnessRecord(crime.Id, _witness, context.Time, _perceived, observation.Id, claimId, message);
                world.Crime.Append(record);
                context.RecordUndo(() => world.Crime.RemoveLastWitness());
                context.Emit(WorldEventType.CrimeChanged, crime.Actor, crime.Facility);
                return WorldRuleViolation.None;
            }
        }

        private sealed class OpenCaseOperation : WorldOperation
        {
            private readonly EntityId _officer;
            private readonly long _message;
            public OpenCaseOperation(EntityId officer, long message) { _officer = officer; _message = message; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (ReportOf(world, _message) == null || world.Crime.FindCaseOfMessage(_message) != null || !Able(world, _officer)
                    || !world.Communication.TryGet(_message, out var message) || message.Recipient != _officer || message.Status != MessageStatus.Delivered)
                    return WorldRuleViolation.InvalidCrime;
                var violation = CommunicationOperations.Read(_officer, _message).Apply(world, context);
                if (violation != WorldRuleViolation.None) return violation;
                if (!world.Communication.TryGet(_message, out var read) || !world.KnowledgeSources.TryGetClaim(read.ReadClaimId, out var claim)
                    || !TryParseReport(claim.Key, claim.Value, out var place, out var suspect, out var at)) return WorldRuleViolation.InvalidCrime;
                var record = new PoliceCase(world.Crime.Cases.Count + 1, _officer, _message, place, suspect, at, message.SentAt, CaseStatus.Open, context.Time,
                    EntityId.None, default);
                world.Crime.Append(record);
                context.RecordUndo(() => world.Crime.RemoveLastCase());
                context.Emit(WorldEventType.PoliceCaseChanged, _officer, suspect);
                return WorldRuleViolation.None;
            }
        }

        private sealed class DispatchOperation : WorldOperation
        {
            private readonly long _case;
            private readonly int _resumeStep;
            private readonly WorldPosition _scene;
            private readonly IReadOnlyList<WorldPosition> _via;
            private readonly GameDuration _travel;
            public DispatchOperation(long @case, int resumeStep, WorldPosition scene, IReadOnlyList<WorldPosition> via, GameDuration travel)
            { _case = @case; _resumeStep = resumeStep; _scene = scene; _via = via; _travel = travel; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var record = world.Crime.FindCase(_case);
                if (record == null || record.Status != CaseStatus.Open || _travel == GameDuration.Zero || world.Crime.ActiveDispatch(record.Officer) != null
                    || !Able(world, record.Officer) || !world.Npcs.TryGet(record.Officer, out var officer) || officer.Status != NpcRoutineStatus.Acting
                    || officer.StepIndex != _resumeStep || officer.EndsAt <= context.Time) return WorldRuleViolation.InvalidCrime;
                var post = officer.Origin;
                var dispatch = new DispatchRecord(_case, record.Officer, DispatchPhase.ToScene, _resumeStep, officer.StartedAt, officer.EndsAt, post, _scene, context.Time);
                world.Crime.Append(dispatch);
                context.RecordUndo(() => world.Crime.RemoveLastDispatch());
                SetNpc(world, context, officer, new NpcState(officer.Actor, officer.Routine, officer.StepCount, officer.StepIndex, NpcRoutineStatus.Responding,
                    post, _scene, context.Time, context.Time + _travel, _via), WorldEventType.NpcTravelStarted);
                SetCase(world, context, record, record.With(CaseStatus.Responding));
                return WorldRuleViolation.None;
            }
        }

        private sealed class AdvanceOperation : WorldOperation
        {
            private readonly long _case;
            private readonly IReadOnlyList<WorldPosition> _via;
            private readonly GameDuration _next;
            public AdvanceOperation(long @case, IReadOnlyList<WorldPosition> via, GameDuration next) { _case = @case; _via = via; _next = next; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!Active(world, _case, out var record, out var dispatch, out var officer) || officer.Status != NpcRoutineStatus.Responding
                    || context.Time < officer.EndsAt || !Able(world, officer.Actor)) return WorldRuleViolation.InvalidCrime;
                NpcState next;
                DispatchPhase phase;
                switch (dispatch.Phase)
                {
                    case DispatchPhase.ToScene:
                        if (_next == GameDuration.Zero) return WorldRuleViolation.InvalidCrime;
                        phase = DispatchPhase.Inspecting;
                        next = new NpcState(officer.Actor, officer.Routine, officer.StepCount, officer.StepIndex, NpcRoutineStatus.Responding,
                            dispatch.Scene, dispatch.Scene, context.Time, context.Time + _next);
                        break;
                    case DispatchPhase.Inspecting:
                    case DispatchPhase.Approaching:
                        // Looked around, or reached where the suspect was and it is not there (ADR-633): walk back.
                        if (_next == GameDuration.Zero) return WorldRuleViolation.InvalidCrime;
                        phase = DispatchPhase.Returning;
                        next = new NpcState(officer.Actor, officer.Routine, officer.StepCount, officer.StepIndex, NpcRoutineStatus.Responding,
                            dispatch.ReturnFrom, dispatch.Post, context.Time, context.Time + _next, _via);
                        break;
                    default:
                        // Back at the post: the duty step it left goes on as it was planned, and ends now if its time has passed.
                        phase = DispatchPhase.Done;
                        next = new NpcState(officer.Actor, officer.Routine, officer.StepCount, dispatch.ResumeStep, NpcRoutineStatus.Acting,
                            dispatch.Post, dispatch.Post, dispatch.ResumeStartedAt, dispatch.ResumeEndsAt);
                        if (record.Status != CaseStatus.Arrested) SetCase(world, context, record, record.With(CaseStatus.Inspected));
                        break;
                }

                SetDispatch(world, context, dispatch, dispatch.With(phase));
                SetNpc(world, context, officer, next, phase == DispatchPhase.Inspecting || phase == DispatchPhase.Done ? WorldEventType.NpcArrived : WorldEventType.NpcTravelStarted);
                return WorldRuleViolation.None;
            }
        }

        private sealed class SpotOperation : WorldOperation
        {
            private readonly long _case;
            private readonly EntityId _actor;
            private readonly WorldPosition _at;
            public SpotOperation(long @case, EntityId actor, WorldPosition at) { _case = @case; _actor = actor; _at = at; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!Active(world, _case, out var record, out var dispatch, out _) || dispatch.Phase != DispatchPhase.Inspecting || record.Spotted.IsValid
                    || !_actor.IsValid || _actor == record.Officer) return WorldRuleViolation.InvalidCrime;
                SetCase(world, context, record, record.WithSighting(_actor, _at, context.Time));
                return WorldRuleViolation.None;
            }
        }

        private sealed class AbortOperation : WorldOperation
        {
            private readonly long _case;
            public AbortOperation(long @case) => _case = @case;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var record = world.Crime.FindCase(_case);
                var dispatch = record == null ? null : world.Crime.FindDispatch(_case);
                if (dispatch == null || !dispatch.IsActive || (world.Npcs.TryGet(dispatch.Officer, out var officer) && officer.Status == NpcRoutineStatus.Responding))
                    return WorldRuleViolation.InvalidCrime;
                SetDispatch(world, context, dispatch, dispatch.With(DispatchPhase.Aborted));
                if (record.Status != CaseStatus.Arrested) SetCase(world, context, record, record.With(CaseStatus.Open));
                return WorldRuleViolation.None;
            }
        }

        private sealed class ApproachOperation : WorldOperation
        {
            private readonly long _case;
            private readonly WorldPosition _target;
            private readonly IReadOnlyList<WorldPosition> _via;
            private readonly GameDuration _travel;
            public ApproachOperation(long @case, WorldPosition target, IReadOnlyList<WorldPosition> via, GameDuration travel)
            { _case = @case; _target = target; _via = via ?? Array.Empty<WorldPosition>(); _travel = travel; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!Active(world, _case, out var record, out var dispatch, out var officer) || dispatch.Phase != DispatchPhase.Inspecting
                    || officer.Status != NpcRoutineStatus.Responding || !record.Suspect.IsValid || record.Spotted != record.Suspect
                    || record.SpottedAt != context.Time || !StopShort(dispatch.Scene, record.LastKnown).Equals(_target) || _travel == GameDuration.Zero
                    || !Able(world, officer.Actor))
                    return WorldRuleViolation.InvalidCustody;
                SetDispatch(world, context, dispatch, dispatch.Approach(_target));
                SetNpc(world, context, officer, new NpcState(officer.Actor, officer.Routine, officer.StepCount, officer.StepIndex, NpcRoutineStatus.Responding,
                    dispatch.Scene, _target, context.Time, context.Time + _travel, _via), WorldEventType.NpcTravelStarted);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ArrestOperation : WorldOperation
        {
            private readonly long _case;
            private readonly CustodyDefinition _custody;
            private readonly IReadOnlyList<WorldPosition> _via;
            private readonly GameDuration _travel;
            public ArrestOperation(long @case, CustodyDefinition custody, IReadOnlyList<WorldPosition> via, GameDuration travel)
            { _case = @case; _custody = custody; _via = via ?? Array.Empty<WorldPosition>(); _travel = travel; }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_custody == null || _travel == GameDuration.Zero || !Active(world, _case, out var record, out var dispatch, out var officer)
                    || dispatch.Phase != DispatchPhase.Approaching || officer.Status != NpcRoutineStatus.Responding || context.Time < officer.EndsAt
                    || !Able(world, officer.Actor)) return WorldRuleViolation.InvalidCustody;
                var suspect = record.Suspect;
                var pose = world.PlayerPose.Current;
                // Only the protagonist has a body the officer can reach; it must be the person the report named and it saw.
                if (!suspect.IsValid || suspect != world.LoopState.Protagonist || record.Spotted != suspect || world.Health.IsDead(suspect)
                    || world.Crime.HeldCustody(suspect) != null || world.Transit.RideOf(suspect) != null || pose == null || pose.Actor != suspect
                    || Horizontal(pose.Pose.Position, dispatch.Target) > _custody.ArrestDistance) return WorldRuleViolation.InvalidCustody;

                var paid = world.Commerce.TryGetAccount(CommerceDefinition.PlayerAccount, out var wallet) && wallet.Owner == suspect
                    && wallet.Balance >= _custody.Fine;
                if (paid)
                {
                    var violation = CommerceOperations.Transfer(FineKey(_case), FineCause(_case), LedgerKind.Fine, CommerceDefinition.PlayerAccount,
                        _custody.FineAccount, _custody.Fine, default, "Case" + _case.ToString(CultureInfo.InvariantCulture)).Apply(world, context);
                    if (violation != WorldRuleViolation.None) return violation;
                }

                var custody = new CustodyRecord(world.Crime.Custodies.Count + 1, suspect, officer.Actor, _case, context.Time, context.Time + _custody.Duration,
                    CustodyStatus.Held, default, _custody.Fine, paid);
                world.Crime.Append(custody);
                context.RecordUndo(() => world.Crime.RemoveLastCustody());
                context.Emit(WorldEventType.CustodyChanged, suspect, officer.Actor);
                var moved = PlayerPoseOperations.Relocate(suspect, _custody.Cell).Apply(world, context);
                if (moved != WorldRuleViolation.None) return moved;

                SetCase(world, context, record, record.With(CaseStatus.Arrested));
                SetDispatch(world, context, dispatch, dispatch.With(DispatchPhase.Returning));
                SetNpc(world, context, officer, new NpcState(officer.Actor, officer.Routine, officer.StepCount, officer.StepIndex, NpcRoutineStatus.Responding,
                    dispatch.Target, dispatch.Post, context.Time, context.Time + _travel, _via), WorldEventType.NpcTravelStarted);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ReleaseOperation : WorldOperation
        {
            private readonly long _custody;
            public ReleaseOperation(long custody) => _custody = custody;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_custody <= 0 || _custody > world.Crime.Custodies.Count) return WorldRuleViolation.InvalidCustody;
                var before = world.Crime.Custodies[(int)_custody - 1];
                if (!before.IsHeld || context.Time < before.ReleaseAt) return WorldRuleViolation.InvalidCustody;
                world.Crime.ReplaceCustody(before.Released(context.Time));
                context.RecordUndo(() => world.Crime.ReplaceCustody(before));
                context.Emit(WorldEventType.CustodyChanged, before.Actor, before.Officer);
                return WorldRuleViolation.None;
            }
        }
    }
}
