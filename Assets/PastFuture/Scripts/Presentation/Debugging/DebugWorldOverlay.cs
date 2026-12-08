using System;
using System.Collections.Generic;
using PastFuture.Application.Loops;
using PastFuture.Presentation.Player;

namespace PastFuture.Presentation.Debugging
{
    /// <summary>
    /// Development overlay of the play scene (ADR-598), Editor and Development builds only: shows
    /// <see cref="DebugWorldReport"/> for the loop it was initialized with, toggled by the debug overlay key (F3), and
    /// logs to the Console each new causal trace node and each change of an NPC's routine status, injury, care case or
    /// appointment status. It reads the actual world, never writes it, and is not game UI. Initialized again with the new
    /// loop after every scene reload (loop transition, load).
    /// </summary>
    [UnityEngine.DisallowMultipleComponent]
    public sealed class DebugWorldOverlay : UnityEngine.MonoBehaviour
    {
        private const string LogPrefix = "[PastFuture.Debug]";

        [UnityEngine.SerializeField] private FirstPersonPlayerRig rig;
        [UnityEngine.SerializeField] private bool visible = true;

        private readonly Dictionary<string, string> _states = new Dictionary<string, string>();
        private LoopRuntime _loop;
        private long _lastTraceId;
        private string _text = string.Empty;
        private UnityEngine.GUIStyle _style;

        public bool IsInitialized => _loop != null;

        public bool IsVisible => visible;

        /// <summary>The text shown now. Test access.</summary>
        public string Text => _text;

        /// <summary>Console lines logged since initialization. Test access.</summary>
        public int LoggedLines { get; private set; }

        public void Initialize(LoopRuntime loop)
        {
            _loop = loop ?? throw new ArgumentNullException(nameof(loop));
            _states.Clear();
            _lastTraceId = 0;
            LoggedLines = 0;
            if (!UnityEngine.Debug.isDebugBuild)
            {
                return;
            }

            Log($"{loop.Id} gen {loop.ExecutionGeneration} at {loop.Simulation.Now}, clock x{loop.Simulation.Clock.Scale}.");
            Refresh();
        }

        private void Update()
        {
            if (_loop == null || !UnityEngine.Debug.isDebugBuild)
            {
                return;
            }

            if (rig != null && rig.DebugOverlayPressedThisFrame)
            {
                visible = !visible;
            }

            Refresh();
        }

        private void Refresh()
        {
            _text = DebugWorldReport.Describe(_loop);
            foreach (var node in DebugWorldReport.OrderedTrace(_loop))
            {
                if (node.Id > _lastTraceId)
                {
                    _lastTraceId = node.Id;
                    Log("Trace " + DebugWorldReport.DescribeNode(node));
                }
            }

            var world = _loop.World;
            foreach (var npc in world.Npcs.GetAll())
            {
                var health = world.Health.IsDead(npc.Actor) ? " dead" : world.Health.IsIncapacitated(npc.Actor) ? " injured" : string.Empty;
                Track("NPC " + npc.Actor.Value, $"{npc.Status} step {npc.StepIndex + 1}/{npc.StepCount}{health}");
            }

            foreach (var care in world.Care.GetCases())
            {
                Track("Care " + care.Key, $"{care.Status} due {care.DueAt}");
            }

            foreach (var appointment in world.Appointments.GetAll())
            {
                Track("Appointment " + appointment.Id, $"{appointment.Status} message {appointment.MessageId} read {appointment.ReadClaimId > 0}");
            }

            foreach (var hazard in world.FallingHazards.GetAll())
            {
                Track("Hazard " + hazard.Item.Value, hazard.Status.ToString());
            }

            foreach (var witness in world.Perception.Witnesses)
            {
                Track("Witness " + witness.Witness.Value + " stimulus " + witness.Stimulus, witness.SawActor ? "saw phenomenon and actor" : "saw phenomenon");
            }

            foreach (var credit in world.Perception.Credits)
            {
                Track("Trust " + credit.Witness.Value + "->" + credit.Rescuer.Value,
                    world.NpcSocial.ForObserver(credit.Witness).TrustIn(credit.Rescuer).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        private void Track(string key, string state)
        {
            if (_states.TryGetValue(key, out var previous) && previous == state)
            {
                return;
            }

            _states[key] = state;
            Log($"{key}: {state} at {_loop.Simulation.Now}");
        }

        private void Log(string message)
        {
            LoggedLines++;
            UnityEngine.Debug.Log($"{LogPrefix} {message}", this);
        }

        private void OnGUI()
        {
            if (_loop == null || !visible || !UnityEngine.Debug.isDebugBuild)
            {
                return;
            }

            if (_style == null)
            {
                _style = new UnityEngine.GUIStyle(UnityEngine.GUI.skin.box)
                {
                    alignment = UnityEngine.TextAnchor.UpperLeft,
                    fontSize = 13,
                    wordWrap = false,
                };
            }

            var content = new UnityEngine.GUIContent(_text);
            var size = _style.CalcSize(content);
            UnityEngine.GUI.Box(new UnityEngine.Rect(8, 8, size.x + 8, size.y + 4), content, _style);
        }
    }
}
