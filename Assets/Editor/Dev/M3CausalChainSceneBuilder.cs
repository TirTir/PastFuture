using System;
using PastFuture.Presentation.Debugging;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;

namespace PastFuture.Editor.Dev
{
    /// <summary>
    /// Generates the M3 causal chain play scene (ADR-598): a ground plane, a building front with a pot on a ledge 5 m
    /// above the sender's walk, the two test NPCs as capsules that follow their logical positions, flat markers for
    /// the appointment place (10, 0, 0, radius 2 m) and the provisional hospital (50, 0, 0), the first-person player
    /// rig of M1 and the development overlay (F3). Playing it starts the CausalChainPlayContent fixture at game clock
    /// scale 1 (DevelopmentContent.StartupFor by scene name). Not in the build scene list. The scene is generated:
    /// re-running overwrites it, so change the layout here rather than by hand. Positions must match the fixture.
    /// Step 8 (ADR-600): a bystander NPC at (-7, 0, -6) and a 2 m wall (x -6..3, z -2.7..-2.3) matching the fixture's
    /// perception occluder, so the play test of who sees the rescuer has the same geometry as the rule.
    /// <para>Batchmode (Editor closed):
    /// <c>Unity -batchmode -nographics -quit -projectPath . -executeMethod PastFuture.Editor.Dev.M3CausalChainSceneBuilder.Build -logFile TestResults/m3scene.log</c></para>
    /// </summary>
    public static class M3CausalChainSceneBuilder
    {
        public const string ScenePath = "Assets/PastFuture/Scenes/Test/M3_CausalChain.unity";

        /// <summary>Test-fixture ids of CausalChainPlayContent (TestFixture range, ADR-577).</summary>
        public const long PlayerEntityId = 900001;
        public const long SenderEntityId = 900301;
        public const long RecipientEntityId = 900302;
        public const long PotEntityId = 900401;
        public const long BystanderEntityId = 900303;
        public static readonly UnityEngine.Vector3 BystanderStart = new UnityEngine.Vector3(-7f, 0f, -6f);

        /// <summary>Centre and size of the witness wall: min (-6, 0, -2.7), max (3, 2, -2.3).</summary>
        public static readonly UnityEngine.Vector3 WallCenter = new UnityEngine.Vector3(-1.5f, 1f, -2.5f);
        public static readonly UnityEngine.Vector3 WallSize = new UnityEngine.Vector3(9f, 2f, 0.4f);

        /// <summary>South-west of the pot, facing it: 5 m away on the ground, about 6 m from the camera to the pot.</summary>
        public static readonly UnityEngine.Vector3 PlayerSpawn = new UnityEngine.Vector3(-3f, 0.05f, -4f);

        public static readonly UnityEngine.Vector3 PotPosition = new UnityEngine.Vector3(0f, 5f, 0f);
        public const float PotSize = 0.4f;
        public const float PotMassKilograms = 4f;

        public static readonly UnityEngine.Vector3 SenderStart = new UnityEngine.Vector3(0f, 0f, 0f);
        public static readonly UnityEngine.Vector3 RecipientStart = new UnityEngine.Vector3(4f, 0f, 0f);
        public static readonly UnityEngine.Vector3 Meeting = new UnityEngine.Vector3(10f, 0f, 0f);
        public const float MeetingRadius = 2f;
        public static readonly UnityEngine.Vector3 Hospital = new UnityEngine.Vector3(50f, 0f, 0f);

        private const string LogPrefix = "[PastFuture.Editor.Dev]";

        [UnityEditor.MenuItem("PastFuture/Dev/Generate M3 Causal Chain Scene")]
        public static void Build()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            // Load after NewScene (see M1TestSceneBuilder).
            var controls = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(M1TestSceneBuilder.ControlsPath);
            if (controls == null || !UnityEditor.EditorUtility.IsPersistent(controls))
            {
                throw new InvalidOperationException($"{LogPrefix} Input actions not found at {M1TestSceneBuilder.ControlsPath}.");
            }

            M1TestSceneBuilder.CreateLight();
            CreateEnvironment();
            CreatePot();
            CreateNpc("NPC_Sender_900301", SenderEntityId, SenderStart, true);
            CreateNpc("NPC_Recipient_900302", RecipientEntityId, RecipientStart, false);
            CreateNpc("NPC_Bystander_900303", BystanderEntityId, BystanderStart, false);

