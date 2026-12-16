using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PastFuture.UnityAdapters.Items;
using UnityEngine.TestTools;

namespace PastFuture.Tests.PlayMode.Items
{
    /// <summary>What counts as hidden behind something thin enough, measured on real colliders (AB_002, ADR-614). Handover ID 없음.</summary>
    public sealed class XRayProbePlayModeTests
    {
        private static readonly UnityEngine.Vector3 Origin = new UnityEngine.Vector3(500, 500, 500);

        private readonly List<UnityEngine.GameObject> _objects = new List<UnityEngine.GameObject>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var created in _objects)
            {
                UnityEngine.Object.Destroy(created);
            }

            _objects.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator Probe_LimitsDistanceAndTotalThickness_AndIgnoresPlainViewTriggersAndTheViewer()
        {
            var viewer = Box(0, 0.4f);
            var target = Box(5, 0.4f);
            Assert.That(Seen(target, viewer), Is.False, "In plain view.");

            var wall = Box(2, 0.2f);
            Assert.That(Seen(target, viewer), Is.True);
            wall.GetComponent<UnityEngine.Collider>().isTrigger = true;
            Assert.That(Seen(target, viewer), Is.False, "A trigger hides nothing.");
            wall.GetComponent<UnityEngine.Collider>().isTrigger = false;

            var overlapping = Box(2, 0.45f);
            Assert.That(Seen(target, viewer), Is.True, "Overlapping walls count once.");
            var second = Box(3.5f, 0.2f);
            Assert.That(Seen(target, viewer), Is.False, "0.65 m in total.");
            overlapping.SetActive(false);
            Assert.That(Seen(target, viewer), Is.True, "0.4 m in total.");
            second.SetActive(false);

            target.transform.position = Origin + UnityEngine.Vector3.forward * 9.9f;
            Assert.That(Seen(target, viewer), Is.True);
            target.transform.position = Origin + UnityEngine.Vector3.forward * 10.1f;
            Assert.That(Seen(target, viewer), Is.False);
            yield return null;
        }

        private static bool Seen(UnityEngine.GameObject target, UnityEngine.GameObject viewer)
        {
            UnityEngine.Physics.SyncTransforms();
            return XRayProbe.IsSeenThrough(Origin, target.transform.position, target.transform, viewer.transform);
        }

        private UnityEngine.GameObject Box(float distance, float thickness)
        {
            var box = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            box.transform.position = Origin + UnityEngine.Vector3.forward * distance;
            box.transform.localScale = new UnityEngine.Vector3(2, 2, thickness);
            _objects.Add(box);
            return box;
        }
    }
}
