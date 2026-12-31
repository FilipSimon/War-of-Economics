using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.World;
using TheWarOfLogistic.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.Buildings
{
    public enum BuildToolMode
    {
        None = 0,
        DirtRoad = 1,
        Building = 2
    }

    /// <summary>
    /// Handles interactive square-grid placement for roads and buildings with a live
    /// color-coded 3D footprint ghost preview and automatic grid visibility.
    /// </summary>
    public sealed class BuildingPlacementController : MonoBehaviour
    {
        private WorldGrid _grid;
        private WorldGridView _gridView;
        private EconomySystem _economy;
        private RoadNetwork _roadNetwork;
        private UnityEngine.Camera _camera;

        private GameObject _ghostRoot;
        private Renderer _ghostBoxRenderer;
        private Renderer _ghostFootprintRenderer;
        private Material _ghostMaterial;

        private bool _userManualGridToggle;

        public BuildToolMode ActiveMode { get; private set; } = BuildToolMode.None;
        public BuildingBlueprint ActiveBlueprint { get; private set; }
        public GridCoord? HoveredCoord { get; private set; }
        public PlacementValidationResult LastValidation { get; private set; } = PlacementValidationResult.Valid;

        public void Initialize(WorldGrid grid, WorldGridView gridView, EconomySystem economy, RoadNetwork roadNetwork, UnityEngine.Camera cam)
        {
            _grid = grid;
            _gridView = gridView;
            _economy = economy;
            _roadNetwork = roadNetwork;
            _camera = cam;

            BuildGhostPreviewObject();
        }

        public void SelectNone()
        {
            ActiveMode = BuildToolMode.None;
            ActiveBlueprint = null;
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            SyncGridOverlay();
        }

        public void SelectRoadTool()
        {
            ActiveMode = BuildToolMode.DirtRoad;
            ActiveBlueprint = null;
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            SyncGridOverlay();
        }

        public void SelectBuilding(string buildingId)
        {
            BuildingBlueprint bp = _economy?.GetBlueprint(buildingId);
            if (bp == null)
            {
                SelectNone();
                return;
            }

            ActiveMode = BuildToolMode.Building;
            ActiveBlueprint = bp;
            SyncGridOverlay();
        }

        public void ToggleManualGridOverlay()
        {
            _userManualGridToggle = !_userManualGridToggle;
            SyncGridOverlay();
        }

        public void TickInput(bool pointerOverUi)
        {
            HandleHotkeys();

            if (_camera == null || _gridView == null) return;
            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            // Right-click cancels active build tool (only on initial press, without interfering with camera drag when in None mode).
            if (ActiveMode != BuildToolMode.None && mouse.rightButton.wasPressedThisFrame)
            {
                SelectNone();
                return;
            }

            if (pointerOverUi)
            {
                HoveredCoord = null;
                _gridView.UpdateHoverCursor(null);
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                return;
            }

            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!_gridView.TryRaycastCell(ray, out GridCoord hovered))
            {
                HoveredCoord = null;
                _gridView.UpdateHoverCursor(null);
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                return;
            }

            HoveredCoord = hovered;

            if (ActiveMode == BuildToolMode.Building && ActiveBlueprint != null)
            {
                _gridView.UpdateHoverCursor(null);
                UpdateBuildingGhost(hovered, ActiveBlueprint);

                if (mouse.leftButton.wasPressedThisFrame)
                {
                    if (_economy.TryPlaceBuilding(ActiveBlueprint.BuildingId, hovered, prebuilt: false, out _))
                    {
                        // Keep tool selected if player can still afford another; otherwise return to inspect mode.
                        if (!_economy.CanAfford(ActiveBlueprint))
                        {
                            SelectNone();
                        }
                    }
                }
            }
            else if (ActiveMode == BuildToolMode.DirtRoad)
            {
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                _gridView.UpdateHoverCursor(hovered);

                if (mouse.leftButton.isPressed)
                {
                    _roadNetwork.TryBuildRoad(hovered, TerrainType.DirtRoad);
                }
            }
            else
            {
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                _gridView.UpdateHoverCursor(hovered);
            }
        }

        private void HandleHotkeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame) SelectNone();
            if (kb.gKey.wasPressedThisFrame) ToggleManualGridOverlay();
            if (kb.digit1Key.wasPressedThisFrame) SelectRoadTool();
            if (kb.digit2Key.wasPressedThisFrame) SelectBuilding("woodcutter");
            if (kb.digit3Key.wasPressedThisFrame) SelectBuilding("sawmill");
            if (kb.digit4Key.wasPressedThisFrame) SelectBuilding("stonecutter");
        }

        private void UpdateBuildingGhost(GridCoord origin, BuildingBlueprint bp)
        {
            if (_ghostRoot == null) return;
            _ghostRoot.SetActive(true);

            LastValidation = _economy.ValidatePlacement(bp, origin, checkCost: true);
            bool valid = LastValidation == PlacementValidationResult.Valid;

            float worldW = bp.FootprintWidth * _grid.CellSize;
            float worldD = bp.FootprintHeight * _grid.CellSize;

            float sumElev = 0f;
            int count = 0;
            for (int dz = 0; dz < bp.FootprintHeight; dz++)
            {
                for (int dx = 0; dx < bp.FootprintWidth; dx++)
                {
                    GridCoord c = new GridCoord(origin.X + dx, origin.Z + dz);
                    if (_grid.TryGetCell(c, out GridCell cell))
                    {
                        sumElev += cell.Elevation;
                        count++;
                    }
                }
            }

            float avgElev = count > 0 ? sumElev / count : 1f;
            float cx = (origin.X + bp.FootprintWidth * 0.5f) * _grid.CellSize;
            float cz = (origin.Z + bp.FootprintHeight * 0.5f) * _grid.CellSize;

            _ghostRoot.transform.position = new Vector3(cx, avgElev, cz);
            _ghostFootprintRenderer.transform.localScale = new Vector3(worldW * 0.96f, worldD * 0.96f, 1f);
            _ghostBoxRenderer.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            _ghostBoxRenderer.transform.localScale = new Vector3(worldW * 0.80f, 2.2f, worldD * 0.80f);

            Color ghostCol = valid
                ? new Color(0.24f, 0.86f, 0.36f, 0.42f)
                : new Color(0.92f, 0.24f, 0.20f, 0.45f);

            _ghostMaterial.color = ghostCol;
            if (_ghostMaterial.HasProperty("_BaseColor"))
            {
                _ghostMaterial.SetColor("_BaseColor", ghostCol);
            }
        }

        private void SyncGridOverlay()
        {
            if (_gridView == null) return;
            bool show = _userManualGridToggle || ActiveMode != BuildToolMode.None;
            _gridView.SetGridOverlayVisible(show);
        }

        private void BuildGhostPreviewObject()
        {
            _ghostRoot = new GameObject("BuildingPlacementGhost");
            _ghostRoot.transform.SetParent(transform, false);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");

            _ghostMaterial = new Material(unlit);
            if (_ghostMaterial.HasProperty("_Surface"))
            {
                _ghostMaterial.SetFloat("_Surface", 1f);
                _ghostMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _ghostMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _ghostMaterial.SetInt("_ZWrite", 0);
                _ghostMaterial.renderQueue = 3005;
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "FootprintQuad";
            quad.transform.SetParent(_ghostRoot.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Destroy(quad.GetComponent<Collider>());
            _ghostFootprintRenderer = quad.GetComponent<Renderer>();
            _ghostFootprintRenderer.sharedMaterial = _ghostMaterial;
            _ghostFootprintRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "VolumePreview";
            box.transform.SetParent(_ghostRoot.transform, false);
            Destroy(box.GetComponent<Collider>());
            _ghostBoxRenderer = box.GetComponent<Renderer>();
            _ghostBoxRenderer.sharedMaterial = _ghostMaterial;
            _ghostBoxRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _ghostRoot.SetActive(false);
        }
    }
}
