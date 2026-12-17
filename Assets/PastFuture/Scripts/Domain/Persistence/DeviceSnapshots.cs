using System;
using System.Collections.Generic;
using PastFuture.Domain.Abilities;
using PastFuture.Domain.Devices;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Time;
using PastFuture.Domain.World;

namespace PastFuture.Domain.Persistence
{
    /// <summary>World schema 21 (ADR-618). Always present; empty arrays when the loop has no devices.</summary>
    public sealed class DeviceStoreData
    {
        /// <summary>Null without the initial effect.</summary>
        public long? FlickerStartedAt { get; set; }
        public DeviceData[] Devices { get; set; }
        public RecordingData[] Recordings { get; set; }
    }

    public sealed class DeviceData
    {
        public long Id { get; set; }
        public int Function { get; set; }

        /// <summary>0 for the uninterrupted supply.</summary>
        public long PowerSource { get; set; }
        public bool WasOnAtStart { get; set; }
        public bool IsOn { get; set; }
        public long Switches { get; set; }
        public long ChangedAt { get; set; }
    }

    public sealed class RecordingData
    {
        public long Camera { get; set; }
        public long Npc { get; set; }
        public int Step { get; set; }
        public long Time { get; set; }

        /// <summary>0 while it is unread.</summary>
        public long Claim { get; set; }
    }

    /// <summary>Saves the devices' real state, what the cameras recorded and which recordings were read (ADR-618).</summary>
    public static class DeviceSnapshots
    {
        public static DeviceStoreData Capture(DeviceStore store)
        {
            var devices = new List<DeviceData>();
            foreach (var d in store.Devices)
            {
                devices.Add(new DeviceData
                {
                    Id = d.Id.Value, Function = (int)d.Function, PowerSource = d.PowerSource.Value, WasOnAtStart = d.WasOnAtStart,
                    IsOn = d.IsOn, Switches = d.Switches, ChangedAt = d.ChangedAt.Milliseconds,
                });
            }

            var recordings = new List<RecordingData>();
            foreach (var r in store.Recordings)
            {
                recordings.Add(new RecordingData { Camera = r.Camera.Value, Npc = r.Npc.Value, Step = r.Step, Time = r.Time.Milliseconds, Claim = r.Claim });
            }

            return new DeviceStoreData { FlickerStartedAt = store.FlickerStartedAt?.Milliseconds, Devices = devices.ToArray(), Recordings = recordings.ToArray() };
        }

        /// <summary>The knowledge sources must be restored first: a read recording without its claim is refused.</summary>
        public static void Restore(RuntimeWorldState world, DeviceStoreData data)
        {
            var store = world.Devices;
            WorldSnapshot.Require(data, "devices");
            try
            {
                store.SetFlicker(data.FlickerStartedAt.HasValue ? new GameTime(data.FlickerStartedAt.Value) : (GameTime?)null);
                foreach (var d in WorldSnapshot.Require(data.Devices, "device states"))
                {
                    WorldSnapshot.Require(d, "device state");
                    var id = new EntityId(d.Id);
                    if (store.TryGet(id, out _))
                    {
                        throw new SnapshotException($"Device {id} is listed twice.");
                    }

                    store.Set(new DeviceState(id, WorldSnapshot.Enum<DeviceFunction>(d.Function), d.PowerSource == 0 ? EntityId.None : new EntityId(d.PowerSource),
                        d.WasOnAtStart, d.IsOn, d.Switches, new GameTime(d.ChangedAt)));
                }

                foreach (var r in WorldSnapshot.Require(data.Recordings, "recordings"))
                {
                    WorldSnapshot.Require(r, "recording");
                    ClaimRecord claim = null;
                    if (store.HasRecording(new EntityId(r.Camera), new EntityId(r.Npc), r.Step)
                        || (r.Claim != 0 && !world.KnowledgeSources.TryGetClaim(r.Claim, out claim)))
                    {
                        throw new SnapshotException("A recording is listed twice or its claim is missing.");
                    }

                    store.Add(new RecordingRecord(new EntityId(r.Camera), new EntityId(r.Npc), r.Step, new GameTime(r.Time), claim));
                }
            }
            catch (ArgumentException e)
            {
                throw new SnapshotException("Invalid device snapshot.", e);
            }
        }

