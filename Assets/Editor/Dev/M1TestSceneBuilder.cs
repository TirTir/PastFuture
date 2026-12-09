using System;
using PastFuture.Presentation.Player;
using PastFuture.UnityAdapters.Entities;
using PastFuture.UnityAdapters.Items;
using PastFuture.UnityAdapters.Physics;
using PastFuture.UnityAdapters.Player;

namespace PastFuture.Editor.Dev
{
    /// <summary>
    /// Generates the M1 greybox test scene: a 6 m × 6 m room, a 1 m doorway and a 2 m × 10 m corridor,
    /// a low step (0.2 m, climbable), a tall block (0.5 m, blocks) and a table, plus the first-person
    /// player rig (Handover 4절 M1 "방/복도", ADR-572). The scene is generated: re-running overwrites it,
    /// so change the layout here rather than by hand. Not in the build scene list.
    /// <para>Batchmode (Editor closed):
    /// <c>Unity -batchmode -nographics -quit -projectPath . -executeMethod PastFuture.Editor.Dev.M1TestSceneBuilder.Build -logFile TestResults/m1scene.log</c></para>
    /// </summary>
    public static class M1TestSceneBuilder
    {
        public const string ScenePath = "Assets/PastFuture/Scenes/Test/M1_TestRoom.unity";
        public const string ControlsPath = "Assets/PastFuture/Settings/Input/PastFutureControls.inputactions";

        /// <summary>Player spawn: room centre-south, facing the doorway (+Z).</summary>
        public static readonly UnityEngine.Vector3 PlayerSpawn = new UnityEngine.Vector3(0f, 0.05f, -1.5f);

        /// <summary>
        /// Test-only entity IDs (ADR-573): not content IDs. 900000+ is kept for generated test scenes
        /// until the M2 IdAllocator defines the content/dynamic ranges (ADR-018).
        /// </summary>
        public const long PlayerEntityId = 900001;

        public const long TableEntityId = 900101;

        /// <summary>Small item on the table (ADR-574).</summary>
        public const long CupEntityId = 900201;

        /// <summary>Item on the floor in the room's north-west quarter (ADR-574).</summary>
        public const long BoxEntityId = 900202;

        public static readonly UnityEngine.Vector3 BoxPosition = new UnityEngine.Vector3(-1.5f, 0.15f, 0.8f);

        /// <summary>A 20 kg crate in the north-west corner: heavier than the telekinesis limit (ADR-583).</summary>
        public const long HeavyCrateEntityId = 900203;

        public static readonly UnityEngine.Vector3 HeavyCratePosition = new UnityEngine.Vector3(-2.2f, 0.2f, 2.2f);

        public const float WallHeight = 2.8f;
        public const float WallThickness = 0.2f;

        private const string LogPrefix = "[PastFuture.Editor.Dev]";

        [UnityEditor.MenuItem("PastFuture/Dev/Generate M1 Test Room Scene")]
        public static void Build()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            // Load after NewScene: opening a scene unloads assets loaded before it, and a reference
            // to such an unloaded (non-persistent) object serializes as null.
            var controls = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(ControlsPath);
            if (controls == null || !UnityEditor.EditorUtility.IsPersistent(controls))
            {
                throw new InvalidOperationException($"{LogPrefix} Input actions not found at {ControlsPath}.");
            }

