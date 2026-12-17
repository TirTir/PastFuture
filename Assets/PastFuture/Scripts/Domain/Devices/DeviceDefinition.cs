using System;
using System.Collections.Generic;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Perception;
using PastFuture.Domain.Spatial;

namespace PastFuture.Domain.Devices
{
    /// <summary>What a device can do. Stored values; never renumber.</summary>
    public enum DeviceFunction
    {
        Light = 1,
        Camera = 2,

        /// <summary>A mechanical switch that supplies other devices. It is moved by hand, not by AB_005.</summary>
        Breaker = 3,
    }

    /// <summary>One fixed device of a loop (Handover 16-9 AB_005 "실제 Device ID, 기능·전원·연결 관계", ADR-618).</summary>
    public sealed class DeviceDefinition
    {
        public DeviceDefinition(EntityId id, string name, DeviceFunction function, EntityId powerSource, WorldPosition position, WorldPosition size, bool isOn = true)
        {
            if (!id.IsValid || string.IsNullOrEmpty(name) || !Enum.IsDefined(typeof(DeviceFunction), function) || powerSource == id
                || (function == DeviceFunction.Breaker && powerSource.IsValid) || !(size.X > 0 && size.Y > 0 && size.Z > 0))
            {
                throw new ArgumentException("Invalid device definition.");
            }

            Id = id;
            Name = name;
            Function = function;
            PowerSource = powerSource;
            Position = position;
            Size = size;
            IsOn = isOn;
        }

        public EntityId Id { get; }
        public string Name { get; }
        public DeviceFunction Function { get; }

        /// <summary>The breaker it is connected to; None for a device on the uninterrupted supply.</summary>
        public EntityId PowerSource { get; }
        public WorldPosition Position { get; }
        public WorldPosition Size { get; }

        /// <summary>Whether it is switched on when the loop starts.</summary>
        public bool IsOn { get; }
    }

    /// <summary>What a camera's picture of an NPC at one routine step shows. It exists only after the camera really saw it.</summary>
    public sealed class RecordingDefinition
    {
        public RecordingDefinition(EntityId camera, EntityId npc, int step, KnowledgeKey key, string text)
        {
            if (!camera.IsValid || !npc.IsValid || step < 0 || !key.IsValid || string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("Invalid recording definition.");
            }

            Camera = camera;
            Npc = npc;
            Step = step;
            Key = key;
            Text = text;
        }

        public EntityId Camera { get; }
        public EntityId Npc { get; }
        public int Step { get; }
        public KnowledgeKey Key { get; }
        public string Text { get; }
    }

    /// <summary>The devices of a loop, how they are connected and what its cameras can record (ADR-618).</summary>
    public sealed class DeviceNetworkDefinition
    {
        /// <summary>Horizontal metres to a breaker that is moved by hand (the same as talking and reading, ADR-605).</summary>
        public const float HandReach = 2.5f;

        /// <param name="cameraView">The cameras' distance and obstacles; the eye is the camera itself.</param>
        /// <param name="initialLight">The light that flickers when the monitor is chosen; None for no initial effect.</param>
        public DeviceNetworkDefinition(IEnumerable<DeviceDefinition> devices, IEnumerable<RecordingDefinition> recordings, PerceptionProfile cameraView, EntityId initialLight)
        {
            var all = new List<DeviceDefinition>(devices ?? Array.Empty<DeviceDefinition>());
            var pictures = new List<RecordingDefinition>(recordings ?? Array.Empty<RecordingDefinition>());
            if (all.Contains(null) || pictures.Contains(null) || (pictures.Count > 0 && cameraView == null))
            {
                throw new ArgumentException("Invalid device network.");
            }

            all.Sort((a, b) => a.Id.CompareTo(b.Id));
            Devices = all.AsReadOnly();
            Recordings = pictures.AsReadOnly();
            CameraView = cameraView;
            InitialLight = initialLight;

            var ids = new HashSet<EntityId>();
            foreach (var device in all)
            {
                if (!ids.Add(device.Id) || (device.PowerSource.IsValid && Find(device.PowerSource)?.Function != DeviceFunction.Breaker))
                {
                    throw new ArgumentException($"Device {device.Id} is listed twice or is not connected to a breaker.", nameof(devices));
                }
            }

            var steps = new HashSet<(EntityId, EntityId, int)>();
            var keys = new HashSet<KnowledgeKey>();
            foreach (var picture in pictures)
            {
                if (Find(picture.Camera)?.Function != DeviceFunction.Camera || !steps.Add((picture.Camera, picture.Npc, picture.Step)) || !keys.Add(picture.Key))
                {
                    throw new ArgumentException("Recordings need their own camera, step and key.", nameof(recordings));
                }
            }

            if (initialLight.IsValid && Find(initialLight)?.Function != DeviceFunction.Light)
            {
                throw new ArgumentException("Only a light can flicker.", nameof(initialLight));
            }
        }

        public IReadOnlyList<DeviceDefinition> Devices { get; }
        public IReadOnlyList<RecordingDefinition> Recordings { get; }
        public PerceptionProfile CameraView { get; }
        public EntityId InitialLight { get; }

        /// <summary>Null when the device is not part of this network.</summary>
        public DeviceDefinition Find(EntityId device)
        {
            foreach (var candidate in Devices)
            {
                if (candidate.Id == device)
                {
                    return candidate;
                }
            }

            return null;
        }

        public RecordingDefinition FindRecording(EntityId camera, EntityId npc, int step)
        {
            foreach (var candidate in Recordings)
            {
                if (candidate.Camera == camera && candidate.Npc == npc && candidate.Step == step)
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
