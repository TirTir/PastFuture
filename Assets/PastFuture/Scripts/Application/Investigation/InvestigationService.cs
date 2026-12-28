using System;
using PastFuture.Application.Commands;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Investigation
{
    /// <summary>The protagonist asks an NPC (ADR-605, <c>Investigation.Talk</c>).</summary>
    public sealed class TalkCommand : ICommandPayload, IEquatable<TalkCommand>
    {
        public const string TypeName = "Investigation.Talk";
        public TalkCommand(EntityId npc) => Npc = npc;
        public string CommandType => TypeName;
        public EntityId Npc { get; }
        public bool Equals(TalkCommand other) => other != null && Npc == other.Npc;
        public override bool Equals(object obj) => Equals(obj as TalkCommand);
        public override int GetHashCode() => Npc.GetHashCode();
    }

    /// <summary>
    /// The protagonist reads a record on a document item (ADR-605, <c>Investigation.Read</c>). An item with several records
    /// needs the evidence id of the one to read (ADR-642).
    /// </summary>
    public sealed class ReadDocumentCommand : ICommandPayload, IEquatable<ReadDocumentCommand>
    {
        public const string TypeName = "Investigation.Read";
        public ReadDocumentCommand(EntityId item, string evidenceId = null) { Item = item; EvidenceId = evidenceId; }
        public string CommandType => TypeName;
        public EntityId Item { get; }

        /// <summary>Which record, or null for the item's only one.</summary>
        public string EvidenceId { get; }
        public bool Equals(ReadDocumentCommand other) => other != null && Item == other.Item && EvidenceId == other.EvidenceId;
        public override bool Equals(object obj) => Equals(obj as ReadDocumentCommand);
        public override int GetHashCode() => Item.GetHashCode();
    }

    /// <summary>The protagonist hands a held document over to the assessor (ADR-619, <c>Investigation.Submit</c>).</summary>
    public sealed class SubmitDocumentCommand : ICommandPayload, IEquatable<SubmitDocumentCommand>
    {
        public const string TypeName = "Investigation.Submit";
        public SubmitDocumentCommand(EntityId item) => Item = item;
        public string CommandType => TypeName;
        public EntityId Item { get; }
        public bool Equals(SubmitDocumentCommand other) => other != null && Item == other.Item;
        public override bool Equals(object obj) => Equals(obj as SubmitDocumentCommand);
        public override int GetHashCode() => Item.GetHashCode();
    }

    /// <summary>The protagonist tells the assessor the testimony in question (ADR-619, <c>Investigation.Report</c>).</summary>
    public sealed class ReportTestimonyCommand : ICommandPayload, IEquatable<ReportTestimonyCommand>
    {
        public const string TypeName = "Investigation.Report";
        public string CommandType => TypeName;
        public bool Equals(ReportTestimonyCommand other) => other != null;
        public override bool Equals(object obj) => Equals(obj as ReportTestimonyCommand);
        public override int GetHashCode() => 1;
    }

    /// <summary>The protagonist brings up a topic with an NPC (ADR-651).</summary>
    public sealed class AskCommand : ICommandPayload, IEquatable<AskCommand>
    {
        public const string TypeName = "Investigation.Ask";
        public AskCommand(string topic) => Topic = topic;
        public string CommandType => TypeName;
        public string Topic { get; }
        public bool Equals(AskCommand other) => other != null && Topic == other.Topic;
        public override bool Equals(object obj) => Equals(obj as AskCommand);
        public override int GetHashCode() => Topic?.GetHashCode() ?? 0;
    }

    /// <summary>
    /// Loop rules of the test investigation (ADR-605). Created by <see cref="Loops.LoopRuntime"/> so a prediction sandbox
    /// runs the same rules (its sightings stay in the sandbox world). Talking and reading are Player Commands checked
    /// again when processed; sightings are phase 3 state reactions. A loop without an investigation registers nothing.
    /// </summary>
    public sealed class InvestigationService : ICommandHandler, IStateReactionWork
    {
        private readonly SimulationCoordinator _simulation;
        private readonly EntityId _protagonist;
        private readonly DeviceNetworkDefinition _devices;
        private readonly Func<Domain.Knowledge.KnowledgeKey, bool> _remembers;

        public InvestigationService(SimulationCoordinator simulation, EntityId protagonist, InvestigationDefinition definition, DeviceNetworkDefinition devices = null,
            Func<Domain.Knowledge.KnowledgeKey, bool> remembers = null)
        {
            _remembers = remembers ?? (_ => false);
            _devices = devices;
            Card = definition == null ? null : devices?.Card;
            _simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
            _protagonist = protagonist;
            Definition = definition;
            var store = simulation.World.Investigation;
            if (definition == null)
            {
                if (store.Documents.Count != 0 || store.Testimonies.Count != 0 || store.Sightings.Count != 0 || store.Submissions.Count != 0 || store.Relays.Count != 0 || store.Dialogues.Count != 0)
                    throw new ArgumentException("The saved world has an investigation that its definition does not.");
                return;
            }

            if (store.Documents.Count != definition.Documents.Count) throw new ArgumentException("Saved documents differ from the definition.");
            foreach (var document in definition.Documents)
                if (!store.TryGetDocument(document.Item, document.EvidenceId, out _))
                    throw new ArgumentException("Saved documents differ from the definition.");
            foreach (var testimony in store.Testimonies)
                if (definition.FindTestimony(testimony.Npc) == null && definition.Case?.Assessor != testimony.Npc) throw new ArgumentException("Saved testimony is not defined.");
            // ADR-624: stated while available, and hearsay only after the authored speaker told it.
            if (!InvestigationOperations.TestimoniesFollow(simulation.World, definition)) throw new ArgumentException("Saved testimony or relay could not have been given.");
            if (!InvestigationOperations.DialoguesFollow(simulation.World, definition)) throw new ArgumentException("Saved dialogues or kept items do not follow from the definition.");
            foreach (var sighting in store.Sightings)
                if (Find(sighting) == null) throw new ArgumentException("Saved sighting is not defined.");

            foreach (var submission in store.Submissions)
                if (definition.Case == null || submission.Recipient != definition.Case.Assessor || definition.FindDocument(submission.Item)?.CanBeSubmitted == false) throw new ArgumentException("Saved submission is not defined.");
            if (definition.Case != null)
            {
                // The verdict was stated exactly when the received material proves the case (ADR-619).
                if (!InvestigationOperations.VerdictFollows(simulation.World, definition.Case))
                    throw new ArgumentException("Saved verdict does not follow from the submissions.");
                simulation.RegisterHandler(SubmitDocumentCommand.TypeName, this);
                simulation.RegisterHandler(ReportTestimonyCommand.TypeName, this);
            }

            simulation.RegisterHandler(TalkCommand.TypeName, this);
            if (definition.Topics.Count > 0) simulation.RegisterHandler(AskCommand.TypeName, this);
            simulation.RegisterHandler(ReadDocumentCommand.TypeName, this);
            foreach (var testimony in definition.Testimonies) _hasHearsay |= testimony.IsHearsay;
            if (definition.Sightings.Count > 0 || _hasHearsay) simulation.RegisterStateReactionWork(this);
        }

        private readonly bool _hasHearsay;

        /// <summary>The name of the person who repeated someone else's words (ADR-624), or null when the information is no hearsay.</summary>
        public string HearsayName(Domain.Knowledge.KnowledgeKey key)
        {
            var testimony = Definition?.FindTestimony(key);
            return testimony == null || !testimony.IsHearsay ? null : Definition.FindPersonName(testimony.Npc) ?? "다른 사람";
        }

        /// <summary>The loop's investigation content, or null. Content, not what the player knows.</summary>
        public InvestigationDefinition Definition { get; }
        public float Reach => Definition?.Reach ?? 0f;
        public bool CanTalkTo(EntityId npc) => Definition?.FindTestimony(npc) != null;

        /// <summary>The NPC has topics to talk about at all (ADR-651). It says nothing about whether one is open now.</summary>
        public bool HasTopics(EntityId npc) => npc.IsValid && Definition?.HasTopics(npc) == true;
        public bool CanConverse(EntityId npc) => Definition != null
            && InvestigationOperations.CanConverse(_simulation.World, _protagonist, npc, Definition.Reach, _simulation.Now) == WorldRuleViolation.None;

        /// <summary>What the protagonist can bring up with the NPC now, in authored order (ADR-651).</summary>
        public System.Collections.Generic.IReadOnlyList<DialogueTopicDefinition> OpenTopics(EntityId npc)
        {
            var open = new System.Collections.Generic.List<DialogueTopicDefinition>();
            if (Definition != null)
                foreach (var topic in Definition.Topics)
                    if (topic.Npc == npc && InvestigationOperations.CanAsk(_simulation.World, _protagonist, Definition, topic, _remembers, _simulation.Now) == WorldRuleViolation.None) open.Add(topic);
            return open.AsReadOnly();
        }

        /// <summary>It was already brought up in this loop.</summary>
        public bool WasAsked(DialogueTopicDefinition topic) => _simulation.World.Investigation.TryGetDialogue(topic.Id, out _);

        /// <summary>The card a camera recording can be copied onto (ADR-623), or null.</summary>
        public RecordCardDefinition Card { get; }

        /// <summary>A paper or the record card, also while the card is blank.</summary>
        public bool IsDocument(EntityId item) => Definition?.FindDocument(item) != null || IsCard(item);

        /// <summary>It carries something that can be handed over: a blank card does not.</summary>
        public bool CanSubmit(EntityId item) => Definition?.FindDocument(item)?.CanBeSubmitted == true || (IsCard(item) && !IsCardBlank);
        public bool IsCardBlank => DeviceOperations.CardContent(_simulation.World, _devices) == null;
        public bool IsCard(EntityId item) => Card != null && Card.Item == item;
        public string NameOf(EntityId item) => IsCard(item) ? Card.Name : Definition?.FindDocument(item)?.ItemName;

        /// <summary>The records the item carries (ADR-642); empty for the record card, whose content is the recorder's.</summary>
        public System.Collections.Generic.IReadOnlyList<DocumentDefinition> RecordsOn(EntityId item) =>
            Definition?.FindDocuments(item) ?? Array.Empty<DocumentDefinition>();

        /// <summary>The key of what the item carries now, its first record when there are several; false for a blank card.</summary>
        public bool TryGetContentKey(EntityId item, out Domain.Knowledge.KnowledgeKey key)
        {
            var document = Definition?.FindDocument(item);
            key = document?.Key ?? (IsCard(item) ? DeviceOperations.CardContent(_simulation.World, _devices)?.Key : null) ?? default;
            return key.IsValid;
        }

        public bool IsAssessor(EntityId npc) => npc.IsValid && Definition?.Case?.Assessor == npc;

        /// <summary>The assessor's judgement of what it received in this loop (ADR-619). Not the truth. Needs a case.</summary>
        public CaseAssessment Assessment => CaseAssessment.Of(_simulation.World.KnowledgeSources, _simulation.World.Investigation, Definition.Case);

        /// <summary>The protagonist heard the testimony in question in this loop and has not passed it on yet.</summary>
        public bool CanReport => Definition?.Case != null && InvestigationOperations.CanReport(_simulation.World, _protagonist, Definition.Case);

        /// <summary>What would be told is only what someone else repeated (ADR-624).</summary>
        public bool ReportsHearsay => Definition?.Case != null && InvestigationOperations.FindStatement(_simulation.World, _protagonist, Definition.Case, out var statement) == WorldRuleViolation.None
            && statement.Npc != Definition.Case.Witness;

        public CommandSubmission Submit(EntityId item) => _simulation.Submit(CommandSource.Player, _protagonist, new SubmitDocumentCommand(item));
        public CommandSubmission Report() => _simulation.Submit(CommandSource.Player, _protagonist, new ReportTestimonyCommand());
        public CommandSubmission Talk(EntityId npc) => _simulation.Submit(CommandSource.Player, _protagonist, new TalkCommand(npc));
        public CommandSubmission Ask(DialogueTopicDefinition topic) => _simulation.Submit(CommandSource.Player, _protagonist, new AskCommand(topic?.Id));
        public CommandSubmission Read(EntityId item, string evidenceId = null) => _simulation.Submit(CommandSource.Player, _protagonist, new ReadDocumentCommand(item, evidenceId));
        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player) return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if (context.Command.Actor != _protagonist || Definition == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            WorldOperation operation;
            switch (context.Command.Payload)
            {
                case TalkCommand talk:
                    var testimony = Definition.FindTestimony(talk.Npc);
                    if (testimony == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    operation = InvestigationOperations.Talk(_protagonist, testimony, Definition.Reach);
                    break;
                case AskCommand ask:
                    var topic = Definition.FindTopic(ask.Topic);
                    if (topic == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    operation = InvestigationOperations.Ask(_protagonist, Definition, topic, _remembers);
                    break;
                case ReadDocumentCommand read:
                    var document = Definition.FindDocument(read.Item, read.EvidenceId);
                    if (document == null && (!IsCard(read.Item) || read.EvidenceId != null)) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    operation = document != null ? InvestigationOperations.Read(_protagonist, document, Definition.Reach)
                        : InvestigationOperations.ReadCard(_protagonist, Card, Definition.Reach);
                    break;
                case SubmitDocumentCommand submit:
                    var submitted = Definition.FindDocument(submit.Item);
                    if ((submitted == null ? !IsCard(submit.Item) : !submitted.CanBeSubmitted) || Definition.Case == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    operation = submitted != null ? InvestigationOperations.Submit(_protagonist, Definition.Case, submitted, Definition.Reach)
                        : InvestigationOperations.SubmitCard(_protagonist, Definition.Case, Card, Definition.Reach);
                    break;
                case ReportTestimonyCommand _:
                    if (Definition.Case == null) return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    operation = InvestigationOperations.Report(_protagonist, Definition.Case, Definition.Reach);
                    break;
                default:
                    return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(operation).Build()));
        }

        /// <summary>The latest private moment the protagonist saw in this loop (ADR-617), or null; and how many.</summary>
        public string LatestPrivateMoment(out int count)
        {
            count = 0;
            SightingRecord latest = null;
            foreach (var record in _simulation.World.Investigation.Sightings)
            {
                if (!record.IsPrivate) continue;
                count++;
                if (latest == null || record.Claim > latest.Claim) latest = record;
            }

            return latest == null ? null : Find(latest).Text;
        }

        public string Name => "Investigation.Sighting";

        public bool HasWork(RuntimeWorldState world, GameTime time)
        {
            if (Definition == null) return false;
            foreach (var sighting in Definition.Sightings)
                if (!world.Investigation.TryGetSighting(sighting.Npc, sighting.Step, sighting.IsPrivate, out _) && InvestigationOperations.CanSee(world, _protagonist, sighting, time))
                    return true;
            return HasRelay(world, time);
        }

        /// <summary>Someone can tell another NPC its testimony now (ADR-624).</summary>
        private bool HasRelay(RuntimeWorldState world, GameTime time)
        {
            if (!_hasHearsay) return false;
            foreach (var hearsay in Definition.Testimonies)
                if (hearsay.IsHearsay && InvestigationOperations.CanRelay(world, Definition.FindTestimony(hearsay.HeardFrom), hearsay, time)) return true;
            return false;
        }

        public void React(StateReactionContext context)
        {
            var change = context.BeginChange();
            foreach (var sighting in Definition.Sightings)
                if (!context.World.Investigation.TryGetSighting(sighting.Npc, sighting.Step, sighting.IsPrivate, out _)
                    && InvestigationOperations.CanSee(context.World, _protagonist, sighting, context.Now))
                    change.Add(InvestigationOperations.RecordSighting(_protagonist, sighting));
            foreach (var hearsay in Definition.Testimonies)
                if (hearsay.IsHearsay && InvestigationOperations.CanRelay(context.World, Definition.FindTestimony(hearsay.HeardFrom), hearsay, context.Now))
                    change.Add(InvestigationOperations.Relay(Definition.FindTestimony(hearsay.HeardFrom), hearsay));
            var result = context.Commit(change.Build());
            if (!result.IsCommitted && result.Status != WorldCommitStatus.NoChange)
                throw new InvalidOperationException("Investigation reaction failed: " + result);
        }

        private SightingDefinition Find(SightingRecord record)
        {
            foreach (var sighting in Definition.Sightings)
                if (sighting.Npc == record.Npc && sighting.Step == record.Step && sighting.IsPrivate == record.IsPrivate) return sighting;
            return null;
        }
    }
}
