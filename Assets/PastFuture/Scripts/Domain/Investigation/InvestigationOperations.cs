using System;
using System.Globalization;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Devices;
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
        /// <summary>How far apart two NPCs still tell each other something, metres (provisional, ADR-624).</summary>
        public const float RelayReach = 5f;

        public static WorldOperation InitializeDocument(DocumentDefinition document) => new InitializeDocumentOperation(document);
        public static WorldOperation Talk(EntityId protagonist, TestimonyDefinition testimony, float reach) => new TalkOperation(protagonist, testimony, reach);

        /// <summary>Brings up a topic (ADR-651). <paramref name="remembers"/>: what the protagonist knows from earlier loops.</summary>
        public static WorldOperation Ask(EntityId protagonist, InvestigationDefinition definition, DialogueTopicDefinition topic, Func<KnowledgeKey, bool> remembers) =>
            new AskOperation(protagonist, definition, topic, remembers);

        /// <summary>Whether the protagonist and the NPC can talk here and now.</summary>
        public static WorldRuleViolation CanConverse(RuntimeWorldState world, EntityId protagonist, EntityId npc, float reach, GameTime time)
        {
            var violation = CheckProtagonist(world, protagonist);
            return violation != WorldRuleViolation.None ? violation : CheckListener(world, protagonist, npc, reach, time);
        }

        /// <summary>Whether the topic can be brought up now: with this NPC, this knowledge, this item in hand (ADR-651).</summary>
        public static WorldRuleViolation CanAsk(RuntimeWorldState world, EntityId protagonist, InvestigationDefinition definition, DialogueTopicDefinition topic,
            Func<KnowledgeKey, bool> remembers, GameTime time)
        {
            var violation = CanConverse(world, protagonist, topic.Npc, definition.Reach, time);
            if (violation != WorldRuleViolation.None) return violation;
            var known = topic.KnowsAny.Count == 0;
            foreach (var key in topic.KnowsAny) known |= world.Knowledge.Knows(protagonist, key) || remembers(key);
            if (!known) return WorldRuleViolation.TestimonyUnavailable;
            foreach (var id in topic.After) if (!world.Investigation.TryGetDialogue(id, out _)) return WorldRuleViolation.TestimonyUnavailable;
            if (topic.Shows != null && !(world.Items.TryGetPlacement(definition.FindEvidence(topic.Shows).Item, out var placement) && placement.Equals(ItemPlacement.HeldBy(protagonist))))
                return WorldRuleViolation.NotHolding;
            return topic.Within != null && !world.Investigation.TryGetDialogue(topic.Id, out _)
                && !(world.Npcs.TryGet(topic.Npc, out var npc) && topic.Within.Contains(npc.PositionAt(time))) ? WorldRuleViolation.TestimonyUnavailable : WorldRuleViolation.None;
        }

        /// <summary>The saved dialogues are those of the content, in a possible order, and every kept item is where they leave it (ADR-651).</summary>
        public static bool DialoguesFollow(RuntimeWorldState world, InvestigationDefinition definition)
        {
            var said = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            foreach (var record in world.Investigation.Dialogues)
            {
                var topic = definition.FindTopic(record.Topic);
                if (topic == null || topic.Npc != record.Npc || !world.KnowledgeSources.TryGetClaim(record.Answer, out var answer) || answer.Key != topic.AnswerKey || answer.Value != topic.Answer)
                    return false;
                foreach (var id in topic.After) if (!said.Contains(id)) return false;
                if ((record.Told != 0) != (topic.Shows != null || topic.Told != null)) return false;
                if (topic.Shows != null && !(world.Investigation.TryGetDocument(record.Told, out var document) && document.EvidenceId == topic.Shows)) return false;
                if (topic.Told != null && !(world.KnowledgeSources.TryGetClaim(record.Told, out var told) && told.Key == topic.ToldKey && told.Value == topic.Told)) return false;
                said.Add(record.Topic);
            }

            foreach (var document in definition.Documents)
            {
                var keeping = definition.FindKeeping(document.Item);
                if (!world.Items.TryGetPlacement(document.Item, out var placement)) return false;
                if (keeping != null && !said.Contains(keeping.Id) ? !placement.Equals(ItemPlacement.KeptBy(keeping.Npc)) : placement.Kind == ItemPlacementKind.KeptBy) return false;
            }

            return true;
        }

        /// <summary>The testifying NPC says it to the hearsay's NPC, who then knows it as something it was told (ADR-624).</summary>
        public static WorldOperation Relay(TestimonyDefinition origin, TestimonyDefinition hearsay) => new RelayOperation(origin, hearsay);
        public static WorldOperation Read(EntityId protagonist, DocumentDefinition document, float reach) =>
            new ReadOperation(protagonist, document?.Item ?? throw new ArgumentNullException(nameof(document)), document.EvidenceId, reach);

        /// <summary>Reads what a recorder wrote on the card (ADR-623): a device's record, not something the reader saw.</summary>
        public static WorldOperation ReadCard(EntityId protagonist, RecordCardDefinition card, float reach) =>
            new ReadOperation(protagonist, card?.Item ?? throw new ArgumentNullException(nameof(card)), null, reach);
        public static WorldOperation RecordSighting(EntityId protagonist, SightingDefinition sighting) => new SightingOperation(protagonist, sighting);

        /// <summary>Hands the held document over to the case's assessor, who reads it (ADR-619).</summary>
        public static WorldOperation Submit(EntityId protagonist, CaseDefinition definition, DocumentDefinition document, float reach) =>
            new SubmitOperation(protagonist, definition, (document ?? throw new ArgumentNullException(nameof(document))).CanBeSubmitted ? document.Item
                : throw new ArgumentException("This document is not one to hand over.", nameof(document)), document.EvidenceId, reach);

        /// <summary>Hands the held record card over; a blank one is refused (ADR-623).</summary>
        public static WorldOperation SubmitCard(EntityId protagonist, CaseDefinition definition, RecordCardDefinition card, float reach) =>
            new SubmitOperation(protagonist, definition, card?.Item ?? throw new ArgumentNullException(nameof(card)), null, reach);

        /// <summary>Tells the case's assessor the testimony that the protagonist heard in this loop (ADR-619).</summary>
        public static WorldOperation Report(EntityId protagonist, CaseDefinition definition, float reach) => new SubmitOperation(protagonist, definition, EntityId.None, null, reach);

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
            FindStatement(world, protagonist, definition, out _) == WorldRuleViolation.None;

        /// <summary>
        /// What the protagonist can tell the assessor: the witness's own words when it heard them, else what someone the witness
        /// told repeated (ADR-624). It is one testimony however it was heard, so it is told once.
        /// </summary>
        public static WorldRuleViolation FindStatement(RuntimeWorldState world, EntityId protagonist, CaseDefinition definition, out TestimonyRecord statement)
        {
            statement = null;
            var store = world.Investigation;
            foreach (var testimony in store.Testimonies)
            {
                if (!store.StatesTestimonyOf(testimony.Npc, definition.Witness) || !world.Knowledge.KnowsClaim(protagonist, testimony.Claim)) continue;
                if (store.TryGetSubmission(testimony.Claim, out _)) return WorldRuleViolation.StatementAlreadyReported;
                if (statement == null || testimony.Npc == definition.Witness) statement = testimony;
            }

            return statement == null ? WorldRuleViolation.NoStatementToReport : WorldRuleViolation.None;
        }

        /// <summary>The two NPCs are alive, able to talk and near each other, and it has not been said yet (ADR-624).</summary>
        public static bool CanRelay(RuntimeWorldState world, TestimonyDefinition origin, TestimonyDefinition hearsay, GameTime time) =>
            hearsay.HeardFrom == origin.Npc && !world.Investigation.TryGetRelay(hearsay.Npc, out _)
            && origin.IsAvailableAt(time) && hearsay.IsAvailableAt(time)
            && world.Npcs.TryGet(origin.Npc, out var speaker) && world.Npcs.TryGet(hearsay.Npc, out var listener)
            && IsAbleToTalk(world, speaker) && IsAbleToTalk(world, listener)
            && Horizontal(speaker.PositionAt(time), listener.PositionAt(time)) <= RelayReach;

        private static bool IsAbleToTalk(RuntimeWorldState world, NpcState npc) =>
            !world.Health.IsDead(npc.Actor) && !world.Health.IsIncapacitated(npc.Actor)
            && npc.Status != NpcRoutineStatus.Transporting && npc.Status != NpcRoutineStatus.Treating;

        /// <summary>The claim of the NPC's testimony: the one it already gave in this loop, or a new one it states now.</summary>
        private static bool TryState(RuntimeWorldState world, WorldOperationContext context, TestimonyDefinition testimony, EntityId to, out ClaimRecord claim)
        {
            var store = world.Investigation;
            if (store.TryGetTestimony(testimony.Npc, out var given)) return world.KnowledgeSources.TryGetClaim(given.Claim, out claim);
            var id = world.KnowledgeSources.NextClaimId;
            claim = new ClaimRecord(id, testimony.Key, testimony.Text, testimony.Npc, context.Time, testimony.Scope, testimony.OccurrenceTime, 0, 0, id);
            ClaimOperations.AddClaim(world, context, claim);
            ClaimOperations.LearnClaim(world, context, testimony.Npc, claim, KnowledgeChannel.Communication, KnowledgeVerification.Unverified);
            var record = new TestimonyRecord(testimony.Npc, claim.Id);
            store.Add(record);
            context.RecordUndo(() => store.Remove(record));
            context.Emit(WorldEventType.InvestigationChanged, testimony.Npc, to);
            return true;
        }

        /// <summary>Every testimony was stated while available, and hearsay only after its authored speaker told it (ADR-624).</summary>
        public static bool TestimoniesFollow(RuntimeWorldState world, InvestigationDefinition definition)
        {
            var store = world.Investigation;
            foreach (var relay in store.Relays)
            {
                var hearsay = definition.FindTestimony(relay.Listener);
                if (hearsay == null || hearsay.HeardFrom != relay.Speaker || !hearsay.IsAvailableAt(relay.At) || !definition.FindTestimony(relay.Speaker).IsAvailableAt(relay.At))
                    return false;
            }

            foreach (var record in store.Testimonies)
            {
                var testimony = definition.FindTestimony(record.Npc);
                if (testimony == null) continue; // The assessor's verdict.
                if (!world.KnowledgeSources.TryGetClaim(record.Claim, out var claim) || claim.Key != testimony.Key || !testimony.IsAvailableAt(claim.AssertedAt)
                    || (testimony.IsHearsay && !store.TryGetRelay(record.Npc, out _)))
                    return false;
            }

            return true;
        }

        /// <summary>The assessor stated the authored verdict exactly when the received material proves the case (ADR-619).</summary>
        public static bool VerdictFollows(RuntimeWorldState world, CaseDefinition definition)
        {
            var proven = CaseAssessment.Of(world.KnowledgeSources, world.Investigation, definition).Outcome == CaseOutcome.Proven;
            if (!world.Investigation.TryGetTestimony(definition.Assessor, out var verdict)) return !proven;
            return proven && world.KnowledgeSources.TryGetClaim(verdict.Claim, out var claim) && claim.Key == definition.VerdictKey && claim.Value == definition.VerdictText
                && world.Knowledge.KnowsClaim(world.LoopState.Protagonist, verdict.Claim);
        }

        /// <summary>The claim an item carries now: a document's, or without an evidence id what the record card holds (ADR-623).</summary>
        private static WorldRuleViolation FindContent(RuntimeWorldState world, EntityId item, string evidenceId, out ClaimRecord claim)
        {
            claim = null;
            long id;
            if (evidenceId == null)
            {
                if (world.Devices.Card != item) return WorldRuleViolation.InvalidInvestigation;
                if (world.Devices.CardClaim == 0) return WorldRuleViolation.RecordCardBlank;
                id = world.Devices.CardClaim;
            }
            else
            {
                if (!world.Investigation.TryGetDocument(item, evidenceId, out var record)) return WorldRuleViolation.InvalidInvestigation;
                id = record.Claim;
            }

            return world.KnowledgeSources.TryGetClaim(id, out claim) ? WorldRuleViolation.None : WorldRuleViolation.InvalidInvestigation;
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
            return IsAbleToTalk(world, state) ? WorldRuleViolation.None : WorldRuleViolation.TestimonyUnavailable;
        }

        private sealed class InitializeDocumentOperation : WorldOperation
        {
            private readonly DocumentDefinition _document;
            public InitializeDocumentOperation(DocumentDefinition document) => _document = document ?? throw new ArgumentNullException(nameof(document));
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var store = world.Investigation;
                if (store.TryGetDocument(_document.Item, _document.EvidenceId, out _) || !world.Entities.TryGetKind(_document.Item, out var kind) || kind != EntityKind.Item
                    || (_document.Author.IsValid && (!world.Entities.TryGetKind(_document.Author, out var author) || author != EntityKind.Actor)))
                    return WorldRuleViolation.InvalidInvestigation;
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, _document.Key, _document.Text, _document.Source, context.Time, KnowledgeTemporalScope.Historical,
                    _document.WrittenAt, 0, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                var record = new DocumentRecord(_document.Item, _document.EvidenceId, claim.Id);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.InvestigationChanged, _document.Item, _document.Source);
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
                if (!_testimony.IsAvailableAt(context.Time) || (_testimony.IsHearsay && !world.Investigation.TryGetRelay(npc, out _)))
                    return WorldRuleViolation.TestimonyUnavailable;
                if (!TryState(world, context, _testimony, _protagonist, out var claim)) return WorldRuleViolation.InvalidInvestigation;
                ClaimOperations.LearnClaim(world, context, _protagonist, claim, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                return WorldRuleViolation.None;
            }
        }

        private sealed class AskOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly InvestigationDefinition _definition;
            private readonly DialogueTopicDefinition _topic;
            private readonly Func<KnowledgeKey, bool> _remembers;
            public AskOperation(EntityId protagonist, InvestigationDefinition definition, DialogueTopicDefinition topic, Func<KnowledgeKey, bool> remembers)
            {
                _protagonist = protagonist; _definition = definition ?? throw new ArgumentNullException(nameof(definition));
                _topic = topic ?? throw new ArgumentNullException(nameof(topic)); _remembers = remembers ?? throw new ArgumentNullException(nameof(remembers));
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CanAsk(world, _protagonist, _definition, _topic, _remembers, context.Time);
                if (violation != WorldRuleViolation.None) return violation;
                var store = world.Investigation;
                if (store.TryGetDialogue(_topic.Id, out _)) return WorldRuleViolation.None; // The same answer again: nobody learns anything new.

                ClaimRecord told = null;
                if (_topic.Shows != null)
                {
                    violation = FindContent(world, _definition.FindEvidence(_topic.Shows).Item, _topic.Shows, out told);
                    if (violation != WorldRuleViolation.None) return violation;
                }
                else if (_topic.Told != null) told = State(world, context, _protagonist, _topic.ToldKey, _topic.Told);
                if (told != null)
                    ClaimOperations.LearnClaim(world, context, _topic.Npc, told, _topic.Shows != null ? KnowledgeChannel.Document : KnowledgeChannel.Communication, KnowledgeVerification.Reported);

                var answer = State(world, context, _topic.Npc, _topic.AnswerKey, _topic.Answer);
                ClaimOperations.LearnClaim(world, context, _topic.Npc, answer, KnowledgeChannel.Communication, KnowledgeVerification.Unverified);
                ClaimOperations.LearnClaim(world, context, _protagonist, answer, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                var record = new DialogueRecord(_topic.Id, _topic.Npc, answer.Id, told?.Id ?? 0, context.Time);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.InvestigationChanged, _topic.Npc, _protagonist);
                return _topic.Puts.IsValid ? ItemOperations.PutDownKept(world, context, _topic.Puts, _topic.Npc) : WorldRuleViolation.None;
            }

            private static ClaimRecord State(RuntimeWorldState world, WorldOperationContext context, EntityId speaker, KnowledgeKey key, string text)
            {
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, key, text, speaker, context.Time, KnowledgeTemporalScope.CurrentLoop, context.Time.Milliseconds, 0, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                return claim;
            }
        }

        private sealed class RelayOperation : WorldOperation
        {
            private readonly TestimonyDefinition _origin;
            private readonly TestimonyDefinition _hearsay;
            public RelayOperation(TestimonyDefinition origin, TestimonyDefinition hearsay)
            { _origin = origin ?? throw new ArgumentNullException(nameof(origin)); _hearsay = hearsay ?? throw new ArgumentNullException(nameof(hearsay)); }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!CanRelay(world, _origin, _hearsay, context.Time)) return WorldRuleViolation.TestimonyUnavailable;
                if (!TryState(world, context, _origin, _hearsay.Npc, out var claim)) return WorldRuleViolation.InvalidInvestigation;
                ClaimOperations.LearnClaim(world, context, _hearsay.Npc, claim, KnowledgeChannel.Communication, KnowledgeVerification.Reported);
                var store = world.Investigation;
                var record = new RelayRecord(_hearsay.Npc, _origin.Npc, context.Time);
                store.Add(record);
                context.RecordUndo(() => store.Remove(record));
                context.Emit(WorldEventType.InvestigationChanged, _hearsay.Npc, _origin.Npc);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ReadOperation : WorldOperation
        {
            private readonly EntityId _protagonist;
            private readonly EntityId _item;
            private readonly string _evidenceId;
            private readonly float _reach;
            public ReadOperation(EntityId protagonist, EntityId item, string evidenceId, float reach)
            { _protagonist = protagonist; _item = item; _evidenceId = evidenceId; _reach = reach; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                if (!world.Items.TryGetPlacement(_item, out var placement)) return WorldRuleViolation.InvalidInvestigation;
                if (!(placement.Kind == ItemPlacementKind.HeldBy && placement.Holder == _protagonist))
                {
                    if (placement.Kind != ItemPlacementKind.InWorld || !TryGetPlayerPosition(world, _protagonist, out var player))
                        return WorldRuleViolation.InvestigationOutOfReach;
                    WorldPosition at;
                    if (world.Items.TryGetSpatial(_item, out var spatial)) at = spatial.Pose.Position;
                    else
                    {
                        var resting = world.Items.GetRestingPositionOrNull(_item);
                        if (!resting.HasValue) return WorldRuleViolation.InvestigationOutOfReach;
                        at = resting.Value;
                    }
                    if (!(player.DistanceTo(at) <= _reach)) return WorldRuleViolation.InvestigationOutOfReach;
                }
                violation = FindContent(world, _item, _evidenceId, out var claim);
                if (violation != WorldRuleViolation.None) return violation;
                ClaimOperations.LearnClaim(world, context, _protagonist, claim, KnowledgeChannel.Document,
                    _evidenceId == null ? KnowledgeVerification.DeviceRecord : KnowledgeVerification.Reported);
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
            private readonly EntityId _item;
            private readonly string _evidenceId;
            private readonly float _reach;
            public SubmitOperation(EntityId protagonist, CaseDefinition definition, EntityId item, string evidenceId, float reach)
            { _protagonist = protagonist; _case = definition ?? throw new ArgumentNullException(nameof(definition)); _item = item; _evidenceId = evidenceId; _reach = reach; }
            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckProtagonist(world, _protagonist);
                if (violation != WorldRuleViolation.None) return violation;
                violation = CheckListener(world, _protagonist, _case.Assessor, _reach, context.Time);
                if (violation != WorldRuleViolation.None) return violation;

                var store = world.Investigation;
                ClaimRecord claim;
                if (_item.IsValid)
                {
                    if (!world.Items.TryGetPlacement(_item, out var placement)) return WorldRuleViolation.InvalidInvestigation;
                    if (placement.Kind != ItemPlacementKind.HeldBy || placement.Holder != _protagonist) return WorldRuleViolation.NotHolding;
                    violation = FindContent(world, _item, _evidenceId, out claim);
                    if (violation != WorldRuleViolation.None) return violation;
                    ItemOperations.HandOver(world, context, _item, _case.Assessor);
                }
                else
                {
                    violation = FindStatement(world, _protagonist, _case, out var testimony);
                    if (violation != WorldRuleViolation.None) return violation;
                    if (!world.KnowledgeSources.TryGetClaim(testimony.Claim, out claim)) return WorldRuleViolation.InvalidInvestigation;
                }

                var submission = new SubmissionRecord(claim.Id, _case.Assessor, _item, context.Time);
                store.Add(submission);
                context.RecordUndo(() => store.Remove(submission));
                ClaimOperations.LearnClaim(world, context, _case.Assessor, claim, _item.IsValid ? KnowledgeChannel.Document : KnowledgeChannel.Communication, KnowledgeVerification.Reported);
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
