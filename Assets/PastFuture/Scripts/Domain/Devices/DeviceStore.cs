using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Time;

namespace PastFuture.Domain.Devices
{
    /// <summary>The actual state of one device. Immutable; a change makes a new one.</summary>
    public sealed class DeviceState
    {
        internal DeviceState(EntityId id, DeviceFunction function, EntityId powerSource, bool wasOnAtStart, bool isOn, long switches, GameTime changedAt)
        {
            if (!id.IsValid || !Enum.IsDefined(typeof(DeviceFunction), function) || switches < 0)
            {
                throw new ArgumentException("Invalid device state.");
            }

            Id = id;
            Function = function;
            PowerSource = powerSource;
            WasOnAtStart = wasOnAtStart;
            IsOn = isOn;
            Switches = switches;
            ChangedAt = changedAt;
        }

        public EntityId Id { get; }
        public DeviceFunction Function { get; }
        public EntityId PowerSource { get; }
        public bool WasOnAtStart { get; }

        /// <summary>The position of its own switch. Whether it runs also depends on the power (<see cref="DeviceStore.IsWorking"/>).</summary>
        public bool IsOn { get; }

        /// <summary>How often it was switched in this loop.</summary>
        public long Switches { get; }

        /// <summary>When it was switched last; the loop start before that.</summary>
        public GameTime ChangedAt { get; }

        internal DeviceState Switched(GameTime time) =>
            new DeviceState(Id, Function, PowerSource, WasOnAtStart, !IsOn, checked(Switches + 1), time);
    }

    /// <summary>Something a camera really saw while it was running, and the protagonist's claim once it was read.</summary>
    public sealed class RecordingRecord
    {
        internal RecordingRecord(EntityId camera, EntityId npc, int step, GameTime time, ClaimRecord claim)
        {
            if (!camera.IsValid || !npc.IsValid || step < 0)
            {
                throw new ArgumentException("Invalid recording.");
            }

            Camera = camera;
            Npc = npc;
            Step = step;
            Time = time;
            Claim = claim?.Id ?? 0;
            ReadAt = claim?.AssertedAt;
        }

        public EntityId Camera { get; }
        public EntityId Npc { get; }
        public int Step { get; }

        /// <summary>When the camera first saw it.</summary>
        public GameTime Time { get; }

        /// <summary>0 while nobody has read it.</summary>
        public long Claim { get; }
        public GameTime? ReadAt { get; }
        public bool IsRead => Claim > 0;
    }

    /// <summary>The loop's devices and recordings (ADR-618). Changes only through <see cref="DeviceOperations"/>.</summary>
    public sealed class DeviceStore
    {
        private readonly SortedDictionary<EntityId, DeviceState> _devices = new SortedDictionary<EntityId, DeviceState>();
        private readonly List<RecordingRecord> _recordings = new List<RecordingRecord>();

        internal DeviceStore()
        {
        }

        public IReadOnlyList<DeviceState> Devices => new List<DeviceState>(_devices.Values).AsReadOnly();

        /// <summary>In the order they were recorded.</summary>
        public IReadOnlyList<RecordingRecord> Recordings => _recordings.AsReadOnly();

        /// <summary>When the chosen monitor made the room light flicker; null without it. Not a use.</summary>
        public GameTime? FlickerStartedAt { get; private set; }

        public bool TryGet(EntityId device, out DeviceState state) => _devices.TryGetValue(device, out state);

        public bool IsPowered(EntityId device) => _devices.TryGetValue(device, out var state)
            && (!state.PowerSource.IsValid || (_devices.TryGetValue(state.PowerSource, out var source) && source.IsOn));

        /// <summary>Switched on and supplied.</summary>
        public bool IsWorking(EntityId device) => IsPowered(device) && _devices[device].IsOn;

        public bool HasRecording(EntityId camera, EntityId npc, int step) => IndexOf(camera, npc, step) >= 0;

        internal void Set(DeviceState state) => _devices[state.Id] = state;

        internal void Remove(EntityId device) => _devices.Remove(device);

        internal void Add(RecordingRecord record) => _recordings.Add(record);

        internal void Remove(RecordingRecord record) => _recordings.Remove(record);

        /// <summary>Puts <paramref name="record"/> in the place of the same recording.</summary>
        internal void Replace(RecordingRecord record) => _recordings[IndexOf(record.Camera, record.Npc, record.Step)] = record;

        internal void SetFlicker(GameTime? time) => FlickerStartedAt = time;

        private int IndexOf(EntityId camera, EntityId npc, int step) =>
            _recordings.FindIndex(r => r.Camera == camera && r.Npc == npc && r.Step == step);
    }
}
