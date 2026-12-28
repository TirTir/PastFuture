using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Items
{
    public static class ItemSpatialOperations
    {
        internal static void Wake(RuntimeWorldState w,WorldOperationContext c,EntityId item)
        {
            if(!w.Items.TryGetSpatial(item,out var old)||!old.Pose.Sleeping)return;
            var p=old.Pose;
            w.Items.SetSpatial(item,new ItemSpatialState(old.Initial,new ItemSpatialPose(p.Position,p.Rotation,p.Velocity,p.AngularVelocity,false),checked(old.Sequence+1),c.Time));
            c.RecordUndo(()=>w.Items.SetSpatial(item,old));c.Emit(WorldEventType.ItemSpatialRecorded,item);
        }
        public static WorldOperation Initialize(EntityId item, ItemSpatialPose pose) => new Operation(item,pose,0,GameTime.Start,true);
        public static WorldOperation Record(EntityId item, ItemSpatialPose pose, long sequence, GameTime observedAt) => new Operation(item,pose,sequence,observedAt,false);
        private sealed class Operation : WorldOperation
        {
            private readonly EntityId _item; private readonly ItemSpatialPose _pose;
            private readonly long _sequence; private readonly GameTime _at; private readonly bool _initialize;
            public Operation(EntityId item,ItemSpatialPose pose,long sequence,GameTime at,bool initialize)
            {_item=item;_pose=pose;_sequence=sequence;_at=at;_initialize=initialize;}
            internal override WorldRuleViolation Apply(RuntimeWorldState w, WorldOperationContext c)
            {
                w.Items.TryGetSpatial(_item,out var previous);
                if(_pose==null || !w.Items.TryGetPlacement(_item,out var placement) || placement.Kind==ItemPlacementKind.Destroyed || w.FallingHazards.TryGet(_item,out _))return WorldRuleViolation.InvalidItemSpatial;
                if(_initialize)
                {
                    if(previous!=null || c.Time!=GameTime.Start || placement.Kind!=ItemPlacementKind.InWorld)return WorldRuleViolation.InvalidItemSpatial;
                }
                else
                {
                    if(previous==null || _sequence<=previous.Sequence || _sequence==long.MaxValue || _at<previous.ObservedAt || _at>c.Time
                        || (placement.Kind!=ItemPlacementKind.InWorld && _pose.Sleeping)
                        || (_pose.Sleeping && w.Activations.TryGetActiveOnTarget(_item,out _)))return WorldRuleViolation.InvalidItemSpatial;
                    if(w.LoopState.IsTerminationRequested)return WorldRuleViolation.LoopAlreadyTerminating;
                    if(previous.Pose.Equals(_pose))return WorldRuleViolation.None;
                }
                w.Items.SetSpatial(_item,new ItemSpatialState(previous?.Initial??_pose,_pose,_sequence,_at));
                c.RecordUndo(()=>w.Items.SetSpatial(_item,previous));
                c.Emit(WorldEventType.ItemSpatialRecorded,_item);
                return WorldRuleViolation.None;
            }
        }
    }
}
