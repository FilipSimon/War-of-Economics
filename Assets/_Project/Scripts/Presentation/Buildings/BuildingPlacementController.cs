using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.Logistics;
using TheWarOfLogistic.Presentation.World;
using TheWarOfLogistic.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheWarOfLogistic.Presentation.Buildings
{
    public enum BuildToolMode
    {
        None = 0,
        FlagOrRoad = 1,
        ConnectRoadFromFlag = 2,
        Building = 3
    }

    /// <summary>
    /// Settlers 2-style interaction controller for 2.5D isometric mode:
    /// - Clicking ANY Flag starts auto-routed road building from that Flag to another Flag or open cell.
    /// - [1] places standalone junction Flags or connects Flags.
    /// - [2-4] previews the actual painted 2D building sprite + footprint highlight + entrance Flag!
    /// </summary>
    public sealed class BuildingPlacementController : MonoBehaviour
    {
        private WorldGrid _grid;
        private WorldGridView _gridView;
        private EconomySystem _economy;
        private RoadNetwork _roadNetwork;
        private LogisticsViewManager _logisticsView;
        private UnityEngine.Camera _camera;

        private GameObject _ghostRoot;
        private Renderer _ghostFootprintRenderer;
        private MeshRenderer _ghostSpriteRenderer;
        private Transform _ghostSpriteTransform;
        private GameObject _ghostFlagMarker;
        private Material _ghostFootprintMaterial;
        private Material _ghostSpriteMaterial;
        private string _ghostLoadedBuildingId;

        private bool _userManualGridToggle;

        public BuildToolMode ActiveMode { get; private set; } = BuildToolMode.None;
        public BuildingBlueprint ActiveBlueprint { get; private set; }
        public int SelectedStartFlagId { get; private set; } = -1;
        public GridCoord? HoveredCoord { get; private set; }
        public PlacementValidationResult LastValidation { get; private set; } = PlacementValidationResult.Valid;
        public bool LastRoadPreviewValid { get; private set; }

        public void Initialize(
            WorldGrid grid,
            WorldGridView gridView,
            EconomySystem economy,
            RoadNetwork roadNetwork,
            LogisticsViewManager logisticsView,
            UnityEngine.Camera cam)
        {
            _grid = grid;
            _gridView = gridView;
            _economy = economy;
            _roadNetwork = roadNetwork;
            _logisticsView = logisticsView;
            _camera = cam;

            BuildGhostPreviewObject();
        }

        public void SelectNone()
        {
            ActiveMode = BuildToolMode.None;
            ActiveBlueprint = null;
            SelectedStartFlagId = -1;
            HideAllPreviews();
            SyncGridOverlay();
        }

        public void SelectFlagOrRoadTool()
        {
            ActiveMode = BuildToolMode.FlagOrRoad;
            ActiveBlueprint = null;
            SelectedStartFlagId = -1;
            HideAllPreviews();
            SyncGridOverlay();
        }

        public void StartRoadFromFlag(int flagId)
        {
            if (_roadNetwork.GetFlag(flagId) == null)
            {
                SelectNone();
                return;
            }

            ActiveMode = BuildToolMode.ConnectRoadFromFlag;
            ActiveBlueprint = null;
            SelectedStartFlagId = flagId;
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            _logisticsView?.SetSelectedFlag(flagId);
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
            SelectedStartFlagId = -1;
            _logisticsView?.SetSelectedFlag(-1);
            _logisticsView?.ClearRoadPreview();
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
                _logisticsView?.ClearRoadPreview();
                return;
            }

            Ray ray = _camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!_gridView.TryRaycastCell(ray, out GridCoord hovered))
            {
                HoveredCoord = null;
                _gridView.UpdateHoverCursor(null);
                if (_ghostRoot != null) _ghostRoot.SetActive(false);
                _logisticsView?.ClearRoadPreview();
                return;
            }

            HoveredCoord = hovered;

            switch (ActiveMode)
            {
                case BuildToolMode.Building:
                    HandleBuildingMode(hovered, mouse);
                    break;

                case BuildToolMode.ConnectRoadFromFlag:
                    HandleConnectRoadMode(hovered, mouse);
                    break;

                case BuildToolMode.FlagOrRoad:
                    HandleFlagOrRoadMode(hovered, mouse);
                    break;

                default:
                    HandleInspectMode(hovered, mouse);
                    break;
            }
        }

        private void HandleInspectMode(GridCoord hovered, Mouse mouse)
        {
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            _logisticsView?.ClearRoadPreview();
            _gridView.UpdateHoverCursor(hovered);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                FlagNode clickedFlag = FindNearestFlag(hovered, maxManhattanRadius: 1);
                if (clickedFlag != null)
                {
                    StartRoadFromFlag(clickedFlag.FlagId);
                }
            }
        }

        private void HandleFlagOrRoadMode(GridCoord hovered, Mouse mouse)
        {
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            _logisticsView?.ClearRoadPreview();
            _gridView.UpdateHoverCursor(hovered);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                FlagNode existingFlag = FindNearestFlag(hovered, maxManhattanRadius: 1);
                if (existingFlag != null)
                {
                    StartRoadFromFlag(existingFlag.FlagId);
                    return;
                }

                FlagNode created = _roadNetwork.PlaceOrGetFlag(hovered, attachedBuildingId: -1);
                if (created != null)
                {
                    StartRoadFromFlag(created.FlagId);
                }
            }
        }

        private void HandleConnectRoadMode(GridCoord hovered, Mouse mouse)
        {
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            _gridView.UpdateHoverCursor(null);

            FlagNode snapFlag = FindNearestFlag(hovered, maxManhattanRadius: 1);
            GridCoord targetCoord = (snapFlag != null && snapFlag.FlagId != SelectedStartFlagId)
                ? snapFlag.Coord
                : hovered;

            List<GridCoord> previewPath = _roadNetwork.PreviewRoadPath(SelectedStartFlagId, targetCoord);
            LastRoadPreviewValid = previewPath != null && previewPath.Count >= 2;

            if (LastRoadPreviewValid)
            {
                _logisticsView?.ShowRoadPreview(previewPath, isValid: true);
            }
            else
            {
                _logisticsView?.ShowRoadPreview(new List<GridCoord> { targetCoord }, isValid: false);
            }

            if (mouse.leftButton.wasPressedThisFrame && LastRoadPreviewValid)
            {
                if (_roadNetwork.TryBuildAutoRoad(SelectedStartFlagId, targetCoord, out RoadSegment seg))
                {
                    bool endedAtExistingFlag = (snapFlag != null);
                    if (endedAtExistingFlag)
                    {
                        SelectNone();
                    }
                    else
                    {
                        StartRoadFromFlag(seg.FlagBId);
                    }
                }
            }
        }

        private void HandleBuildingMode(GridCoord hovered, Mouse mouse)
        {
            if (ActiveBlueprint == null)
            {
                SelectNone();
                return;
            }

            _gridView.UpdateHoverCursor(null);
            _logisticsView?.ClearRoadPreview();
            UpdateBuildingGhost(hovered, ActiveBlueprint);

            if (mouse.leftButton.wasPressedThisFrame)
            {
                if (_economy.TryPlaceBuilding(ActiveBlueprint.BuildingId, hovered, prebuilt: false, out BuildingInstance placed))
                {
                    if (placed != null && placed.EntranceFlagId >= 0)
                    {
                        StartRoadFromFlag(placed.EntranceFlagId);
                    }
                    else
                    {
                        SelectNone();
                    }
                }
            }
        }

        private FlagNode FindNearestFlag(GridCoord center, int maxManhattanRadius)
        {
            FlagNode exact = _roadNetwork.GetFlagAt(center);
            if (exact != null) return exact;

            if (maxManhattanRadius <= 0) return null;
            for (int d = 0; d < GridCoord.CardinalDirections.Length; d++)
            {
                FlagNode neighbor = _roadNetwork.GetFlagAt(center + GridCoord.CardinalDirections[d]);
                if (neighbor != null) return neighbor;
            }
            return null;
        }

        private void HandleHotkeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame) SelectNone();
            if (kb.gKey.wasPressedThisFrame) ToggleManualGridOverlay();
            if (kb.digit1Key.wasPressedThisFrame) SelectFlagOrRoadTool();
            if (kb.digit2Key.wasPressedThisFrame) SelectBuilding("woodcutter");
            if (kb.digit3Key.wasPressedThisFrame) SelectBuilding("sawmill");
            if (kb.digit4Key.wasPressedThisFrame) SelectBuilding("stonecutter");
        }

        private void UpdateBuildingGhost(GridCoord origin, BuildingBlueprint bp)
        {
            if (_ghostRoot == null) return;
            _ghostRoot.SetActive(true);

            // Swap ghost sprite texture when switching between Woodcutter / Sawmill / Stonecutter.
            if (_ghostLoadedBuildingId != bp.BuildingId)
            {
                _ghostLoadedBuildingId = bp.BuildingId;
                string spritePath = BuildingViewManager.GetBuildingSpritePath(bp.BuildingId);
                _ghostSpriteMaterial = IsometricSpriteUtility.CreateTransparentGhostMaterial(spritePath);
                _ghostSpriteRenderer.sharedMaterial = _ghostSpriteMaterial;

                Texture2D tex = IsometricSpriteUtility.LoadTexture(spritePath);
                float aspect = (tex != null && tex.width > 0) ? (tex.height / (float)tex.width) : 1f;
                float projectedW = (bp.FootprintWidth + bp.FootprintHeight) * _grid.CellSize * 0.74f;
                _ghostSpriteTransform.localScale = new Vector3(projectedW, projectedW * aspect, 1f);
            }

            LastValidation = _economy.ValidatePlacement(bp, origin, checkCost: false);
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

            GridCoord flagCoord = BuildingInstance.GetEntranceFlagCoord(origin, bp);
            _grid.GridToWorldCenter(flagCoord, out float fx, out float fz);
            float fElev = _grid.TryGetCell(flagCoord, out GridCell fCell) ? fCell.Elevation : avgElev;
            _ghostFlagMarker.transform.position = new Vector3(fx, fElev, fz);

            Color footCol = valid
                ? new Color(0.24f, 0.86f, 0.36f, 0.42f)
                : new Color(0.92f, 0.24f, 0.20f, 0.45f);
            _ghostFootprintMaterial.color = footCol;
            if (_ghostFootprintMaterial.HasProperty("_BaseColor"))
            {
                _ghostFootprintMaterial.SetColor("_BaseColor", footCol);
            }

            if (_ghostSpriteMaterial != null)
            {
                Color spriteTint = valid
                    ? new Color(0.75f, 1.0f, 0.78f, 0.76f)
                    : new Color(1.0f, 0.45f, 0.42f, 0.72f);
                _ghostSpriteMaterial.color = spriteTint;
                if (_ghostSpriteMaterial.HasProperty("_BaseColor"))
                {
                    _ghostSpriteMaterial.SetColor("_BaseColor", spriteTint);
                }
            }
        }

        private void HideAllPreviews()
        {
            if (_ghostRoot != null) _ghostRoot.SetActive(false);
            _logisticsView?.SetSelectedFlag(-1);
            _logisticsView?.ClearRoadPreview();
        }

        private void SyncGridOverlay()
        {
            if (_gridView == null) return;
            bool show = _userManualGridToggle || ActiveMode == BuildToolMode.Building;
            _gridView.SetGridOverlayVisible(show);
        }

        private void BuildGhostPreviewObject()
        {
            _ghostRoot = new GameObject("BuildingPlacementGhost");
            _ghostRoot.transform.SetParent(transform, false);

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");

            _ghostFootprintMaterial = new Material(unlit);
            if (_ghostFootprintMaterial.HasProperty("_Surface"))
            {
                _ghostFootprintMaterial.SetFloat("_Surface", 1f);
                _ghostFootprintMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                _ghostFootprintMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                _ghostFootprintMaterial.SetInt("_ZWrite", 0);
                _ghostFootprintMaterial.renderQueue = 3005;
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "FootprintQuad";
            quad.transform.SetParent(_ghostRoot.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Destroy(quad.GetComponent<Collider>());
            _ghostFootprintRenderer = quad.GetComponent<Renderer>();
            _ghostFootprintRenderer.sharedMaterial = _ghostFootprintMaterial;
            _ghostFootprintRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Live translucent 2.5D painted building sprite preview!
            GameObject spriteObj = new GameObject("PaintedBuildingGhostSprite");
            spriteObj.transform.SetParent(_ghostRoot.transform, false);
            spriteObj.transform.localRotation = IsometricSpriteUtility.IsometricSpriteRotation;
            MeshFilter mf = spriteObj.AddComponent<MeshFilter>();
            mf.sharedMesh = IsometricSpriteUtility.GetBuildingDiamondQuad();
            _ghostSpriteRenderer = spriteObj.AddComponent<MeshRenderer>();
            _ghostSpriteRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ghostSpriteTransform = spriteObj.transform;

            // Golden flag preview right in front of the entrance!
            _ghostFlagMarker = IsometricSpriteUtility.CreateSpriteCard(
                name: "EntranceFlagPreview",
                parent: _ghostRoot.transform,
                resourcesPath: "Sprites/Logistics/flag_selected",
                worldWidth: 1.95f,
                useBuildingDiamondAnchor: false,
                sharedMaterial: true,
                castShadows: false,
                out _
            );

            _ghostRoot.SetActive(false);
        }
    }
}
