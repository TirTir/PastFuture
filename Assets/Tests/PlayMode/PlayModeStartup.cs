using NUnit.Framework;
using PastFuture.Bootstrap;

namespace PastFuture.Tests.PlayMode
{
    /// <summary>
    /// Since M4 step 1 the Bootstrap scene starts the main scenario and loads the start room (ADR-601). The PlayMode tests
    /// written before it open Bootstrap and then the M1 test room, expecting the test room fixture (protagonist 900001,
    /// AB_009 preselected) and no scene load of their own; for them Bootstrap keeps starting the test room. The override is
    /// only for the Bootstrap scene: scenes with their own startup (M3_CausalChain, the start room) are not affected. Tests of the
    /// real Bootstrap path (StartRoomPlayModeTests) clear the override for their duration and put it back.
    /// </summary>
    [SetUpFixture]
    public sealed class PlayModeStartup
    {
        [OneTimeSetUp]
        public void BootstrapStartsTheTestRoom()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = DevelopmentContent.TestRoomStartup();
        }

        [OneTimeTearDown]
        public void ClearOverride()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = null;
        }
    }
}
