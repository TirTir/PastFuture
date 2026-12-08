using System;
using System.Collections.Generic;
using PastFuture.Application.Commands;
using PastFuture.Application.Knowledge;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Appointments;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Communication;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Appointments
{
    public sealed class AppointmentShareCommand:ICommandPayload,IEquatable<AppointmentShareCommand>
    {
        public const string TypeName="Appointment.Share";
        public AppointmentShareCommand(string appointment,long claim){Appointment=appointment;Claim=claim;}
        public string Appointment { get; }
        public long Claim { get; }
        public string CommandType=>TypeName;
        public bool Equals(AppointmentShareCommand other)=>other!=null&&other.Appointment==Appointment&&other.Claim==Claim;
        public override bool Equals(object obj)=>Equals(obj as AppointmentShareCommand);
        public override int GetHashCode()=>HashCode.Combine(Appointment,Claim);
    }

    /// <summary>Actual encounter resolution in phase 3; participants choose sharing/reading from their own views in phase 5.</summary>
    public sealed class AppointmentService:IStateReactionWork,INpcSimulationWork,ICommandHandler
    {
        private readonly SimulationCoordinator _simulation;
        private readonly KnowledgeService _knowledge;
        private readonly SortedDictionary<string,AppointmentDefinition> _definitions=new SortedDictionary<string,AppointmentDefinition>(StringComparer.Ordinal);
        private readonly SortedSet<EntityId> _participants=new SortedSet<EntityId>();
        private readonly Dictionary<EntityId,CommandId> _pending=new Dictionary<EntityId,CommandId>();
        public AppointmentService(SimulationCoordinator simulation,KnowledgeService knowledge,IReadOnlyList<AppointmentDefinition> definitions)
        {
            _simulation=simulation??throw new ArgumentNullException(nameof(simulation));
            _knowledge=knowledge??throw new ArgumentNullException(nameof(knowledge));
            foreach(var definition in definitions??throw new ArgumentNullException(nameof(definitions)))
            {
                _definitions.Add(definition.Id,definition);_participants.Add(definition.Sender);_participants.Add(definition.Recipient);
                if(!simulation.World.Appointments.TryGet(definition.Id,out var state)||!definition.SameAs(state.Definition))
                    throw new ArgumentException("Saved appointment differs from its definition.");
            }
            if(simulation.World.Appointments.Count!=_definitions.Count)throw new ArgumentException("Saved appointment count differs.");
            if(_definitions.Count==0)return;
            simulation.RegisterHandler(AppointmentShareCommand.TypeName,this);
            simulation.RegisterStateReactionWork(this);simulation.RegisterNpcWork(this);
        }
        public string Name=>"Appointment state reactions";
        private static bool ReadOccurred(RuntimeWorldState world,AppointmentState state)
        {
            if(state.MessageId<=0||state.ReadClaimId!=0)return false;
            foreach(var envelope in world.Communication.ForObserver(state.Definition.Recipient).Messages)
                if(envelope.Id==state.MessageId&&envelope.Status==MessageStatus.Read)return true;
            return false;
        }
        public bool HasWork(RuntimeWorldState world,GameTime time)
        {
            foreach(var state in world.Appointments.GetAll())
                if(state.Status==AppointmentStatus.Scheduled
                    ?AppointmentOperations.CanMeet(world,state.Definition,time)||time>=state.Definition.ClosesAt:ReadOccurred(world,state))return true;
            return false;
        }
        public void React(StateReactionContext context)
        {
            var change=context.BeginChange();
            foreach(var state in context.World.Appointments.GetAll())
            {
                if(state.Status==AppointmentStatus.Scheduled)
                {
                    var held=AppointmentOperations.CanMeet(context.World,state.Definition,context.Now);
                    if(held||context.Now>=state.Definition.ClosesAt)change.Add(AppointmentOperations.Resolve(state.Id,held,context.ExecutionSequence));
                }
                else if(ReadOccurred(context.World,state))change.Add(AppointmentOperations.RecordRead(state.Id,context.ExecutionSequence));
            }
            var result=context.Commit(change.Build());
            if(!result.IsCommitted)throw new InvalidOperationException("Appointment reaction failed: "+result);
        }
        public GameTime? NextBoundaryAfter(GameTime time)
        {
            GameTime? next=null;
            foreach(var definition in _definitions.Values)
            {
                if(definition.OpensAt>time&&(!next.HasValue||definition.OpensAt<next.Value))next=definition.OpensAt;
                if(definition.ClosesAt>time&&(!next.HasValue||definition.ClosesAt<next.Value))next=definition.ClosesAt;
            }
            return next;
        }
        public bool HasActionCompletions(GameTime time)=>false;
        public void CompleteActions(NpcActionContext context)=>throw new InvalidOperationException("Appointments have no movement completions.");
        private bool OwnActionAvailable(EntityId actor)
        {
            if(_simulation.World.Health.IsDead(actor)||_simulation.World.Health.IsIncapacitated(actor)
                ||!_simulation.World.Npcs.TryGet(actor,out var own))return false;
            return own.Status==NpcRoutineStatus.Waiting||own.Status==NpcRoutineStatus.Acting||own.Status==NpcRoutineStatus.Completed;
        }
        private bool Select(EntityId actor,GameTime time,out ParticipantAppointmentView share,out KnownClaimView claim,out MessageView read)
        {
            share=null;claim=null;read=null;
            if(!OwnActionAvailable(actor)||(_pending.TryGetValue(actor,out var pending)&&_simulation.IsPending(pending)))return false;
            var ownAppointments=_simulation.World.Appointments.ForParticipant(actor);
            var agent=_knowledge.ForActor(actor);
            foreach(var envelope in agent.Inbox.Messages)
            {
                if(envelope.Status!=MessageStatus.Delivered)continue;
                foreach(var view in ownAppointments)
                    if(!view.IsSender&&view.Definition.Sender==envelope.Sender&&view.Status==AppointmentStatus.Held)
                    {read=envelope;return true;}
            }
            _simulation.World.Npcs.TryGet(actor,out var own);
            foreach(var view in ownAppointments)
            {
                var definition=view.Definition;
                if(!view.IsSender||view.Status!=AppointmentStatus.Held||view.SentMessageId!=0||time<definition.OpensAt||time>definition.ClosesAt
                    ||own.PositionAt(time).DistanceTo(definition.Location)>definition.Radius)continue;
                foreach(var known in agent.Reader.GetClaims(definition.Information))
                {share=view;claim=known;return true;}
            }
            return false;
        }
        public bool HasDecisions(GameTime time)
        {
            foreach(var actor in _participants)if(Select(actor,time,out _,out _,out _))return true;
            return false;
        }
        public void Decide(GameTime time)
        {
            if(_simulation.CurrentPhase!=SimulationPhase.NpcDecisions)throw new InvalidOperationException("Appointment decisions run in phase 5.");
            foreach(var actor in _participants)
            {
                if(!Select(actor,time,out var appointment,out var claim,out var read))continue;
                var submitted=read!=null?_knowledge.ForActor(actor).Read(read):Share(actor,appointment,claim);
                if(submitted.IsAccepted)_pending[actor]=submitted.Id;
            }
        }
        public CommandSubmission Share(EntityId actor,ParticipantAppointmentView appointment,KnownClaimView claim)
        {
            if(!_simulation.World.Appointments.Owns(actor,appointment)||!appointment.IsSender||!_knowledge.ForActor(actor).Reader.Owns(claim))
                return new CommandSubmission(CommandSubmissionStatus.Rejected,CommandId.None,CommandRejection.InvalidPayload);
            return _simulation.Submit(CommandSource.Npc,actor,new AppointmentShareCommand(appointment.Definition.Id,claim.ClaimId));
        }
        public CommandHandlerResult Handle(CommandContext context)
        {
            if(context.Command.Source!=CommandSource.Npc)return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            if(!(context.Command.Payload is AppointmentShareCommand payload)||string.IsNullOrEmpty(payload.Appointment)
                ||!_definitions.TryGetValue(payload.Appointment,out var definition)||definition.Sender!=context.Command.Actor)
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange()
                .Add(AppointmentOperations.Send(payload.Appointment,payload.Claim,_simulation.ExecutionSequence)).Build()));
        }
    }
}
