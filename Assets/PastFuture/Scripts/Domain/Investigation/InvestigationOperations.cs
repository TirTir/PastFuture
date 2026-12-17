using System;
using System.Globalization;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Investigation
{
    /// <summary>
    /// Rules of the minimal investigation (ADR-605). A document's content exists in the world from the start as its
    /// author's historical claim; the protagonist learns it only by reading the actual item within reach (Document,
    /// Reported). An NPC's testimony is its own claim, made when the protagonist asks within reach after it is available
    /// (Communication, Reported; the NPC itself holds it as its own Unverified assertion). A sighting is the protagonist's direct observation of an NPC doing a routine activity
    /// within the profile's line of sight. None of them judges truth, marks a lie or reveals what was not perceived.
    /// </summary>
    public static class InvestigationOperations
    {
        public static WorldOperation InitializeDocument(DocumentDefinition document) => new InitializeDocumentOperation(document);
        public static WorldOperation Talk(EntityId protagonist, TestimonyDefinition testimony, float reach) => new TalkOperation(protagonist, testimony, reach);
        public static WorldOperation Read(EntityId protagonist, DocumentDefinition document, float reach) => new ReadOperation(protagonist, document, reach);
        public static WorldOperation RecordSighting(EntityId protagonist, SightingDefinition sighting) => new SightingOperation(protagonist, sighting);

        /// <summary>Hands the held document over to the case's assessor, who reads it (ADR-619).</summary>
        public static WorldOperation Submit(EntityId protagonist, CaseDefinition definition, DocumentDefinition document, float reach) =>
            new SubmitOperation(protagonist, definition, document ?? throw new ArgumentNullException(nameof(document)), reach);

        /// <summary>Tells the case's assessor the testimony that the protagonist heard in this loop (ADR-619).</summary>
        public static WorldOperation Report(EntityId protagonist, CaseDefinition definition, float reach) => new SubmitOperation(protagonist, definition, null, reach);

        public static string SightingOccurrence(EntityId npc, int step, bool isPrivate) =>
            "Investigation.Sighting." + npc.Value.ToString(CultureInfo.InvariantCulture) + "." + step.ToString(CultureInfo.InvariantCulture)
            + (isPrivate ? ".Private" : "");

        /// <summary>The protagonist's recorded feet position, when it has one in this world.</summary>
        public static bool TryGetPlayerPosition(RuntimeWorldState world, EntityId protagonist, out WorldPosition position)
        {
            position = default;
            var pose = world.PlayerPose.Current;
            if (pose == null || pose.Actor != protagonist) return false;
            position = pose.Pose.Position;
            return true;
        }

        /// <summary>
        /// True while the NPC notices nobody (ADR-617): no other person is in its line of sight, and the protagonist makes no
        /// steps nearby. AB_006 hides the protagonist from sight only.
        /// </summary>
        public static bool NoticesNobody(RuntimeWorldState world, EntityId protagonist, NpcState npc, PerceptionProfile awareness, GameTime time)
        {
            var feet = npc.PositionAt(time);
            var eye = awareness.Eye(feet);
            if (TryGetPlayerPosition(world, protagonist, out var player))
            {
                if (!world.Invisibility.IsActiveFor(protagonist, time) && awareness.CanSee(eye, awareness.Body(player))) return false;
                if (Footsteps.AreMade(world.PlayerPose.Current.Pose) && Horizontal(player, feet) <= Footsteps.Radius) return false;
            }

            foreach (var other in world.Npcs.GetAll())
                if (other.Actor != npc.Actor && awareness.CanSee(eye, awareness.Body(other.PositionAt(time)))) return false;
            return true;
        }

        /// <summary>True when the NPC is doing the sighting's activity and the living protagonist can see its body now.</summary>
        public static bool CanSee(RuntimeWorldState world, EntityId protagonist, SightingDefinition sighting, GameTime time)
        {
            if (world.Health.IsDead(protagonist) || world.Health.IsDead(sighting.Npc)) return false;
            if (!world.Npcs.TryGet(sighting.Npc, out var npc) || npc.StepIndex != sighting.Step || npc.Status != NpcRoutineStatus.Acting) return false;
            if (!TryGetPlayerPosition(world, protagonist, out var player)) return false;
            if (sighting.IsPrivate && !NoticesNobody(world, protagonist, npc, sighting.Awareness, time)) return false;
            var profile = sighting.Profile;
            var eye = profile.Eye(player);
            var body = profile.Body(npc.PositionAt(time));
            if (profile.CanSee(eye, body)) return true;

            // AB_002 only thins the obstacles: the sighting's own distance still applies (ADR-614).
            return world.XRay.IsActiveFor(protagonist, time) && eye.DistanceTo(body) <= profile.Radius
                && XRayAbility.SeesThrough(eye, body, profile.Occluders);
        }

        /// <summary>The protagonist heard the testimony in question in this loop and has not passed it on (ADR-619).</summary>
        public static bool CanReport(RuntimeWorldState world, EntityId protagonist, CaseDefinition definition) =>
            world.Investigation.TryGetTestimony(definition.Witness, out var testimony) && world.Knowledge.KnowsClaim(protagonist, testimony.Claim)
            && !world.Investigation.TryGetSubmission(testimony.Claim, out _);

        /// <summary>The assessor stated the authored verdict exactly when the received material proves the case (ADR-619).</summary>
        public static bool VerdictFollows(RuntimeWorldState world, CaseDefinition definition)
        {
            var proven = CaseAssessment.Of(world.KnowledgeSources, world.Investigation, definition).Outcome == CaseOutcome.Proven;
            if (!world.Investigation.TryGetTestimony(definition.Assessor, out var verdict)) return !proven;
            return proven && world.KnowledgeSources.TryGetClaim(verdict.Claim, out var claim) && claim.Key == definition.VerdictKey && claim.Value == definition.VerdictText
                && world.Knowledge.KnowsClaim(world.LoopState.Protagonist, verdict.Claim);
        }

        private static float Horizontal(WorldPosition a, WorldPosition b)
        {
            var dx = (double)a.X - b.X; var dz = (double)a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        private static WorldRuleViolation CheckProtagonist(RuntimeWorldState world, EntityId protagonist)
        {
            if (protagonist != world.LoopState.Protagonist || !world.Entities.TryGetKind(protagonist, out var kind) || kind != EntityKind.Actor)
                return WorldRuleViolation.InvalidActor;
            return world.Health.IsDead(protagonist) ? WorldRuleViolation.ActorDead : WorldRuleViolation.None;
        }

        /// <summary>The NPC is alive, within reach and able to talk now.</summary>
        private static WorldRuleViolation CheckListener(RuntimeWorldState world, EntityId protagonist, EntityId npc, float reach, GameTime time)
        {
            if (!world.Npcs.TryGet(npc, out var state)) return WorldRuleViolation.InvalidInvestigation;
            if (world.Health.IsDead(npc)) return WorldRuleViolation.ActorDead;
            if (!TryGetPlayerPosition(world, protagonist, out var player)) return WorldRuleViolation.InvalidInvestigation;
            if (!(Horizontal(player, state.PositionAt(time)) <= reach)) return WorldRuleViolation.InvestigationOutOfReach;
            return world.Health.IsIncapacitated(npc) || state.Status == NpcRoutineStatus.Transporting || state.Status == NpcRoutineStatus.Treating
                ? WorldRuleViolation.TestimonyUnavailable : WorldRuleViolation.None;
        }

        private sealed class InitializeDocumentOperation : WorldOperation
        {
            private readonly DocumentDefinition _document;
            public InitializeDocumentOperation(DocumentDefinition document) => _document = document ?? throw new ArgumentNullException(nameof(document));
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Investigation;
                if (store.TryGetDocument(_document.Item, out _) || !world.Entities.TryGetKind(_document.Item, out var kind) || kind != EntityKind.Item
                    || !world.Entities.TryGetKind(_document.Author, out var author) || author != EntityKind.Actor)
                    return WorldRuleViolation.InvalidInvestigation;
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, _document.Key, _document.Text, _document.Author, context.Time, KnowledgeTemporalScope.Historical,
                    _document.WrittenAt, 0, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                var record = new DocumentRecord(_document.Item, _document.EvidenceId, claim.Id);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.InvestigationChanged, _document.Item, _document.Author);
                return WorldRuleViolation.None;
            }
        }

        private sealed class TalkOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly TestimonyDefinition _testimony;
            private readonly float _reach;
            public TalkOperation(EntityId protagonist, TestimonyDefinition testimony, float reach)
            { _protagonist = protagonist; _testimony = testimony ?? throw new ArgumentNullException(nameof(testimony)); _reach = reach; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                var npc = _testimony.Npc;
                violation = CheckListener(world, _protagonist, npc, _reach, context.Time);
                if (violation != WorldRuleViolation.None) return violation;
                if (context.Time < _testimony.AvailableFrom) return WorldRuleViolation.TestimonyUnavailable;

                var store = world.Investigation;
                ClaimRecord claim;
                if (store.TryGetTestimony(npc, out var given))
                {
                    if (!world.KnowledgeSources.TryGetClaim(given.Claim, out claim)) return WorldRuleViolation.InvalidInvestigation;
                }
                else
                {
                    var id = world.KnowledgeSources.NextClaimId;
                    claim = new ClaimRecord(id, _testimony.Key, _testimony.Text, npc, context.Time, _testimony.Scope, _testimony.OccurrenceTime, 0, 0, id);
                    ClaimOperations.AddClaim(world, context, claim);
                    ClaimOperations.LearnClaim(world, context, npc, claim, KnowledgeChannel.Communication, KnowledgeVerification.Unverified);
                    var record = new TestimonyRecord(npc, claim.Id);
                    store.Add(record);
                    context.RecordUndo(() => store.Remove(record));
                    context.Emit(WorldEventType.InvestigationChanged, npc, _protagonist);
                }

                ClaimOperations.LearnClaim(world, context, _protagonist, claim, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ReadOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly DocumentDefinition _document;
            private readonly float _reach;
            public ReadOperation(EntityId protagonist, DocumentDefinition document, float reach)
            { _protagonist = protagonist; _document = document ?? throw new ArgumentNullException(nameof(document)); _reach = reach; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                if (!world.Investigation.TryGetDocument(_document.Item, out var record) || record.EvidenceId != _document.EvidenceId
                    || !world.KnowledgeSources.TryGetClaim(record.Claim, out var claim) || !world.Items.TryGetPlacement(_document.Item, out var placement))
                    return WorldRuleViolation.InvalidInvestigation;
                if (!(placement.Kind == ItemPlacementKind.HeldBy && placement.Holder == _protagonist))
                {
                    if (placement.Kind != ItemPlacementKind.InWorld || !TryGetPlayerPosition(world, _protagonist, out var player))
                        return WorldRuleViolation.InvestigationOutOfReach;
                    WorldPosition at;
                    if (world.Items.TryGetSpatial(_document.Item, out var spatial)) at = spatial.Pose.Position;
                    else
                    {
                        var resting = world.Items.GetRestingPositionOrNull(_document.Item);
                        if (!resting.HasValue) return WorldRuleViolation.InvestigationOutOfReach;
                        at = resting.Value;
                    }
                    if (!(player.DistanceTo(at) <= _reach)) return WorldRuleViolation.InvestigationOutOfReach;
                }
                ClaimOperations.LearnClaim(world, context, _protagonist, claim, KnowledgeChannel.Document, KnowledgeVerification.Reported);
                return WorldRuleViolation.None;
            }
        }

        /// <summary>
        /// One submission (ADR-619). Only the real item in the protagonist's hand, or a testimony actually heard in this
        /// loop, can be given; what is remembered from an earlier loop or was learned with an ability has no such source.
        /// When the received material is enough, the assessor states its verdict as its own claim.
        /// </summary>
        private sealed class SubmitOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly CaseDefinition _case;
            private readonly DocumentDefinition _document;
            private readonly float _reach;
            public SubmitOperation(EntityId protagonist, CaseDefinition definition, DocumentDefinition document, float reach)
            { _protagonist = protagonist; _case = definition ?? throw new ArgumentNullException(nameof(definition)); _document = document; _reach = reach; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                violation = CheckListener(world, _protagonist, _case.Assessor, _reach, context.Time);
                if (violation != WorldRuleViolation.None) return violation;

                var store = world.Investigation;
                long claimId;
                if (_document != null)
                {
                    if (!store.TryGetDocument(_document.Item, out var record) || record.EvidenceId != _document.EvidenceId
                        || !world.Items.TryGetPlacement(_document.Item, out var placement)) return WorldRuleViolation.InvalidInvestigation;
                    if (placement.Kind != ItemPlacementKind.HeldBy || placement.Holder != _protagonist) return WorldRuleViolation.NotHolding;
                    claimId = record.Claim;
                    ItemOperations.HandOver(world, context, _document.Item, _case.Assessor);
                }
                else
                {
                    if (!store.TryGetTestimony(_case.Witness, out var testimony) || !world.Knowledge.KnowsClaim(_protagonist, testimony.Claim))
                        return WorldRuleViolation.NoStatementToReport;
                    if (store.TryGetSubmission(testimony.Claim, out _)) return WorldRuleViolation.StatementAlreadyReported;
                    claimId = testimony.Claim;
                }

                if (!world.KnowledgeSources.TryGetClaim(claimId, out var claim)) return WorldRuleViolation.InvalidInvestigation;
                var submission = new SubmissionRecord(claimId, _case.Assessor, _document?.Item ?? EntityId.None, context.Time);
                store.Add(submission);
                context.RecordUndo(() => store.Remove(submission));
                ClaimOperations.LearnClaim(world, context, _case.Assessor, claim, _document != null ? KnowledgeChannel.Document : KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                context.Emit(WorldEventType.InvestigationChanged, _case.Assessor, _protagonist);

                if (CaseAssessment.Of(world.KnowledgeSources, store, _case).Outcome == CaseOutcome.Proven && !store.TryGetTestimony(_case.Assessor, out _))
                {
                    var id = world.KnowledgeSources.NextClaimId;
                    var verdict = new ClaimRecord(id, _case.VerdictKey, _case.VerdictText, _case.Assessor, context.Time, KnowledgeTemporalScope.CurrentLoop, context.Time.Milliseconds, 0, 0, id);
                    ClaimOperations.AddClaim(world, context, verdict);
                    ClaimOperations.LearnClaim(world, context, _case.Assessor, verdict, KnowledgeChannel.Communication, KnowledgeVerification.Unverified);
                    ClaimOperations.LearnClaim(world, context, _protagonist, verdict, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                    var statement = new TestimonyRecord(_case.Assessor, id);
                    store.Add(statement);
                    context.RecordUndo(() => store.Remove(statement));
                }

                return WorldRuleViolation.None;
            }
        }

        private sealed class SightingOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly SightingDefinition _sighting;
            public SightingOperation(EntityId protagonist, SightingDefinition sighting)
            { _protagonist = protagonist; _sighting = sighting ?? throw new ArgumentNullException(nameof(sighting)); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                var store = world.Investigation;
                if (store.TryGetSighting(_sighting.Npc, _sighting.Step, _sighting.IsPrivate, out _) || !CanSee(world, _protagonist, _sighting, context.Time)
                    || !TryGetPlayerPosition(world, _protagonist, out var player))
                    return WorldRuleViolation.InvalidInvestigation;
                var occurrence = SightingOccurrence(_sighting.Npc, _sighting.Step, _sighting.IsPrivate);
                var observation = new ObservationRecord(world.KnowledgeSources.NextObservationId, _protagonist, _sighting.Key, _sighting.Text,
                    context.Time, player, occurrence);
                world.KnowledgeSources.Add(observation);
                context.RecordUndo(() => world.KnowledgeSources.RemoveObservation(observation.Id));
                context.Emit(WorldEventType.ObservationRecorded, _protagonist, _sighting.Npc);
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, _sighting.Key, _sighting.Text, _protagonist, context.Time, KnowledgeTemporalScope.CurrentLoop,
                    context.Time.Milliseconds, observation.Id, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                ClaimOperations.LearnClaim(world, context, _protagonist, claim, KnowledgeChannel.Observation, KnowledgeVerification.DirectObservation);
                var record = new SightingRecord(_sighting.Npc, _sighting.Step, _sighting.IsPrivate, observation.Id, claim.Id);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.InvestigationChanged, _sighting.Npc, _protagonist);
                return WorldRuleViolation.None;
            }
        }
    }
}
