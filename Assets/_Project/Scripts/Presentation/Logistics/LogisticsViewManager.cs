using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.Presentation.World;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.Logistics
{
    /// <summary>
    /// Renders Settlers 2-style Flags, waiting cargo items, live A* auto-road preview,
    /// and animated Carriers using crisp 2.5D isometric painted sprites.
    /// </summary>
    public sealed class LogisticsViewManager : MonoBehaviour
    {
        private sealed class FlagVisual
        {
            public FlagNode Flag;
            public GameObject Root;
            public MeshRenderer SpriteRenderer;
            public Transform GoodsRoot;
            public int LastRenderedGoodCount = -1;
            public string LastGoodsSignature = "";
        }

        private sealed class CarrierVisual
        {
            public CarrierAgent Agent;
            public RoadSegment Segment;
            public GameObject Root;
            public Transform SpriteTransform;
            public Transform CarryAnchor;
            public GameObject CurrentCarryProp;
            public string CurrentCarryResourceId;
            public float BaseWidth;
        }

        private WorldGrid _grid;
        private RoadNetwork _roadNetwork;
        private EventBus _eventBus;

        private readonly Dictionary<int, FlagVisual> _flagVisuals = new Dictionary<int, FlagVisual>();
        private readonly Dictionary<int, CarrierVisual> _carrierVisuals = new Dictionary<int, CarrierVisual>();
        private readonly List<GameObject> _roadPreviewPool = new List<GameObject>();
        private Transform _previewRoot;

        private int _selectedFlagId = -1;

        private Material _flagNormalMat;
        private Material _flagSelectedMat;
        private Material _previewValidMat;
        private Material _previewInvalidMat;

        public void Initialize(WorldGrid grid, RoadNetwork roadNetwork, EventBus eventBus, GameObject customCarrierPrefab = null)
        {
            _grid = grid;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;

            _flagNormalMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_normal");
            _flagSelectedMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_selected");
            CreatePreviewMaterials();

            _previewRoot = new GameObject("AutoRoadPreviewPool").transform;
            _previewRoot.SetParent(transform, false);

            foreach (FlagNode flag in _roadNetwork.AllFlags)
            {
                SpawnFlagVisual(flag);
            }
            for (int i = 0; i < _roadNetwork.AllSegments.Count; i++)
            {
                RoadSegment seg = _roadNetwork.AllSegments[i];
                if (seg.Carrier != null)
                {
                    SpawnCarrierVisual(seg.Carrier, seg);
                }
            }

            _eventBus?.Subscribe<FlagPlacedEvent>(OnFlagPlaced);
            _eventBus?.Subscribe<CarrierSpawnedEvent>(OnCarrierSpawned);
        }

        private void OnDestroy()
        {
            _eventBus?.Unsubscribe<FlagPlacedEvent>(OnFlagPlaced);
            _eventBus?.Unsubscribe<CarrierSpawnedEvent>(OnCarrierSpawned);
        }

        public void SetSelectedFlag(int flagId)
        {
            _selectedFlagId = flagId;
            foreach (FlagVisual vis in _flagVisuals.Values)
            {
                bool selected = vis.Flag.FlagId == _selectedFlagId;
                if (vis.SpriteRenderer != null)
                {
                    vis.SpriteRenderer.sharedMaterial = selected ? _flagSelectedMat : _flagNormalMat;
                }
            }
        }

        public void ShowRoadPreview(List<GridCoord> path, bool isValid)
        {
            int count = (path != null) ? path.Count : 0;

            while (_roadPreviewPool.Count < count)
            {
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
                marker.name = "RoadPreviewTile";
                marker.transform.SetParent(_previewRoot, false);
                marker.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                marker.transform.localScale = new Vector3(_grid.CellSize * 0.58f, _grid.CellSize * 0.58f, 1f);
                Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marker.SetActive(false);
                _roadPreviewPool.Add(marker);
            }

            Material mat = isValid ? _previewValidMat : _previewInvalidMat;
            for (int i = 0; i < _roadPreviewPool.Count; i++)
            {
                GameObject marker = _roadPreviewPool[i];
                if (i < count)
                {
                    GridCoord c = path[i];
                    _grid.GridToWorldCenter(c, out float wx, out float wz);
                    float y = _grid.TryGetCell(c, out GridCell cell) ? cell.Elevation + 0.11f : 1.0f;
                    marker.transform.position = new Vector3(wx, y, wz);
                    marker.GetComponent<Renderer>().sharedMaterial = mat;
                    marker.SetActive(true);
                }
                else
                {
                    marker.SetActive(false);
                }
            }
        }

        public void ClearRoadPreview()
        {
            for (int i = 0; i < _roadPreviewPool.Count; i++)
            {
                _roadPreviewPool[i].SetActive(false);
            }
        }

        private void Update()
        {
            float time = Time.time;

            foreach (FlagVisual vis in _flagVisuals.Values)
            {
                UpdateFlagGoodsVisuals(vis);
            }

            foreach (CarrierVisual cv in _carrierVisuals.Values)
            {
                UpdateCarrierVisual(cv, time);
            }
        }

        private void OnFlagPlaced(FlagPlacedEvent evt)
        {
            SpawnFlagVisual(evt.Flag);
        }

        private void OnCarrierSpawned(CarrierSpawnedEvent evt)
        {
            SpawnCarrierVisual(evt.Carrier, evt.Segment);
        }

        private void SpawnFlagVisual(FlagNode flag)
        {
            if (flag == null || _flagVisuals.ContainsKey(flag.FlagId)) return;

            _grid.GridToWorldCenter(flag.Coord, out float wx, out float wz);
            float elev = _grid.TryGetCell(flag.Coord, out GridCell cell) ? cell.Elevation : 1f;

            GameObject root = new GameObject($"Flag_{flag.FlagId}");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(wx, elev, wz);

            GameObject card = IsometricSpriteUtility.CreateSpriteCard(
                name: "FlagSprite",
                parent: root.transform,
                resourcesPath: flag.FlagId == _selectedFlagId ? "Sprites/Logistics/flag_selected" : "Sprites/Logistics/flag_normal",
                worldWidth: 2.15f,
                useBuildingDiamondAnchor: false,
                sharedMaterial: true,
                castShadows: true,
                out _
            );

            GameObject goodsRoot = new GameObject("WaitingGoods");
            goodsRoot.transform.SetParent(root.transform, false);

            _flagVisuals[flag.FlagId] = new FlagVisual
            {
                Flag = flag,
                Root = root,
                SpriteRenderer = card.GetComponent<MeshRenderer>(),
                GoodsRoot = goodsRoot.transform
            };
        }

        private void SpawnCarrierVisual(CarrierAgent carrier, RoadSegment segment)
        {
            if (carrier == null || segment == null || _carrierVisuals.ContainsKey(carrier.CarrierId)) return;

            GameObject root = new GameObject($"Carrier_{carrier.CarrierId}");
            root.transform.SetParent(transform, false);

            float carrierWidth = 1.45f;
            GameObject spriteCard = IsometricSpriteUtility.CreateSpriteCard(
                name: "CarrierSprite",
                parent: root.transform,
                resourcesPath: "Sprites/Characters/carrier",
                worldWidth: carrierWidth,
                useBuildingDiamondAnchor: false,
                sharedMaterial: true,
                castShadows: true,
                out _
            );

            GameObject anchor = new GameObject("CarryAnchor");
            anchor.transform.SetParent(root.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 0.72f, -0.18f);

            CarrierVisual cv = new CarrierVisual
            {
                Agent = carrier,
                Segment = segment,
                Root = root,
                SpriteTransform = spriteCard.transform,
                CarryAnchor = anchor.transform,
                BaseWidth = carrierWidth
            };

            _carrierVisuals[carrier.CarrierId] = cv;
            UpdateCarrierVisual(cv, Time.time);
        }

        private void UpdateCarrierVisual(CarrierVisual cv, float time)
        {
            RoadSegment seg = cv.Segment;
            if (seg.PathCells == null || seg.PathCells.Count == 0) return;

            Vector3 pos = EvaluateSegmentWorldPos(seg, cv.Agent.ProgressAlongPath, out Vector3 forwardDir);
            cv.Root.transform.position = pos;

            bool isWalking = cv.Agent.State != CarrierState.IdleAtCenter;
            if (cv.SpriteTransform != null)
            {
                // Gentle walking bounce & subtle sway.
                float bobY = isWalking ? Mathf.Abs(Mathf.Sin(time * 9.5f + cv.Agent.CarrierId)) * 0.14f : 0f;
                cv.SpriteTransform.localPosition = new Vector3(0f, bobY, 0f);

                // Flip sprite left/right based on screen-space horizontal velocity.
                if (isWalking && forwardDir.sqrMagnitude > 0.0001f)
                {
                    float moveSign = cv.Agent.TargetProgress >= cv.Agent.ProgressAlongPath ? 1f : -1f;
                    Vector3 vel = forwardDir * moveSign;
                    // Screen-right axis for fixed 45-degree isometric camera is (0.707, 0, -0.707).
                    float screenRightDot = vel.x * 0.707f - vel.z * 0.707f;
                    Vector3 s = cv.SpriteTransform.localScale;
                    s.x = (screenRightDot < -0.02f) ? -cv.BaseWidth : cv.BaseWidth;
                    cv.SpriteTransform.localScale = s;
                }
            }

            // Sync carried cargo sprite in front of carrier.
            string desiredRes = cv.Agent.CarriedGood != null ? cv.Agent.CarriedGood.ResourceId : null;
            if (desiredRes != cv.CurrentCarryResourceId)
            {
                if (cv.CurrentCarryProp != null)
                {
                    Destroy(cv.CurrentCarryProp);
                    cv.CurrentCarryProp = null;
                }

                cv.CurrentCarryResourceId = desiredRes;
                if (!string.IsNullOrEmpty(desiredRes) && cv.CarryAnchor != null)
                {
                    cv.CurrentCarryProp = CreateCargoSprite(desiredRes, cv.CarryAnchor, 0.85f);
                }
            }
        }

        private void UpdateFlagGoodsVisuals(FlagVisual vis)
        {
            List<GoodItem> goods = vis.Flag.WaitingGoods;
            string sig = goods.Count == 0 ? "" : BuildGoodsSignature(goods);
            if (vis.LastRenderedGoodCount == goods.Count && vis.LastGoodsSignature == sig)
            {
                return;
            }

            vis.LastRenderedGoodCount = goods.Count;
            vis.LastGoodsSignature = sig;

            for (int i = vis.GoodsRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(vis.GoodsRoot.GetChild(i).gameObject);
            }

            for (int i = 0; i < goods.Count; i++)
            {
                float angle = (i / (float)Mathf.Max(1, goods.Count)) * Mathf.PI * 2f;
                float radius = 0.68f;
                Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, 0.04f, Mathf.Sin(angle) * radius);

                GameObject prop = CreateCargoSprite(goods[i].ResourceId, vis.GoodsRoot, 0.72f);
                prop.transform.localPosition = localPos;
            }
        }

        private Vector3 EvaluateSegmentWorldPos(RoadSegment seg, float t, out Vector3 tangent)
        {
            t = Mathf.Clamp01(t);
            int lastIdx = seg.PathCells.Count - 1;
            if (lastIdx <= 0)
            {
                tangent = Vector3.forward;
                return CellToWorldPos(seg.PathCells[0]);
            }

            float scaled = t * lastIdx;
            int idxA = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, lastIdx - 1);
            int idxB = idxA + 1;
            float frac = scaled - idxA;

            Vector3 pA = CellToWorldPos(seg.PathCells[idxA]);
            Vector3 pB = CellToWorldPos(seg.PathCells[idxB]);
            tangent = (pB - pA);
            return Vector3.Lerp(pA, pB, frac);
        }

        private Vector3 CellToWorldPos(GridCoord coord)
        {
            _grid.GridToWorldCenter(coord, out float wx, out float wz);
            float y = _grid.TryGetCell(coord, out GridCell cell) ? cell.Elevation : 1f;
            return new Vector3(wx, y, wz);
        }

        private static GameObject CreateCargoSprite(string resourceId, Transform parent, float width)
        {
            string path;
            switch (resourceId)
            {
                case ResourceIds.Timber: path = "Sprites/Logistics/cargo_timber"; break;
                case ResourceIds.Planks: path = "Sprites/Logistics/cargo_planks"; break;
                default:                 path = "Sprites/Logistics/cargo_stone"; break;
            }

            return IsometricSpriteUtility.CreateSpriteCard(
                name: $"Cargo_{resourceId}",
                parent: parent,
                resourcesPath: path,
                worldWidth: width,
                useBuildingDiamondAnchor: false,
                sharedMaterial: true,
                castShadows: false,
                out _
            );
        }

        private static string BuildGoodsSignature(List<GoodItem> goods)
        {
            char[] chars = new char[goods.Count];
            for (int i = 0; i < goods.Count; i++)
            {
                string r = goods[i].ResourceId;
                chars[i] = string.IsNullOrEmpty(r) ? '?' : r[0];
            }
            return new string(chars);
        }

        private void CreatePreviewMaterials()
        {
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit == null) urpUnlit = Shader.Find("Unlit/Color");

            _previewValidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.98f, 0.84f, 0.26f, 0.68f));
            _previewInvalidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.92f, 0.24f, 0.20f, 0.62f));
        }

        private static Material MakeTransparentUnlitMat(Shader shader, Color color)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.renderQueue = 3006;
            }
            return mat;
        }
    }
}
