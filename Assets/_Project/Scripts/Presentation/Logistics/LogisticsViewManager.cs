using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.Logistics
{
    /// <summary>
    /// Renders Settlers 2-style Flags (Vlajky), queued goods waiting around each Flag,
    /// live A* auto-road preview markers, and animated Carriers walking along road segments.
    /// </summary>
    public sealed class LogisticsViewManager : MonoBehaviour
    {
        private sealed class FlagVisual
        {
            public FlagNode Flag;
            public GameObject Root;
            public Transform Pennant;
            public Renderer BaseRingRenderer;
            public Transform GoodsRoot;
            public int LastRenderedGoodCount = -1;
            public string LastGoodsSignature = "";
        }

        private sealed class CarrierVisual
        {
            public CarrierAgent Agent;
            public RoadSegment Segment;
            public GameObject Root;
            public Transform Body;
            public Transform CarryAnchor;
            public GameObject CurrentCarryProp;
            public string CurrentCarryResourceId;
        }

        private WorldGrid _grid;
        private RoadNetwork _roadNetwork;
        private EventBus _eventBus;
        private GameObject _customCarrierPrefab;

        private readonly Dictionary<int, FlagVisual> _flagVisuals = new Dictionary<int, FlagVisual>();
        private readonly Dictionary<int, CarrierVisual> _carrierVisuals = new Dictionary<int, CarrierVisual>();
        private readonly List<GameObject> _roadPreviewPool = new List<GameObject>();
        private Transform _previewRoot;

        private int _selectedFlagId = -1;

        private Material _poleMat;
        private Material _pennantMat;
        private Material _pennantSelectedMat;
        private Material _flagRingMat;
        private Material _flagRingSelectedMat;
        private Material _previewValidMat;
        private Material _previewInvalidMat;

        private Material _carrierTunicMat;
        private Material _carrierSkinMat;
        private Material _carrierBootsMat;

        private Material _cargoLogMat;
        private Material _cargoPlankMat;
        private Material _cargoStoneMat;

        public void Initialize(WorldGrid grid, RoadNetwork roadNetwork, EventBus eventBus, GameObject customCarrierPrefab = null)
        {
            _grid = grid;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;
            _customCarrierPrefab = customCarrierPrefab;

            CreateMaterials();
            _previewRoot = new GameObject("AutoRoadPreviewPool").transform;
            _previewRoot.SetParent(transform, false);

            // Spawn any flags/carriers already present before view subscribed.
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
                if (vis.BaseRingRenderer != null)
                {
                    vis.BaseRingRenderer.sharedMaterial = selected ? _flagRingSelectedMat : _flagRingMat;
                }
                if (vis.Pennant != null)
                {
                    Renderer r = vis.Pennant.GetComponent<Renderer>();
                    if (r != null) r.sharedMaterial = selected ? _pennantSelectedMat : _pennantMat;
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
                marker.transform.localScale = new Vector3(_grid.CellSize * 0.62f, _grid.CellSize * 0.62f, 1f);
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

            // Animate waving flags and refresh queued cargo props around each Flag.
            foreach (FlagVisual vis in _flagVisuals.Values)
            {
                if (vis.Pennant != null)
                {
                    float flutter = Mathf.Sin(time * 4.5f + vis.Flag.FlagId * 1.3f) * 14f;
                    vis.Pennant.localRotation = Quaternion.Euler(0f, flutter, 0f);
                }

                UpdateFlagGoodsVisuals(vis);
            }

            // Smoothly position & animate walking Carriers along their road segments.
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

            // Stone/gold clickable base ring.
            GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "BaseRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ring.transform.localScale = new Vector3(0.85f, 0.06f, 0.85f);
            Destroy(ring.GetComponent<Collider>());
            Renderer ringRend = ring.GetComponent<Renderer>();
            ringRend.sharedMaterial = (flag.FlagId == _selectedFlagId) ? _flagRingSelectedMat : _flagRingMat;

            // Wooden pole.
            GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pole.name = "Pole";
            pole.transform.SetParent(root.transform, false);
            pole.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            pole.transform.localScale = new Vector3(0.11f, 1.05f, 0.11f);
            Destroy(pole.GetComponent<Collider>());
            pole.GetComponent<Renderer>().sharedMaterial = _poleMat;

            // Golden finial tip.
            GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tip.name = "Finial";
            tip.transform.SetParent(root.transform, false);
            tip.transform.localPosition = new Vector3(0f, 2.15f, 0f);
            tip.transform.localScale = Vector3.one * 0.22f;
            Destroy(tip.GetComponent<Collider>());
            tip.GetComponent<Renderer>().sharedMaterial = _flagRingSelectedMat;

            // Fluttering red-gold pennant.
            GameObject pennantPivot = new GameObject("PennantPivot");
            pennantPivot.transform.SetParent(root.transform, false);
            pennantPivot.transform.localPosition = new Vector3(0f, 1.82f, 0f);

            GameObject pennant = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pennant.name = "BannerCloth";
            pennant.transform.SetParent(pennantPivot.transform, false);
            pennant.transform.localPosition = new Vector3(0.45f, 0f, 0f);
            pennant.transform.localScale = new Vector3(0.88f, 0.44f, 0.06f);
            Destroy(pennant.GetComponent<Collider>());
            pennant.GetComponent<Renderer>().sharedMaterial = (flag.FlagId == _selectedFlagId) ? _pennantSelectedMat : _pennantMat;

            GameObject goodsRoot = new GameObject("WaitingGoods");
            goodsRoot.transform.SetParent(root.transform, false);

            _flagVisuals[flag.FlagId] = new FlagVisual
            {
                Flag = flag,
                Root = root,
                Pennant = pennant.transform,
                BaseRingRenderer = ringRend,
                GoodsRoot = goodsRoot.transform
            };
        }

        private void SpawnCarrierVisual(CarrierAgent carrier, RoadSegment segment)
        {
            if (carrier == null || segment == null || _carrierVisuals.ContainsKey(carrier.CarrierId)) return;

            GameObject root = new GameObject($"Carrier_{carrier.CarrierId}");
            root.transform.SetParent(transform, false);

            Transform bodyTransform;
            Transform carryAnchor;

            if (_customCarrierPrefab != null)
            {
                GameObject custom = Instantiate(_customCarrierPrefab, root.transform);
                custom.transform.localPosition = Vector3.zero;
                bodyTransform = custom.transform;

                GameObject anchor = new GameObject("CarryAnchor");
                anchor.transform.SetParent(root.transform, false);
                anchor.transform.localPosition = new Vector3(0f, 0.95f, 0.45f);
                carryAnchor = anchor.transform;
            }
            else
            {
                GameObject body = new GameObject("Body");
                body.transform.SetParent(root.transform, false);
                bodyTransform = body.transform;

                // Stylized medieval carrier silhouette (boots, warm tunic, head, hood/cap).
                CreatePart(body.transform, "Boots", PrimitiveType.Cylinder, new Vector3(0f, 0.22f, 0f), new Vector3(0.32f, 0.22f, 0.32f), _carrierBootsMat);
                CreatePart(body.transform, "Tunic", PrimitiveType.Cylinder, new Vector3(0f, 0.68f, 0f), new Vector3(0.42f, 0.34f, 0.38f), _carrierTunicMat);
                CreatePart(body.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.18f, 0f), new Vector3(0.34f, 0.34f, 0.34f), _carrierSkinMat);

                GameObject anchor = new GameObject("CarryAnchor");
                anchor.transform.SetParent(body.transform, false);
                anchor.transform.localPosition = new Vector3(0f, 0.80f, 0.36f);
                carryAnchor = anchor.transform;
            }

            CarrierVisual cv = new CarrierVisual
            {
                Agent = carrier,
                Segment = segment,
                Root = root,
                Body = bodyTransform,
                CarryAnchor = carryAnchor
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

            if (forwardDir.sqrMagnitude > 0.0001f)
            {
                float moveSign = cv.Agent.TargetProgress >= cv.Agent.ProgressAlongPath ? 1f : -1f;
                Vector3 lookDir = forwardDir * moveSign;
                lookDir.y = 0f;
                if (lookDir.sqrMagnitude > 0.0001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(lookDir.normalized, Vector3.up);
                    cv.Root.transform.rotation = Quaternion.Slerp(cv.Root.transform.rotation, targetRot, Time.deltaTime * 12f);
                }
            }

            // Gentle walking bob when moving.
            bool isWalking = cv.Agent.State != CarrierState.IdleAtCenter;
            if (cv.Body != null)
            {
                float bobY = isWalking ? Mathf.Abs(Mathf.Sin(time * 9.5f + cv.Agent.CarrierId)) * 0.10f : 0f;
                cv.Body.localPosition = new Vector3(0f, bobY, 0f);
            }

            // Sync carried cargo prop in the carrier's hands.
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
                    cv.CurrentCarryProp = CreateCargoProp(desiredRes, cv.CarryAnchor);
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
                float radius = 0.62f;
                Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, 0.16f, Mathf.Sin(angle) * radius);

                GameObject prop = CreateCargoProp(goods[i].ResourceId, vis.GoodsRoot);
                prop.transform.localPosition = localPos;
                prop.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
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

        private GameObject CreateCargoProp(string resourceId, Transform parent)
        {
            GameObject prop;
            switch (resourceId)
            {
                case ResourceIds.Timber:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    prop.transform.localScale = new Vector3(0.22f, 0.34f, 0.22f);
                    prop.GetComponent<Renderer>().sharedMaterial = _cargoLogMat;
                    break;

                case ResourceIds.Planks:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localScale = new Vector3(0.58f, 0.16f, 0.28f);
                    prop.GetComponent<Renderer>().sharedMaterial = _cargoPlankMat;
                    break;

                case ResourceIds.Stone:
                default:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localScale = new Vector3(0.32f, 0.28f, 0.32f);
                    prop.GetComponent<Renderer>().sharedMaterial = _cargoStoneMat;
                    break;
            }

            prop.name = $"Cargo_{resourceId}";
            Collider col = prop.GetComponent<Collider>();
            if (col != null) Destroy(col);
            return prop;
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

        private static void CreatePart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private void CreateMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit == null) urpUnlit = Shader.Find("Unlit/Color");

            _poleMat = MakeLitMat(urpLit, new Color(0.36f, 0.24f, 0.14f), 0.10f);
            _pennantMat = MakeLitMat(urpLit, new Color(0.76f, 0.18f, 0.14f), 0.12f);
            _pennantSelectedMat = MakeLitMat(urpLit, new Color(0.98f, 0.80f, 0.18f), 0.25f);
            _flagRingMat = MakeLitMat(urpLit, new Color(0.74f, 0.66f, 0.48f), 0.18f);
            _flagRingSelectedMat = MakeLitMat(urpLit, new Color(0.98f, 0.82f, 0.24f), 0.35f);

            _previewValidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.98f, 0.84f, 0.26f, 0.68f));
            _previewInvalidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.92f, 0.24f, 0.20f, 0.62f));

            _carrierTunicMat = MakeLitMat(urpLit, new Color(0.24f, 0.46f, 0.66f), 0.08f);
            _carrierSkinMat = MakeLitMat(urpLit, new Color(0.90f, 0.75f, 0.62f), 0.10f);
            _carrierBootsMat = MakeLitMat(urpLit, new Color(0.25f, 0.18f, 0.13f), 0.12f);

            _cargoLogMat = MakeLitMat(urpLit, new Color(0.42f, 0.27f, 0.15f), 0.08f);
            _cargoPlankMat = MakeLitMat(urpLit, new Color(0.82f, 0.66f, 0.40f), 0.10f);
            _cargoStoneMat = MakeLitMat(urpLit, new Color(0.66f, 0.65f, 0.61f), 0.14f);
        }

        private static Material MakeLitMat(Shader shader, Color color, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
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
