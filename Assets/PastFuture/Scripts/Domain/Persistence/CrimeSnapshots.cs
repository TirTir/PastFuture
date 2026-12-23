using System;
using System.Collections.Generic;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Crime;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    /// <summary>World schema 28 (ADR-632), custodies since 29 (ADR-633). Always present; empty arrays when nothing happened.</summary>
    public sealed class CrimeStoreData
    {
        public CrimeData[] Crimes { get; set; }
        public CrimeWitnessData[] Witnesses { get; set; }
        public PoliceCaseData[] Cases { get; set; }
        public DispatchData[] Dispatches { get; set; }
        public CustodyData[] Custodies { get; set; }
    }

    public sealed class CustodyData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public long Officer { get; set; }
        public long Case { get; set; }
        public long Start { get; set; }
        public long ReleaseAt { get; set; }
        public int Status { get; set; }
        public long ReleasedAt { get; set; }
        public long Fine { get; set; }
        public bool FinePaid { get; set; }
    }

    public sealed class CrimeData
    {
        public long Id { get; set; }
        public long Actor { get; set; }
        public long Facility { get; set; }
        public long Start { get; set; }
        public long End { get; set; }
        public bool IsOpen { get; set; }
    }

    public sealed class CrimeWitnessData
    {
        public long Crime { get; set; }
        public long Witness { get; set; }
        public long Time { get; set; }
        public long Perceived { get; set; }
        public long Observation { get; set; }
        public long Claim { get; set; }
        public long Message { get; set; }
    }

    public sealed class PoliceCaseData
    {
        public long Id { get; set; }
        public long Officer { get; set; }
        public long Message { get; set; }
        public long Place { get; set; }
        public long Suspect { get; set; }
        public PositionData LastKnown { get; set; }
        public long LastKnownAt { get; set; }
        public int Status { get; set; }
        public long OpenedAt { get; set; }
        public long Spotted { get; set; }
        public long SpottedAt { get; set; }
    }

    public sealed class DispatchData
    {
        public long Case { get; set; }
        public long Officer { get; set; }
        public int Phase { get; set; }
        public int ResumeStep { get; set; }
        public long ResumeStartedAt { get; set; }
        public long ResumeEndsAt { get; set; }
        public PositionData Post { get; set; }
        public PositionData Scene { get; set; }
        public long StartedAt { get; set; }
        public bool Approached { get; set; }
        public PositionData Target { get; set; }
    }

    /// <summary>
    /// Saves actual crimes, witnesses, police cases and dispatches (ADR-632). <see cref="Validate"/> checks what holds without
    /// the definition: ordered ids, that each witness's claim and report are the ones it made, that each case says what its
    /// report says, and that a dispatch under way is the officer's actual state. Leg times and routes are checked by the loop.
    /// </summary>
    public static class CrimeSnapshots
    {
        public static CrimeStoreData Capture(CrimeStore store)
        {
            var crimes = new List<CrimeData>();
            foreach (var c in store.Crimes)
                crimes.Add(new CrimeData { Id = c.Id, Actor = c.Actor.Value, Facility = c.Facility.Value, Start = c.Start.Milliseconds, End = c.End.Milliseconds, IsOpen = c.IsOpen });
            var witnesses = new List<CrimeWitnessData>();
            foreach (var w in store.Witnesses)
                witnesses.Add(new CrimeWitnessData { Crime = w.Crime, Witness = w.Witness.Value, Time = w.Time.Milliseconds, Perceived = w.Perceived.Value,
                    Observation = w.Observation, Claim = w.Claim, Message = w.Message });
            var cases = new List<PoliceCaseData>();
            foreach (var c in store.Cases)
                cases.Add(new PoliceCaseData { Id = c.Id, Officer = c.Officer.Value, Message = c.Message, Place = c.Place.Value, Suspect = c.Suspect.Value,
                    LastKnown = Position(c.LastKnown), LastKnownAt = c.LastKnownAt.Milliseconds, Status = (int)c.Status, OpenedAt = c.OpenedAt.Milliseconds,
                    Spotted = c.Spotted.Value, SpottedAt = c.SpottedAt.Milliseconds });
            var dispatches = new List<DispatchData>();
            foreach (var d in store.Dispatches)
                dispatches.Add(new DispatchData { Case = d.Case, Officer = d.Officer.Value, Phase = (int)d.Phase, ResumeStep = d.ResumeStep,
                    ResumeStartedAt = d.ResumeStartedAt.Milliseconds, ResumeEndsAt = d.ResumeEndsAt.Milliseconds, Post = Position(d.Post), Scene = Position(d.Scene),
                    StartedAt = d.StartedAt.Milliseconds, Approached = d.Approached, Target = Position(d.Target) });
            var custodies = new List<CustodyData>();
            foreach (var c in store.Custodies)
                custodies.Add(new CustodyData { Id = c.Id, Actor = c.Actor.Value, Officer = c.Officer.Value, Case = c.Case, Start = c.Start.Milliseconds,
                    ReleaseAt = c.ReleaseAt.Milliseconds, Status = (int)c.Status, ReleasedAt = c.ReleasedAt.Milliseconds, Fine = c.Fine, FinePaid = c.FinePaid });
            return new CrimeStoreData { Crimes = crimes.ToArray(), Witnesses = witnesses.ToArray(), Cases = cases.ToArray(), Dispatches = dispatches.ToArray(),
                Custodies = custodies.ToArray() };
        }

        public static void Restore(CrimeStore store, CrimeStoreData data)
        {
            WorldSnapshot.Require(data, "crimes");
            try
            {
                foreach (var c in WorldSnapshot.Require(data.Crimes, "crime records"))
                {
                    WorldSnapshot.Require(c, "crime record");
                    if (c.Id != store.Crimes.Count + 1) throw new SnapshotException($"Crime {c.Id} is out of order.");
                    store.Append(new CrimeRecord(c.Id, new EntityId(c.Actor), new EntityId(c.Facility), new GameTime(c.Start), new GameTime(c.End), c.IsOpen));
                }

                foreach (var w in WorldSnapshot.Require(data.Witnesses, "crime witnesses"))
                {
                    WorldSnapshot.Require(w, "crime witness");
                    store.Append(new CrimeWitnessRecord(w.Crime, new EntityId(w.Witness), new GameTime(w.Time), OrNone(w.Perceived), w.Observation, w.Claim, w.Message));
                }

                foreach (var c in WorldSnapshot.Require(data.Cases, "police cases"))
                {
                    WorldSnapshot.Require(c, "police case");
                    if (c.Id != store.Cases.Count + 1) throw new SnapshotException($"Case {c.Id} is out of order.");
                    store.Append(new PoliceCase(c.Id, new EntityId(c.Officer), c.Message, new EntityId(c.Place), OrNone(c.Suspect),
                        Position(WorldSnapshot.Require(c.LastKnown, "last known position")), new GameTime(c.LastKnownAt), WorldSnapshot.Enum<CaseStatus>(c.Status),
                        new GameTime(c.OpenedAt), OrNone(c.Spotted), new GameTime(c.SpottedAt)));
                }

                foreach (var d in WorldSnapshot.Require(data.Dispatches, "dispatches"))
                {
                    WorldSnapshot.Require(d, "dispatch");
                    store.Append(new DispatchRecord(d.Case, new EntityId(d.Officer), WorldSnapshot.Enum<DispatchPhase>(d.Phase), d.ResumeStep,
                        new GameTime(d.ResumeStartedAt), new GameTime(d.ResumeEndsAt), Position(WorldSnapshot.Require(d.Post, "post")),
                        Position(WorldSnapshot.Require(d.Scene, "scene")), new GameTime(d.StartedAt), d.Approached,
                        Position(WorldSnapshot.Require(d.Target, "approach target"))));
                }

                foreach (var c in WorldSnapshot.Require(data.Custodies, "custodies"))
                {
                    WorldSnapshot.Require(c, "custody");
                    if (c.Id != store.Custodies.Count + 1) throw new SnapshotException($"Custody {c.Id} is out of order.");
                    store.Append(new CustodyRecord(c.Id, new EntityId(c.Actor), new EntityId(c.Officer), c.Case, new GameTime(c.Start), new GameTime(c.ReleaseAt),
                        WorldSnapshot.Enum<CustodyStatus>(c.Status), new GameTime(c.ReleasedAt), c.Fine, c.FinePaid));
                }
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Invalid crime snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Crime;
            var now = world.LastCommitTime;
            bool Actor(EntityId id) => world.Entities.TryGetKind(id, out var kind) && kind == EntityKind.Actor;

            var open = new HashSet<(EntityId, EntityId)>();
            for (var i = store.Crimes.Count - 1; i >= 0; i--)
            {
                var c = store.Crimes[i];
                if (!Actor(c.Actor) || !world.Facilities.TryGet(c.Facility, out _) || c.Start > now || (!c.IsOpen && c.End > now))
                    errors.Add($"Invalid crime {c.Id}.");
                // Only the latest crime of an actor in a place may still go on.
                if (!open.Add((c.Actor, c.Facility)) && c.IsOpen) errors.Add($"Crime {c.Id} goes on behind a later one.");
            }

            var witnessed = new HashSet<(long, EntityId)>();
            var reports = new HashSet<long>();
            foreach (var w in store.Witnesses)
            {
                var crime = w.Crime <= store.Crimes.Count ? store.Crimes[(int)w.Crime - 1] : null;
                if (crime == null || !witnessed.Add((w.Crime, w.Witness)) || !Actor(w.Witness) || w.Time < crime.Start || (!crime.IsOpen && w.Time > crime.End)
                    || w.Time > now || (w.Perceived.IsValid && w.Perceived != crime.Actor))
                {
                    errors.Add($"Invalid witness of crime {w.Crime}.");
                    continue;
                }

                var key = CrimeOperations.ReportKey(crime.Facility, crime.Id);
                if (!world.KnowledgeSources.TryGetObservation(w.Observation, out var o) || o.Observer != w.Witness || o.Key != key || o.Time != w.Time
                    || o.Occurrence != CrimeOperations.WitnessOccurrence(crime.Id, w.Witness)
                    || !CrimeOperations.TryParseReport(o.Key, o.Value, out var place, out var perceived, out _) || place != crime.Facility || perceived != w.Perceived
                    || !world.KnowledgeSources.TryGetClaim(w.Claim, out var claim) || claim.ObservationId != w.Observation || claim.Speaker != w.Witness)
                    errors.Add($"Witness {w.Witness} of crime {w.Crime} has another observation or claim.");
                if (w.Message != 0 && (!reports.Add(w.Message) || !world.Communication.TryGet(w.Message, out var m) || m.Sender != w.Witness
                    || m.ClaimId != w.Claim || m.SentAt != w.Time))
                    errors.Add($"Witness {w.Witness} of crime {w.Crime} sent another report.");
            }

            var messages = new HashSet<long>();
            foreach (var c in store.Cases)
            {
                var report = CrimeOperations.ReportOf(world, c.Message);
                if (report == null || !messages.Add(c.Message) || !world.Communication.TryGet(c.Message, out var m) || m.Recipient != c.Officer
                    || m.Status != MessageStatus.Read || m.ReadAt != c.OpenedAt || c.OpenedAt > now || c.LastKnownAt > now
                    || !world.KnowledgeSources.TryGetClaim(m.ReadClaimId, out var read)
                    || !CrimeOperations.TryParseReport(read.Key, read.Value, out var place, out var suspect, out var at)
                    || place != c.Place || suspect != c.Suspect
                    || (c.Spotted != c.Suspect || !c.Spotted.IsValid ? !c.LastKnown.Equals(at) || c.LastKnownAt != m.SentAt : c.LastKnownAt != c.SpottedAt))
                {
                    errors.Add($"Case {c.Id} differs from its report.");
                    continue;
                }

                var dispatch = store.FindDispatch(c.Id);
                var expected = store.CustodyOfCase(c.Id) != null ? CaseStatus.Arrested
                    : dispatch == null || dispatch.Phase == DispatchPhase.Aborted ? CaseStatus.Open
                    : dispatch.Phase == DispatchPhase.Done ? CaseStatus.Inspected : CaseStatus.Responding;
                if (c.Status != expected) errors.Add($"Case {c.Id}'s status differs from its dispatch.");
                if (c.Spotted.IsValid && (dispatch == null || dispatch.Phase == DispatchPhase.ToScene || c.SpottedAt < dispatch.StartedAt || c.SpottedAt > now))
                    errors.Add($"Case {c.Id} saw someone outside a dispatch.");
                // ADR-633: an officer walks towards a suspect only from the scene, to where it saw the named suspect.
                if (dispatch != null && dispatch.Approached && (!c.Suspect.IsValid || c.Spotted != c.Suspect || !dispatch.Target.Equals(CrimeOperations.StopShort(dispatch.Scene, c.LastKnown))
                    || dispatch.Phase == DispatchPhase.ToScene || dispatch.Phase == DispatchPhase.Inspecting))
                    errors.Add($"Case {c.Id} walked to someone it did not see.");
            }

            var active = new HashSet<EntityId>();
            foreach (var d in store.Dispatches)
            {
                var c = store.FindCase(d.Case);
                if (c == null || c.Officer != d.Officer || d.StartedAt < c.OpenedAt || d.StartedAt > now || d.ResumeStartedAt > d.StartedAt || d.ResumeEndsAt <= d.StartedAt)
                    errors.Add($"Invalid dispatch for case {d.Case}.");
                if (d.IsActive && !active.Add(d.Officer)) errors.Add($"Officer {d.Officer} is on two dispatches.");
                if (!d.IsActive) continue;
                if (store.FindDispatch(d.Case) != d) errors.Add($"Dispatch for case {d.Case} goes on behind a later one.");
                if (!world.Npcs.TryGet(d.Officer, out var npc) || npc.Status != NpcRoutineStatus.Responding || npc.StepIndex != d.ResumeStep
                    || !Leg(d, npc)) errors.Add($"Officer {d.Officer}'s state differs from its dispatch.");
            }

            foreach (var npc in world.Npcs.GetAll())
                if (npc.Status == NpcRoutineStatus.Responding && !active.Contains(npc.Actor)) errors.Add($"NPC {npc.Actor} responds to no case.");

            // ADR-633: one custody per case, made by the case's officer on the way back from the suspect, at most one held per
            // person, released at or after its time; a paid fine is exactly one fine transaction of the custody's amount.
            var held = new HashSet<EntityId>();
            var fined = new HashSet<string>(StringComparer.Ordinal);
            foreach (var k in store.Custodies)
            {
                var c = store.FindCase(k.Case);
                var d = c == null ? null : store.FindDispatch(k.Case);
                if (c == null || store.CustodyOfCase(k.Case) != k || c.Officer != k.Officer || c.Suspect != k.Actor || c.Spotted != k.Actor
                    || k.Actor != world.LoopState.Protagonist || d == null || !d.Approached
                    || (d.Phase != DispatchPhase.Returning && d.Phase != DispatchPhase.Done && d.Phase != DispatchPhase.Aborted)
                    || k.Start < c.SpottedAt || k.Start > now || (!k.IsHeld && k.ReleasedAt > now) || (k.IsHeld && !held.Add(k.Actor)))
                    errors.Add($"Invalid custody {k.Id}.");
                var key = CrimeOperations.FineKey(k.Case);
                var has = world.Commerce.TryGetTransaction(key, out var t);
                if (k.FinePaid != has || (has && (t.Kind != LedgerKind.Fine || t.Amount != k.Fine || t.Time != k.Start
                    || t.AmountOn(CommerceDefinition.PlayerAccount) != -k.Fine))) errors.Add($"Custody {k.Id}'s fine differs from the ledger.");
                fined.Add(key);
            }

            foreach (var t in world.Commerce.Transactions)
                if (t.Kind == LedgerKind.Fine && !fined.Contains(t.Key)) errors.Add($"Fine {t.Key} has no custody.");
            var relocations = world.PlayerPose.Current?.Relocations ?? 0;
            if (relocations != store.Custodies.Count) errors.Add("The player was moved by something else than an arrest.");
        }

        private static bool Leg(DispatchRecord d, NpcState npc)
        {
            switch (d.Phase)
            {
                case DispatchPhase.ToScene: return npc.Origin.Equals(d.Post) && npc.Destination.Equals(d.Scene) && npc.StartedAt == d.StartedAt;
                case DispatchPhase.Inspecting: return npc.Origin.Equals(d.Scene) && npc.Destination.Equals(d.Scene) && npc.Via.Count == 0;
                case DispatchPhase.Approaching: return npc.Origin.Equals(d.Scene) && npc.Destination.Equals(d.Target);
                default: return npc.Origin.Equals(d.ReturnFrom) && npc.Destination.Equals(d.Post);
            }
        }

        private static EntityId OrNone(long id) => id == 0 ? EntityId.None : new EntityId(id);

        private static PositionData Position(WorldPosition p) => new PositionData { X = p.X, Y = p.Y, Z = p.Z };
        private static WorldPosition Position(PositionData p) => new WorldPosition(p.X, p.Y, p.Z);
    }
}