            CreateLight();
            CreateEnvironment();
            CreatePlayer(controls);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"{LogPrefix} Failed to save {ScenePath}.");
            }

            UnityEditor.AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log($"{LogPrefix} Generated {ScenePath}.");
        }

        internal static void CreateLight()
        {
            var light = new UnityEngine.GameObject("Directional Light").AddComponent<UnityEngine.Light>();
            light.type = UnityEngine.LightType.Directional;
            light.shadows = UnityEngine.LightShadows.Soft;
            light.transform.rotation = UnityEngine.Quaternion.Euler(50f, -30f, 0f);
        }

        private static void CreateEnvironment()
        {
            var root = new UnityEngine.GameObject("Environment").transform;
            const float h = WallHeight;
            const float t = WallThickness;
            const float half = h / 2f;

            // Floors (top surface at y = 0).
            Box(root, "Room_Floor", new UnityEngine.Vector3(0f, -0.1f, 0f), new UnityEngine.Vector3(6f, 0.2f, 6f));
            Box(root, "Corridor_Floor", new UnityEngine.Vector3(0f, -0.1f, 8.1f), new UnityEngine.Vector3(2.2f, 0.2f, 10.2f));

            // Room walls (inner faces at x = ±3, z = ±3).
            Box(root, "Room_Wall_South", new UnityEngine.Vector3(0f, half, -3f - t / 2f), new UnityEngine.Vector3(6f + 2f * t, h, t));
            Box(root, "Room_Wall_East", new UnityEngine.Vector3(3f + t / 2f, half, 0f), new UnityEngine.Vector3(t, h, 6f));
            Box(root, "Room_Wall_West", new UnityEngine.Vector3(-3f - t / 2f, half, 0f), new UnityEngine.Vector3(t, h, 6f));

            // North wall with a 1.0 m × 2.1 m doorway centred on x = 0.
            const float door = 1.0f;
            const float doorHeight = 2.1f;
            var segment = 3f + t - door / 2f;
            var northZ = 3f + t / 2f;
            Box(root, "Room_Wall_North_Left", new UnityEngine.Vector3(-(door / 2f + segment / 2f), half, northZ), new UnityEngine.Vector3(segment, h, t));
            Box(root, "Room_Wall_North_Right", new UnityEngine.Vector3(door / 2f + segment / 2f, half, northZ), new UnityEngine.Vector3(segment, h, t));
            Box(root, "Room_Doorway_Lintel", new UnityEngine.Vector3(0f, (doorHeight + h) / 2f, northZ), new UnityEngine.Vector3(door, h - doorHeight, t));

            // Corridor (inner width 2 m, from z = 3.2 to 13.2).
            Box(root, "Corridor_Wall_East", new UnityEngine.Vector3(1f + t / 2f, half, 8.2f), new UnityEngine.Vector3(t, h, 10f));
            Box(root, "Corridor_Wall_West", new UnityEngine.Vector3(-1f - t / 2f, half, 8.2f), new UnityEngine.Vector3(t, h, 10f));
            Box(root, "Corridor_Wall_End", new UnityEngine.Vector3(0f, half, 13.2f + t / 2f), new UnityEngine.Vector3(2f + 2f * t, h, t));

            // Movement checks.
            Box(root, "Obstacle_LowStep_0.2m", new UnityEngine.Vector3(1.5f, 0.1f, -1.5f), new UnityEngine.Vector3(1f, 0.2f, 1f));
            Box(root, "Obstacle_TallBlock_0.5m", new UnityEngine.Vector3(1.5f, 0.25f, 1f), new UnityEngine.Vector3(1f, 0.5f, 1f));
            var table = Box(root, "Prop_Table", new UnityEngine.Vector3(-1.5f, 0.375f, -1.5f), new UnityEngine.Vector3(1.2f, 0.75f, 0.6f));
            AddEntityView(table, TableEntityId);

            // Pick-up items (dynamic rigidbodies, not static).
            Item(root, "Item_Cup", new UnityEngine.Vector3(-1.5f, 0.81f, -1.5f), 0.12f, 0.3f, CupEntityId);
            Item(root, "Item_Box", BoxPosition, 0.3f, 1.5f, BoxEntityId);
            Item(root, "Item_HeavyCrate", HeavyCratePosition, 0.4f, 20f, HeavyCrateEntityId);
        }

        private static void CreatePlayer(UnityEngine.InputSystem.InputActionAsset controls) =>
            CreatePlayer(controls, PlayerSpawn, UnityEngine.Quaternion.identity);

        /// <summary>The first-person player rig with item, telekinesis, loop and save controls. Also used by the M3 scene (ADR-598).</summary>
        internal static UnityEngine.GameObject CreatePlayer(UnityEngine.InputSystem.InputActionAsset controls, UnityEngine.Vector3 position, UnityEngine.Quaternion rotation) =>
            CreatePlayer(controls, position, rotation, PlayerEntityId);

        /// <summary>The same rig as the player entity <paramref name="entityId"/> (the start room's protagonist 1, ADR-601).</summary>
        internal static UnityEngine.GameObject CreatePlayer(UnityEngine.InputSystem.InputActionAsset controls, UnityEngine.Vector3 position, UnityEngine.Quaternion rotation, long entityId)
        {
            var player = new UnityEngine.GameObject("Player");
            player.transform.SetPositionAndRotation(position, rotation);

            var controller = player.AddComponent<UnityEngine.CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.3f;
            controller.center = new UnityEngine.Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.slopeLimit = 45f;
            controller.skinWidth = 0.03f;
            controller.minMoveDistance = 0f; // PlayerMotor also enforces this.

            var motor = player.AddComponent<PlayerMotor>();
            AddEntityView(player, entityId);

            var pivot = new UnityEngine.GameObject("CameraPivot").transform;
            pivot.SetParent(player.transform, false);
            pivot.localPosition = new UnityEngine.Vector3(0f, 1.6f, 0f);

            var cameraObject = new UnityEngine.GameObject("Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetParent(pivot, false);
            var camera = cameraObject.AddComponent<UnityEngine.Camera>();
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 70f;
            cameraObject.AddComponent<UnityEngine.AudioListener>();

            var holdAnchor = new UnityEngine.GameObject("HoldAnchor").transform;
            holdAnchor.SetParent(pivot, false);
            holdAnchor.localPosition = new UnityEngine.Vector3(0.25f, -0.25f, 0.6f);

            var rig = player.AddComponent<FirstPersonPlayerRig>();
            player.AddComponent<PlayerNotebookPanel>();
            var serialized = new UnityEditor.SerializedObject(rig);
            serialized.FindProperty("controls").objectReferenceValue = controls;
            serialized.FindProperty("motor").objectReferenceValue = motor;
            serialized.FindProperty("cameraPivot").objectReferenceValue = pivot;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            if (serialized.FindProperty("controls").objectReferenceValue == null
                || serialized.FindProperty("motor").objectReferenceValue == null
                || serialized.FindProperty("cameraPivot").objectReferenceValue == null)
            {
                throw new InvalidOperationException($"{LogPrefix} FirstPersonPlayerRig references were not assigned.");
            }

            var interaction = player.AddComponent<PlayerItemInteraction>();
            var interactionSerialized = new UnityEditor.SerializedObject(interaction);
            interactionSerialized.FindProperty("rig").objectReferenceValue = rig;
            interactionSerialized.FindProperty("actor").objectReferenceValue = player.GetComponent<EntityView>();
            interactionSerialized.FindProperty("viewOrigin").objectReferenceValue = cameraObject.transform;
            interactionSerialized.FindProperty("holdAnchor").objectReferenceValue = holdAnchor;
            interactionSerialized.ApplyModifiedPropertiesWithoutUndo();

            var telekinesis = player.AddComponent<PlayerTelekinesis>();
            var telekinesisSerialized = new UnityEditor.SerializedObject(telekinesis);
            telekinesisSerialized.FindProperty("rig").objectReferenceValue = rig;
            telekinesisSerialized.FindProperty("actor").objectReferenceValue = player.GetComponent<EntityView>();
            telekinesisSerialized.FindProperty("viewOrigin").objectReferenceValue = cameraObject.transform;
            telekinesisSerialized.ApplyModifiedPropertiesWithoutUndo();

            // F10 restart (Y/N) and F9 debug death (ADR-585).
            var loopControls = player.AddComponent<PlayerLoopControls>();
            var loopControlsSerialized = new UnityEditor.SerializedObject(loopControls);
            loopControlsSerialized.FindProperty("rig").objectReferenceValue = rig;
            loopControlsSerialized.FindProperty("actor").objectReferenceValue = player.GetComponent<EntityView>();
            loopControlsSerialized.ApplyModifiedPropertiesWithoutUndo();

            // F5 save and F8 load, Editor and Development builds only (ADR-590).
            var saveControls = player.AddComponent<DebugSaveControls>();
            var saveControlsSerialized = new UnityEditor.SerializedObject(saveControls);
            saveControlsSerialized.FindProperty("rig").objectReferenceValue = rig;
            saveControlsSerialized.ApplyModifiedPropertiesWithoutUndo();
            return player;
        }

        private static void Item(UnityEngine.Transform parent, string name, UnityEngine.Vector3 position, float size, float mass, long entityId)
        {
            var item = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = position;
            item.transform.localScale = UnityEngine.Vector3.one * size;
            var body = item.AddComponent<UnityEngine.Rigidbody>();
            body.mass = mass;
            body.interpolation = UnityEngine.RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = UnityEngine.CollisionDetectionMode.ContinuousDynamic;
            AddEntityView(item, entityId);
            item.AddComponent<ItemView>();
            item.AddComponent<PhysicsObservationReporter>();
        }

        internal static void AddEntityView(UnityEngine.GameObject target, long entityId)
        {
            var view = target.AddComponent<EntityView>();
            var serialized = new UnityEditor.SerializedObject(view);
            serialized.FindProperty("entityId").longValue = entityId;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static UnityEngine.GameObject Box(UnityEngine.Transform parent, string name, UnityEngine.Vector3 position, UnityEngine.Vector3 size)
        {
            var box = UnityEngine.GameObject.CreatePrimitive(UnityEngine.PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.isStatic = true;
            return box;
        }
    }
}
