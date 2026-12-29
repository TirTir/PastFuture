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
        public const string WestRoadScenePath = "Assets/PastFuture/Scenes/WestRoad.unity";
        public const string AvenueScenePath = "Assets/PastFuture/Scenes/CentralAvenue.unity";
        public const string NorthAlleyScenePath = "Assets/PastFuture/Scenes/NorthAlley.unity";
        public const string OldTownRoadScenePath = "Assets/PastFuture/Scenes/OldTownRoad.unity";
        public const string OldTownScenePath = "Assets/PastFuture/Scenes/OldTown.unity";
        public const string CoastScenePath = "Assets/PastFuture/Scenes/Coast.unity";
        public const string EstateRoadScenePath = "Assets/PastFuture/Scenes/EstateRoad.unity";
        public const string MedicalScenePath = "Assets/PastFuture/Scenes/Medical.unity";
        public const string EstateScenePath = "Assets/PastFuture/Scenes/Estate.unity";
        public const string HarborEastScenePath = "Assets/PastFuture/Scenes/HarborEast.unity";
        public const string MountainRoadScenePath = "Assets/PastFuture/Scenes/MountainRoad.unity";
        public const string MountainScenePath = "Assets/PastFuture/Scenes/Mountain.unity";
        public const string OutskirtsRoadScenePath = "Assets/PastFuture/Scenes/OutskirtsRoad.unity";
        public const string OutskirtsScenePath = "Assets/PastFuture/Scenes/Outskirts.unity";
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
            BuildWestRoad();
            BuildAvenue();
            BuildNorthAlley();
            BuildOldTownRoad();
            BuildOldTown();
            BuildCoast();
            BuildEstateRoad();
            BuildMedical();
            BuildEstate();
            BuildHarborEast();
            BuildMountainRoad();
            BuildMountain();
            BuildOutskirtsRoad();
            BuildOutskirts();
        }

        /// <summary>
        /// Regenerates only the lane, the test harbor (ADR-628), the bus road with the stop of 01 (ADR-634) and the residential road and avenue (ADR-643) the four of ADR-644 the three of ADR-645 and the five of ADR-646, leaving the start room and persistent scenes as they are.
        /// <para>Batchmode: <c>Unity -batchmode -nographics -projectPath . -executeMethod PastFuture.Editor.Scenes.StartRoomSceneBuilder.BuildStreamingEnvironments -quit</c></para>
        /// </summary>
        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Lane and Harbor Scenes")]
        public static void BuildStreamingEnvironments()
        {
            BuildLane();
            BuildHarbor();
            BuildBusRoad();
            BuildCentral();
            BuildWestRoad();
            BuildAvenue();
            BuildNorthAlley();
            BuildOldTownRoad();
            BuildOldTown();
            BuildCoast();
            BuildEstateRoad();
            BuildMedical();
            BuildEstate();
            BuildHarborEast();
            BuildMountainRoad();
            BuildMountain();
            BuildOutskirtsRoad();
            BuildOutskirts();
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
            // West wall with a 2 m opening at z -9..-7 to the residential road (ADR-643; WestCityContent.LaneWestDoorPosition).
            M1TestSceneBuilder.Box(root,"Lane_WestNorth",new UnityEngine.Vector3(-3.1f,1.4f,-4.5f),new UnityEngine.Vector3(0.2f,2.8f,5));
            M1TestSceneBuilder.Box(root,"Lane_WestSouth",new UnityEngine.Vector3(-3.1f,1.4f,-22.6f),new UnityEngine.Vector3(0.2f,2.8f,27.2f));
            M1TestSceneBuilder.Box(root,"Lane_WestLintel",new UnityEngine.Vector3(-3.1f,2.45f,-8),new UnityEngine.Vector3(0.2f,0.7f,2));
            M1TestSceneBuilder.Box(root,"Lane_WestSill",new UnityEngine.Vector3(-3.1f,-0.1f,-8),new UnityEngine.Vector3(0.2f,0.2f,2));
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
            // The east end is open on the pavement only (z -119.2..-116.2, ADR-646).
            M1TestSceneBuilder.Box(root,"Road_East",new UnityEngine.Vector3(10.1f,1.4f,-122.6f),new UnityEngine.Vector3(0.2f,2.8f,6.8f));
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
            // West wall with a 3 m opening at z -115.5..-112.5 to the old town road (ADR-644).
            M1TestSceneBuilder.Box(root,"Stop_WestNorth",new UnityEngine.Vector3(-314.1f,1.4f,-109.25f),new UnityEngine.Vector3(0.2f,2.8f,6.5f));
            M1TestSceneBuilder.Box(root,"Stop_WestSouth",new UnityEngine.Vector3(-314.1f,1.4f,-120.85f),new UnityEngine.Vector3(0.2f,2.8f,10.7f));
            M1TestSceneBuilder.Box(root,"Stop_WestSill",new UnityEngine.Vector3(-314.1f,-0.1f,-114),new UnityEngine.Vector3(0.2f,0.2f,3));
            M1TestSceneBuilder.Box(root,"Stop_East",new UnityEngine.Vector3(-293.9f,1.4f,-111),new UnityEngine.Vector3(0.2f,2.8f,10));
            // Open to the avenue in the north since ADR-643.
            M1TestSceneBuilder.Box(root,"Stop_Post",new UnityEngine.Vector3(-307,1.2f,-116.5f),new UnityEngine.Vector3(0.1f,2.4f,0.1f));
            M1TestSceneBuilder.Box(root,"Stop_Sign",new UnityEngine.Vector3(-307,2.1f,-116.5f),new UnityEngine.Vector3(0.6f,0.6f,0.12f));
            M1TestSceneBuilder.Box(root,"Stop_Bench",new UnityEngine.Vector3(-301,0.25f,-115.6f),new UnityEngine.Vector3(1.6f,0.5f,0.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,CentralScenePath))throw new InvalidOperationException("Could not save "+CentralScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The residential road of 02 west of the lane (ADR-643). Greybox; boxes match WestCityContent.</summary>
        private static void BuildWestRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("WestRoadEnvironment").transform;
            // 6 m wide, x -314..-3, z -11..-5. North wall z -5..-4.8 with a gap for the apartment lobby; the closed doors are only drawn.
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-158.7f,-0.1f,-7.9f),new UnityEngine.Vector3(311,0.2f,6.2f));
            // The north alley (ADR-644) opens at x -13..-11; its first 8 m, up to z 3, belong to this scene.
            M1TestSceneBuilder.Box(root,"Road_North_East",new UnityEngine.Vector3(-96,1.4f,-4.9f),new UnityEngine.Vector3(166,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_North_Corner",new UnityEngine.Vector3(-7.1f,1.4f,-4.9f),new UnityEngine.Vector3(7.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Alley_Floor",new UnityEngine.Vector3(-12,-0.1f,-0.9f),new UnityEngine.Vector3(4,0.2f,7.8f));
            M1TestSceneBuilder.Box(root,"Alley_West",new UnityEngine.Vector3(-14.1f,1.4f,-0.9f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Alley_East",new UnityEngine.Vector3(-9.9f,1.4f,-0.9f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Road_North_West",new UnityEngine.Vector3(-247.6f,1.4f,-4.9f),new UnityEngine.Vector3(133.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_North_Lintel",new UnityEngine.Vector3(-180,2.45f,-4.9f),new UnityEngine.Vector3(2,0.7f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South",new UnityEngine.Vector3(-148.6f,1.4f,-11.1f),new UnityEngine.Vector3(290.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South_Floor",new UnityEngine.Vector3(-148.6f,-0.1f,-11.1f),new UnityEngine.Vector3(290.8f,0.2f,0.2f));
            // The west end is open to the estate road (ADR-645).
            // The apartment lobby (x -190..-170, z -5..-1); its inner door never opens and the units behind it are not built.
            M1TestSceneBuilder.Box(root,"Lobby_Floor",new UnityEngine.Vector3(-180,-0.1f,-2.9f),new UnityEngine.Vector3(20,0.2f,3.8f));
            M1TestSceneBuilder.Box(root,"Lobby_West",new UnityEngine.Vector3(-190.1f,1.4f,-2.8f),new UnityEngine.Vector3(0.2f,2.8f,4));
            M1TestSceneBuilder.Box(root,"Lobby_East",new UnityEngine.Vector3(-169.9f,1.4f,-2.8f),new UnityEngine.Vector3(0.2f,2.8f,4));
            M1TestSceneBuilder.Box(root,"Lobby_North",new UnityEngine.Vector3(-180,1.4f,-0.9f),new UnityEngine.Vector3(20,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lobby_UnitsDoor",new UnityEngine.Vector3(-180,1.05f,-1.03f),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"Lobby_Mailboxes",new UnityEngine.Vector3(-189.75f,1.2f,-3),new UnityEngine.Vector3(0.3f,0.6f,2));
            M1TestSceneBuilder.Box(root,"Apartment_Block",new UnityEngine.Vector3(-180,7.4f,-0.9f),new UnityEngine.Vector3(20.4f,9.2f,7.8f));
            // Closed houses: the neighbour (x -34..-26) and the one kept for NPC_007 (x -214..-206, ADR-643).
            M1TestSceneBuilder.Box(root,"Neighbour_House",new UnityEngine.Vector3(-30,4.4f,-1.9f),new UnityEngine.Vector3(8,3.2f,5.8f));
            M1TestSceneBuilder.Box(root,"Neighbour_Door",new UnityEngine.Vector3(-30,1.05f,-5.03f),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"ReservedHouse",new UnityEngine.Vector3(-210,3.65f,-1.9f),new UnityEngine.Vector3(8,1.7f,5.8f));
            M1TestSceneBuilder.Box(root,"ReservedHouse_Door",new UnityEngine.Vector3(-210,1.05f,-5.03f),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-280,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-240,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_2",new UnityEngine.Vector3(-200,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_3",new UnityEngine.Vector3(-160,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_4",new UnityEngine.Vector3(-120,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_5",new UnityEngine.Vector3(-80,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_6",new UnityEngine.Vector3(-40,1.7f,-10.84f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,WestRoadScenePath))throw new InvalidOperationException("Could not save "+WestRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The avenue of 01 with the company, the police station and the crosswalk (ADR-643). Greybox; boxes match WestCityContent.</summary>
        private static void BuildAvenue()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("CentralAvenueEnvironment").transform;
            // Pavements x -299..-294 and x -314..-309 at height 0; the carriageway between them is 5 cm lower.
            M1TestSceneBuilder.Box(root,"Pavement_East",new UnityEngine.Vector3(-296.5f,-0.1f,-58.5f),new UnityEngine.Vector3(5,0.2f,95));
            M1TestSceneBuilder.Box(root,"Pavement_West",new UnityEngine.Vector3(-311.5f,-0.1f,-58.5f),new UnityEngine.Vector3(5,0.2f,95));
            M1TestSceneBuilder.Box(root,"Carriageway_Floor",new UnityEngine.Vector3(-304,-0.15f,-58.5f),new UnityEngine.Vector3(10,0.2f,95));
            M1TestSceneBuilder.Box(root,"East_North",new UnityEngine.Vector3(-293.9f,1.4f,-31.5f),new UnityEngine.Vector3(0.2f,2.8f,41));
            M1TestSceneBuilder.Box(root,"East_South",new UnityEngine.Vector3(-293.9f,1.4f,-80),new UnityEngine.Vector3(0.2f,2.8f,52));
            M1TestSceneBuilder.Box(root,"East_Lintel",new UnityEngine.Vector3(-293.9f,2.45f,-53),new UnityEngine.Vector3(0.2f,0.7f,2));
            M1TestSceneBuilder.Box(root,"West_North",new UnityEngine.Vector3(-314.1f,1.4f,-41.5f),new UnityEngine.Vector3(0.2f,2.8f,61));
            M1TestSceneBuilder.Box(root,"West_South",new UnityEngine.Vector3(-314.1f,1.4f,-90),new UnityEngine.Vector3(0.2f,2.8f,32));
            M1TestSceneBuilder.Box(root,"West_Lintel",new UnityEngine.Vector3(-314.1f,2.45f,-73),new UnityEngine.Vector3(0.2f,0.7f,2));
            M1TestSceneBuilder.Box(root,"Crosswalk_0",new UnityEngine.Vector3(-308.3f,-0.05f,-63),new UnityEngine.Vector3(1,0.02f,4));
            M1TestSceneBuilder.Box(root,"Crosswalk_1",new UnityEngine.Vector3(-306.3f,-0.05f,-63),new UnityEngine.Vector3(1,0.02f,4));
            M1TestSceneBuilder.Box(root,"Crosswalk_2",new UnityEngine.Vector3(-304.3f,-0.05f,-63),new UnityEngine.Vector3(1,0.02f,4));
            M1TestSceneBuilder.Box(root,"Crosswalk_3",new UnityEngine.Vector3(-302.3f,-0.05f,-63),new UnityEngine.Vector3(1,0.02f,4));
            M1TestSceneBuilder.Box(root,"Crosswalk_4",new UnityEngine.Vector3(-300.3f,-0.05f,-63),new UnityEngine.Vector3(1,0.02f,4));
            // The company: one office room, x -294..-280, z -60..-46.
            M1TestSceneBuilder.Box(root,"Company_Floor",new UnityEngine.Vector3(-287,-0.1f,-53),new UnityEngine.Vector3(14,0.2f,14.4f));
            M1TestSceneBuilder.Box(root,"Company_North",new UnityEngine.Vector3(-286.9f,1.4f,-45.9f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Company_South",new UnityEngine.Vector3(-286.9f,1.4f,-60.1f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Company_East",new UnityEngine.Vector3(-279.9f,1.4f,-53),new UnityEngine.Vector3(0.2f,2.8f,14.4f));
            M1TestSceneBuilder.Box(root,"Company_Desk_Lee",new UnityEngine.Vector3(-281.3f,0.375f,-58),new UnityEngine.Vector3(0.8f,0.75f,2));
            M1TestSceneBuilder.Box(root,"Company_Desk_Kim",new UnityEngine.Vector3(-284.8f,0.375f,-50),new UnityEngine.Vector3(0.8f,0.75f,2));
            M1TestSceneBuilder.Box(root,"Company_Upper",new UnityEngine.Vector3(-286.8f,8.4f,-53),new UnityEngine.Vector3(14,11.2f,14.4f));
            M1TestSceneBuilder.Box(root,"Company_Sign",new UnityEngine.Vector3(-294.15f,2.45f,-53),new UnityEngine.Vector3(0.3f,0.5f,4));
            // The police station: one public room, x -328..-314, z -80..-66, the counter south of the way to the post.
            M1TestSceneBuilder.Box(root,"Police_Floor",new UnityEngine.Vector3(-321,-0.1f,-73),new UnityEngine.Vector3(14,0.2f,14.4f));
            M1TestSceneBuilder.Box(root,"Police_North",new UnityEngine.Vector3(-321.1f,1.4f,-65.9f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Police_South",new UnityEngine.Vector3(-321.1f,1.4f,-80.1f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Police_West",new UnityEngine.Vector3(-328.1f,1.4f,-73),new UnityEngine.Vector3(0.2f,2.8f,14.4f));
            M1TestSceneBuilder.Box(root,"Police_Counter",new UnityEngine.Vector3(-320,0.525f,-77.75f),new UnityEngine.Vector3(0.8f,1.05f,3.5f));
            M1TestSceneBuilder.Box(root,"Police_Upper",new UnityEngine.Vector3(-321.2f,4.9f,-73),new UnityEngine.Vector3(14,4.2f,14.4f));
            M1TestSceneBuilder.Box(root,"Police_Sign",new UnityEngine.Vector3(-313.85f,2.45f,-73),new UnityEngine.Vector3(0.3f,0.5f,6));
            M1TestSceneBuilder.Box(root,"Avenue_Bench",new UnityEngine.Vector3(-294.4f,0.225f,-82),new UnityEngine.Vector3(0.4f,0.45f,2));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,AvenueScenePath))throw new InvalidOperationException("Could not save "+AvenueScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The alley of 02 north of the residential road (ADR-644). Greybox; boxes match OldTownCoastContent.</summary>
        private static void BuildNorthAlley()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("NorthAlleyEnvironment").transform;
            // The alley from z 3 north (its first 8 m are in WestRoad) and the closed house at its end.
            M1TestSceneBuilder.Box(root,"Alley_Floor",new UnityEngine.Vector3(-12,-0.1f,49.5f),new UnityEngine.Vector3(4,0.2f,93));
            M1TestSceneBuilder.Box(root,"Alley_West",new UnityEngine.Vector3(-14.1f,1.4f,49.6f),new UnityEngine.Vector3(0.2f,2.8f,93.2f));
            M1TestSceneBuilder.Box(root,"Alley_East",new UnityEngine.Vector3(-9.9f,1.4f,49.6f),new UnityEngine.Vector3(0.2f,2.8f,93.2f));
            M1TestSceneBuilder.Box(root,"Alley_End",new UnityEngine.Vector3(-12,1.4f,96.1f),new UnityEngine.Vector3(4,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"House",new UnityEngine.Vector3(-5.9f,3,90),new UnityEngine.Vector3(7.8f,6,8));
            M1TestSceneBuilder.Box(root,"House_Door",new UnityEngine.Vector3(-10.03f,1.05f,90),new UnityEngine.Vector3(0.06f,2.1f,1.2f));
            M1TestSceneBuilder.Box(root,"House_Step",new UnityEngine.Vector3(-10.33f,0.05f,90),new UnityEngine.Vector3(0.54f,0.1f,1.6f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,NorthAlleyScenePath))throw new InvalidOperationException("Could not save "+NorthAlleyScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The road from the stop square to the old town, with the start of the coast road (ADR-644). Greybox; boxes match OldTownCoastContent.</summary>
        private static void BuildOldTownRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("OldTownRoadEnvironment").transform;
            // 6 m wide, x -480..-314, z -117..-111; the coast road leaves it southward at x -334..-328.
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-397.1f,-0.1f,-114),new UnityEngine.Vector3(165.8f,0.2f,6));
            M1TestSceneBuilder.Box(root,"Road_North",new UnityEngine.Vector3(-397.1f,1.4f,-110.9f),new UnityEngine.Vector3(165.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South_West",new UnityEngine.Vector3(-407,1.4f,-117.1f),new UnityEngine.Vector3(146,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_South_East",new UnityEngine.Vector3(-321.1f,1.4f,-117.1f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Coast_Floor",new UnityEngine.Vector3(-331,-0.1f,-121.5f),new UnityEngine.Vector3(6,0.2f,9));
            M1TestSceneBuilder.Box(root,"Coast_West",new UnityEngine.Vector3(-334.1f,1.4f,-121.6f),new UnityEngine.Vector3(0.2f,2.8f,8.8f));
            M1TestSceneBuilder.Box(root,"Coast_East",new UnityEngine.Vector3(-327.9f,1.4f,-121.6f),new UnityEngine.Vector3(0.2f,2.8f,8.8f));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-460,1.7f,-111.16f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-420,1.7f,-111.16f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_2",new UnityEngine.Vector3(-380,1.7f,-111.16f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_3",new UnityEngine.Vector3(-340,1.7f,-111.16f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,OldTownRoadScenePath))throw new InvalidOperationException("Could not save "+OldTownRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The old town (03) with the bookshop and the restaurant (ADR-644) and 정미숙's home (ADR-653). Greybox; boxes match OldTownCoastContent.</summary>
        private static void BuildOldTown()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("OldTownEnvironment").transform;
            // The way in (x -497..-480) and the street (x -505..-497, z -142..-92).
            M1TestSceneBuilder.Box(root,"Entry_Floor",new UnityEngine.Vector3(-488.5f,-0.1f,-114),new UnityEngine.Vector3(17,0.2f,6));
            M1TestSceneBuilder.Box(root,"Entry_South",new UnityEngine.Vector3(-488.4f,1.4f,-117.1f),new UnityEngine.Vector3(16.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Entry_North",new UnityEngine.Vector3(-488.4f,1.4f,-110.9f),new UnityEngine.Vector3(16.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_Floor",new UnityEngine.Vector3(-501,-0.1f,-117),new UnityEngine.Vector3(8,0.2f,50));
            M1TestSceneBuilder.Box(root,"Street_SouthEnd",new UnityEngine.Vector3(-501,1.4f,-142.1f),new UnityEngine.Vector3(8.4f,2.8f,0.2f));
            // North end with a 3 m opening to the estate street (ADR-645).
            M1TestSceneBuilder.Box(root,"Street_NorthEnd_West",new UnityEngine.Vector3(-503.85f,1.4f,-91.9f),new UnityEngine.Vector3(2.7f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_NorthEnd_East",new UnityEngine.Vector3(-498.15f,1.4f,-91.9f),new UnityEngine.Vector3(2.7f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_NorthSill",new UnityEngine.Vector3(-501,-0.1f,-91.9f),new UnityEngine.Vector3(3,0.2f,0.2f));
            // West wall with a 6 m opening at z -131..-125, between the newspaper office and a home, to the outskirts (ADR-646).
            M1TestSceneBuilder.Box(root,"Street_West_South",new UnityEngine.Vector3(-505.1f,1.4f,-136.5f),new UnityEngine.Vector3(0.2f,2.8f,11));
            M1TestSceneBuilder.Box(root,"Street_West_Middle",new UnityEngine.Vector3(-505.1f,1.4f,-111.5f),new UnityEngine.Vector3(0.2f,2.8f,27));
            M1TestSceneBuilder.Box(root,"Street_West_North",new UnityEngine.Vector3(-505.1f,1.4f,-94),new UnityEngine.Vector3(0.2f,2.8f,4));
            M1TestSceneBuilder.Box(root,"West_Floor",new UnityEngine.Vector3(-517.5f,-0.1f,-128),new UnityEngine.Vector3(25,0.2f,6));
            M1TestSceneBuilder.Box(root,"West_South",new UnityEngine.Vector3(-517.6f,1.4f,-131.1f),new UnityEngine.Vector3(24.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"West_North",new UnityEngine.Vector3(-517.6f,1.4f,-124.9f),new UnityEngine.Vector3(24.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_East_0",new UnityEngine.Vector3(-496.9f,1.4f,-135.6f),new UnityEngine.Vector3(0.2f,2.8f,12.8f));
            M1TestSceneBuilder.Box(root,"Street_East_1",new UnityEngine.Vector3(-496.9f,1.4f,-118.4f),new UnityEngine.Vector3(0.2f,2.8f,2.8f));
            M1TestSceneBuilder.Box(root,"Street_East_2",new UnityEngine.Vector3(-496.9f,1.4f,-110.1f),new UnityEngine.Vector3(0.2f,2.8f,1.8f));
            M1TestSceneBuilder.Box(root,"Street_East_3",new UnityEngine.Vector3(-496.9f,1.4f,-95.9f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            // Bookshop: x -497..-488, z -109..-100; the 1.2 m door in its west wall is made by the streaming host.
            M1TestSceneBuilder.Box(root,"Bookshop_Floor",new UnityEngine.Vector3(-492.5f,-0.1f,-104.5f),new UnityEngine.Vector3(9,0.2f,9));
            M1TestSceneBuilder.Box(root,"Bookshop_West_South",new UnityEngine.Vector3(-496.9f,1.4f,-107.05f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Bookshop_West_North",new UnityEngine.Vector3(-496.9f,1.4f,-101.95f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Bookshop_Lintel",new UnityEngine.Vector3(-496.9f,2.45f,-104.5f),new UnityEngine.Vector3(0.2f,0.7f,1.2f));
            M1TestSceneBuilder.Box(root,"Bookshop_South",new UnityEngine.Vector3(-492.4f,1.4f,-109.1f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Bookshop_North",new UnityEngine.Vector3(-492.4f,1.4f,-99.9f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Bookshop_East",new UnityEngine.Vector3(-487.9f,1.4f,-104.5f),new UnityEngine.Vector3(0.2f,2.8f,9));
            M1TestSceneBuilder.Box(root,"Bookshop_Upper",new UnityEngine.Vector3(-492.4f,4.4f,-104.5f),new UnityEngine.Vector3(9.2f,3.2f,9.4f));
            M1TestSceneBuilder.Box(root,"Bookshop_Sign",new UnityEngine.Vector3(-497.15f,2.45f,-104.5f),new UnityEngine.Vector3(0.3f,0.5f,3));
            M1TestSceneBuilder.Box(root,"Bookshop_ShelfNorth",new UnityEngine.Vector3(-492,1.05f,-100.25f),new UnityEngine.Vector3(6,2.1f,0.5f));
            M1TestSceneBuilder.Box(root,"Bookshop_ShelfSouth",new UnityEngine.Vector3(-492,1.05f,-108.75f),new UnityEngine.Vector3(6,2.1f,0.5f));
            M1TestSceneBuilder.Box(root,"Bookshop_Counter",new UnityEngine.Vector3(-490.1f,0.475f,-106.5f),new UnityEngine.Vector3(0.6f,0.95f,2));
            // Restaurant: x -497..-488, z -129..-120; the 1.2 m door in its west wall is made by the streaming host.
            M1TestSceneBuilder.Box(root,"Restaurant_Floor",new UnityEngine.Vector3(-492.5f,-0.1f,-124.5f),new UnityEngine.Vector3(9,0.2f,9));
            M1TestSceneBuilder.Box(root,"Restaurant_West_South",new UnityEngine.Vector3(-496.9f,1.4f,-127.05f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Restaurant_West_North",new UnityEngine.Vector3(-496.9f,1.4f,-121.95f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Restaurant_Lintel",new UnityEngine.Vector3(-496.9f,2.45f,-124.5f),new UnityEngine.Vector3(0.2f,0.7f,1.2f));
            M1TestSceneBuilder.Box(root,"Restaurant_South",new UnityEngine.Vector3(-492.4f,1.4f,-129.1f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Restaurant_North",new UnityEngine.Vector3(-492.4f,1.4f,-119.9f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Restaurant_East",new UnityEngine.Vector3(-487.9f,1.4f,-124.5f),new UnityEngine.Vector3(0.2f,2.8f,9));
            M1TestSceneBuilder.Box(root,"Restaurant_Upper",new UnityEngine.Vector3(-492.4f,4.4f,-124.5f),new UnityEngine.Vector3(9.2f,3.2f,9.4f));
            M1TestSceneBuilder.Box(root,"Restaurant_Sign",new UnityEngine.Vector3(-497.15f,2.45f,-124.5f),new UnityEngine.Vector3(0.3f,0.5f,3));
            M1TestSceneBuilder.Box(root,"Restaurant_Counter",new UnityEngine.Vector3(-490.1f,0.5f,-122.05f),new UnityEngine.Vector3(0.6f,1,2.9f));
            M1TestSceneBuilder.Box(root,"Restaurant_Table_0",new UnityEngine.Vector3(-494,0.375f,-127.5f),new UnityEngine.Vector3(1.2f,0.75f,1));
            M1TestSceneBuilder.Box(root,"Restaurant_Table_1",new UnityEngine.Vector3(-494,0.375f,-121.5f),new UnityEngine.Vector3(1.2f,0.75f,1));
            // West side: 정미숙's home, open since ADR-653 (x -511..-505, z -100..-94), and the closed outsides of a home and the newspaper office.
            M1TestSceneBuilder.Box(root,"Home_1",new UnityEngine.Vector3(-508.6f,4.4f,-97),new UnityEngine.Vector3(6.8f,3.2f,8));
            M1TestSceneBuilder.Box(root,"Home_1_Floor",new UnityEngine.Vector3(-508,-0.1f,-97),new UnityEngine.Vector3(6,0.2f,6));
            M1TestSceneBuilder.Box(root,"Home_1_Lintel",new UnityEngine.Vector3(-505.1f,2.55f,-97),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Home_1_West",new UnityEngine.Vector3(-511.1f,1.4f,-97),new UnityEngine.Vector3(0.2f,2.8f,6.4f));
            M1TestSceneBuilder.Box(root,"Home_1_South",new UnityEngine.Vector3(-508.1f,1.4f,-100.1f),new UnityEngine.Vector3(5.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Home_1_North",new UnityEngine.Vector3(-508.1f,1.4f,-93.9f),new UnityEngine.Vector3(5.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Home_1_Drawers",new UnityEngine.Vector3(-508,0.45f,-94.3f),new UnityEngine.Vector3(1.6f,0.9f,0.6f));
            M1TestSceneBuilder.Box(root,"Home_1_Bed",new UnityEngine.Vector3(-510,0.3f,-99.4f),new UnityEngine.Vector3(2,0.6f,1.2f));
            M1TestSceneBuilder.Box(root,"Home_2",new UnityEngine.Vector3(-508.6f,4.4f,-137),new UnityEngine.Vector3(6.8f,3.2f,8));
            M1TestSceneBuilder.Box(root,"Home_2_Door",new UnityEngine.Vector3(-504.97f,1.05f,-137),new UnityEngine.Vector3(0.06f,2.1f,1.2f));
            M1TestSceneBuilder.Box(root,"Newspaper",new UnityEngine.Vector3(-510.1f,5.9f,-114),new UnityEngine.Vector3(9.8f,6.2f,16));
            M1TestSceneBuilder.Box(root,"Newspaper_Door",new UnityEngine.Vector3(-504.97f,1.05f,-114),new UnityEngine.Vector3(0.06f,2.1f,1.6f));
            M1TestSceneBuilder.Box(root,"Newspaper_Sign",new UnityEngine.Vector3(-504.85f,2.45f,-114),new UnityEngine.Vector3(0.3f,0.5f,6));
            // The box of back issues in front of the office, off everybody's way (ADR-652).
            M1TestSceneBuilder.Box(root,"Newspaper_BackIssues",new UnityEngine.Vector3(-504.55f,0.45f,-111.5f),new UnityEngine.Vector3(0.7f,0.9f,1.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,OldTownScenePath))throw new InvalidOperationException("Could not save "+OldTownScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The coast (08) with the café, the promenade and the sand (ADR-644). Greybox; boxes match OldTownCoastContent.</summary>
        private static void BuildCoast()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("CoastEnvironment").transform;
            // The coast road (x -334..-328) down to the promenade (z -245..-235) and the sand (to z -285).
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-331,-0.1f,-180.5f),new UnityEngine.Vector3(6,0.2f,109));
            M1TestSceneBuilder.Box(root,"Road_West",new UnityEngine.Vector3(-334.1f,1.4f,-180.5f),new UnityEngine.Vector3(0.2f,2.8f,109));
            M1TestSceneBuilder.Box(root,"Road_East",new UnityEngine.Vector3(-327.9f,1.4f,-180.5f),new UnityEngine.Vector3(0.2f,2.8f,109));
            M1TestSceneBuilder.Box(root,"Promenade_Floor",new UnityEngine.Vector3(-317.5f,-0.1f,-240),new UnityEngine.Vector3(55,0.2f,10));
            M1TestSceneBuilder.Box(root,"Promenade_North_West",new UnityEngine.Vector3(-339.6f,1.4f,-234.9f),new UnityEngine.Vector3(11.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Promenade_North_East",new UnityEngine.Vector3(-308.9f,1.4f,-234.9f),new UnityEngine.Vector3(38.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Sand_Floor",new UnityEngine.Vector3(-310,-0.15f,-265),new UnityEngine.Vector3(70,0.2f,40));
            M1TestSceneBuilder.Box(root,"Side_West",new UnityEngine.Vector3(-345.1f,1.4f,-259.9f),new UnityEngine.Vector3(0.2f,2.8f,50.2f));
            M1TestSceneBuilder.Box(root,"Side_East",new UnityEngine.Vector3(-274.9f,1.375f,-265),new UnityEngine.Vector3(0.2f,2.85f,40));
            M1TestSceneBuilder.Box(root,"Sand_North_East",new UnityEngine.Vector3(-277.8f,1.375f,-244.9f),new UnityEngine.Vector3(6,2.85f,0.2f));
            // The water is only seen: an unseen wall stands at its edge.
            M1TestSceneBuilder.Box(root,"Water",new UnityEngine.Vector3(-310,-0.275f,-352.5f),new UnityEngine.Vector3(180,0.25f,135));
            UnityEngine.Object.DestroyImmediate(M1TestSceneBuilder.Box(root,"Shore_Blocker",new UnityEngine.Vector3(-310,2.475f,-285.1f),new UnityEngine.Vector3(70.4f,5.05f,0.2f)).GetComponent<UnityEngine.MeshRenderer>());
            // Cafe: x -290..-281, z -245..-236; the 1.2 m door in its west wall is made by the streaming host.
            M1TestSceneBuilder.Box(root,"Cafe_Floor",new UnityEngine.Vector3(-285.5f,-0.1f,-240.5f),new UnityEngine.Vector3(9,0.2f,9));
            M1TestSceneBuilder.Box(root,"Cafe_West_South",new UnityEngine.Vector3(-289.9f,1.4f,-243.05f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Cafe_West_North",new UnityEngine.Vector3(-289.9f,1.4f,-237.95f),new UnityEngine.Vector3(0.2f,2.8f,3.9f));
            M1TestSceneBuilder.Box(root,"Cafe_Lintel",new UnityEngine.Vector3(-289.9f,2.45f,-240.5f),new UnityEngine.Vector3(0.2f,0.7f,1.2f));
            M1TestSceneBuilder.Box(root,"Cafe_South",new UnityEngine.Vector3(-285.4f,1.4f,-245.1f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Cafe_North",new UnityEngine.Vector3(-285.4f,1.4f,-235.9f),new UnityEngine.Vector3(9.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Cafe_East",new UnityEngine.Vector3(-280.9f,1.4f,-240.5f),new UnityEngine.Vector3(0.2f,2.8f,9));
            M1TestSceneBuilder.Box(root,"Cafe_Upper",new UnityEngine.Vector3(-285.4f,3.1f,-240.5f),new UnityEngine.Vector3(9.2f,0.6f,9.4f));
            M1TestSceneBuilder.Box(root,"Cafe_Sign",new UnityEngine.Vector3(-290.15f,2.45f,-240.5f),new UnityEngine.Vector3(0.3f,0.5f,3));
            M1TestSceneBuilder.Box(root,"Cafe_Counter",new UnityEngine.Vector3(-283.1f,0.525f,-238.05f),new UnityEngine.Vector3(0.6f,1.05f,2.9f));
            M1TestSceneBuilder.Box(root,"Cafe_Table_0",new UnityEngine.Vector3(-287.1f,0.375f,-243.5f),new UnityEngine.Vector3(1,0.75f,1));
            M1TestSceneBuilder.Box(root,"Cafe_Table_1",new UnityEngine.Vector3(-287.1f,0.375f,-237.5f),new UnityEngine.Vector3(1,0.75f,1));
            // Closed outsides on the north side of the promenade: the café keeper's home and a guest house.
            M1TestSceneBuilder.Box(root,"Home_1",new UnityEngine.Vector3(-322,3.9f,-231.4f),new UnityEngine.Vector3(8,2.2f,6.8f));
            M1TestSceneBuilder.Box(root,"Home_1_Door",new UnityEngine.Vector3(-322,1.05f,-235.03f),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"GuestHouse",new UnityEngine.Vector3(-303,4.9f,-230.4f),new UnityEngine.Vector3(12,4.2f,8.8f));
            M1TestSceneBuilder.Box(root,"GuestHouse_Door",new UnityEngine.Vector3(-303,1.05f,-235.03f),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"GuestHouse_Sign",new UnityEngine.Vector3(-303,2.45f,-235.15f),new UnityEngine.Vector3(4,0.5f,0.3f));
            M1TestSceneBuilder.Box(root,"Promenade_Bench",new UnityEngine.Vector3(-311,0.225f,-243.4f),new UnityEngine.Vector3(2,0.45f,0.4f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,CoastScenePath))throw new InvalidOperationException("Could not save "+CoastScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The road west of the residential road, with the start of the medical street (ADR-645). Greybox; boxes match MedicalEstateContent.</summary>
        private static void BuildEstateRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("EstateRoadEnvironment").transform;
            // 6 m wide, x -480..-314, z -11..-5; the medical street leaves it northward at x -326..-318.
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-397.1f,-0.1f,-8),new UnityEngine.Vector3(165.8f,0.2f,6));
            M1TestSceneBuilder.Box(root,"Road_South",new UnityEngine.Vector3(-397.1f,1.4f,-11.1f),new UnityEngine.Vector3(165.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_North_West",new UnityEngine.Vector3(-403,1.4f,-4.9f),new UnityEngine.Vector3(154,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_North_East",new UnityEngine.Vector3(-316.1f,1.4f,-4.9f),new UnityEngine.Vector3(3.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Medical_Floor",new UnityEngine.Vector3(-322,-0.1f,-1),new UnityEngine.Vector3(8,0.2f,8));
            M1TestSceneBuilder.Box(root,"Medical_West",new UnityEngine.Vector3(-326.1f,1.4f,-0.9f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Medical_East",new UnityEngine.Vector3(-317.9f,1.4f,-0.9f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-460,1.7f,-10.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-420,1.7f,-10.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_2",new UnityEngine.Vector3(-380,1.7f,-10.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_3",new UnityEngine.Vector3(-340,1.7f,-10.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,EstateRoadScenePath))throw new InvalidOperationException("Could not save "+EstateRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>Regenerates only the medical district's scene (ADR-650).</summary>
        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Estate Scene")]
        public static void BuildEstateScene()=>BuildEstate();

        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Medical and Old Town Scenes")]
        public static void BuildMedicalAndOldTownScenes(){BuildMedical();BuildOldTown();}

        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Medical Scene")]
        public static void BuildMedicalScene()=>BuildMedical();

        /// <summary>The medical district (04) with the foundation (ADR-645) and the archive's room (ADR-650) and the hospital's (ADR-653). Greybox; boxes match MedicalEstateContent.</summary>
        private static void BuildMedical()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("MedicalEnvironment").transform;
            // The street (x -326..-318, z 3..70).
            M1TestSceneBuilder.Box(root,"Street_Floor",new UnityEngine.Vector3(-322,-0.1f,36.5f),new UnityEngine.Vector3(8,0.2f,67));
            // The north end is open to the mountain road (ADR-646).
            M1TestSceneBuilder.Box(root,"Street_West_South",new UnityEngine.Vector3(-326.1f,1.4f,23.5f),new UnityEngine.Vector3(0.2f,2.8f,41));
            M1TestSceneBuilder.Box(root,"Street_West_North",new UnityEngine.Vector3(-326.1f,1.4f,58),new UnityEngine.Vector3(0.2f,2.8f,24));
            M1TestSceneBuilder.Box(root,"Street_East_South",new UnityEngine.Vector3(-317.9f,1.4f,8),new UnityEngine.Vector3(0.2f,2.8f,10));
            M1TestSceneBuilder.Box(root,"Street_East_Middle",new UnityEngine.Vector3(-317.9f,1.4f,37.5f),new UnityEngine.Vector3(0.2f,2.8f,21));
            M1TestSceneBuilder.Box(root,"Street_East_North",new UnityEngine.Vector3(-317.9f,1.4f,64),new UnityEngine.Vector3(0.2f,2.8f,12));
            // Foundation: x -318..-304, z 13..27, with an open 2 m entrance from the street.
            M1TestSceneBuilder.Box(root,"Foundation_Floor",new UnityEngine.Vector3(-311,-0.1f,20),new UnityEngine.Vector3(14,0.2f,14));
            M1TestSceneBuilder.Box(root,"Foundation_West_South",new UnityEngine.Vector3(-317.9f,1.4f,16),new UnityEngine.Vector3(0.2f,2.8f,6));
            M1TestSceneBuilder.Box(root,"Foundation_West_North",new UnityEngine.Vector3(-317.9f,1.4f,24),new UnityEngine.Vector3(0.2f,2.8f,6));
            M1TestSceneBuilder.Box(root,"Foundation_Lintel",new UnityEngine.Vector3(-317.9f,2.55f,20),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Foundation_South",new UnityEngine.Vector3(-310.9f,1.4f,13.1f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Foundation_North",new UnityEngine.Vector3(-310.9f,1.4f,26.9f),new UnityEngine.Vector3(13.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Foundation_East",new UnityEngine.Vector3(-304.1f,1.4f,20),new UnityEngine.Vector3(0.2f,2.8f,13.6f));
            M1TestSceneBuilder.Box(root,"Foundation_Upper",new UnityEngine.Vector3(-311,5.9f,20),new UnityEngine.Vector3(14,6.2f,14));
            M1TestSceneBuilder.Box(root,"Foundation_Sign",new UnityEngine.Vector3(-318.15f,2.55f,20),new UnityEngine.Vector3(0.3f,0.4f,4));
            M1TestSceneBuilder.Box(root,"Foundation_Desk",new UnityEngine.Vector3(-307,0.375f,20),new UnityEngine.Vector3(0.8f,0.75f,2));
            M1TestSceneBuilder.Box(root,"Foundation_MeetingTable",new UnityEngine.Vector3(-311,0.375f,24),new UnityEngine.Vector3(4,0.75f,2));
            // The hospital: one record room, x -334..-326, z 40..50, with an open 2 m entrance (ADR-653); the rest of the building is closed.
            M1TestSceneBuilder.Box(root,"Hospital_Floor",new UnityEngine.Vector3(-330,-0.1f,45),new UnityEngine.Vector3(8,0.2f,10));
            M1TestSceneBuilder.Box(root,"Hospital_Lintel",new UnityEngine.Vector3(-326.1f,2.55f,45),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Hospital_South",new UnityEngine.Vector3(-330.1f,1.4f,36),new UnityEngine.Vector3(7.8f,2.8f,8));
            M1TestSceneBuilder.Box(root,"Hospital_North",new UnityEngine.Vector3(-330.1f,1.4f,54),new UnityEngine.Vector3(7.8f,2.8f,8));
            M1TestSceneBuilder.Box(root,"Hospital_West",new UnityEngine.Vector3(-339.5f,1.4f,45),new UnityEngine.Vector3(11,2.8f,26));
            M1TestSceneBuilder.Box(root,"Hospital_Upper",new UnityEngine.Vector3(-335.6f,7.4f,45),new UnityEngine.Vector3(18.8f,9.2f,26));
            M1TestSceneBuilder.Box(root,"Hospital_Shelf",new UnityEngine.Vector3(-333.5f,0.45f,45),new UnityEngine.Vector3(1,0.9f,5));
            M1TestSceneBuilder.Box(root,"Hospital_Sign",new UnityEngine.Vector3(-325.85f,2.45f,45),new UnityEngine.Vector3(0.3f,0.5f,6));
            // The archive: one room, x -318..-310, z 48..58, with an open 2 m entrance (ADR-650); the rest of the building is closed.
            M1TestSceneBuilder.Box(root,"Archive_Floor",new UnityEngine.Vector3(-314,-0.1f,53),new UnityEngine.Vector3(8,0.2f,10));
            M1TestSceneBuilder.Box(root,"Archive_West_South",new UnityEngine.Vector3(-317.9f,1.4f,50),new UnityEngine.Vector3(0.2f,2.8f,4));
            M1TestSceneBuilder.Box(root,"Archive_West_North",new UnityEngine.Vector3(-317.9f,1.4f,56),new UnityEngine.Vector3(0.2f,2.8f,4));
            M1TestSceneBuilder.Box(root,"Archive_Lintel",new UnityEngine.Vector3(-317.9f,2.55f,53),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Archive_South",new UnityEngine.Vector3(-313.9f,1.4f,47),new UnityEngine.Vector3(7.8f,2.8f,2));
            M1TestSceneBuilder.Box(root,"Archive_North",new UnityEngine.Vector3(-313.9f,1.4f,59),new UnityEngine.Vector3(7.8f,2.8f,2));
            M1TestSceneBuilder.Box(root,"Archive_East",new UnityEngine.Vector3(-307,1.4f,53),new UnityEngine.Vector3(6,2.8f,14));
            M1TestSceneBuilder.Box(root,"Archive_Upper",new UnityEngine.Vector3(-311,3.9f,53),new UnityEngine.Vector3(14,2.2f,14));
            M1TestSceneBuilder.Box(root,"Archive_Shelf",new UnityEngine.Vector3(-310.5f,0.45f,53),new UnityEngine.Vector3(1,0.9f,5));
            M1TestSceneBuilder.Box(root,"Archive_Sign",new UnityEngine.Vector3(-318.15f,2.45f,53),new UnityEngine.Vector3(0.3f,0.5f,4));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,MedicalScenePath))throw new InvalidOperationException("Could not save "+MedicalScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The estate district (06) with the wildlife foundation (ADR-645). Greybox; boxes match MedicalEstateContent.</summary>
        private static void BuildEstate()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("EstateEnvironment").transform;
            // The way in (x -497..-480) and the street (x -505..-497, z -92..22); the old town scene has the sill at its south end.
            M1TestSceneBuilder.Box(root,"Entry_Floor",new UnityEngine.Vector3(-488.5f,-0.1f,-8),new UnityEngine.Vector3(17,0.2f,6));
            M1TestSceneBuilder.Box(root,"Entry_South",new UnityEngine.Vector3(-488.4f,1.4f,-11.1f),new UnityEngine.Vector3(16.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Entry_North",new UnityEngine.Vector3(-488.4f,1.4f,-4.9f),new UnityEngine.Vector3(16.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_Floor",new UnityEngine.Vector3(-501,-0.1f,-34.9f),new UnityEngine.Vector3(8,0.2f,113.8f));
            M1TestSceneBuilder.Box(root,"Street_NorthEnd",new UnityEngine.Vector3(-501,1.4f,22.1f),new UnityEngine.Vector3(8.4f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_West_South",new UnityEngine.Vector3(-505.1f,1.4f,-42.4f),new UnityEngine.Vector3(0.2f,2.8f,98.8f));
            M1TestSceneBuilder.Box(root,"Street_West_North",new UnityEngine.Vector3(-505.1f,1.4f,15.5f),new UnityEngine.Vector3(0.2f,2.8f,13));
            M1TestSceneBuilder.Box(root,"Street_East_0",new UnityEngine.Vector3(-496.9f,1.4f,-68.9f),new UnityEngine.Vector3(0.2f,2.8f,45.8f));
            M1TestSceneBuilder.Box(root,"Street_East_1",new UnityEngine.Vector3(-496.9f,1.4f,-22.5f),new UnityEngine.Vector3(0.2f,2.8f,23));
            M1TestSceneBuilder.Box(root,"Street_East_2",new UnityEngine.Vector3(-496.9f,1.4f,8.5f),new UnityEngine.Vector3(0.2f,2.8f,27));
            // Wildlife: x -497..-485, z -46..-34, with an open 2 m entrance from the street.
            M1TestSceneBuilder.Box(root,"Wildlife_Floor",new UnityEngine.Vector3(-491,-0.1f,-40),new UnityEngine.Vector3(12,0.2f,12));
            M1TestSceneBuilder.Box(root,"Wildlife_West_South",new UnityEngine.Vector3(-496.9f,1.4f,-43.5f),new UnityEngine.Vector3(0.2f,2.8f,5));
            M1TestSceneBuilder.Box(root,"Wildlife_West_North",new UnityEngine.Vector3(-496.9f,1.4f,-36.5f),new UnityEngine.Vector3(0.2f,2.8f,5));
            M1TestSceneBuilder.Box(root,"Wildlife_Lintel",new UnityEngine.Vector3(-496.9f,2.55f,-40),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Wildlife_South",new UnityEngine.Vector3(-490.9f,1.4f,-45.9f),new UnityEngine.Vector3(11.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Wildlife_North",new UnityEngine.Vector3(-490.9f,1.4f,-34.1f),new UnityEngine.Vector3(11.8f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Wildlife_East",new UnityEngine.Vector3(-485.1f,1.4f,-40),new UnityEngine.Vector3(0.2f,2.8f,11.6f));
            M1TestSceneBuilder.Box(root,"Wildlife_Upper",new UnityEngine.Vector3(-491,4.4f,-40),new UnityEngine.Vector3(12,3.2f,12));
            M1TestSceneBuilder.Box(root,"Wildlife_Sign",new UnityEngine.Vector3(-497.15f,2.55f,-40),new UnityEngine.Vector3(0.3f,0.4f,4));
            M1TestSceneBuilder.Box(root,"Wildlife_Desk",new UnityEngine.Vector3(-487,0.375f,-40),new UnityEngine.Vector3(0.8f,0.75f,2));
            M1TestSceneBuilder.Box(root,"Wildlife_Shelf",new UnityEngine.Vector3(-491,1,-34.4f),new UnityEngine.Vector3(6,2,0.4f));
            // West side: the mansion with its gate posts, open in one living room, x -513..-505, z 3..13 (ADR-654), and two closed homes.
            M1TestSceneBuilder.Box(root,"Mansion_Floor",new UnityEngine.Vector3(-509,-0.1f,8),new UnityEngine.Vector3(8,0.2f,10));
            M1TestSceneBuilder.Box(root,"Mansion_Lintel",new UnityEngine.Vector3(-505.1f,2.55f,8),new UnityEngine.Vector3(0.2f,0.5f,2));
            M1TestSceneBuilder.Box(root,"Mansion_West",new UnityEngine.Vector3(-521.5f,1.4f,9),new UnityEngine.Vector3(17,2.8f,30));
            M1TestSceneBuilder.Box(root,"Mansion_South",new UnityEngine.Vector3(-509.1f,1.4f,-1.5f),new UnityEngine.Vector3(7.8f,2.8f,9));
            M1TestSceneBuilder.Box(root,"Mansion_North",new UnityEngine.Vector3(-509.1f,1.4f,18.5f),new UnityEngine.Vector3(7.8f,2.8f,11));
            M1TestSceneBuilder.Box(root,"Mansion_Upper",new UnityEngine.Vector3(-517.5f,6.9f,9),new UnityEngine.Vector3(25,8.2f,30));
            // The family stands at (-509, 10), (-509, 6) and (-511, 8); the furniture keeps to the walls.
            M1TestSceneBuilder.Box(root,"Mansion_Desk",new UnityEngine.Vector3(-511.6f,0.375f,12.5f),new UnityEngine.Vector3(2,0.75f,0.8f));
            M1TestSceneBuilder.Box(root,"Mansion_Cabinet",new UnityEngine.Vector3(-510.5f,1,3.3f),new UnityEngine.Vector3(4,2,0.5f));
            M1TestSceneBuilder.Box(root,"Mansion_Post_South",new UnityEngine.Vector3(-504.8f,1.7f,5.8f),new UnityEngine.Vector3(0.4f,3.4f,0.4f));
            M1TestSceneBuilder.Box(root,"Mansion_Post_North",new UnityEngine.Vector3(-504.8f,1.7f,10.2f),new UnityEngine.Vector3(0.4f,3.4f,0.4f));
            M1TestSceneBuilder.Box(root,"Home_1",new UnityEngine.Vector3(-509.6f,3.5f,-60),new UnityEngine.Vector3(8.8f,7,12));
            M1TestSceneBuilder.Box(root,"Home_1_Door",new UnityEngine.Vector3(-504.97f,1.05f,-60),new UnityEngine.Vector3(0.06f,2.1f,1.2f));
            M1TestSceneBuilder.Box(root,"Home_2",new UnityEngine.Vector3(-509.6f,3.5f,-80),new UnityEngine.Vector3(8.8f,7,12));
            M1TestSceneBuilder.Box(root,"Home_2_Door",new UnityEngine.Vector3(-504.97f,1.05f,-80),new UnityEngine.Vector3(0.06f,2.1f,1.2f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,EstateScenePath))throw new InvalidOperationException("Could not save "+EstateScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The street east of the harbor stop with the shipping company (ADR-646). Greybox; boxes match OuterCityContent.</summary>
        private static void BuildHarborEast()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("HarborEastEnvironment").transform;
            // The street (x 10..62, z -126..-116), open only to the pavement of the harbor stop; the carriageway stays walled off in the bus road scene.
            M1TestSceneBuilder.Box(root,"Street_Floor",new UnityEngine.Vector3(36,-0.1f,-121),new UnityEngine.Vector3(52,0.2f,10));
            M1TestSceneBuilder.Box(root,"Street_North",new UnityEngine.Vector3(36.1f,1.4f,-116.1f),new UnityEngine.Vector3(52.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_South_West",new UnityEngine.Vector3(21.5f,1.4f,-126.1f),new UnityEngine.Vector3(23,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_South_East",new UnityEngine.Vector3(54.6f,1.4f,-126.1f),new UnityEngine.Vector3(15.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Quay_Rail",new UnityEngine.Vector3(62.1f,0.6f,-121.1f),new UnityEngine.Vector3(0.2f,1.2f,9.8f));
            M1TestSceneBuilder.Box(root,"Quay_Water",new UnityEngine.Vector3(64.1f,-0.5f,-121),new UnityEngine.Vector3(3.8f,0.2f,10));
            UnityEngine.Object.DestroyImmediate(M1TestSceneBuilder.Box(root,"Quay_Blocker",new UnityEngine.Vector3(62.1f,2.5f,-121),new UnityEngine.Vector3(0.2f,5,10)).GetComponent<UnityEngine.MeshRenderer>());
            // Shipping company: x 33..47, z -140..-126, with an open 2 m entrance from the street.
            M1TestSceneBuilder.Box(root,"Shipping_Floor",new UnityEngine.Vector3(40,-0.1f,-133),new UnityEngine.Vector3(14,0.2f,14));
            M1TestSceneBuilder.Box(root,"Shipping_North_West",new UnityEngine.Vector3(36,1.4f,-126.1f),new UnityEngine.Vector3(6,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Shipping_North_East",new UnityEngine.Vector3(44,1.4f,-126.1f),new UnityEngine.Vector3(6,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Shipping_Lintel",new UnityEngine.Vector3(40,2.55f,-126.1f),new UnityEngine.Vector3(2,0.5f,0.2f));
            M1TestSceneBuilder.Box(root,"Shipping_West",new UnityEngine.Vector3(33.1f,1.4f,-133),new UnityEngine.Vector3(0.2f,2.8f,13.6f));
            M1TestSceneBuilder.Box(root,"Shipping_East",new UnityEngine.Vector3(46.9f,1.4f,-133),new UnityEngine.Vector3(0.2f,2.8f,13.6f));
            M1TestSceneBuilder.Box(root,"Shipping_South",new UnityEngine.Vector3(40,1.4f,-139.9f),new UnityEngine.Vector3(14,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Shipping_Upper",new UnityEngine.Vector3(40,5.9f,-133),new UnityEngine.Vector3(14,6.2f,14));
            M1TestSceneBuilder.Box(root,"Shipping_Sign",new UnityEngine.Vector3(40,2.55f,-125.85f),new UnityEngine.Vector3(4,0.4f,0.3f));
            M1TestSceneBuilder.Box(root,"Shipping_Desk",new UnityEngine.Vector3(40,0.375f,-137),new UnityEngine.Vector3(2,0.75f,0.8f));
            M1TestSceneBuilder.Box(root,"Shipping_Table",new UnityEngine.Vector3(35.5f,0.375f,-131),new UnityEngine.Vector3(2,0.75f,4));
            // The closed warehouse of the company; the test shed of ADR-629 is another place.
            M1TestSceneBuilder.Box(root,"Warehouse",new UnityEngine.Vector3(22,3,-134.1f),new UnityEngine.Vector3(16,6,15.8f));
            M1TestSceneBuilder.Box(root,"Warehouse_Door",new UnityEngine.Vector3(22,1.3f,-126),new UnityEngine.Vector3(4,2.6f,0.06f));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(25,1.7f,-116.3f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(50,1.7f,-116.3f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,HarborEastScenePath))throw new InvalidOperationException("Could not save "+HarborEastScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The road from the medical street to the mountains (ADR-646). Greybox; boxes match OuterCityContent.</summary>
        private static void BuildMountainRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("MountainRoadEnvironment").transform;
            // The road (x -326..-318, z 70..200), flat: walks do not change height. Rock rises on both sides.
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-322,-0.1f,135),new UnityEngine.Vector3(8,0.2f,130));
            M1TestSceneBuilder.Box(root,"Road_West",new UnityEngine.Vector3(-326.1f,1.4f,135.1f),new UnityEngine.Vector3(0.2f,2.8f,129.8f));
            M1TestSceneBuilder.Box(root,"Road_East",new UnityEngine.Vector3(-317.9f,1.4f,135.1f),new UnityEngine.Vector3(0.2f,2.8f,129.8f));
            M1TestSceneBuilder.Box(root,"Rock_West_0",new UnityEngine.Vector3(-328.1f,2,90),new UnityEngine.Vector3(3.8f,4,20));
            M1TestSceneBuilder.Box(root,"Rock_West_1",new UnityEngine.Vector3(-328.1f,3,120),new UnityEngine.Vector3(3.8f,6,20));
            M1TestSceneBuilder.Box(root,"Rock_West_2",new UnityEngine.Vector3(-328.1f,2.5f,155),new UnityEngine.Vector3(3.8f,5,20));
            M1TestSceneBuilder.Box(root,"Rock_West_3",new UnityEngine.Vector3(-328.1f,4,185),new UnityEngine.Vector3(3.8f,8,20));
            M1TestSceneBuilder.Box(root,"Rock_East_0",new UnityEngine.Vector3(-315.9f,2.5f,102),new UnityEngine.Vector3(3.8f,5,20));
            M1TestSceneBuilder.Box(root,"Rock_East_1",new UnityEngine.Vector3(-315.9f,3.5f,138),new UnityEngine.Vector3(3.8f,7,20));
            M1TestSceneBuilder.Box(root,"Rock_East_2",new UnityEngine.Vector3(-315.9f,3,170),new UnityEngine.Vector3(3.8f,6,20));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-325.8f,1.7f,100),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-325.8f,1.7f,150),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,MountainRoadScenePath))throw new InvalidOperationException("Could not save "+MountainRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>Regenerates only the scenes of the mountains and the old town (ADR-652).</summary>
        [UnityEditor.MenuItem("PastFuture/Scenes/Generate Mountain and Old Town Scenes")]
        public static void BuildMountainAndOldTownScenes(){BuildOldTown();BuildMountain();}

        /// <summary>The mountains (07) (ADR-646) with the lodge and a room of the shut facility (ADR-652). Greybox; boxes match OuterCityContent and MountainCluesContent.</summary>
        private static void BuildMountain()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("MountainEnvironment").transform;
            // The grounds (x -345..-265, z 200..252), open to the road at x -326..-318; both buildings stand on the north edge.
            M1TestSceneBuilder.Box(root,"Grounds_Floor",new UnityEngine.Vector3(-305,-0.1f,226),new UnityEngine.Vector3(80,0.2f,52));
            M1TestSceneBuilder.Box(root,"Grounds_South_West",new UnityEngine.Vector3(-335.6f,1.4f,200.1f),new UnityEngine.Vector3(19.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Grounds_South_East",new UnityEngine.Vector3(-291.4f,1.4f,200.1f),new UnityEngine.Vector3(53.2f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Grounds_West",new UnityEngine.Vector3(-345.1f,1.4f,226.2f),new UnityEngine.Vector3(0.2f,2.8f,52));
            M1TestSceneBuilder.Box(root,"Grounds_East",new UnityEngine.Vector3(-264.9f,1.4f,226.2f),new UnityEngine.Vector3(0.2f,2.8f,52));
            M1TestSceneBuilder.Box(root,"Grounds_North_West",new UnityEngine.Vector3(-343.5f,1.4f,252.1f),new UnityEngine.Vector3(3,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Grounds_North_Middle",new UnityEngine.Vector3(-316,1.4f,252.1f),new UnityEngine.Vector3(24,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Grounds_North_East",new UnityEngine.Vector3(-279.5f,1.4f,252.1f),new UnityEngine.Vector3(29,2.8f,0.2f));
            // The lodge: x -304..-294, z 252..260, with an open 2 m entrance (ADR-652).
            M1TestSceneBuilder.Box(root,"Lodge_Floor",new UnityEngine.Vector3(-299,-0.1f,256),new UnityEngine.Vector3(10,0.2f,8));
            M1TestSceneBuilder.Box(root,"Lodge_Front_West",new UnityEngine.Vector3(-302,1.4f,252.1f),new UnityEngine.Vector3(4,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lodge_Front_East",new UnityEngine.Vector3(-296,1.4f,252.1f),new UnityEngine.Vector3(4,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lodge_Lintel",new UnityEngine.Vector3(-299,2.55f,252.1f),new UnityEngine.Vector3(2,0.5f,0.2f));
            M1TestSceneBuilder.Box(root,"Lodge_West",new UnityEngine.Vector3(-303.9f,1.4f,256.1f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Lodge_East",new UnityEngine.Vector3(-294.1f,1.4f,256.1f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Lodge_Back",new UnityEngine.Vector3(-299,1.4f,259.9f),new UnityEngine.Vector3(9.6f,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lodge_Upper",new UnityEngine.Vector3(-299,3.65f,256),new UnityEngine.Vector3(10,1.7f,8));
            M1TestSceneBuilder.Box(root,"Lodge_Roof",new UnityEngine.Vector3(-299,4.9f,256.3f),new UnityEngine.Vector3(11.2f,0.8f,8.6f));
            M1TestSceneBuilder.Box(root,"Lodge_Desk",new UnityEngine.Vector3(-296.1f,0.375f,257.4f),new UnityEngine.Vector3(1,0.75f,2.4f));
            M1TestSceneBuilder.Box(root,"Lodge_Bed",new UnityEngine.Vector3(-302.9f,0.3f,258.4f),new UnityEngine.Vector3(1.8f,0.6f,2.4f));
            // The shut facility: the main door stays closed; the side entrance (x -331..-329) is broken open to one room, z 252..260 (ADR-652).
            M1TestSceneBuilder.Box(root,"Facility_Floor",new UnityEngine.Vector3(-335,-0.1f,256),new UnityEngine.Vector3(14,0.2f,8));
            M1TestSceneBuilder.Box(root,"Facility_Front_West",new UnityEngine.Vector3(-336.5f,1.4f,252.1f),new UnityEngine.Vector3(11,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Facility_Front_East",new UnityEngine.Vector3(-328.5f,1.4f,252.1f),new UnityEngine.Vector3(1,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Facility_Lintel",new UnityEngine.Vector3(-330,2.55f,252.1f),new UnityEngine.Vector3(2,0.5f,0.2f));
            M1TestSceneBuilder.Box(root,"Facility_West",new UnityEngine.Vector3(-341.9f,1.4f,256.1f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Facility_East",new UnityEngine.Vector3(-328.1f,1.4f,256.1f),new UnityEngine.Vector3(0.2f,2.8f,7.8f));
            M1TestSceneBuilder.Box(root,"Facility",new UnityEngine.Vector3(-335,3.5f,267),new UnityEngine.Vector3(14,7,14));
            M1TestSceneBuilder.Box(root,"Facility_Upper",new UnityEngine.Vector3(-335,4.9f,256),new UnityEngine.Vector3(14,4.2f,8));
            M1TestSceneBuilder.Box(root,"Facility_Door",new UnityEngine.Vector3(-335,1.05f,252),new UnityEngine.Vector3(1.6f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"Facility_Sign",new UnityEngine.Vector3(-335,2.55f,251.85f),new UnityEngine.Vector3(4,0.4f,0.3f));
            M1TestSceneBuilder.Box(root,"Facility_BrokenDoor",new UnityEngine.Vector3(-332.1f,1.05f,252.25f),new UnityEngine.Vector3(2,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"Facility_Shelf",new UnityEngine.Vector3(-335,0.45f,259.6f),new UnityEngine.Vector3(4,0.9f,0.8f));
            M1TestSceneBuilder.Box(root,"Facility_Bed_0",new UnityEngine.Vector3(-340.8f,0.3f,254),new UnityEngine.Vector3(1.8f,0.6f,0.9f));
            M1TestSceneBuilder.Box(root,"Facility_Bed_1",new UnityEngine.Vector3(-340.8f,0.3f,257),new UnityEngine.Vector3(1.8f,0.6f,0.9f));
            // Slopes behind the grounds, trunks off the walks.
            M1TestSceneBuilder.Box(root,"Slope_0",new UnityEngine.Vector3(-315.5f,3,271),new UnityEngine.Vector3(21,6,18));
            M1TestSceneBuilder.Box(root,"Slope_1",new UnityEngine.Vector3(-277,4,273.5f),new UnityEngine.Vector3(30,8,23));
            M1TestSceneBuilder.Box(root,"Slope_2",new UnityEngine.Vector3(-305,7,291.5f),new UnityEngine.Vector3(86,14,13));
            M1TestSceneBuilder.Box(root,"Tree_0",new UnityEngine.Vector3(-310,3,215),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_1",new UnityEngine.Vector3(-290,3,210),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_2",new UnityEngine.Vector3(-340,3,235),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_3",new UnityEngine.Vector3(-270,3,245),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_4",new UnityEngine.Vector3(-274,3,216),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_5",new UnityEngine.Vector3(-284,3,212),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_6",new UnityEngine.Vector3(-318,3,240),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_7",new UnityEngine.Vector3(-341,3,206),new UnityEngine.Vector3(0.5f,6,0.5f));
            M1TestSceneBuilder.Box(root,"Tree_8",new UnityEngine.Vector3(-268,3,206),new UnityEngine.Vector3(0.5f,6,0.5f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,MountainScenePath))throw new InvalidOperationException("Could not save "+MountainScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The road from the old town to the outskirts (ADR-646). Greybox; boxes match OuterCityContent.</summary>
        private static void BuildOutskirtsRoad()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("OutskirtsRoadEnvironment").transform;
            // 6 m wide, x -670..-530, z -131..-125.
            M1TestSceneBuilder.Box(root,"Road_Floor",new UnityEngine.Vector3(-600,-0.1f,-128),new UnityEngine.Vector3(140,0.2f,6));
            M1TestSceneBuilder.Box(root,"Road_South",new UnityEngine.Vector3(-600,1.4f,-131.1f),new UnityEngine.Vector3(140,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Road_North",new UnityEngine.Vector3(-600,1.4f,-124.9f),new UnityEngine.Vector3(140,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-560,1.7f,-130.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-600,1.7f,-130.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_2",new UnityEngine.Vector3(-640,1.7f,-130.92f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,OutskirtsRoadScenePath))throw new InvalidOperationException("Could not save "+OutskirtsRoadScenePath+".");
            UnityEditor.AssetDatabase.SaveAssets();
        }

        /// <summary>The outskirts (09) with a closed house and the closed station (ADR-646). Greybox; boxes match OuterCityContent.</summary>
        private static void BuildOutskirts()
        {
            var scene=UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
            var root=new UnityEngine.GameObject("OutskirtsEnvironment").transform;
            // The street (x -732..-670, z -134..-122), open to the road at z -131..-125.
            M1TestSceneBuilder.Box(root,"Street_Floor",new UnityEngine.Vector3(-701,-0.1f,-128),new UnityEngine.Vector3(62,0.2f,12));
            M1TestSceneBuilder.Box(root,"Street_East_South",new UnityEngine.Vector3(-669.9f,1.4f,-132.6f),new UnityEngine.Vector3(0.2f,2.8f,3.2f));
            M1TestSceneBuilder.Box(root,"Street_East_North",new UnityEngine.Vector3(-669.9f,1.4f,-123.4f),new UnityEngine.Vector3(0.2f,2.8f,3.2f));
            M1TestSceneBuilder.Box(root,"Street_West",new UnityEngine.Vector3(-732.1f,1.4f,-128),new UnityEngine.Vector3(0.2f,2.8f,12.4f));
            M1TestSceneBuilder.Box(root,"Street_South_West",new UnityEngine.Vector3(-731,1.4f,-134.1f),new UnityEngine.Vector3(2,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_South_East",new UnityEngine.Vector3(-686,1.4f,-134.1f),new UnityEngine.Vector3(32,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_North_West",new UnityEngine.Vector3(-713,1.4f,-121.9f),new UnityEngine.Vector3(38,2.8f,0.2f));
            M1TestSceneBuilder.Box(root,"Street_North_East",new UnityEngine.Vector3(-677,1.4f,-121.9f),new UnityEngine.Vector3(14,2.8f,0.2f));
            // A closed house and the closed railway station.
            M1TestSceneBuilder.Box(root,"Home_1",new UnityEngine.Vector3(-689,2.8f,-118),new UnityEngine.Vector3(10,5.6f,8));
            M1TestSceneBuilder.Box(root,"Home_1_Door",new UnityEngine.Vector3(-689,1.05f,-122),new UnityEngine.Vector3(1.2f,2.1f,0.06f));
            M1TestSceneBuilder.Box(root,"Station",new UnityEngine.Vector3(-716,3.5f,-140),new UnityEngine.Vector3(28,7,12));
            M1TestSceneBuilder.Box(root,"Station_Door",new UnityEngine.Vector3(-716,1.2f,-134),new UnityEngine.Vector3(3,2.4f,0.06f));
            M1TestSceneBuilder.Box(root,"Station_Sign",new UnityEngine.Vector3(-716,2.9f,-133.85f),new UnityEngine.Vector3(10,0.6f,0.3f));
            M1TestSceneBuilder.Box(root,"Station_Rail",new UnityEngine.Vector3(-705,0,-148),new UnityEngine.Vector3(68,0.2f,2));
            M1TestSceneBuilder.Box(root,"Lamp_0",new UnityEngine.Vector3(-680,1.7f,-122.2f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            M1TestSceneBuilder.Box(root,"Lamp_1",new UnityEngine.Vector3(-725,1.7f,-122.2f),new UnityEngine.Vector3(0.12f,3.4f,0.12f));
            root.gameObject.SetActive(false);
            if(!UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene,OutskirtsScenePath))throw new InvalidOperationException("Could not save "+OutskirtsScenePath+".");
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
