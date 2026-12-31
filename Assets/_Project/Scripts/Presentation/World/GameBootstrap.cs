using System.Collections.Generic;
using TheWarOfLogistic.Combat;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.Buildings;
using TheWarOfLogistic.Presentation.Camera;
using TheWarOfLogistic.Presentation.Logistics;
using TheWarOfLogistic.Presentation.UI;
using TheWarOfLogistic.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Composition root wiring pure C# simulation modules (Core, World, Logistics, Economy, Combat)
    /// to Unity Presentation (WorldGridView, BuildingViewManager, LogisticsViewManager,
    /// BuildingPlacementController, GameHud, RTS Camera).
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Header("World Generation")]
        [SerializeField] private int mapWidth = 96;
        [SerializeField] private int mapHeight = 96;
        [SerializeField] private float cellSize = 2f;
        [SerializeField] private int worldSeed = 1348;

        [Header("Simulation")]
        [SerializeField] private float ticksPerSecond = 10f;

        [Header("Optional Custom 3D Building Models (Drag FBX/GLB here)")]
        [SerializeField] private GameObject headquartersModelPrefab = null;
        [SerializeField] private GameObject woodcutterModelPrefab = null;
        [SerializeField] private GameObject sawmillModelPrefab = null;
        [SerializeField] private GameObject stonecutterModelPrefab = null;

        [Header("Optional Custom 3D Character Model (Mixamo FBX)")]
        [SerializeField] private GameObject carrierModelPrefab = null;

        private EventBus _eventBus;
        private SimulationClock _clock;
        private WorldGrid _worldGrid;
        private RoadNetwork _roadNetwork;
        private EconomySystem _economySystem;
        private CombatSystem _combatSystem;

        private WorldGridView _gridView;
        private BuildingViewManager _buildingViewManager;
        private LogisticsViewManager _logisticsViewManager;
        private BuildingPlacementController _placementController;
        private GameHud _hud;
        private UnityEngine.Camera _mainCamera;

        private void Awake()
        {
            InitializeGame();
        }

        private void InitializeGame()
        {
            // Clean up any stale runtime container (e.g. after Unity Editor hot-reload while in Play Mode).
            Transform existingRoot = transform.Find("RuntimeRoot");
            if (existingRoot != null)
            {
                Destroy(existingRoot.gameObject);
            }

            GameObject runtimeRoot = new GameObject("RuntimeRoot");
            runtimeRoot.transform.SetParent(transform, false);

            // 1. Pure C# simulation modules.
            _eventBus = new EventBus();
            _clock = new SimulationClock(ticksPerSecond > 0f ? ticksPerSecond : 10f);
            _worldGrid = new WorldGrid(mapWidth, mapHeight, cellSize, _eventBus);
            WorldGenerator.GenerateEuropeanForestValley(_worldGrid, worldSeed);

            _roadNetwork = new RoadNetwork(_worldGrid, _eventBus);
            _economySystem = new EconomySystem(_worldGrid, _roadNetwork, _eventBus);
            _combatSystem = new CombatSystem(_worldGrid, _eventBus);

            _clock.Register(_roadNetwork);
            _clock.Register(_economySystem);
            _clock.Register(_combatSystem);

            // 2. Unity World, Building & Logistics views (subscribed before starter HQ & Flag spawn).
            GameObject viewGo = new GameObject("WorldGridView");
            viewGo.transform.SetParent(runtimeRoot.transform, false);
            _gridView = viewGo.AddComponent<WorldGridView>();
            _gridView.Initialize(_worldGrid, _eventBus);

            GameObject buildingViewGo = new GameObject("BuildingViewManager");
            buildingViewGo.transform.SetParent(runtimeRoot.transform, false);
            _buildingViewManager = buildingViewGo.AddComponent<BuildingViewManager>();
            _buildingViewManager.Initialize(_worldGrid, _eventBus, BuildCustomModelMap());

            GameObject logisticsViewGo = new GameObject("LogisticsViewManager");
            logisticsViewGo.transform.SetParent(runtimeRoot.transform, false);
            _logisticsViewManager = logisticsViewGo.AddComponent<LogisticsViewManager>();
            _logisticsViewManager.Initialize(_worldGrid, _gridView, _roadNetwork, _eventBus, carrierModelPrefab);

            // 3. Spawn starter Headquarters (+ its automatic front entrance Flag) & initial stockpile.
            GridCoord hqOrigin = new GridCoord(mapWidth / 2 - 1, mapHeight / 2 - 2);
            _economySystem.InitializeStartingSettlement(hqOrigin);

            // 4. Configure Fixed 2.5D Isometric Camera with generous map-edge inset so void never appears.
            _mainCamera = UnityEngine.Camera.main;
            if (_mainCamera != null)
            {
                RtsCameraController rtsCam = _mainCamera.GetComponent<RtsCameraController>();
                if (rtsCam == null)
                {
                    rtsCam = _mainCamera.gameObject.AddComponent<RtsCameraController>();
                }

                float totalW = mapWidth * cellSize;
                float totalH = mapHeight * cellSize;
                float edgeMargin = 26f;
                rtsCam.ConfigureBounds(
                    new Vector2(edgeMargin, edgeMargin),
                    new Vector2(totalW - edgeMargin, totalH - edgeMargin),
                    new Vector3(totalW * 0.5f, 1.4f, totalH * 0.5f)
                );
            }

            // 5. Placement controller & HUD.
            GameObject placementGo = new GameObject("BuildingPlacementController");
            placementGo.transform.SetParent(runtimeRoot.transform, false);
            _placementController = placementGo.AddComponent<BuildingPlacementController>();
            _placementController.Initialize(_worldGrid, _gridView, _economySystem, _roadNetwork, _logisticsViewManager, _mainCamera);

            GameObject hudGo = new GameObject("GameHud");
            hudGo.transform.SetParent(runtimeRoot.transform, false);
            _hud = hudGo.AddComponent<GameHud>();
            _hud.Initialize(_clock, _worldGrid, _gridView, _economySystem, _roadNetwork, _placementController, _mainCamera);

            ConfigureAtmosphere();
        }

        private void Update()
        {
            if (_clock == null)
            {
                InitializeGame();
                if (_clock == null) return;
            }

            _clock.Advance(Time.deltaTime);

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame)
            {
                _clock.IsPaused = !_clock.IsPaused;
            }

            bool pointerOverUi = false;
            Mouse mouse = Mouse.current;
            if (mouse != null && _hud != null)
            {
                pointerOverUi = _hud.IsPointerOverUi(mouse.position.ReadValue());
            }

            _placementController?.TickInput(pointerOverUi);
        }

        private Dictionary<string, GameObject> BuildCustomModelMap()
        {
            return new Dictionary<string, GameObject>
            {
                { "headquarters", headquartersModelPrefab },
                { "woodcutter", woodcutterModelPrefab },
                { "sawmill", sawmillModelPrefab },
                { "stonecutter", stonecutterModelPrefab }
            };
        }

        private void ConfigureAtmosphere()
        {
            // Fresh crisp European daylight (matching vibrant emerald meadow & clear sunlit river).
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.76f, 0.85f, 0.90f);
            RenderSettings.fogStartDistance = 120f;
            RenderSettings.fogEndDistance = 290f;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.72f, 0.82f, 0.90f);
            RenderSettings.ambientEquatorColor = new Color(0.68f, 0.72f, 0.62f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.40f, 0.28f);

            Light[] lights = FindObjectsByType<Light>();
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i].type == LightType.Directional)
                {
                    lights[i].color = new Color(1.0f, 0.96f, 0.86f);
                    lights[i].intensity = 2.0f;
                    lights[i].transform.rotation = Quaternion.Euler(44f, -32f, 0f);
                    break;
                }
            }
        }
    }
}