        public static void Validate(RuntimeWorldState world, List<string> errors)
        {
            var store = world.Devices;
            var selected = world.Abilities.Selected == TechnokinesisAbility.Id;
            if (store.FlickerStartedAt.HasValue != (selected && world.Abilities.InitialEffectOutcome == InitialAbilityEffectOutcome.Applied)
                || store.FlickerStartedAt > world.LastCommitTime)
            {
                errors.Add("The flickering light does not match the initial effect.");
            }

            var uses = 0L;
            foreach (var device in store.Devices)
            {
                if (!world.Entities.TryGetKind(device.Id, out var kind) || kind != EntityKind.Device
                    || (device.PowerSource.IsValid && (device.Function == DeviceFunction.Breaker
                        || !store.TryGet(device.PowerSource, out var source) || source.Function != DeviceFunction.Breaker)))
                {
                    errors.Add($"Device {device.Id} is not a device or has no supply.");
                }

                if (device.IsOn != (device.WasOnAtStart == (device.Switches % 2 == 0)) || device.ChangedAt > world.LastCommitTime
                    || (device.Switches == 0 && device.ChangedAt != LoopDefinition.StartTime)
                    || (device.Switches > 0 && device.Function == DeviceFunction.Camera))
                {
                    errors.Add($"Device {device.Id} does not match how it was switched.");
                }

                uses += device.Function == DeviceFunction.Light ? device.Switches : 0;
            }

            foreach (var entity in world.Entities.GetAllSorted())
            {
                if (entity.Value == EntityKind.Device && !store.TryGet(entity.Key, out _))
                {
                    errors.Add($"Device {entity.Key} has no state.");
                }
            }

            var claims = new HashSet<long>();
            foreach (var recording in store.Recordings)
            {
                uses += recording.IsRead ? 1 : 0;
                if (!store.TryGet(recording.Camera, out var camera) || camera.Function != DeviceFunction.Camera || recording.Time > world.LastCommitTime
                    || !HappenedBefore(world, recording) || RecordedWithoutPower(store, camera, recording)
                    || (recording.IsRead && (!claims.Add(recording.Claim) || !IsReadClaim(world, recording))))
                {
                    errors.Add($"The recording of {recording.Npc} step {recording.Step} has no matching event.");
                }
            }

            if (uses != world.Activations.GetUseCount(world.Abilities.Selector, TechnokinesisAbility.Id) || (uses > 0 && !selected))
            {
                errors.Add("The used devices do not match the uses.");
            }

            foreach (var use in world.Activations.RecentlyEnded)
            {
                if (use.Ability == TechnokinesisAbility.Id && !HasEffect(store, use))
                {
                    errors.Add($"Activation {use.Id} has no matching device.");
                }
            }
        }

        /// <summary>True when the claim is one this store recorded, so knowing it comes from a device.</summary>
        internal static bool IsSource(RuntimeWorldState world, long claim)
        {
            foreach (var recording in world.Devices.Recordings)
            {
                if (recording.IsRead && recording.Claim == claim)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The NPC really arrived at that step before the camera saw it there.</summary>
        private static bool HappenedBefore(RuntimeWorldState world, RecordingRecord recording)
        {
            var key = ClaimOperations.ArrivalKey(recording.Npc, recording.Step);
            foreach (var observation in world.KnowledgeSources.Observations)
            {
                if (observation.Observer == recording.Npc && observation.Key == key && observation.Time <= recording.Time)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool RecordedWithoutPower(DeviceStore store, DeviceState camera, RecordingRecord recording) =>
            !camera.IsOn || (store.TryGet(camera.PowerSource, out var source) && !source.IsOn && recording.Time > source.ChangedAt);

        private static bool IsReadClaim(RuntimeWorldState world, RecordingRecord recording)
        {
            if (!world.KnowledgeSources.TryGetClaim(recording.Claim, out var claim) || claim.Scope != KnowledgeTemporalScope.CurrentLoop
                || claim.OccurrenceTime != recording.Time.Milliseconds)
            {
                return false;
            }

            foreach (var known in world.Knowledge.GetKnowledgeOf(world.LoopState.Protagonist))
            {
                if (known.ClaimId == claim.Id)
                {
                    return known.Verification == KnowledgeVerification.DeviceRecord && known.AcquiredTime == claim.AssertedAt;
                }
            }

            return false;
        }

        private static bool HasEffect(DeviceStore store, AbilityActivation use)
        {
            if (!store.TryGet(use.Target, out var device))
            {
                return false;
            }

            if (device.Function == DeviceFunction.Light)
            {
                return device.Switches > 0 && device.ChangedAt >= use.StartTime;
            }

            foreach (var recording in store.Recordings)
            {
                if (recording.Camera == use.Target && recording.ReadAt == use.StartTime)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
