using System.Text;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.Buildings;
using TheWarOfLogistic.Presentation.World;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.UI
{
    /// <summary>
    /// Clean medieval-themed HUD displaying live stockpiles, flags, carriers, simulation speed,
    /// and a Settlers 2-style Flag/Road + Building toolbar with pointer-over-UI hit detection.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        private SimulationClock _clock;
        private WorldGrid _world;
        private WorldGridView _gridView;
        private EconomySystem _economy;
        private RoadNetwork _roadNetwork;
        private BuildingPlacementController _placement;
        private UnityEngine.Camera _camera;
        private bool _showBuildingLabels = true;

        private Rect _topBarRect;
        private Rect _bottomBarRect;

        private Texture2D _panelBgTex;
        private Texture2D _buttonBgTex;
        private Texture2D _buttonActiveTex;
        private Texture2D _badgeBgTex;
        private GUIStyle _panelStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _activeButtonStyle;
        private GUIStyle _badgeStyle;
        private bool _stylesReady;

        public void Initialize(
            SimulationClock clock,
            WorldGrid world,
            WorldGridView gridView,
            EconomySystem economy,
            RoadNetwork roadNetwork,
            BuildingPlacementController placement,
            UnityEngine.Camera cam)
        {
            _clock = clock;
            _world = world;
            _gridView = gridView;
            _economy = economy;
            _roadNetwork = roadNetwork;
            _placement = placement;
            _camera = cam;
        }

        public bool IsPointerOverUi(Vector2 mouseScreenPos)
        {
            Vector2 guiPos = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
            return _topBarRect.Contains(guiPos) || _bottomBarRect.Contains(guiPos);
        }

        private void OnGUI()
        {
            if (_economy == null || _clock == null || _placement == null) return;
            EnsureStyles();

            if (_showBuildingLabels)
            {
                DrawFloatingBuildingBadges();
            }

            DrawTopResourceBar();
            DrawStatusBanner();
            DrawBottomBuildToolbar();
        }

        private void DrawFloatingBuildingBadges()
        {
            if (_camera == null || _economy == null) return;

            var buildings = _economy.Buildings;
            for (int i = 0; i < buildings.Count; i++)
            {
                BuildingInstance b = buildings[i];
                float wx = (b.OriginCoord.X + b.Blueprint.FootprintWidth * 0.5f) * _world.CellSize;
                float wz = (b.OriginCoord.Z + b.Blueprint.FootprintHeight * 0.5f) * _world.CellSize;
                float wy = _gridView.SampleWorldElevation(wx, wz) + (b.Blueprint.Role == BuildingRole.Headquarters ? 5.6f : 3.9f);

                Vector3 screen = _camera.WorldToScreenPoint(new Vector3(wx, wy, wz));
                if (screen.z <= 0f) continue;

                float guiX = screen.x;
                float guiY = Screen.height - screen.y;
                if (guiX < -80f || guiX > Screen.width + 80f || guiY < 60f || guiY > Screen.height - 140f) continue;

                string statusLine;
                string colorHex;
                if (b.Blueprint.Role == BuildingRole.Headquarters)
                {
                    statusLine = "";
                    colorHex = "#F5D782";
                }
                else if (b.State == BuildingState.UnderConstruction)
                {
                    bool connected = _economy.Headquarters != null &&
                                     _roadNetwork.AreFlagsConnected(_economy.Headquarters.EntranceFlagId, b.EntranceFlagId);
                    if (!connected)
                    {
                        statusLine = "\nBez cesty";
                        colorHex = "#FF7B6B";
                    }
                    else
                    {
                        int pct = Mathf.RoundToInt(b.ConstructionProgress * 100f);
                        statusLine = $"\nStavba {pct} %";
                        colorHex = "#F4C462";
                    }
                }
                else if (b.State == BuildingState.WaitingForResources)
                {
                    statusLine = "\nCeka";
                    colorHex = "#E8B95B";
                }
                else
                {
                    statusLine = "\n100 %";
                    colorHex = "#8EE66B";
                }

                string text = $"<color=#FFFFFF><b>{b.Blueprint.DisplayName}</b></color><color={colorHex}>{statusLine}</color>";
                float badgeW = 96f;
                float badgeH = string.IsNullOrEmpty(statusLine) ? 22f : 34f;
                Rect r = new Rect(guiX - badgeW * 0.5f, guiY - badgeH * 0.5f, badgeW, badgeH);
                GUI.Box(r, text, _badgeStyle);
            }
        }

        private void DrawTopResourceBar()
        {
            float barW = Mathf.Min(Screen.width - 24f, 960f);
            _topBarRect = new Rect((Screen.width - barW) * 0.5f, 12f, barW, 46f);
            GUI.Box(_topBarRect, GUIContent.none, _panelStyle);

            int timber = _economy.GetStock(ResourceIds.Timber);
            int planks = _economy.GetStock(ResourceIds.Planks);
            int stone = _economy.GetStock(ResourceIds.Stone);

            string resources =
                $"  Klady: {timber}  |  Prkna: {planks}  |  Kamen: {stone}  |  Budovy: {_economy.Buildings.Count}  |  Vlajky: {_roadNetwork.FlagCount}  |  Nosici: {_roadNetwork.CarrierCount}";
            GUI.Label(new Rect(_topBarRect.x + 12f, _topBarRect.y + 11f, barW - 306f, 26f), resources, _labelStyle);

            float rx = _topBarRect.xMax - 292f;
            float ry = _topBarRect.y + 8f;

            if (GUI.Button(new Rect(rx, ry, 62f, 30f), _clock.IsPaused ? "Pauza" : "||", _clock.IsPaused ? _activeButtonStyle : _buttonStyle))
            {
                _clock.IsPaused = !_clock.IsPaused;
            }
            if (GUI.Button(new Rect(rx + 66f, ry, 42f, 30f), "1x", (!_clock.IsPaused && Mathf.Approximately(_clock.SpeedMultiplier, 1f)) ? _activeButtonStyle : _buttonStyle))
            {
                _clock.IsPaused = false;
                _clock.SetSpeed(1f);
            }
            if (GUI.Button(new Rect(rx + 112f, ry, 42f, 30f), "2x", (!_clock.IsPaused && Mathf.Approximately(_clock.SpeedMultiplier, 2f)) ? _activeButtonStyle : _buttonStyle))
            {
                _clock.IsPaused = false;
                _clock.SetSpeed(2f);
            }
            if (GUI.Button(new Rect(rx + 158f, ry, 42f, 30f), "4x", (!_clock.IsPaused && Mathf.Approximately(_clock.SpeedMultiplier, 4f)) ? _activeButtonStyle : _buttonStyle))
            {
                _clock.IsPaused = false;
                _clock.SetSpeed(4f);
            }
            if (GUI.Button(new Rect(rx + 206f, ry, 76f, 30f), "Mrizka [G]", _gridView.IsGridOverlayVisible ? _activeButtonStyle : _buttonStyle))
            {
                _placement.ToggleManualGridOverlay();
            }
        }

        private void DrawStatusBanner()
        {
            string message = BuildContextMessage();
            float w = Mathf.Min(Screen.width - 40f, 820f);
            Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height - 134f, w, 28f);
            GUI.Box(r, message, _statusStyle);
        }

        private void DrawBottomBuildToolbar()
        {
            float barW = Mathf.Min(Screen.width - 24f, 860f);
            float barH = 82f;
            float bottomMargin = 18f;
            _bottomBarRect = new Rect((Screen.width - barW) * 0.5f, Screen.height - barH - bottomMargin, barW, barH);
            GUI.Box(_bottomBarRect, GUIContent.none, _panelStyle);

            float pad = 10f;
            float btnW = (barW - pad * 6f) / 5f;
            float btnH = 62f;
            float bx = _bottomBarRect.x + pad;
            float by = _bottomBarRect.y + 10f;

            // Button 1: Settlers 2 Flag / Auto-Road
            bool roadSelected = _placement.ActiveMode == BuildToolMode.FlagOrRoad || _placement.ActiveMode == BuildToolMode.ConnectRoadFromFlag;
            if (GUI.Button(new Rect(bx, by, btnW, btnH), "[1] Vlajka / Cesta\nAuto-cesta A -> B", roadSelected ? _activeButtonStyle : _buttonStyle))
            {
                _placement.SelectFlagOrRoadTool();
            }
            bx += btnW + pad;

            // Buttons 2-4: Buildable structures
            var buildables = _economy.BuildableBlueprints;
            for (int i = 0; i < buildables.Count && i < 3; i++)
            {
                BuildingBlueprint bp = buildables[i];
                bool selected = _placement.ActiveMode == BuildToolMode.Building && _placement.ActiveBlueprint == bp;
                string label = $"[{i + 2}] {bp.DisplayName} ({bp.FootprintWidth}x{bp.FootprintHeight})\n{FormatCost(bp)}";
                if (GUI.Button(new Rect(bx, by, btnW, btnH), label, selected ? _activeButtonStyle : _buttonStyle))
                {
                    _placement.SelectBuilding(bp.BuildingId);
                }
                bx += btnW + pad;
            }

            // Button 5: Cancel / Inspect
            bool inspectSelected = _placement.ActiveMode == BuildToolMode.None;
            if (GUI.Button(new Rect(bx, by, btnW, btnH), "[Esc] Zrusit\nVyber / Vlajky", inspectSelected ? _activeButtonStyle : _buttonStyle))
            {
                _placement.SelectNone();
            }
        }

        private string BuildContextMessage()
        {
            if (_placement.ActiveMode == BuildToolMode.ConnectRoadFromFlag)
            {
                if (_placement.LastRoadPreviewValid)
                {
                    return $"Auto-cesta z vlajky #{_placement.SelectedStartFlagId}: klikni na druhou vlajku nebo volnou zem | Pravy klik / Esc: konec";
                }
                return $"Auto-cesta z vlajky #{_placement.SelectedStartFlagId}: sem cesta vest nemuze (voda, les, skala nebo budova) | Pravy klik / Esc: zrusit";
            }

            if (_placement.ActiveMode == BuildToolMode.FlagOrRoad)
            {
                return "Vlajka / Cesta: klikni na existujici vlajku pro natazeni cesty, nebo na volnou louku pro novou vlajku | Esc: konec";
            }

            if (_placement.ActiveMode == BuildToolMode.Building && _placement.ActiveBlueprint != null)
            {
                BuildingBlueprint bp = _placement.ActiveBlueprint;
                if (!_placement.HoveredCoord.HasValue)
                {
                    return $"Stavba: {bp.DisplayName} ({bp.FootprintWidth}x{bp.FootprintHeight}) - zluty sloupek ukazuje misto vlajky pred vchodem";
                }

                switch (_placement.LastValidation)
                {
                    case PlacementValidationResult.Valid:
                        return $"Levy klik: polozit {bp.DisplayName} (po polozeni hned spoj vlajku s Hradem) | Pravy klik / Esc: zrusit";
                    case PlacementValidationResult.EntranceFlagBlocked:
                        return $"Nelze postavit {bp.DisplayName}: pred vchodem neni misto pro vlajku";
                    case PlacementValidationResult.SlopeTooSteep:
                        return $"Nelze postavit {bp.DisplayName}: prilis strmy teren";
                    case PlacementValidationResult.BlockedByTerrainOrObject:
                        return $"Nelze postavit {bp.DisplayName}: misto je obsazene (les, skala, voda, cesta nebo budova)";
                    default:
                        return $"Nelze postavit {bp.DisplayName} na toto misto";
                }
            }

            int unconnected = _economy.CountUnconnectedBuildings();
            if (unconnected > 0)
            {
                return $"Tip: {unconnected} budova ceka na pripojeni! Klikni na vlajku budovy a pak na vlajku Hradu (nosic hned vyrazi se surovinami).";
            }

            if (_placement.HoveredCoord.HasValue)
            {
                FlagNode hoveredFlag = _roadNetwork.GetFlagAt(_placement.HoveredCoord.Value);
                if (hoveredFlag != null)
                {
                    return $"Vlajka #{hoveredFlag.FlagId} (ceka zbozi: {hoveredFlag.WaitingGoods.Count}/{FlagNode.MaxQueuedGoods}) - KLIKNI pro automaticke natazeni cesty!";
                }

                if (_world.TryGetCell(_placement.HoveredCoord.Value, out GridCell cell))
                {
                    return $"Policko {cell.Coord} | Teren: {cell.Terrain} | Zdroj: {cell.ResourceNode} | Klikni na libovolnou vlajku pro natazeni cesty";
                }
            }

            return "Klikni na libovolnou vlajku pro cestu A -> B | Budovy: [2] Drevorubec, [3] Pila, [4] Kamenik";
        }

        private static string FormatCost(BuildingBlueprint bp)
        {
            if (bp.ConstructionCosts == null || bp.ConstructionCosts.Length == 0) return "Zdarma";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < bp.ConstructionCosts.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(bp.ConstructionCosts[i].Amount);
                sb.Append(" ");
                sb.Append(ResourceIds.GetDisplayName(bp.ConstructionCosts[i].ResourceId));
            }
            return sb.ToString();
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            _panelBgTex = MakeSolidTexture(new Color(0.14f, 0.11f, 0.08f, 0.88f));
            _buttonBgTex = MakeSolidTexture(new Color(0.24f, 0.19f, 0.13f, 0.95f));
            _buttonActiveTex = MakeSolidTexture(new Color(0.56f, 0.37f, 0.16f, 0.98f));
            _badgeBgTex = MakeSolidTexture(new Color(0.08f, 0.09f, 0.07f, 0.78f));

            _badgeStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 11,
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(4, 4, 2, 2),
                normal = { background = _badgeBgTex, textColor = Color.white }
            };

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _panelBgTex }
            };

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.96f, 0.92f, 0.82f) }
            };

            _statusStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                normal = { background = _panelBgTex, textColor = new Color(0.96f, 0.90f, 0.76f) }
            };

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                padding = new RectOffset(4, 4, 4, 4),
                normal = { background = _buttonBgTex, textColor = new Color(0.95f, 0.91f, 0.82f) },
                hover = { background = _buttonActiveTex, textColor = Color.white },
                active = { background = _buttonActiveTex, textColor = Color.white }
            };

            _activeButtonStyle = new GUIStyle(_buttonStyle)
            {
                fontStyle = FontStyle.Bold,
                normal = { background = _buttonActiveTex, textColor = Color.white }
            };
        }

        private static Texture2D MakeSolidTexture(Color color)
        {
            Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }
    }
}
