using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Appointments
{
    /// <summary>An authored mutual commitment. Knowing the commitment reveals no participant's live whereabouts.</summary>
    public sealed class AppointmentDefinition
    {
        public AppointmentDefinition(string id, EntityId sender, EntityId recipient, WorldPosition location,
            GameTime opensAt, GameTime closesAt, float radius, KnowledgeKey information, GameDuration deliveryDelay)
        {
            if(string.IsNullOrEmpty(id)||!sender.IsValid||!recipient.IsValid||sender==recipient||opensAt<=GameTime.Start
                ||closesAt<=opensAt||float.IsNaN(radius)||float.IsInfinity(radius)||radius<=0||!information.IsValid
                ||deliveryDelay==GameDuration.Zero)throw new ArgumentException("Invalid appointment definition.");
            Id=id; Sender=sender; Recipient=recipient; Location=location; OpensAt=opensAt; ClosesAt=closesAt;
            Radius=radius; Information=information; DeliveryDelay=deliveryDelay;
        }
        public string Id { get; }
        public EntityId Sender { get; }
        public EntityId Recipient { get; }
        public WorldPosition Location { get; }
        public GameTime OpensAt { get; }
        public GameTime ClosesAt { get; }
        public float Radius { get; }
        public KnowledgeKey Information { get; }
        public GameDuration DeliveryDelay { get; }
        public bool HasParticipant(EntityId actor)=>actor==Sender||actor==Recipient;
        public bool SameAs(AppointmentDefinition other)=>other!=null&&Id==other.Id&&Sender==other.Sender&&Recipient==other.Recipient
            &&Location.Equals(other.Location)&&OpensAt==other.OpensAt&&ClosesAt==other.ClosesAt&&Radius==other.Radius
            &&Information==other.Information&&DeliveryDelay==other.DeliveryDelay;
    }

    public enum AppointmentStatus { Scheduled=1, Held=2, Missed=3 }

    /// <summary>Management state of an actual encounter and its one information transfer; never an NPC decision view.</summary>
    public sealed class AppointmentState
    {
        internal AppointmentState(AppointmentDefinition definition,AppointmentStatus status,GameTime? heldAt,GameTime? resolvedAt,
            WorldPosition? senderPosition,WorldPosition? recipientPosition,long messageId,long readClaimId)
        {
            if(definition==null||!Enum.IsDefined(typeof(AppointmentStatus),status)||messageId<0||readClaimId<0
                ||(status==AppointmentStatus.Held)!=heldAt.HasValue
                ||(status!=AppointmentStatus.Scheduled)!=resolvedAt.HasValue
                ||(status==AppointmentStatus.Held)!=(senderPosition.HasValue&&recipientPosition.HasValue)
                ||(status!=AppointmentStatus.Held&&(senderPosition.HasValue||recipientPosition.HasValue||messageId!=0||readClaimId!=0))
                ||(messageId==0&&readClaimId!=0))throw new ArgumentException("Invalid appointment state.");
            Definition=definition; Status=status; HeldAt=heldAt; ResolvedAt=resolvedAt;
            SenderPosition=senderPosition; RecipientPosition=recipientPosition; MessageId=messageId; ReadClaimId=readClaimId;
        }
        public AppointmentDefinition Definition { get; }
        public string Id=>Definition.Id;
        public AppointmentStatus Status { get; }
        public GameTime? HeldAt { get; }
        public GameTime? ResolvedAt { get; }
        public WorldPosition? SenderPosition { get; }
        public WorldPosition? RecipientPosition { get; }
        public long MessageId { get; }
        public long ReadClaimId { get; }
    }

    /// <summary>What one participant knows: their commitment, encounter result and own send/read experience.</summary>
    public sealed class ParticipantAppointmentView
    {
        internal ParticipantAppointmentView(AppointmentStore source,EntityId owner,AppointmentState state)
        {
            Source=source; Owner=owner; Definition=state.Definition; Status=state.Status; HeldAt=state.HeldAt; ResolvedAt=state.ResolvedAt;
            IsSender=owner==state.Definition.Sender;
            SentMessageId=IsSender?state.MessageId:0;
            ReadClaimId=IsSender?0:state.ReadClaimId;
        }
        internal AppointmentStore Source { get; }
        public EntityId Owner { get; }
        public AppointmentDefinition Definition { get; }
        public bool IsSender { get; }
        public AppointmentStatus Status { get; }
        public GameTime? HeldAt { get; }
        public GameTime? ResolvedAt { get; }
        public long SentMessageId { get; }
        public long ReadClaimId { get; }
    }

    public sealed class AppointmentStore
    {
        private readonly SortedDictionary<string,AppointmentState> _states=new SortedDictionary<string,AppointmentState>(StringComparer.Ordinal);
        internal AppointmentStore() { }
        public int Count=>_states.Count;
        public bool TryGet(string id,out AppointmentState state)=>_states.TryGetValue(id,out state);
        /// <summary>Management/testing projection, not an NPC context.</summary>
        public IReadOnlyList<AppointmentState> GetAll()=>new List<AppointmentState>(_states.Values).AsReadOnly();
        public IReadOnlyList<ParticipantAppointmentView> ForParticipant(EntityId owner)
        {
            var result=new List<ParticipantAppointmentView>();
            foreach(var state in _states.Values)if(state.Definition.HasParticipant(owner))result.Add(new ParticipantAppointmentView(this,owner,state));
            return result.AsReadOnly();
        }
        public bool Owns(EntityId owner,ParticipantAppointmentView view)=>view!=null&&view.Owner==owner&&ReferenceEquals(view.Source,this);
        internal void Set(AppointmentState state)=>_states[state.Id]=state;
        internal void Remove(string id)=>_states.Remove(id);
    }
}
