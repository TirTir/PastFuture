using System;
using System.Collections.Generic;
using PastFuture.Application.Abilities;
using PastFuture.Application.Commands;
using PastFuture.Application.Loops;
using PastFuture.Application.Simulation;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Commands;
using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Application.Devices
{
    /// <summary>
    /// The loop's devices (ADR-618): the cameras' recording, the breaker moved by hand with any ability, and AB_005's uses
    /// and initial effect. Created by every <see cref="LoopRuntime"/>, so a prediction sandbox records by the same rule. A
    /// loop without devices registers nothing.
    /// </summary>
    public sealed class DeviceService : ICommandHandler, IStateReactionWork
    {
        private readonly LoopRuntime _loop;
        private CommandId _queued;

        public DeviceService(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            Definition = loop.Definition.Devices;
            CheckSavedDevices();
            if (Definition == null)
            {
                return;
            }

            loop.Simulation.RegisterHandler(BreakerCommand.TypeName, this);
            loop.Simulation.RegisterHandler(LightCommand.TypeName, this);
            loop.Simulation.RegisterHandler(ReadCommand.TypeName, this);
            if (Definition.Card != null)
            {
                loop.Simulation.RegisterHandler(CopyCommand.TypeName, this);
            }

            if (Definition.Recordings.Count > 0)
            {
                loop.Simulation.RegisterStateReactionWork(this);
            }

            if (Definition.InitialLight.IsValid && loop.Abilities.TryGetDefinition(TechnokinesisAbility.Id, out _))
            {
                loop.Abilities.RegisterInitialEffect(TechnokinesisAbility.Id, new InitialEffect());
            }
        }

        /// <summary>The loop's device content, or null.</summary>
        public DeviceNetworkDefinition Definition { get; }

        public bool IsActive => _loop.IsActive && !_loop.IsTerminationRequested;

        /// <summary>True when the protagonist has AB_005 and its initial effect is done.</summary>
        public bool IsAvailable => IsActive && Definition != null && _loop.World.Abilities.Selected == TechnokinesisAbility.Id
            && _loop.World.Abilities.Status == AbilitySelectionStatus.Completed;

        public bool IsFlickering => _loop.World.Devices.FlickerStartedAt is { } started && TechnokinesisAbility.IsFlickering(started, _loop.Simulation.Now);

        /// <summary>Recordings read in this loop.</summary>
        public int ReadCount
        {
            get
            {
                var count = 0;
                foreach (var recording in _loop.World.Devices.Recordings)
                {
                    count += recording.IsRead ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>When and what the recording read last shows, or null. It names nothing that is still unread.</summary>
        public string LatestText
        {
            get
            {
                RecordingRecord latest = null;
                foreach (var recording in _loop.World.Devices.Recordings)
                {
                    if (recording.IsRead && (latest == null || recording.Claim > latest.Claim))
                    {
                        latest = recording;
                    }
                }

                return latest == null ? null : $"Day {latest.Time.Day} {latest.Time.Hour:00}:{latest.Time.Minute:00} · "
                    + Definition.FindRecording(latest.Camera, latest.Npc, latest.Step).Text;
            }
        }

        public bool IsOn(EntityId device) => _loop.World.Devices.TryGet(device, out var state) && state.IsOn;

        public bool IsPowered(EntityId device) => _loop.World.Devices.IsPowered(device);

        /// <summary>What the device looks like now: running, and not in a dark part of the flicker.</summary>
        public bool LooksOn(EntityId device) => _loop.World.Devices.IsWorking(device)
            && !(device == Definition?.InitialLight && _loop.World.Devices.FlickerStartedAt is { } started && TechnokinesisAbility.IsDark(started, _loop.Simulation.Now));

        public bool IsBreaker(EntityId device) => Definition?.Find(device)?.Function == DeviceFunction.Breaker;

        /// <summary>The recorder that writes the loop's record card (ADR-623).</summary>
        public bool IsRecorder(EntityId device) => Definition?.Card != null && Definition.Card.Recorder == device;

        public bool HoldsCard => Definition?.Card != null && _loop.World.Items.TryGetPlacement(Definition.Card.Item, out var placement)
            && placement.Equals(Domain.Items.ItemPlacement.HeldBy(_loop.Protagonist));

        public bool IsWithinHandReach(EntityId device) => IsWithin(device, DeviceNetworkDefinition.HandReach);

        public bool IsWithinRange(EntityId device) => IsWithin(device, TechnokinesisAbility.Range);

        /// <summary>Moves a breaker by hand to the other position.</summary>
        public CommandSubmission SwitchBreaker(EntityId actor, EntityId breaker) => SubmitOnce(actor, new BreakerCommand(breaker, !IsOn(breaker)));

        /// <summary>Copies the camera's newest recording onto the held card by hand (ADR-623).</summary>
        public CommandSubmission CopyRecord(EntityId actor, EntityId recorder) => SubmitOnce(actor, new CopyCommand(recorder));

        /// <summary>One AB_005 use on a light or a camera: switches the light to the other state, or reads the camera.</summary>
        public CommandSubmission Use(EntityId actor, EntityId device) =>
            SubmitOnce(actor, Definition?.Find(device)?.Function == DeviceFunction.Camera ? new ReadCommand(device) : (ICommandPayload)new LightCommand(device, !IsOn(device)));

        public bool IsPending(CommandId command) => _loop.Simulation.IsPending(command);

        public bool TryGetReceipt(CommandId command, out CommandReceipt receipt) => _loop.Simulation.TryGetReceipt(command, out receipt);

        public CommandHandlerResult Handle(CommandContext context)
        {
            if (context.Command.Source != CommandSource.Player)
            {
                return CommandHandlerResult.Rejected(CommandRejection.SourceNotAllowed);
            }

            var actor = context.Command.Actor;
            var device = Definition.Find((context.Command.Payload as DeviceCommand)?.Device ?? EntityId.None);
            if (device == null)
            {
                return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
            }

            WorldOperation operation;
            switch (context.Command.Payload)
            {
                case BreakerCommand breaker:
                    operation = DeviceOperations.SwitchByHand(actor, device, breaker.On);
                    break;
                case CopyCommand _:
                    if (!IsRecorder(device.Id))
                    {
                        return CommandHandlerResult.Rejected(CommandRejection.InvalidPayload);
                    }

                    operation = DeviceOperations.CopyByHand(actor, Definition);
                    break;
                case LightCommand light:
                    operation = DeviceOperations.SwitchLight(actor, device, light.On, context.Command.Id);
                    break;
                default:
                    operation = DeviceOperations.ReadCamera(actor, Definition, device, context.Command.Id);
                    break;
            }

            return CommandHandlerResult.FromCommit(context.Commit(context.BeginChange().Add(operation).Build()));
        }

        string IStateReactionWork.Name => "Devices.Recording";

        bool IStateReactionWork.HasWork(RuntimeWorldState world, GameTime time)
        {
            foreach (var recording in Definition.Recordings)
            {
                if (DeviceOperations.CanRecord(world, Definition, recording, time))
                {
                    return true;
                }
            }

            return false;
        }

        void IStateReactionWork.React(StateReactionContext context)
        {
            var change = context.BeginChange();
            foreach (var recording in Definition.Recordings)
            {
                if (DeviceOperations.CanRecord(context.World, Definition, recording, context.Now))
                {
                    change.Add(DeviceOperations.Record(Definition, recording));
                }
            }

            var result = context.Commit(change.Build());
            if (!result.IsCommitted)
            {
                throw new InvalidOperationException("Recording failed: " + result);
            }
        }

        private bool IsWithin(EntityId device, float reach)
        {
            var definition = Definition?.Find(device);
            return definition != null && DeviceOperations.IsWithin(_loop.World, _loop.Protagonist, definition, reach);
        }

        private CommandSubmission SubmitOnce(EntityId actor, ICommandPayload payload)
        {
            if (actor == _loop.Protagonist && _queued.IsValid && _loop.Simulation.IsPending(_queued))
            {
                return new CommandSubmission(CommandSubmissionStatus.AlreadyQueued, _queued, CommandRejection.None);
            }

            var result = _loop.Simulation.Submit(CommandSource.Player, actor, payload);
            if (result.IsAccepted && actor == _loop.Protagonist)
            {
                _queued = result.Id;
            }

            return result;
        }

        private void CheckSavedDevices()
        {
            var store = _loop.World.Devices;
            if (store.Devices.Count != (Definition?.Devices.Count ?? 0))
            {
                throw new ArgumentException("Saved devices differ from the definition.");
            }

            foreach (var state in store.Devices)
            {
                var device = Definition.Find(state.Id);
                if (device == null || device.Function != state.Function || device.PowerSource != state.PowerSource || device.IsOn != state.WasOnAtStart)
                {
                    throw new ArgumentException($"Saved device {state.Id} differs from the definition.");
                }
            }

            foreach (var recording in store.Recordings)
            {
                if (Definition?.FindRecording(recording.Camera, recording.Npc, recording.Step) == null)
                {
                    throw new ArgumentException("A saved recording is not defined.");
                }
            }

            if (!DeviceOperations.CopiesFollow(_loop.World, Definition))
            {
                throw new ArgumentException("The saved record card differs from the definition.");
            }
        }

        /// <summary>GDD 5.2 "모니터의 전자 장치 이상", 15-2 "모니터는 조명": the room light flickers for a moment. Not a use.</summary>
        private sealed class InitialEffect : IInitialAbilityEffectHandler
        {
            public void Plan(InitialAbilityEffectContext context) => context.Change.Add(DeviceOperations.StartFlicker(context.Selector));
        }

        private abstract class DeviceCommand
        {
            protected DeviceCommand(EntityId device) => Device = device;

            public EntityId Device { get; }
        }

        private sealed class BreakerCommand : DeviceCommand, ICommandPayload
        {
            public const string TypeName = "Device.Breaker";

            public BreakerCommand(EntityId device, bool on) : base(device) => On = on;

            public string CommandType => TypeName;
            public bool On { get; }
        }

        private sealed class CopyCommand : DeviceCommand, ICommandPayload
        {
            public const string TypeName = "Device.CopyRecord";

            public CopyCommand(EntityId device) : base(device)
            {
            }

            public string CommandType => TypeName;
        }

        private sealed class LightCommand : DeviceCommand, ICommandPayload
        {
            public const string TypeName = "Technokinesis.Light";

            public LightCommand(EntityId device, bool on) : base(device) => On = on;

            public string CommandType => TypeName;
            public bool On { get; }
        }

        private sealed class ReadCommand : DeviceCommand, ICommandPayload
        {
            public const string TypeName = "Technokinesis.Read";

            public ReadCommand(EntityId device) : base(device)
            {
            }

            public string CommandType => TypeName;
        }
    }
}
