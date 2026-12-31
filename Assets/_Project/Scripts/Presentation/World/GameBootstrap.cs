using TheWarOfLogistic.Combat;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.Camera;
using TheWarOfLogistic.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.World
{
    /// <summary>
    /// Composition root for Phase 0 playable test scene.
    /// Wires pure C# simulation modules (Core, World, Logistics, Economy, Combat)
    /// to Unity Presentation (WorldGridView, RtsCameraController, debug HUD).
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [Header("World Generation")]
        [SerializeField] private int mapWidth = 64;
        [SerializeField] private int mapHeight = 64;
        [SerializeField] private float cellSize = 2f;
        [SerializeField] private int worldSeed = 1348;

        [Header("Simulation")]
        [SerializeField] private float ticksPerSecond = 10f;

        private EventBus _eventBus;
        private SimulationClock _clock;
        private WorldGrid _worldGrid;
        private RoadNetwork _roadNetwork;
        private EconomySystem _economySystem;
        private CombatSystem _combatSystem;

        private WorldGridView _gridView;
        private UnityEngine.Camera _mainCamera;
        private GridCoord? _hoveredCoord;

        private void Awake()
        {
            // 1. Initialize pure C# simulation modules (no UnityEngine dependency inside them).
            _eventBus = new EventBus();
            _clock = new SimulationClock(ticksPerSecond);
            _worldGrid = new WorldGrid(mapWidth, mapHeight, cellSize, _eventBus);
            WorldGenerator.GenerateEuropeanForestValley(_worldGrid, worldSeed);

            _roadNetwork = new RoadNetwork(_worldGrid, _eventBus);
            _economySystem = new EconomySystem(_worldGrid, _roadNetwork, _eventBus);
            _combatSystem = new CombatSystem(_worldGrid, _eventBus);

            _clock.Register(_roadNetwork);
            _clock.Register(_economySystem);
            _clock.Register(_combatSystem);

            // 2. Build Unity View layer.
            GameObject viewGo = new GameObject("WorldGridView");
            _gridView = viewGo.AddComponent<WorldGridView>();
            _gridView.Initialize(_worldGrid, _eventBus);

            // 3. Configure Main Camera with RTS controller.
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
                rtsCam.ConfigureBounds(
                    new Vector2(4f, 4f),
                    new Vector2(totalW - 4f, totalH - 4f),
                    new Vector3(totalW * 0.5f, 1.4f, totalH * 0.5f)
                );
            }

            ConfigureAtmosphere();
        }

        private void Update()
        {
            _clock.Advance(Time.deltaTime);
            HandleDebugInputs();
            UpdateMouseHoverAndRoadTest();
        }

        private void HandleDebugInputs()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.gKey.wasPressedThisFrame && _gridView != null)
            {
                _gridView.SetGridOverlayVisible(!_gridView.IsGridOverlayVisible);
            }

            if (kb.spaceKey.wasPressedThisFrame)
            {
                _clock.IsPaused = !_clock.IsPaused;
            }
            if (kb.digit1Key.wasPressedThisFrame) { _clock.IsPaused = false; _clock.SetSpeed(1f); }
            if (kb.digit2Key.wasPressedThisFrame) { _clock.IsPaused = false; _clock.SetSpeed(2f); }
            if (kb.digit3Key.wasPressedThisFrame) { _clock.IsPaused = false; _clock.SetSpeed(4f); }
        }

        private void UpdateMouseHoverAndRoadTest()
        {
            if (_mainCamera == null || _gridView == null) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 screenPos = mouse.position.ReadValue();
            Ray ray = _mainCamera.ScreenPointToRay(screenPos);

            if (_gridView.TryRaycastCell(ray, out GridCoord coord))
            {
                _hoveredCoord = coord;
                _gridView.UpdateHoverCursor(coord);

                // Left-click paints a dirt road to immediately test square-grid interaction & logistics hooks.
                if (mouse.leftButton.isPressed)
                {
                    _roadNetwork.TryBuildRoad(coord, TerrainType.DirtRoad);
                }
            }
            else
            {
                _hoveredCoord = null;
                _gridView.UpdateHoverCursor(null);
            }
        }

        private void ConfigureAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.74f, 0.76f);
            RenderSettings.fogStartDistance = 65f;
            RenderSettings.fogEndDistance = 190f;
        }

        private void OnGUI()
        {
            GUIStyle boxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 13,
                padding = new RectOffset(10, 10, 8, 8)
            };

            string speedLabel = _clock.IsPaused ? "PAUSED" : $"{_clock.SpeedMultiplier:0}x";
            string cellInfo = "Mimo mapu";

            if (_hoveredCoord.HasValue && _worldGrid.TryGetCell(_hoveredCoord.Value, out GridCell cell))
            {
                cellInfo = $"Policko {cell.Coord} | Teren: {cell.Terrain} | Zdroj: {cell.ResourceNode} | Stavitelne: {(cell.IsBuildable ? "Ano" : "Ne")}";
            }

            string text =
                $"THE WAR OF LOGISTIC  (Faze 0 - Testovaci udoli)\n" +
                $"Simulace Tick: {_clock.CurrentTick} ({speedLabel})  |  Cesty: {_roadNetwork.RoadCellCount}\n" +
                $"{cellInfo}\n" +
                $"Ovladani: WASD/Sipky = pohyb | Q/E nebo Prave tlacitko = rotace | Kolecko = zoom\n" +
                $"Akce: Levy klik = kreslit polni cestu | G = zobrazit/skryt mrizku | Space / 1-3 = rychlost";

            GUI.Box(new Rect(14, 14, 620, 108), text, boxStyle);
        }
    }
}
