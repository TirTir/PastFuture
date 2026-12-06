using System;
using System.IO;
using NUnit.Framework;
using PastFuture.Bootstrap;

namespace PastFuture.Tests.PlayMode
{
    /// <summary>
    /// Every PlayMode test saves into a temporary folder, never into the profile folder below persistentDataPath: loop
    /// transitions are saved (ADR-590), and the tests make many of them. The folder is deleted after the run.
    /// </summary>
    [SetUpFixture]
    public sealed class PlayModeSaveFolder
    {
        private string _root;

        [OneTimeSetUp]
        public void UseTemporaryFolder()
        {
            _root = Path.Combine(Path.GetTempPath(), "PastFuturePlayModeSaves", "run-" + Guid.NewGuid().ToString("N"));
            GameBootstrapper.SavesRootOverride = _root;
        }

        [OneTimeTearDown]
        public void DeleteFolder()
        {
            GameBootstrapper.SavesRootOverride = null;
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }
    }
}