            var facing = UnityEngine.Quaternion.LookRotation(new UnityEngine.Vector3(PotPosition.x - PlayerSpawn.x, 0f, PotPosition.z - PlayerSpawn.z));
            var player = M1TestSceneBuilder.CreatePlayer(controls, PlayerSpawn, facing);
            var overlay = player.AddComponent<DebugWorldOverlay>();
            var overlaySerialized = new UnityEditor.SerializedObject(overlay);
            overlaySerialized.FindProperty("rig").objectReferenceValue = player.GetComponent<FirstPersonPlayerRig>();
            overlaySerialized.ApplyModifiedPropertiesWithoutUndo();
            if (overlaySerialized.FindProperty("rig").objectReferenceValue == null)
            {
                throw new InvalidOperationException($"{LogPrefix} DebugWorldOverlay rig was not assigned.");
            }

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"{LogPrefix} Failed to save {ScenePath}.");
            }

            UnityEditor.AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log($"{LogPrefix} Generated {ScenePath}.");
        }

        private static void CreateEnvironment()
        {
            var root = new UnityEngine.GameObject("Environment").transform;

            // Ground from x = -15 to 65 and z = -15 to 15 (top surface at y = 0): pot, meeting place and hospital.
            M1TestSceneBuilder.Box(root, "Ground", new UnityEngine.Vector3(25f, -0.1f, 0f), new UnityEngine.Vector3(80f, 0.2f, 30f));

            // Building front behind the pot (z = 1.1 to 2.1) and a ledge that does not touch the pot (z = 0.25 to 1.1).
            M1TestSceneBuilder.Box(root, "Building_Front", new UnityEngine.Vector3(0f, 3f, 1.6f), new UnityEngine.Vector3(6f, 6f, 1f));
            M1TestSceneBuilder.Box(root, "Building_Ledge", new UnityEngine.Vector3(0f, 4.75f, 0.675f), new UnityEngine.Vector3(1.2f, 0.1f, 0.85f));

            // The perception occluder of the fixture (ADR-600), as a real wall.
            M1TestSceneBuilder.Box(root, "Witness_Wall", WallCenter, WallSize);

            Marker(root, "Marker_Meeting_r2m", Meeting, MeetingRadius * 2f);
            Marker(root, "Marker_Hospital_Provisional", Hospital, 6f);
        }

        private static void CreatePot()
        {
            var pot = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            pot.name = "Hazard_Pot_900401";
            pot.transform.position = PotPosition;
            pot.transform.localScale = UnityEngine.Vector3.one * PotSize;
            var body = pot.AddComponent<UnityEngine.Rigidbody>();
            body.mass = PotMassKilograms;
            body.isKinematic = true;
            body.interpolation = UnityEngine.RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = UnityEngine.CollisionDetectionMode.ContinuousDynamic;
            M1TestSceneBuilder.AddEntityView(pot, PotEntityId);
            pot.AddComponent<ItemView>();
            // No PhysicsObservationReporter: the hazard adapter is the pot's only physics authority (ADR-596).
            pot.AddComponent<FallingHazardAdapter>();
        }

        private static void CreateNpc(string name, long entityId, UnityEngine.Vector3 position, bool marked)
        {
            var npc = new UnityEngine.GameObject(name);
            npc.transform.position = position;
            var collider = npc.AddComponent<UnityEngine.CapsuleCollider>();
            collider.height = 2f;
            collider.radius = 0.35f;
            collider.center = new UnityEngine.Vector3(0f, 1f, 0f);
            var body = npc.AddComponent<UnityEngine.Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            M1TestSceneBuilder.AddEntityView(npc, entityId);
            npc.AddComponent<NpcBodyAdapter>();

            Visual(npc.transform, "Body", UnityEngine.PrimitiveType.Capsule, new UnityEngine.Vector3(0f, 1f, 0f), new UnityEngine.Vector3(0.7f, 1f, 0.7f));
            if (marked)
            {
                // The sender carries a box on its head so the two capsules can be told apart.
                Visual(npc.transform, "Marker_Sender", UnityEngine.PrimitiveType.Cube, new UnityEngine.Vector3(0f, 2.15f, 0f), new UnityEngine.Vector3(0.3f, 0.3f, 0.3f));
            }
        }

        private static void Visual(UnityEngine.Transform parent, string name, UnityEngine.PrimitiveType type, UnityEngine.Vector3 position, UnityEngine.Vector3 scale)
        {
            var visual = UnityEngine.GameObject.CreatePrimitive(type);
            visual.name = name;
            UnityEngine.Object.DestroyImmediate(visual.GetComponent<UnityEngine.Collider>());
            visual.transform.SetParent(parent, false);
            visual.transform.localPosition = position;
            visual.transform.localScale = scale;
        }

        private static void Marker(UnityEngine.Transform parent, string name, UnityEngine.Vector3 position, float diameter)
        {
            var marker = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cylinder);
            marker.name = name;
            UnityEngine.Object.DestroyImmediate(marker.GetComponent<UnityEngine.Collider>());
            marker.transform.SetParent(parent, false);
            marker.transform.localPosition = position + new UnityEngine.Vector3(0f, 0.01f, 0f);
            marker.transform.localScale = new UnityEngine.Vector3(diameter, 0.005f, diameter);
            marker.isStatic = true;
        }
    }
}
