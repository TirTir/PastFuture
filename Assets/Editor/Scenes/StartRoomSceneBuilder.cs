using System;
using PastFuture.Editor.Dev;
using PastFuture.Presentation.Player;

namespace PastFuture.Editor.Scenes
{
    /// <summary>
    /// Generates three local streaming scenes (ADR-603): the start-room environment, a connected greybox lane,
    /// and the persistent protagonist/light/UI. Roots start inactive; the streaming owner grants activation after
    /// collision and world restoration are ready. Selection-item views are built from current world definitions,
    /// not duplicated in an environment scene. Re-running preserves the existing UI settings and Unity GUIDs.
    /// </summary>
    public static class StartRoomSceneBuilder
    {
        public const string ScenePath = "Assets/PastFuture/Scenes/StartRoom.unity";
        public const string PersistentScenePath = "Assets/PastFuture/Scenes/PersistentGameplay.unity";
        public const string LaneScenePath = "Assets/PastFuture/Scenes/ResidentialLane.unity";
        public const string HarborScenePath = "Assets/PastFuture/Scenes/HarborTest.unity";
        public const string BusRoadScenePath = "Assets/PastFuture/Scenes/BusRoad.unity";
        public const string CentralScenePath = "Assets/PastFuture/Scenes/CentralTest.unity";
        public const string PanelSettingsPath = "Assets/PastFuture/Settings/UI/RuntimePanelSettings.asset";
        public const string ThemePath = "Assets/PastFuture/Settings/UI/RuntimeTheme.tss";

        /// <summary>MainScenarioContent.Protagonist.</summary>
        public const long ProtagonistEntityId = 1;

        /// <summary>Feet of the player: room centre, facing the desk (+Z).</summary>
        public static readonly UnityEngine.Vector3 PlayerSpawn = new UnityEngine.Vector3(0f, 0.05f, -0.6f);

        public const float WallHeight = 2.6f;
        public const float WallThickness = 0.2f;

        private const string LogPrefix = "[PastFuture.Editor.Scenes]";

        private const float DeskTop = 0.75f;
        private const float NightstandTop = 0.5f;
        private const float DresserTop = 0.9f;
        private const float ShelfTop = 0.4f;

        [UnityEditor.MenuItem("PastFuture/Scenes/Regenerate HUD and Notebook Scenes")]
        public static void BuildHudNotebookScenes()
        {
            Build();
            M1TestSceneBuilder.Build();
            M3CausalChainSceneBuilder.Build();
        }

        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Start Room Scene")]
        public static void Build()
        {
            EnsurePanelSettings();
            EnsureStreamingPanelSettings();

            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            // Load after NewScene (see M1TestSceneBuilder).
            var controls = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(M1TestSceneBuilder.ControlsPath);
            var panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelSettingsPath);
            if (controls == null || !UnityEditor.EditorUtility.IsPersistent(controls))
            {
                throw new InvalidOperationException($"{LogPrefix} Input actions not found at {M1TestSceneBuilder.ControlsPath}.");
            }

            if (panelSettings == null || !UnityEditor.EditorUtility.IsPersistent(panelSettings))
            {
                throw new InvalidOperationException($"{LogPrefix} Panel settings not found at {PanelSettingsPath}.");
            }

