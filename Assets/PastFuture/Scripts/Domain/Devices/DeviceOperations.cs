using System;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Investigation;
using PastFuture.Domain.Items;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Npcs;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Devices
{
    /// <summary>
    /// Change-set operations of the devices and AB_005 (ADR-618). A breaker is moved by hand with any ability. AB_005 uses
    /// one light or camera per use, only within range and while it has power. A camera records by itself, for nobody.
    /// </summary>
    public static class DeviceOperations
    {
        public static WorldOperation Initialize(DeviceDefinition device) => new InitializeOperation(device);

        /// <summary>Declares the loop's blank record card; its item must exist (ADR-623).</summary>
        public static WorldOperation InitializeCard(RecordCardDefinition card) => new InitializeCardOperation(card);

        /// <summary>
        /// The protagonist, card in hand, copies the camera's newest recording at the recorder (ADR-623). No ability, no use,
        /// and nobody learns the content by it. An older recording never replaces a newer one.
        /// </summary>
        public static WorldOperation CopyByHand(EntityId actor, DeviceNetworkDefinition network) => new CopyOperation(actor, network);

        /// <summary>The protagonist moves a breaker within reach to the given position.</summary>
        public static WorldOperation SwitchByHand(EntityId actor, DeviceDefinition breaker, bool on) => new HandOperation(actor, breaker, on);

        /// <summary>One AB_005 use: the light is switched to the given state.</summary>
        public static WorldOperation SwitchLight(EntityId actor, DeviceDefinition light, bool on, CommandId command) => new LightOperation(actor, light, on, command);

        /// <summary>One AB_005 use: the camera's newest unread recording.</summary>
        public static WorldOperation ReadCamera(EntityId actor, DeviceNetworkDefinition network, DeviceDefinition camera, CommandId command) =>
            new ReadOperation(actor, network, camera, command);

        public static WorldOperation Record(DeviceNetworkDefinition network, RecordingDefinition recording) => new RecordOperation(network, recording);

        /// <summary>The initial effect of the choice: the room light flickers. Not a use.</summary>
        public static WorldOperation StartFlicker(EntityId actor) => new FlickerOperation(actor);

        /// <summary>True when the camera runs now, sees the NPC doing that step and has not recorded it yet.</summary>
        public static bool CanRecord(RuntimeWorldState world, DeviceNetworkDefinition network, RecordingDefinition recording, GameTime time)
        {
            var view = network.CameraView;
            return !world.Devices.HasRecording(recording.Camera, recording.Npc, recording.Step) && world.Devices.IsWorking(recording.Camera)
                && world.Npcs.TryGet(recording.Npc, out var npc) && npc.StepIndex == recording.Step && npc.Status == NpcRoutineStatus.Acting
                && !world.Health.IsDead(recording.Npc) && view.CanSee(network.Find(recording.Camera).Position, view.Body(npc.PositionAt(time)));
        }

        /// <summary>The recording the card holds now, or null while it is blank (ADR-623).</summary>
        public static RecordingDefinition CardContent(RuntimeWorldState world, DeviceNetworkDefinition network) =>
            network?.Card != null && world.Devices.TryGetCopy(world.Devices.CardClaim, out var copy) ? network.FindRecording(copy.Camera, copy.Npc, copy.Step) : null;

        /// <summary>The card and its copies are the defined ones, with the authored words of the very recording (ADR-623).</summary>
        public static bool CopiesFollow(RuntimeWorldState world, DeviceNetworkDefinition network)
        {
            var card = network?.Card;
            if (world.Devices.Card != (card?.Item ?? EntityId.None))
            {
                return false;
            }

            foreach (var copy in world.Devices.Copies)
            {
                var recording = network.FindRecording(copy.Camera, copy.Npc, copy.Step);
                if (recording == null || copy.Recorder != card.Recorder || copy.Camera != card.Camera
                    || !world.KnowledgeSources.TryGetClaim(copy.Claim, out var claim) || claim.Key != recording.Key || claim.Value != recording.Text)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>True when the actor's recorded position is within <paramref name="reach"/> horizontal metres of the device.</summary>
        public static bool IsWithin(RuntimeWorldState world, EntityId actor, DeviceDefinition device, float reach)
        {
            if (!InvestigationOperations.TryGetPlayerPosition(world, actor, out var feet))
            {
                return false;
            }

            var x = (double)feet.X - device.Position.X;
            var z = (double)feet.Z - device.Position.Z;
            return Math.Sqrt(x * x + z * z) <= reach;
        }

        private static WorldRuleViolation CheckAbility(RuntimeWorldState world, EntityId actor, AbilitySelectionStatus status)
        {
            if (world.Abilities.Selector != actor)
            {
                return WorldRuleViolation.NotAbilityOwner;
            }

            if (world.Abilities.Selected != TechnokinesisAbility.Id || world.Abilities.Status != status)
            {
                return WorldRuleViolation.AbilityNotAvailable;
            }

            return world.Health.IsDead(actor) ? WorldRuleViolation.ActorDead : WorldRuleViolation.None;
        }

        private static WorldRuleViolation CheckUse(RuntimeWorldState world, EntityId actor, DeviceDefinition device, DeviceFunction function)
        {
            var violation = CheckAbility(world, actor, AbilitySelectionStatus.Completed);
            if (violation != WorldRuleViolation.None)
            {
                return violation;
            }

            if (!world.Devices.TryGet(device.Id, out var state) || state.Function != function)
            {
                return WorldRuleViolation.InvalidDevice;
            }

            if (!IsWithin(world, actor, device, TechnokinesisAbility.Range))
            {
                return WorldRuleViolation.DeviceOutOfReach;
            }

            return world.Devices.IsPowered(device.Id) ? WorldRuleViolation.None : WorldRuleViolation.DeviceWithoutPower;
        }

        private static void Switch(RuntimeWorldState world, WorldOperationContext context, DeviceState before, EntityId actor)
        {
            world.Devices.Set(before.Switched(context.Time));
            context.RecordUndo(() => world.Devices.Set(before));
            context.Emit(WorldEventType.DeviceSwitched, before.Id, actor);
        }

        private static void CountUse(RuntimeWorldState world, WorldOperationContext context, EntityId actor, EntityId device, CommandId command)
        {
            var activations = world.Activations;
            var before = activations.Current;
            var use = new AbilityActivation(before.NextId, TechnokinesisAbility.Id, actor, device, context.Time, command,
                AbilityActivationStatus.Active, context.Time, AbilityActivationEndReason.None, CommandId.None);
            activations.Set(before.Started(use).Finished(use.Ended(context.Time, AbilityActivationEndReason.InstantUse, command)));
            context.RecordUndo(() => activations.Set(before));
            context.Emit(WorldEventType.AbilityActivationStarted, device, actor);
            context.Emit(WorldEventType.AbilityActivationEnded, device, actor);
        }

        private static CommandId Required(CommandId command) =>
            command.IsValid ? command : throw new ArgumentException("A use needs its Command.", nameof(command));

        private sealed class InitializeOperation : WorldOperation
        {
            private readonly DeviceDefinition _device;

            public InitializeOperation(DeviceDefinition device) => _device = device ?? throw new ArgumentNullException(nameof(device));

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Devices.TryGet(_device.Id, out _) || !world.Entities.TryGetKind(_device.Id, out var kind) || kind != EntityKind.Device)
                {
                    return WorldRuleViolation.InvalidDevice;
                }

                world.Devices.Set(new DeviceState(_device.Id, _device.Function, _device.PowerSource, _device.IsOn, _device.IsOn, 0, LoopDefinition.StartTime));
                context.RecordUndo(() => world.Devices.Remove(_device.Id));
                return WorldRuleViolation.None;
            }
        }

        private sealed class HandOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly DeviceDefinition _breaker;
            private readonly bool _on;

            public HandOperation(EntityId actor, DeviceDefinition breaker, bool on)
            {
                _actor = actor;
                _breaker = breaker ?? throw new ArgumentNullException(nameof(breaker));
                _on = on;
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_actor != world.LoopState.Protagonist)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                if (!world.Devices.TryGet(_breaker.Id, out var state) || state.Function != DeviceFunction.Breaker)
                {
                    return WorldRuleViolation.InvalidDevice;
                }

                if (!IsWithin(world, _actor, _breaker, DeviceNetworkDefinition.HandReach))
                {
                    return WorldRuleViolation.DeviceOutOfReach;
                }

                if (state.IsOn == _on)
                {
                    return WorldRuleViolation.DeviceUnchanged;
                }

                Switch(world, context, state, _actor);
                return WorldRuleViolation.None;
            }
        }

        private sealed class InitializeCardOperation : WorldOperation
        {
            private readonly RecordCardDefinition _card;

            public InitializeCardOperation(RecordCardDefinition card) => _card = card ?? throw new ArgumentNullException(nameof(card));

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (world.Devices.Card.IsValid || !world.Items.TryGetPlacement(_card.Item, out _))
                {
                    return WorldRuleViolation.InvalidDevice;
                }

                world.Devices.SetCard(_card.Item, 0);
                context.RecordUndo(() => world.Devices.SetCard(EntityId.None, 0));
                return WorldRuleViolation.None;
            }
        }

        private sealed class CopyOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly DeviceNetworkDefinition _network;

            public CopyOperation(EntityId actor, DeviceNetworkDefinition network)
            {
                _actor = actor;
                _network = network ?? throw new ArgumentNullException(nameof(network));
                if (network.Card == null)
                {
                    throw new ArgumentException("The network has no record card.", nameof(network));
                }
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (_actor != world.LoopState.Protagonist)
                {
                    return WorldRuleViolation.InvalidActor;
                }

                if (world.Health.IsDead(_actor))
                {
                    return WorldRuleViolation.ActorDead;
                }

                var card = _network.Card;
                var store = world.Devices;
                if (store.Card != card.Item || !store.TryGet(card.Recorder, out var recorder) || recorder.Function != DeviceFunction.Recorder)
                {
                    return WorldRuleViolation.InvalidDevice;
                }

                if (!IsWithin(world, _actor, _network.Find(card.Recorder), DeviceNetworkDefinition.HandReach))
                {
                    return WorldRuleViolation.DeviceOutOfReach;
                }

                if (!store.IsWorking(card.Recorder))
                {
                    return WorldRuleViolation.DeviceWithoutPower;
                }

                if (!world.Items.TryGetPlacement(card.Item, out var placement) || !placement.Equals(ItemPlacement.HeldBy(_actor)))
                {
                    return WorldRuleViolation.NotHolding;
                }

                // Two recordings of the same moment replace each other, so that neither is lost for good.
                var current = store.TryGetCopy(store.CardClaim, out var held) ? store.FindRecording(held.Camera, held.Npc, held.Step) : null;
                RecordingRecord newest = null;
                foreach (var recording in store.Recordings)
                {
                    if (recording.Camera == card.Camera && recording != current && (newest == null || recording.Time > newest.Time))
                    {
                        newest = recording;
                    }
                }

                if (newest == null || (current != null && newest.Time < current.Time))
                {
                    return WorldRuleViolation.NoRecordingToRead;
                }

                RecordCopy copy = null;
                foreach (var known in store.Copies)
                {
                    if (known.Camera == newest.Camera && known.Npc == newest.Npc && known.Step == newest.Step)
                    {
                        copy = known;
                    }
                }

                if (copy == null)
                {
                    var definition = _network.FindRecording(newest.Camera, newest.Npc, newest.Step);
                    var id = world.KnowledgeSources.NextClaimId;
                    var claim = new ClaimRecord(id, definition.Key, definition.Text, newest.Camera, context.Time, KnowledgeTemporalScope.CurrentLoop, newest.Time.Milliseconds, 0, 0, id);
                    ClaimOperations.AddClaim(world, context, claim);
                    copy = new RecordCopy(card.Recorder, newest.Camera, newest.Npc, newest.Step, claim);
                    store.Add(copy);
                    context.RecordUndo(() => store.Remove(copy));
                }

                var before = store.CardClaim;
                store.SetCard(card.Item, copy.Claim);
                context.RecordUndo(() => store.SetCard(card.Item, before));
                context.Emit(WorldEventType.DeviceRecordCopied, card.Item, card.Recorder);
                return WorldRuleViolation.None;
            }
        }

        private sealed class LightOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly DeviceDefinition _light;
            private readonly bool _on;
            private readonly CommandId _command;

            public LightOperation(EntityId actor, DeviceDefinition light, bool on, CommandId command)
            {
                _actor = actor;
                _light = light ?? throw new ArgumentNullException(nameof(light));
                _on = on;
                _command = Required(command);
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckUse(world, _actor, _light, DeviceFunction.Light);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                world.Devices.TryGet(_light.Id, out var state);
                if (state.IsOn == _on)
                {
                    return WorldRuleViolation.DeviceUnchanged;
                }

                Switch(world, context, state, _actor);
                CountUse(world, context, _actor, _light.Id, _command);
                return WorldRuleViolation.None;
            }
        }

        private sealed class ReadOperation : WorldOperation
        {
            private readonly EntityId _actor;
            private readonly DeviceNetworkDefinition _network;
            private readonly DeviceDefinition _camera;
            private readonly CommandId _command;

            public ReadOperation(EntityId actor, DeviceNetworkDefinition network, DeviceDefinition camera, CommandId command)
            {
                _actor = actor;
                _network = network ?? throw new ArgumentNullException(nameof(network));
                _camera = camera ?? throw new ArgumentNullException(nameof(camera));
                _command = Required(command);
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckUse(world, _actor, _camera, DeviceFunction.Camera);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                RecordingRecord newest = null;
                foreach (var recording in world.Devices.Recordings)
                {
                    if (recording.Camera == _camera.Id && !recording.IsRead && (newest == null || recording.Time > newest.Time))
                    {
                        newest = recording;
                    }
                }

                if (newest == null)
                {
                    return WorldRuleViolation.NoRecordingToRead;
                }

                // What the camera has is a record with its exact time, not something the protagonist saw.
                var definition = _network.FindRecording(newest.Camera, newest.Npc, newest.Step);
                var id = world.KnowledgeSources.NextClaimId;
                var claim = new ClaimRecord(id, definition.Key, definition.Text, _actor, context.Time, KnowledgeTemporalScope.CurrentLoop, newest.Time.Milliseconds, 0, 0, id);
                ClaimOperations.AddClaim(world, context, claim);
                ClaimOperations.LearnClaim(world, context, _actor, claim, KnowledgeChannel.Ability, KnowledgeVerification.DeviceRecord);
                world.Devices.Replace(new RecordingRecord(newest.Camera, newest.Npc, newest.Step, newest.Time, claim));
                context.RecordUndo(() => world.Devices.Replace(newest));
                CountUse(world, context, _actor, _camera.Id, _command);
                return WorldRuleViolation.None;
            }
        }

        private sealed class RecordOperation : WorldOperation
        {
            private readonly DeviceNetworkDefinition _network;
            private readonly RecordingDefinition _recording;

            public RecordOperation(DeviceNetworkDefinition network, RecordingDefinition recording)
            {
                _network = network ?? throw new ArgumentNullException(nameof(network));
                _recording = recording ?? throw new ArgumentNullException(nameof(recording));
            }

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                if (!CanRecord(world, _network, _recording, context.Time))
                {
                    return WorldRuleViolation.InvalidDevice;
                }

                var record = new RecordingRecord(_recording.Camera, _recording.Npc, _recording.Step, context.Time, null);
                world.Devices.Add(record);
                context.RecordUndo(() => world.Devices.Remove(record));
                context.Emit(WorldEventType.DeviceRecorded, _recording.Camera, _recording.Npc);
                return WorldRuleViolation.None;
            }
        }

        private sealed class FlickerOperation : WorldOperation
        {
            private readonly EntityId _actor;

            public FlickerOperation(EntityId actor) => _actor = actor;

            internal override WorldRuleViolation Apply(RuntimeWorldState world, WorldOperationContext context)
            {
                var violation = CheckAbility(world, _actor, AbilitySelectionStatus.ApplyingInitialEffect);
                if (violation != WorldRuleViolation.None)
                {
                    return violation;
                }

                world.Devices.SetFlicker(context.Time);
                context.RecordUndo(() => world.Devices.SetFlicker(null));
                return WorldRuleViolation.None;
            }
        }
    }
}
