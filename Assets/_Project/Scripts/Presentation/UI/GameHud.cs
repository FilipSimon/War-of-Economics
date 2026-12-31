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
    /// Clean medieval-themed HUD displaying live resource stockpiles, simulation speed controls,
    /// and a bottom construction toolbar with pointer-over-UI hit detection.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        private SimulationClock _clock;
        private WorldGrid _world;
        private WorldGridView _gridView;
        private EconomySystem _economy;
        private RoadNetwork _roadNetwork;
        private BuildingPlacementController _placement;

        private Rect _topBarRect;
        private Rect _bottomBarRect;

        private Texture2D _panelBgTex;
        private Texture2D _buttonBgTex;
        private Texture2D _buttonActiveTex;
        private GUIStyle _panelStyle;
        private GUIStyle _labelStyle;
        private GUIStyle _statusStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _activeButtonStyle;
        private bool _stylesReady;

        public void Initialize(
            SimulationClock clock,
            WorldGrid world,
            WorldGridView gridView,
            EconomySystem economy,
            RoadNetwork roadNetwork,
            BuildingPlacementController placement)
        {
            _clock = clock;
            _world = world;
            _gridView = gridView;
            _economy = economy;
            _roadNetwork = roadNetwork;
            _placement = placement;
        }

        public bool IsPointerOverUi(Vector2 mouseScreenPos)
        {
            // Convert Unity InputSystem screen coords (bottom-left origin) to OnGUI coords (top-left origin).
            Vector2 guiPos = new Vector2(mouseScreenPos.x, Screen.height - mouseScreenPos.y);
            return _topBarRect.Contains(guiPos) || _bottomBarRect.Contains(guiPos);
        }

        private void OnGUI()
        {
            if (_economy == null || _clock == null || _placement == null) return;
            EnsureStyles();

            DrawTopResourceBar();
            DrawStatusBanner();
            DrawBottomBuildToolbar();
        }

        private void DrawTopResourceBar()
        {
            float barW = Mathf.Min(Screen.width - 24f, 920f);
            _topBarRect = new Rect((Screen.width - barW) * 0.5f, 12f, barW, 46f);
            GUI.Box(_topBarRect, GUIContent.none, _panelStyle);

            int timber = _economy.GetStock(ResourceIds.Timber);
            int planks = _economy.GetStock(ResourceIds.Planks);
            int stone = _economy.GetStock(ResourceIds.Stone);

            string resources =
                $"  Klady: {timber}   |   Prkna: {planks}   |   Kamen: {stone}   |   Budovy: {_economy.Buildings.Count}   |   Cesty: {_roadNetwork.RoadCellCount}";
            GUI.Label(new Rect(_topBarRect.x + 12f, _topBarRect.y + 11f, barW - 310f, 26f), resources, _labelStyle);

            // Speed & Grid buttons on the right side of the top bar.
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
            float w = Mathf.Min(Screen.width - 40f, 700f);
            Rect r = new Rect((Screen.width - w) * 0.5f, Screen.height - 134f, w, 28f);
            GUI.Box(r, message, _statusStyle);
        }

        private void DrawBottomBuildToolbar()
        {
            float barW = Mathf.Min(Screen.width - 24f, 840f);
            float barH = 82f;
            float bottomMargin = 18f;
            _bottomBarRect = new Rect((Screen.width - barW) * 0.5f, Screen.height - barH - bottomMargin, barW, barH);
            GUI.Box(_bottomBarRect, GUIContent.none, _panelStyle);

            float pad = 10f;
            float btnW = (barW - pad * 6f) / 5f;
            float btnH = 62f;
            float bx = _bottomBarRect.x + pad;
            float by = _bottomBarRect.y + 10f;

            // Button 1: Dirt Road
            bool roadSelected = _placement.ActiveMode == BuildToolMode.DirtRoad;
            if (GUI.Button(new Rect(bx, by, btnW, btnH), "[1] Polni cesta\nZdarma", roadSelected ? _activeButtonStyle : _buttonStyle))
            {
                _placement.SelectRoadTool();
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
            if (GUI.Button(new Rect(bx, by, btnW, btnH), "[Esc] Zrusit\nVyber / Kamera", inspectSelected ? _activeButtonStyle : _buttonStyle))
            {
                _placement.SelectNone();
            }
        }

        private string BuildContextMessage()
        {
            if (_placement.ActiveMode == BuildToolMode.Building && _placement.ActiveBlueprint != null)
            {
                BuildingBlueprint bp = _placement.ActiveBlueprint;
                if (!_placement.HoveredCoord.HasValue)
                {
                    return $"Stavba: {bp.DisplayName} ({bp.FootprintWidth}x{bp.FootprintHeight}) - najed mysi na mapu";
                }

                switch (_placement.LastValidation)
                {
                    case PlacementValidationResult.Valid:
                        return $"Levy klik: postavit {bp.DisplayName} na {_placement.HoveredCoord.Value} | Pravy klik / Esc: zrusit";
                    case PlacementValidationResult.InsufficientResources:
                        return $"Nelze postavit {bp.DisplayName}: nedostatek surovin ({FormatCost(bp)})";
                    case PlacementValidationResult.SlopeTooSteep:
                        return $"Nelze postavit {bp.DisplayName}: prilis strmy teren";
                    case PlacementValidationResult.BlockedByTerrainOrObject:
                        return $"Nelze postavit {bp.DisplayName}: misto je obsazene (les, skala, voda nebo budova)";
                    default:
                        return $"Nelze postavit {bp.DisplayName} na toto misto";
                }
            }

            if (_placement.ActiveMode == BuildToolMode.DirtRoad)
            {
                return "Rezim cesty: drz levy klik pro kresleni polni cesty | Pravy klik / Esc: konec";
            }

            if (_placement.HoveredCoord.HasValue && _world.TryGetCell(_placement.HoveredCoord.Value, out GridCell cell))
            {
                return $"Policko {cell.Coord} | Teren: {cell.Terrain} | Zdroj: {cell.ResourceNode} ({cell.ResourceAmount}) | WASD pohyb, Q/E nebo pravy klik rotace";
            }

            return "Vyber budovu dole [1-4] | Kamera: WASD pohyb, Q/E nebo pravy klik rotace, kolecko zoom";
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
