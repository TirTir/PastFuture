using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using PastFuture.Application.Content;
using PastFuture.Application.Streaming;
using PastFuture.Bootstrap;
using PastFuture.Domain.Commerce;
using PastFuture.Domain.Entities;
using PastFuture.Domain.Knowledge;
using PastFuture.Domain.Loops;
using PastFuture.Domain.Player;
using PastFuture.Domain.Spatial;
using PastFuture.Domain.Time;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Scenes
{
    // ADR-606: the test shop in the actual slice (E starts the job, E buys, then E picks up). Direct play stays NotRun.
    public sealed class TestShopPlayModeTests : UnityEngine.InputSystem.InputTestFixture
    {
        private DevelopmentStartup _previous;
        private UnityEngine.InputSystem.Keyboard _keyboard;
        private CompositionRoot _root;
        private GameBootstrapper _bootstrap;
        private FirstPersonPlayerRig Rig => UnityEngine.Object.FindFirstObjectByType<FirstPersonPlayerRig>();
        private SliceStreamingHost Host => _bootstrap.Streaming;
        private static readonly EntityId Keeper = TestShopContent.Keeper;
        private static readonly EntityId Product = TestShopContent.Product;

        [SetUp] public void Configure()
        {
            _previous = GameBootstrapper.BootstrapSceneStartupOverride; GameBootstrapper.BootstrapSceneStartupOverride = null;
            _keyboard = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
        }

        [UnityTearDown] public IEnumerator Cleanup()
        {
            GameBootstrapper.BootstrapSceneStartupOverride = _previous;
            foreach (var b in UnityEngine.Object.FindObjectsByType<GameBootstrapper>(UnityEngine.FindObjectsSortMode.None)) UnityEngine.Object.Destroy(b.gameObject);
            yield return null;
            yield return Wait(() => UnityEngine.Object.FindObjectsByType<StreamingCleanup>(UnityEngine.FindObjectsSortMode.None).Length == 0, 10, false);
            var empty = SceneManager.GetSceneByName("ShopTestsEmpty"); if (!empty.isLoaded) empty = SceneManager.CreateScene("ShopTestsEmpty");
            SceneManager.SetActiveScene(empty);
            for (var i = SceneManager.sceneCount - 1; i >= 0; i--) { var s = SceneManager.GetSceneAt(i); if (s != empty && s.isLoaded) yield return SceneManager.UnloadSceneAsync(s); }
        }

        private IEnumerator Wait(Func<bool> done, float seconds = 10, bool assert = true)
        {
            var until = UnityEngine.Time.realtimeSinceStartup + seconds;
            while (!done() && UnityEngine.Time.realtimeSinceStartup < until) yield return null;
            if (assert) Assert.That(done(), Is.True, "Timed out. " + Host?.Error + " now=" + _root?.Simulation.Now
                + " player=" + (Rig != null ? Rig.transform.position.ToString() : "none") + " notice=" + Shop?.LastNotice);
        }

        private PlayerCommerce Shop => Rig != null ? Rig.GetComponent<PlayerCommerce>() : null;

        private IEnumerator OpenAndChoose()
        {
            yield return SceneManager.LoadSceneAsync("Bootstrap", LoadSceneMode.Single);
            _bootstrap = UnityEngine.Object.FindFirstObjectByType<GameBootstrapper>(); _root = _bootstrap.Root;
            yield return Wait(() => Host.Ready && Rig != null);
            _root.Loop.Abilities.Select(_root.Loop.Protagonist, new EntityId(109));
            yield return Wait(() => _root.Loop.Lifecycle == LoopLifecycleState.Running);
            yield return new UnityEngine.WaitForSeconds(1);
        }

        private IEnumerator WalkOut()
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(0.5f, 0.05f, -0.8f), 180));
            Press(_keyboard.wKey);
            yield return Wait(() => Rig.transform.position.z < -6, 15);
            Release(_keyboard.wKey);
            yield return Wait(() => Host.Policy.Get(SliceRegions.Lane).Status == RegionStatus.Active);
        }

        /// <summary>Stands at <paramref name="at"/> and looks straight at <paramref name="target"/>.</summary>
        private void LookAt(UnityEngine.Vector3 at, UnityEngine.Vector3 target)
        {
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(at.x, at.y, at.z), 0));
            var eye = Rig.GetComponentInChildren<UnityEngine.Camera>().transform.position;
            var d = target - eye;
            var yaw = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Atan2(d.x, d.z) * UnityEngine.Mathf.Rad2Deg, 360f);
            var pitch = UnityEngine.Mathf.Clamp(-UnityEngine.Mathf.Atan2(d.y, new UnityEngine.Vector2(d.x, d.z).magnitude) * UnityEngine.Mathf.Rad2Deg, -85f, 85f);
            Rig.RestoreWorldPose(PlayerPose.At(new WorldPosition(at.x, at.y, at.z), yaw, pitch));
        }

        private bool TryGetView(EntityId id, out EntityView view)
        {
            view = null;
            if (!_root.EntityPresentations.TryGetPresentation(id, out var presentation)) return false;
            view = presentation as EntityView;
            return view != null;
        }

        [UnityTest] public IEnumerator E_StartsTheJob_ThenBuysTheProduct_ThenPicksItUp()
        {
            yield return OpenAndChoose();
            yield return WalkOut();
            yield return Wait(() => TryGetView(Product, out _));
            TryGetView(Product, out var product);
            Assert.That(product.name, Is.EqualTo("Product_" + Product.Value));
            Assert.That(UnityEngine.GameObject.Find("Shop_Counter"), Is.Not.Null, "The generated lane has the counter.");
            _root.Simulation.SetTimeScale(300);
            yield return Wait(() => _root.Simulation.Now >= GameTime.At(1, 7, 6), 20);
            _root.Simulation.SetTimeScale(1);
            yield return Wait(() => TryGetView(Keeper, out _));
            TryGetView(Keeper, out var keeper);
            var stand = new UnityEngine.Vector3(-1.4f, 0.05f, -12.6f);

            // An unsold product with too little money: E asks to buy, never picks up.
            LookAt(stand, product.transform.position);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(Shop.TryGetProductTarget(out var aimed, out _) && aimed == Product, Is.True);
            var panel = Rig.GetComponent<PlayerNotebookPanel>();
            yield return Wait(() => panel.HudText.Contains("[E] 사기"));
            Assert.That(panel.HudText, Does.Contain("잔액 1,000원"));
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => Shop.LastNotice == "돈이 부족합니다.");
            Assert.That(_root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist), Is.Empty);

            LookAt(stand, keeper.transform.position + UnityEngine.Vector3.up);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            Assert.That(Shop.ClaimsInteract, Is.True);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => _root.Loop.Commerce.Work == WorkStatus.Working);
            _root.Simulation.SetTimeScale(300);
            yield return Wait(() => _root.Loop.Commerce.Work == WorkStatus.Paid, 20);
            _root.Simulation.SetTimeScale(1);
            yield return Wait(() => panel.HudText.Contains("잔액 11,000원"));
            Assert.That(Shop.LastNotice, Does.Contain("10,000원"));

            LookAt(stand, product.transform.position);
            yield return new UnityEngine.WaitForSeconds(0.5f);
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => !_root.Loop.Commerce.IsForSale(Product));
            yield return null; yield return null;
            Assert.That(_root.Loop.Commerce.Balance, Is.EqualTo(6_000));
            Assert.That(_root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist), Is.Empty, "The buying press does not also pick up.");
            PressAndRelease(_keyboard.eKey);
            yield return Wait(() => _root.Loop.World.Items.GetHeldItems(_root.Loop.Protagonist).Contains(Product));
        }
    }
}