            CreateRoom();
            foreach(var root in scene.GetRootGameObjects())root.SetActive(false);

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ScenePath));
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException($"{LogPrefix} Failed to save {ScenePath}.");
            }

            UnityEditor.AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log($"{LogPrefix} Generated {ScenePath}.");
            BuildPersistent(controls,panelSettings);
            BuildLane();
            BuildHarbor();
            BuildBusRoad();
            BuildCentral();
        }

        /// <summary>
        /// Regenerates only the lane, the test harbor (ADR-628) and the bus road with the stop of 01 (ADR-634), leaving the start room and persistent scenes as they are.
        /// <para>Batchmode: <c>Unity -batchmode -nographics -projectPath . -executeMethod PastFuture.Editor.Scenes.StartRoomSceneBuilder.BuildStreamingEnvironments -quit</c></para>
        /// </summary>
        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Lane and Harbor Scenes")]
        public static void BuildStreamingEnvironments()
        {
            BuildLane();
            BuildHarbor();
            BuildBusRoad();
            BuildCentral();
        }

        private static void BuildPersistent(UnityEngine.InputSystem.InputActionAsset controls,UnityEngine.UIElements.PanelSettings settings)
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            controls=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(M1TestSceneBuilder.ControlsPath);
            settings=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelSettingsPath);
            M1TestSceneBuilder.CreateLight();
            var player=M1TestSceneBuilder.CreatePlayer(controls,PlayerSpawn,UnityEngine.Quaternion.identity,ProtagonistEntityId);
            CreatePanel(settings,AddSelection(player));
            foreach(var root in scene.GetRootGameObjects())root.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,PersistentScenePath))throw new InvalidOperationException("Could not save persistent scene.");
        }
        private static void EnsureStreamingPanelSettings()
        {
            const string folder="Assets/PastFuture/Settings/UI/Resources";
            const string path=folder+"/StreamingPanelSettings.asset";
            if(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(path)!=null)return;
            if(!UnityEditor.AssetDatabase.IsValidFolder(folder))UnityEditor.AssetDatabase.CreateFolder("Assets/PastFuture/Settings/UI","Resources");
            var template=UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelSettingsPath);
            UnityEditor.AssetDatabase.CreateAsset(UnityEngine.Object.Instantiate(template),path);
            UnityEditor.AssetDatabase.SaveAssets();
        }
        private static void BuildLane()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("ResidentialLaneEnvironment").transform;
            // Connected to the room's south threshold. All collision belongs to this environment lease.
            M1TestSceneBuilder.Box(root,"Lane_Floor",new UnityEngine.Vector3(0,-0.1f,-19.1f),new UnityEngine.Vector3(6,0.2f,34.2f));
            M1TestSceneBuilder.Box(root,"Lane_West",new UnityEngine.Vector3(-3.1f,1.4f,-19.1f),new UnityEngine.Vector3(0.2f,2.8f,34.2f));
            M1TestSceneBuilder.Box(root,"Lane_East",new UnityEngine.Vector3(3.1f,1.4f,-19.1f),new UnityEngine.Vector3(0.2f,2.8f,34.2f));
            // South end wall with a 2 m door at x -1..1 to the test harbor road (ADR-628; MainCityContent.LaneSouthDoorPosition).
            M1TestSceneBuilder.Box(root,"Lane_EndWest",new UnityEngine.Vector3(-2.1f,1.4f,-36.2f),new UnityEngine.Vector3(2.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lane_EndEast",new UnityEngine.Vector3(2.1f,1.4f,-36.2f),new UnityEngine.Vector3(2.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lane_NorthLeft",new UnityEngine.Vector3(-1.5f,1.4f,-2.1f),new UnityEngine.Vector3(3,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lane_NorthRight",new UnityEngine.Vector3(2,1.4f,-2.1f),new UnityEngine.Vector3(2,2.8f,0.2f));
            for(var i=0;i<3;i++)M1TestSceneBuilder.Box(root,"Lane_Bench_"+i,new UnityEngine.Vector3(2.5f,0.25f,-8-i*9),new UnityEngine.Vector3(0.5f,0.5f,1.5f));
            // Test shop counter (ADR-606); matches TestShopContent.CounterCentre/CounterSize.
            M1TestSceneBuilder.Box(root,"Shop_Counter",new UnityEngine.Vector3(-2.5f,0.45f,-11.8f),new UnityEngine.Vector3(0.8f,0.9f,1.6f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,LaneScenePath))throw new InvalidOperationException("Could not save lane scene.");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Test harbor of 05 (ADR-628): a 6 m wide, 60 m road south of the lane door and a 20 m square at its end, and east of
        /// the square the test shed of ADR-629 behind a door, west of it the test holding cell of ADR-633. Greybox only; no formal facility. Boxes match MainCityContent's HarborRoad/HarborSquare sites and the Harbor region.
        /// </summary>
        private static void BuildHarbor()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("HarborTestEnvironment").transform;
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(0,-0.1f,-66.1f),new UnityEngine.Vector3(6,0.2f,59.8f));
            M1TestSceneBuilder.Box(root,"Road_West",new UnityEngine.Vector3(-3.1f,1.4f,-66.1f),new UnityEngine.Vector3(0.2f,2.8f,59.8f));
            M1TestSceneBuilder.Box(root,"Road_East",new UnityEngine.Vector3(3.1f,1.4f,-66.1f),new UnityEngine.Vector3(0.2f,2.8f,59.8f));
            M1TestSceneBuilder.Box(root,"Square_Floor",new UnityEngine.Vector3(0,-0.1f,-106),new UnityEngine.Vector3(20,0.2f,20));
            M1TestSceneBuilder.Box(root,"Square_NorthWest",new UnityEngine.Vector3(-6.6f,1.4f,-95.9f),new UnityEngine.Vector3(7.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Square_NorthEast",new UnityEngine.Vector3(6.6f,1.4f,-95.9f),new UnityEngine.Vector3(7.2f,2.8f,0.2f));
            // ADR-633: the west wall has a 1.2 m door (z -102.6..-101.4, 2.1 m high) into the test holding cell. The door itself is
            // a runtime view of the custody (CellDoorView), not part of this scene.
            M1TestSceneBuilder.Box(root,"Square_WestSouth",new UnityEngine.Vector3(-10.1f,1.4f,-109.35f),new UnityEngine.Vector3(0.2f,2.8f,13.5f));
            M1TestSceneBuilder.Box(root,"Square_WestNorth",new UnityEngine.Vector3(-10.1f,1.4f,-98.65f),new UnityEngine.Vector3(0.2f,2.8f,5.5f));
            M1TestSceneBuilder.Box(root,"Square_WestLintel",new UnityEngine.Vector3(-10.1f,2.45f,-102),new UnityEngine.Vector3(0.2f,0.7f,1.2f));
            // Test holding cell (HarborPoliceContent): inside x -14.2..-10.2, z -104..-100; open to the sky (greybox).
            M1TestSceneBuilder.Box(root,"Cell_Floor",new UnityEngine.Vector3(-12.2f,-0.1f,-102),new UnityEngine.Vector3(4.4f,0.2f,4.4f));
            M1TestSceneBuilder.Box(root,"Cell_North",new UnityEngine.Vector3(-12.3f,1.4f,-99.9f),new UnityEngine.Vector3(4.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Cell_South",new UnityEngine.Vector3(-12.3f,1.4f,-104.1f),new UnityEngine.Vector3(4.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Cell_West",new UnityEngine.Vector3(-14.3f,1.4f,-102),new UnityEngine.Vector3(0.2f,2.8f,4.4f));
            // ADR-629: the east wall has a 1.2 m door (z -108.6..-107.4, 2.1 m high) into the test shed. The door itself is a
            // runtime view of the facility's state (FacilityDoorView), not part of this scene.
            M1TestSceneBuilder.Box(root,"Square_EastSouth",new UnityEngine.Vector3(10.1f,1.4f,-112.35f),new UnityEngine.Vector3(0.2f,2.8f,7.5f));
            M1TestSceneBuilder.Box(root,"Square_EastNorth",new UnityEngine.Vector3(10.1f,1.4f,-101.65f),new UnityEngine.Vector3(0.2f,2.8f,11.5f));
            M1TestSceneBuilder.Box(root,"Square_EastLintel",new UnityEngine.Vector3(10.1f,2.45f,-108),new UnityEngine.Vector3(0.2f,0.7f,1.2f));
            // Test shed (HarborShedContent): inside x 10.2..16.2, z -112..-104; open to the sky (greybox).
            M1TestSceneBuilder.Box(root,"Shed_Floor",new UnityEngine.Vector3(13.2f,-0.1f,-108),new UnityEngine.Vector3(6.4f,0.2f,8.4f));
            M1TestSceneBuilder.Box(root,"Shed_North",new UnityEngine.Vector3(13.3f,1.4f,-103.9f),new UnityEngine.Vector3(6.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Shed_South",new UnityEngine.Vector3(13.3f,1.4f,-112.1f),new UnityEngine.Vector3(6.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Shed_East",new UnityEngine.Vector3(16.3f,1.4f,-108),new UnityEngine.Vector3(0.2f,2.8f,8.4f));
            M1TestSceneBuilder.Box(root,"Shed_Crate",new UnityEngine.Vector3(15.2f,0.4f,-110.8f),new UnityEngine.Vector3(1,0.8f,1));
            // ADR-634: the south wall has a 2 m opening (2.1 m high) to the bus stop.
            M1TestSceneBuilder.Box(root,"Square_SouthWest",new UnityEngine.Vector3(-5.6f,1.4f,-116.1f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Square_SouthEast",new UnityEngine.Vector3(5.6f,1.4f,-116.1f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Square_SouthLintel",new UnityEngine.Vector3(0,2.45f,-116.1f),new UnityEngine.Vector3(2,0.7f,0.2f));
            M1TestSceneBuilder.Box(root,"Square_Bollard",new UnityEngine.Vector3(6,0.5f,-110),new UnityEngine.Vector3(0.4f,1,0.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,HarborScenePath))throw new InvalidOperationException("Could not save harbor scene.");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The harbor bus stop and the 300 m road to 01 (ADR-634): a 3 m pavement, a 1.2 m fence and the carriageway. Greybox; boxes match HarborBusContent.</summary>
        private static void BuildBusRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("BusRoadEnvironment").transform;
            M1TestSceneBuilder.Box(root,"Pavement_Floor",new UnityEngine.Vector3(-142,-0.1f,-117.65f),new UnityEngine.Vector3(304,0.2f,3.3f));
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-142,-0.15f,-122.65f),new UnityEngine.Vector3(304,0.2f,6.7f));
            M1TestSceneBuilder.Box(root,"Road_Fence",new UnityEngine.Vector3(-142,0.6f,-119.3f),new UnityEngine.Vector3(304,1.2f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South",new UnityEngine.Vector3(-142,1.4f,-126.1f),new UnityEngine.Vector3(304,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_East",new UnityEngine.Vector3(10.1f,1.4f,-121.1f),new UnityEngine.Vector3(0.2f,2.8f,9.8f));
            // The square's own south wall closes the pavement from x -10.2 to 10.2.
            M1TestSceneBuilder.Box(root,"Pavement_North",new UnityEngine.Vector3(-152.1f,1.4f,-116.1f),new UnityEngine.Vector3(283.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Stop_Post",new UnityEngine.Vector3(-7,1.2f,-116.5f),new UnityEngine.Vector3(0.1f,2.4f,0.1f));
            M1TestSceneBuilder.Box(root,"Stop_Sign",new UnityEngine.Vector3(-7,2.1f,-116.5f),new UnityEngine.Vector3(0.6f,0.6f,0.12f));
            M1TestSceneBuilder.Box(root,"Stop_Bench",new UnityEngine.Vector3(-1.8f,0.25f,-116.6f),new UnityEngine.Vector3(1.4f,0.5f,0.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,BusRoadScenePath))throw new InvalidOperationException("Could not save "+BusRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The small test stop square of 01 (ADR-634), open to the pavement. Greybox only; no formal facility.</summary>
        private static void BuildCentral()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("CentralTestEnvironment").transform;
            M1TestSceneBuilder.Box(root,"Pavement_Floor",new UnityEngine.Vector3(-304,-0.1f,-117.75f),new UnityEngine.Vector3(20,0.2f,3.1f));
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-304,-0.15f,-122.65f),new UnityEngine.Vector3(20,0.2f,6.7f));
            M1TestSceneBuilder.Box(root,"Road_Fence",new UnityEngine.Vector3(-304,0.6f,-119.3f),new UnityEngine.Vector3(20,1.2f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South",new UnityEngine.Vector3(-304,1.4f,-126.1f),new UnityEngine.Vector3(20,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Stop_Floor",new UnityEngine.Vector3(-304,-0.1f,-111.1f),new UnityEngine.Vector3(20,0.2f,10.2f));
            M1TestSceneBuilder.Box(root,"Stop_West",new UnityEngine.Vector3(-314.1f,1.4f,-116.1f),new UnityEngine.Vector3(0.2f,2.8f,20.2f));
            M1TestSceneBuilder.Box(root,"Stop_East",new UnityEngine.Vector3(-293.9f,1.4f,-111),new UnityEngine.Vector3(0.2f,2.8f,10));
            M1TestSceneBuilder.Box(root,"Stop_North",new UnityEngine.Vector3(-304,1.4f,-105.9f),new UnityEngine.Vector3(20.4f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Stop_Post",new UnityEngine.Vector3(-307,1.2f,-116.5f),new UnityEngine.Vector3(0.1f,2.4f,0.1f));
            M1TestSceneBuilder.Box(root,"Stop_Sign",new UnityEngine.Vector3(-307,2.1f,-116.5f),new UnityEngine.Vector3(0.6f,0.6f,0.12f));
            M1TestSceneBuilder.Box(root,"Stop_Bench",new UnityEngine.Vector3(-301,0.25f,-115.6f),new UnityEngine.Vector3(1.6f,0.5f,0.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,CentralScenePath))throw new InvalidOperationException("Could not save "+CentralScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        private static void CreateRoom()
        {
            var root = new UnityEngine.GameObject("Environment").transform;
            const float h = WallHeight;
            const float t = WallThickness;
            const float half = h / 2f;

            // Inner faces at x = ±2.5, z = ±2; floor top at y = 0.
            M1TestSceneBuilder.Box(root, "Room_Floor", new UnityEngine.Vector3(0f, -0.1f, 0f), new UnityEngine.Vector3(5f, 0.2f, 4f));
            M1TestSceneBuilder.Box(root, "Room_Ceiling", new UnityEngine.Vector3(0f, h + 0.1f, 0f), new UnityEngine.Vector3(5f + 2f * t, 0.2f, 4f + 2f * t));
            M1TestSceneBuilder.Box(root, "Room_Wall_North", new UnityEngine.Vector3(0f, half, 2f + t / 2f), new UnityEngine.Vector3(5f + 2f * t, h, t));
            M1TestSceneBuilder.Box(root, "Room_Wall_East", new UnityEngine.Vector3(2.5f + t / 2f, half, 0f), new UnityEngine.Vector3(t, h, 4f));
            M1TestSceneBuilder.Box(root, "Room_Wall_West", new UnityEngine.Vector3(-2.5f - t / 2f, half, 0f), new UnityEngine.Vector3(t, h, 4f));

            // South wall with a closed 1.0 m × 2.1 m door at x = 0.5 (the rooms beyond come in M4 step 3).
            const float door = 1.0f;
            const float doorHeight = 2.1f;
            const float doorX = 0.5f;
            var southZ = -2f - t / 2f;
            var leftWidth = doorX - door / 2f + 2.5f + t;
            var rightWidth = 2.5f + t - (doorX + door / 2f);
            M1TestSceneBuilder.Box(root, "Room_Wall_South_Left", new UnityEngine.Vector3(-2.5f - t + leftWidth / 2f, half, southZ), new UnityEngine.Vector3(leftWidth, h, t));
            M1TestSceneBuilder.Box(root, "Room_Wall_South_Right", new UnityEngine.Vector3(2.5f + t - rightWidth / 2f, half, southZ), new UnityEngine.Vector3(rightWidth, h, t));
            M1TestSceneBuilder.Box(root, "Room_Door_Lintel", new UnityEngine.Vector3(doorX, (doorHeight + h) / 2f, southZ), new UnityEngine.Vector3(door, h - doorHeight, t));
            // The runtime guard holds this opening until the choice and both regions are ready (ADR-603).

            // Furniture (static). The bed is not a choice (GDD 5.1) and has no entity.
            M1TestSceneBuilder.Box(root, "Prop_Bed", new UnityEngine.Vector3(-2.0f, 0.25f, -0.9f), new UnityEngine.Vector3(1.0f, 0.5f, 2.0f));
            M1TestSceneBuilder.Box(root, "Prop_Nightstand", new UnityEngine.Vector3(-2.2f, NightstandTop / 2f, 0.5f), new UnityEngine.Vector3(0.5f, NightstandTop, 0.45f));
            M1TestSceneBuilder.Box(root, "Prop_Desk", new UnityEngine.Vector3(0f, DeskTop / 2f, 1.6f), new UnityEngine.Vector3(1.6f, DeskTop, 0.7f));
            M1TestSceneBuilder.Box(root, "Prop_Dresser", new UnityEngine.Vector3(2.2f, DresserTop / 2f, 0.6f), new UnityEngine.Vector3(0.5f, DresserTop, 1.0f));
            M1TestSceneBuilder.Box(root, "Prop_Shelf", new UnityEngine.Vector3(2.2f, ShelfTop / 2f, -1.3f), new UnityEngine.Vector3(0.5f, ShelfTop, 0.6f));
        }

        private static PlayerAbilitySelection AddSelection(UnityEngine.GameObject player)
        {
            var rig = player.GetComponent<FirstPersonPlayerRig>();
            var camera = player.GetComponentInChildren<UnityEngine.Camera>().transform;
            var selection = player.AddComponent<PlayerAbilitySelection>();
            var serialized = new UnityEditor.SerializedObject(selection);
            serialized.FindProperty("rig").objectReferenceValue = rig;
            serialized.FindProperty("actor").objectReferenceValue = player.GetComponent<UnityAdapters.Entities.EntityView>();
            serialized.FindProperty("viewOrigin").objectReferenceValue = camera;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var interaction = new UnityEditor.SerializedObject(player.GetComponent<PlayerItemInteraction>());
            interaction.FindProperty("abilitySelection").objectReferenceValue = selection;
            interaction.ApplyModifiedPropertiesWithoutUndo();

            if (serialized.FindProperty("rig").objectReferenceValue == null
                || serialized.FindProperty("actor").objectReferenceValue == null
                || serialized.FindProperty("viewOrigin").objectReferenceValue == null
                || interaction.FindProperty("abilitySelection").objectReferenceValue == null)
            {
                throw new InvalidOperationException($"{LogPrefix} Start-room choice references were not assigned.");
            }

            return selection;
        }

        private static void CreatePanel(UnityEngine.UIElements.PanelSettings panelSettings, PlayerAbilitySelection selection)
        {
            var ui = new UnityEngine.GameObject("UI_AbilitySelection");
            var document = ui.AddComponent<UnityEngine.UIElements.UIDocument>();
            document.panelSettings = panelSettings;
            var panel = ui.AddComponent<AbilitySelectionPanel>();
            var serialized = new UnityEditor.SerializedObject(panel);
            serialized.FindProperty("selection").objectReferenceValue = selection;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (serialized.FindProperty("selection").objectReferenceValue == null)
            {
                throw new InvalidOperationException($"{LogPrefix} The selection panel reference was not assigned.");
            }
        }

        /// <summary>Creates the runtime theme and panel settings once; existing assets are kept.</summary>
        private static void EnsurePanelSettings()
        {
            if (UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.PanelSettings>(PanelSettingsPath) != null)
            {
                return;
            }

            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PanelSettingsPath));
            if (!System.IO.File.Exists(ThemePath))
            {
                // The same content Unity writes for its default runtime theme.
                System.IO.File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\nVisualElement {}\n");
                UnityEditor.AssetDatabase.ImportAsset(ThemePath);
            }

            var theme = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.UIElements.ThemeStyleSheet>(ThemePath);
            if (theme == null)
            {
                throw new InvalidOperationException($"{LogPrefix} Runtime theme not imported at {ThemePath}.");
            }

            var settings = UnityEngine.ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.themeStyleSheet = theme;
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new UnityEngine.Vector2Int(1920, 1080);
            UnityEditor.AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            UnityEditor.AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log($"{LogPrefix} Created {PanelSettingsPath} with {ThemePath}.");
        }

    }
}
