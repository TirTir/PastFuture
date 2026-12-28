using System.Linq;
using PastFuture.Application.Content;
using PastFuture.Domain.Loops;

namespace PastFuture.Tests.EditMode.Endings
{
    /// <summary>
    /// Main with the M4 test accident (ADR-607), which Main itself no longer has since ADR-649: keeps the rules of the test endings
    /// under test. Everything else, EVT_010 included, is Main's own.
    /// </summary>
    internal static class TestAccidentLoop
    {
        public static SessionDefinition Create()
        {
            var main = MainScenarioContent.CreateSessionDefinition();
            var l = main.Loop;
            return new SessionDefinition(main.Content, new LoopDefinition("Test.AccidentLoop", l.Protagonist, l.SelectionPolicy, l.Abilities,
                new[] { TestAccidentContent.Create(l.Protagonist) }.Concat(l.InitialEvents), l.InitialActors, l.Npcs, l.FallingHazards, l.CareProfiles, l.Appointments,
                l.Perception, l.PlayerStart, l.SpatialItems, l.Investigation, l.Commerce, l.Devices, l.City, l.Facilities, l.NpcPace, l.Economy, l.Crime, l.Transit,
                l.InitialClaims, l.VehicleRun));
        }
    }
}
