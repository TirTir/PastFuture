using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PastFuture.Application.Loops;
using PastFuture.Domain.Causality;
using PastFuture.Domain.Spatial;

namespace PastFuture.Presentation.Debugging
{
    /// <summary>
    /// Development text about the actual world of one loop (ADR-598): clock, falling hazards, NPCs and their health, care
    /// cases, appointments and the causal trace. It reads the true world state, not what the player knows: it is a
    /// debug view for the Editor and Development builds, not game UI and not a knowledge boundary (QG_006). It never
    /// changes the world.
    /// </summary>
    public static class DebugWorldReport
    {
        /// <summary>The overlay text for <paramref name="loop"/>.</summary>
        public static string Describe(LoopRuntime loop)
        {
            var text = new StringBuilder();
            var world = loop.World;
            text.Append("DEBUG actual world state (F3)\n");
            text.Append(loop.Id).Append(" gen ").Append(loop.ExecutionGeneration.ToString(CultureInfo.InvariantCulture))
                .Append("  ").Append(loop.Simulation.Now).Append("  x")
                .Append(loop.Simulation.Clock.Scale.ToString("0.##", CultureInfo.InvariantCulture))
                .Append(loop.IsActive ? string.Empty : "  (closed)").Append('\n');

            foreach (var hazard in world.FallingHazards.GetAll().OrderBy(h => h.Item.Value))
            {
                text.Append("Hazard ").Append(hazard.Item.Value.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(hazard.Status)
                    .Append(" release ").Append(hazard.Definition.ReleaseAt)
                    .Append(loop.FallingHazards.IsControlled(hazard.Item) ? " [telekinesis]" : string.Empty).Append('\n');
            }

            foreach (var npc in world.Npcs.GetAll().OrderBy(n => n.Actor.Value))
            {
                text.Append("NPC ").Append(npc.Actor.Value.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(npc.Status)
                    .Append(" step ").Append((npc.StepIndex + 1).ToString(CultureInfo.InvariantCulture)).Append('/')
                    .Append(npc.StepCount.ToString(CultureInfo.InvariantCulture))
                    .Append(" at ").Append(Format(npc.PositionAt(loop.Simulation.Now)));
                if (world.Health.IsDead(npc.Actor))
                {
                    text.Append(" DEAD");
                }
                else if (world.Health.IsIncapacitated(npc.Actor))
                {
                    text.Append(" INJURED");
                }

                text.Append('\n');
            }

            foreach (var care in world.Care.GetCases().OrderBy(c => c.Key))
            {
                text.Append("Care ").Append(care.Actor.Value.ToString(CultureInfo.InvariantCulture)).Append(": ").Append(care.Status)
                    .Append(" due ").Append(care.DueAt).Append('\n');
            }

            foreach (var appointment in world.Appointments.GetAll().OrderBy(a => a.Id))
            {
                text.Append("Appointment ").Append(appointment.Id).Append(": ").Append(appointment.Status)
                    .Append(" (").Append(appointment.Definition.OpensAt).Append(" ~ ").Append(appointment.Definition.ClosesAt).Append(')')
                    .Append(" message ").Append(appointment.MessageId.ToString(CultureInfo.InvariantCulture))
                    .Append(" read ").Append(appointment.ReadClaimId > 0 ? "yes" : "no").Append('\n');
            }

            // Perception (ADR-600): who actually saw what, and perceived rescues. Debug truth, not anyone's knowledge.
            var perception = world.Perception;
            if (perception.Profile != null)
            {
                foreach (var stimulus in perception.Stimuli)
                {
                    text.Append("Seen ").Append(stimulus.Kind).Append(" #").Append(stimulus.Id.ToString(CultureInfo.InvariantCulture)).Append(" at ")
                        .Append(stimulus.Time).Append(": ");
                    var witnesses = perception.Witnesses.Where(w => w.Stimulus == stimulus.Id).ToList();
                    if (!stimulus.IsResolved) text.Append("pending");
                    else if (witnesses.Count == 0) text.Append("nobody");
                    else text.Append(string.Join(", ", witnesses.Select(w => w.Witness.Value.ToString(CultureInfo.InvariantCulture) + (w.SawActor ? "(+actor)" : string.Empty))));
                    text.Append('\n');
                }

                foreach (var credit in perception.Credits)
                {
                    text.Append("Rescue seen by ").Append(credit.Witness.Value.ToString(CultureInfo.InvariantCulture)).Append(": trust in ")
                        .Append(credit.Rescuer.Value.ToString(CultureInfo.InvariantCulture)).Append(' ')
                        .Append(world.NpcSocial.ForObserver(credit.Witness).TrustIn(credit.Rescuer).ToString(CultureInfo.InvariantCulture)).Append('\n');
                }
            }

            var trace = OrderedTrace(loop);
            text.Append("Trace nodes: ").Append(trace.Count.ToString(CultureInfo.InvariantCulture));
            if (trace.Count > 0)
            {
                text.Append(", last ").Append(DescribeNode(trace[trace.Count - 1]));
            }

            return text.ToString();
        }

        /// <summary>The loop's causal trace in id (creation) order.</summary>
        public static List<CausalTraceNode> OrderedTrace(LoopRuntime loop) =>
            loop.World.Causality.Nodes.OrderBy(n => n.Id).ToList();

        /// <summary>One trace node on one line, with its parents.</summary>
        public static string DescribeNode(CausalTraceNode node)
        {
            var text = new StringBuilder();
            text.Append('#').Append(node.Id.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(node.Kind)
                .Append(" subject ").Append(node.Subject.Value.ToString(CultureInfo.InvariantCulture));
            if (node.Related.IsValid)
            {
                text.Append(" related ").Append(node.Related.Value.ToString(CultureInfo.InvariantCulture));
            }

            text.Append(" at ").Append(node.Time);
            if (node.ParentIds.Count > 0)
            {
                text.Append(" <- ").Append(string.Join(",", node.ParentIds.Select(p => "#" + p.ToString(CultureInfo.InvariantCulture))));
            }

            return text.ToString();
        }

        private static string Format(WorldPosition p) =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.0}, {1:0.0}, {2:0.0})", p.X, p.Y, p.Z);
    }
}
