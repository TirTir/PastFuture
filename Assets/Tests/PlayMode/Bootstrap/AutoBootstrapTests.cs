#if UNITY_EDITOR
using System.Collections;
using NUnit.Framework;
using PastFuture.Bootstrap;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Bootstrap
{
    /// <summary>
    /// Editor-only automatic GameBootstrapper (ADR-574). Handover ID 없음.
    /// Named to sort first in the run, so the first test sees the state right after Play started.
    /// </summary>
    [Category("Bootstrap")]
    public sealed class AutoBootstrapTests
    {
        [UnityTearDown]
        public IEnumerator DestroyBootstrappers()
        {
            foreach (var bootstrapper in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None))
            {
                UnityEngine.Object.Destroy(bootstrapper.gameObject);
            }

            yield return null;
        }

        [Test]
        public void EditorPlayBootstrap_DuringTestRun_IsDetected_AndCreatedNothing()
        {
            Assert.That(EditorPlayBootstrap.IsTestRunActive(), Is.True, "The test runner scene was not recognised.");
            Assert.That(UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None), Is.Empty,
                "A bootstrapper was auto-created at the start of the test run.");
            Assert.That(EditorPlayBootstrap.EnsureBootstrapper(testRunActive: true), Is.Null);
        }

        [UnityTest]
        public IEnumerator EditorPlayBootstrap_NoBootstrapper_CreatesOne_AndKeepsTheActiveScene()
        {
            var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

            var created = EditorPlayBootstrap.EnsureBootstrapper(testRunActive: false);
            yield return null;

            Assert.That(created, Is.Not.Null);
            Assert.That(created.name, Is.EqualTo(EditorPlayBootstrap.AutoObjectName));
            Assert.That(created.Root, Is.Not.Null, "The auto-created bootstrapper did not build a composition root.");
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), Is.EqualTo(activeScene));
            Assert.That(EditorPlayBootstrap.EnsureBootstrapper(testRunActive: false), Is.SameAs(created),
                "A second call must reuse the existing bootstrapper.");
        }
    }
}
#endif
