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
    /// Renders Settlers 2-style logistics with crisp visual polish:
    /// - Slim, graceful Catmull-Rom spline road ribbons hugging the terrain (no blurry brown blobs!)
    /// - Well-proportioned heraldic medieval flags at building entrances and junctions
    /// - Waiting cargo props around flags
    /// - Clean, nimble animated 3D medieval settlers walking smoothly along the curving spline roads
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

        private sealed class RoadVisual
        {
            public RoadSegment Segment;
            public List<Vector3> SplinePoints;
            public GameObject MeshObject;
        }

        private sealed class CarrierVisual
        {
            public CarrierAgent Agent;
            public RoadVisual Road;
            public GameObject Root;
            public Transform Body;
            public Transform CarryAnchor;
            public GameObject CurrentCarryProp;
            public string CurrentCarryResourceId;
        }

        private const float RoadHalfWidth = 0.42f; // Slim graceful medieval footpath (~0.84m wide)

        private WorldGrid _grid;
        private WorldGridView _gridView;
        private RoadNetwork _roadNetwork;
        private EventBus _eventBus;

        private readonly Dictionary<int, FlagVisual> _flagVisuals = new Dictionary<int, FlagVisual>();
        private readonly Dictionary<int, RoadVisual> _roadVisuals = new Dictionary<int, RoadVisual>();
        private readonly Dictionary<int, CarrierVisual> _carrierVisuals = new Dictionary<int, CarrierVisual>();
        private readonly List<GameObject> _roadPreviewPool = new List<GameObject>();
        private Transform _previewRoot;
        private Transform _roadsRoot;

        private int _selectedFlagId = -1;

        private Material _flagNormalMat;
        private Material _flagSelectedMat;
        private Material _dirtRoadRibbonMat;
        private Material _cobbleRoadRibbonMat;
        private Material _previewValidMat;
        private Material _previewInvalidMat;

        // Clean miniature settler & cargo materials.
        private Material _carrierTunicMat;
        private Material _carrierPantsMat;
        private Material _carrierSkinMat;
        private Material _carrierHatMat;
        private Material _cargoLogMat;
        private Material _cargoPlankMat;
        private Material _cargoStoneMat;

        public void Initialize(WorldGrid grid, WorldGridView gridView, RoadNetwork roadNetwork, EventBus eventBus, GameObject customCarrierPrefab = null)
        {
            _grid = grid;
            _gridView = gridView;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;

            _flagNormalMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_normal");
            _flagSelectedMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_selected");
            CreateMaterials();

            _roadsRoot = new GameObject("SplineRoadRibbons").transform;
            _roadsRoot.SetParent(transform, false);

            _previewRoot = new GameObject("AutoRoadPreviewPool").transform;
            _previewRoot.SetParent(transform, false);

            foreach (FlagNode flag in _roadNetwork.AllFlags)
            {
                SpawnFlagVisual(flag);
            }
            for (int i = 0; i < _roadNetwork.AllSegments.Count; i++)
            {
                RoadSegment seg = _roadNetwork.AllSegments[i];
                SpawnRoadVisual(seg);
                if (seg.Carrier != null)
                {
                    SpawnCarrierVisual(seg.Carrier, seg);
                }
            }

            _eventBus?.Subscribe<FlagPlacedEvent>(OnFlagPlaced);
            _eventBus?.Subscribe<RoadSegmentCreatedEvent>(OnRoadSegmentCreated);
            _eventBus?.Subscribe<CarrierSpawnedEvent>(OnCarrierSpawned);
        }

        private void OnDestroy()
        {
            _eventBus?.Unsubscribe<FlagPlacedEvent>(OnFlagPlaced);
            _eventBus?.Unsubscribe<RoadSegmentCreatedEvent>(OnRoadSegmentCreated);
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
            if (path == null || path.Count == 0)
            {
                ClearRoadPreview();
                return;
            }

            // Build smooth preview dots along the spline so the player sees the exact graceful curve!
            List<Vector3> pts = path.Count >= 2 ? BuildSmoothSplinePoints(path, subdivisionsPerStep: 2) : new List<Vector3> { CellCenterPos(path[0]) };

            while (_roadPreviewPool.Count < pts.Count)
            {
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                marker.name = "RoadPreviewDot";
                marker.transform.SetParent(_previewRoot, false);
                marker.transform.localScale = new Vector3(0.55f, 0.04f, 0.55f);
                Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marker.SetActive(false);
                _roadPreviewPool.Add(marker);
            }

            Material mat = isValid ? _previewValidMat : _previewInvalidMat;
            for (int i = 0; i < _roadPreviewPool.Count; i++)
            {
                GameObject marker = _roadPreviewPool[i];
                if (i < pts.Count)
                {
                    Vector3 p = pts[i];
                    marker.transform.position = new Vector3(p.x, p.y + 0.08f, p.z);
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

        private void OnRoadSegmentCreated(RoadSegmentCreatedEvent evt)
        {
            SpawnRoadVisual(evt.Segment);
        }

        private void OnCarrierSpawned(CarrierSpawnedEvent evt)
        {
            if (!_roadVisuals.ContainsKey(evt.Segment.SegmentId))
            {
                SpawnRoadVisual(evt.Segment);
            }
            SpawnCarrierVisual(evt.Carrier, evt.Segment);
        }

        private void SpawnFlagVisual(FlagNode flag)
        {
            if (flag == null || _flagVisuals.ContainsKey(flag.FlagId)) return;

            Vector3 pos = CellCenterPos(flag.Coord);

            GameObject root = new GameObject($"Flag_{flag.FlagId}");
            root.transform.SetParent(transform, false);
            root.transform.position = pos;

            // Tasteful compact medieval flag matching classic Settlers 2 proportions.
            GameObject card = IsometricSpriteUtility.CreateSpriteCard(
                name: "FlagSprite",
                parent: root.transform,
                resourcesPath: flag.FlagId == _selectedFlagId ? "Sprites/Logistics/flag_selected" : "Sprites/Logistics/flag_normal",
                worldWidth: 1.25f,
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

        /// <summary>
        /// Generates a slim, graceful curving Catmull-Rom ribbon mesh hugging the smoothed terrain.
        /// </summary>
        private void SpawnRoadVisual(RoadSegment seg)
        {
            if (seg == null || _roadVisuals.ContainsKey(seg.SegmentId)) return;

            List<Vector3> spline = BuildSmoothSplinePoints(seg.PathCells, subdivisionsPerStep: 4);
            if (spline.Count < 2) return;

            int count = spline.Count;
            Vector3[] verts = new Vector3[count * 2];
            Vector2[] uvs = new Vector2[count * 2];
            int[] tris = new int[(count - 1) * 6];

            float accumDist = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 center = spline[i];
                Vector3 forward;
                if (i == 0) forward = (spline[1] - spline[0]).normalized;
                else if (i == count - 1) forward = (spline[count - 1] - spline[count - 2]).normalized;
                else forward = (spline[i + 1] - spline[i - 1]).normalized;

                forward.y = 0f;
                if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
                forward.Normalize();

                Vector3 right = new Vector3(forward.z, 0f, -forward.x) * RoadHalfWidth;

                Vector3 leftPos = center - right;
                Vector3 rightPos = center + right;
                leftPos.y = SampleTerrainY(leftPos.x, leftPos.z) + 0.055f;
                rightPos.y = SampleTerrainY(rightPos.x, rightPos.z) + 0.055f;

                verts[i * 2] = leftPos;
                verts[i * 2 + 1] = rightPos;

                if (i > 0) accumDist += Vector3.Distance(spline[i - 1], center);
                float v = accumDist * 0.45f;
                uvs[i * 2] = new Vector2(0f, v);
                uvs[i * 2 + 1] = new Vector2(1f, v);

                if (i < count - 1)
                {
                    int ti = i * 6;
                    int vi = i * 2;
                    tris[ti + 0] = vi;
                    tris[ti + 1] = vi + 2;
                    tris[ti + 2] = vi + 1;
                    tris[ti + 3] = vi + 1;
                    tris[ti + 4] = vi + 2;
                    tris[ti + 5] = vi + 3;
                }
            }

            Mesh mesh = new Mesh { name = $"RoadRibbon_{seg.SegmentId}" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject($"RoadRibbon_{seg.SegmentId}");
            go.transform.SetParent(_roadsRoot, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = seg.IsCobble ? _cobbleRoadRibbonMat : _dirtRoadRibbonMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _roadVisuals[seg.SegmentId] = new RoadVisual
            {
                Segment = seg,
                SplinePoints = spline,
                MeshObject = go
            };
        }

        private void SpawnCarrierVisual(CarrierAgent carrier, RoadSegment segment)
        {
            if (carrier == null || segment == null || _carrierVisuals.ContainsKey(carrier.CarrierId)) return;
            if (!_roadVisuals.TryGetValue(segment.SegmentId, out RoadVisual roadVis)) return;

            GameObject root = new GameObject($"Carrier_{carrier.CarrierId}");
            root.transform.SetParent(transform, false);

            GameObject body = new GameObject("SettlerBody");
            body.transform.SetParent(root.transform, false);

            // Crisp miniature medieval settler silhouette (proportionally scaled to buildings & slim roads).
            CreatePart(body.transform, "Legs", PrimitiveType.Cylinder, new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.16f, 0.22f), _carrierPantsMat);
            CreatePart(body.transform, "Tunic", PrimitiveType.Cylinder, new Vector3(0f, 0.48f, 0f), new Vector3(0.28f, 0.24f, 0.26f), _carrierTunicMat);
            CreatePart(body.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 0.82f, 0f), new Vector3(0.24f, 0.24f, 0.24f), _carrierSkinMat);
            CreatePart(body.transform, "Cap", PrimitiveType.Sphere, new Vector3(0f, 0.90f, 0f), new Vector3(0.26f, 0.14f, 0.26f), _carrierHatMat);

            GameObject anchor = new GameObject("CarryAnchor");
            anchor.transform.SetParent(body.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 0.56f, 0.26f);

            CarrierVisual cv = new CarrierVisual
            {
                Agent = carrier,
                Road = roadVis,
                Root = root,
                Body = body.transform,
                CarryAnchor = anchor.transform
            };

            _carrierVisuals[carrier.CarrierId] = cv;
            UpdateCarrierVisual(cv, Time.time);
        }

        private void UpdateCarrierVisual(CarrierVisual cv, float time)
        {
            List<Vector3> pts = cv.Road.SplinePoints;
            if (pts == null || pts.Count == 0) return;

            Vector3 pos = EvaluateSpline(pts, cv.Agent.ProgressAlongPath, out Vector3 tangent);
            cv.Root.transform.position = pos;

            bool isWalking = cv.Agent.State != CarrierState.IdleAtCenter;
            if (tangent.sqrMagnitude > 0.0001f)
            {
                float moveSign = cv.Agent.TargetProgress >= cv.Agent.ProgressAlongPath ? 1f : -1f;
                Vector3 look = tangent * moveSign;
                look.y = 0f;
                if (look.sqrMagnitude > 0.0001f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(look.normalized, Vector3.up);
                    cv.Root.transform.rotation = Quaternion.Slerp(cv.Root.transform.rotation, targetRot, Time.deltaTime * 14f);
                }
            }

            if (cv.Body != null)
            {
                float bob = isWalking ? Mathf.Abs(Mathf.Sin(time * 10.5f + cv.Agent.CarrierId)) * 0.08f : 0f;
                cv.Body.localPosition = new Vector3(0f, bob, 0f);
            }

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
                    cv.CurrentCarryProp = CreateMiniCargoProp(desiredRes, cv.CarryAnchor);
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
                float radius = 0.50f;
                Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, 0.12f, Mathf.Sin(angle) * radius);

                GameObject prop = CreateMiniCargoProp(goods[i].ResourceId, vis.GoodsRoot);
                prop.transform.localPosition = localPos;
                prop.transform.localRotation = Quaternion.Euler(0f, angle * Mathf.Rad2Deg, 0f);
            }
        }

        private List<Vector3> BuildSmoothSplinePoints(List<GridCoord> cells, int subdivisionsPerStep)
        {
            List<Vector3> ctrl = new List<Vector3>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                ctrl.Add(CellCenterPos(cells[i]));
            }

            if (ctrl.Count <= 2) return ctrl;

            List<Vector3> result = new List<Vector3>((ctrl.Count - 1) * subdivisionsPerStep + 1);
            for (int i = 0; i < ctrl.Count - 1; i++)
            {
                Vector3 p0 = ctrl[Mathf.Max(0, i - 1)];
                Vector3 p1 = ctrl[i];
                Vector3 p2 = ctrl[i + 1];
                Vector3 p3 = ctrl[Mathf.Min(ctrl.Count - 1, i + 2)];

                for (int s = 0; s < subdivisionsPerStep; s++)
                {
                    float t = s / (float)subdivisionsPerStep;
                    Vector3 pt = CatmullRom(p0, p1, p2, p3, t);
                    pt.y = SampleTerrainY(pt.x, pt.z);
                    result.Add(pt);
                }
            }
            Vector3 last = ctrl[ctrl.Count - 1];
            last.y = SampleTerrainY(last.x, last.z);
            result.Add(last);
            return result;
        }

        private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (
                (2f * p1) +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3
            );
        }

        private static Vector3 EvaluateSpline(List<Vector3> pts, float t, out Vector3 tangent)
        {
            t = Mathf.Clamp01(t);
            int last = pts.Count - 1;
            if (last <= 0)
            {
                tangent = Vector3.forward;
                return pts[0];
            }

            float scaled = t * last;
            int idxA = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, last - 1);
            int idxB = idxA + 1;
            float frac = scaled - idxA;
            tangent = pts[idxB] - pts[idxA];
            return Vector3.Lerp(pts[idxA], pts[idxB], frac);
        }

        private Vector3 CellCenterPos(GridCoord coord)
        {
            _grid.GridToWorldCenter(coord, out float wx, out float wz);
            return new Vector3(wx, SampleTerrainY(wx, wz), wz);
        }

        private float SampleTerrainY(float wx, float wz)
        {
            return _gridView != null ? _gridView.SampleWorldElevation(wx, wz) : 1.4f;
        }

        private GameObject CreateMiniCargoProp(string resourceId, Transform parent)
        {
            GameObject prop;
            switch (resourceId)
            {
                case ResourceIds.Timber:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    prop.transform.localScale = new Vector3(0.16f, 0.26f, 0.16f);
                    prop.GetComponent<Renderer>().sharedMaterial = _cargoLogMat;
                    break;
                case ResourceIds.Planks:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localScale = new Vector3(0.42f, 0.12f, 0.20f);
                    prop.GetComponent<Renderer>().sharedMaterial = _cargoPlankMat;
                    break;
                default:
                    prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    prop.transform.SetParent(parent, false);
                    prop.transform.localScale = new Vector3(0.24f, 0.20f, 0.24f);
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

            // Crisp warm sandy medieval footpath material using our real painted dirt road texture.
            _dirtRoadRibbonMat = MakeLitMat(urpLit, new Color(0.94f, 0.85f, 0.67f), 0.06f);
            Texture2D dirtTex = Resources.Load<Texture2D>("Environment/tex_dirt_road");
            if (dirtTex != null)
            {
                _dirtRoadRibbonMat.mainTexture = dirtTex;
                if (_dirtRoadRibbonMat.HasProperty("_BaseMap")) _dirtRoadRibbonMat.SetTexture("_BaseMap", dirtTex);
            }

            _cobbleRoadRibbonMat = MakeLitMat(urpLit, new Color(0.86f, 0.84f, 0.79f), 0.14f);
            Texture2D rockTex = Resources.Load<Texture2D>("Environment/tex_rock_ground");
            if (rockTex != null)
            {
                _cobbleRoadRibbonMat.mainTexture = rockTex;
                if (_cobbleRoadRibbonMat.HasProperty("_BaseMap")) _cobbleRoadRibbonMat.SetTexture("_BaseMap", rockTex);
            }

            _previewValidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.98f, 0.86f, 0.30f, 0.78f));
            _previewInvalidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.92f, 0.24f, 0.20f, 0.70f));

            _carrierTunicMat = MakeLitMat(urpLit, new Color(0.20f, 0.42f, 0.64f), 0.08f);
            _carrierPantsMat = MakeLitMat(urpLit, new Color(0.26f, 0.20f, 0.15f), 0.08f);
            _carrierSkinMat = MakeLitMat(urpLit, new Color(0.92f, 0.76f, 0.62f), 0.10f);
            _carrierHatMat = MakeLitMat(urpLit, new Color(0.50f, 0.30f, 0.16f), 0.08f);

            _cargoLogMat = MakeLitMat(urpLit, new Color(0.42f, 0.27f, 0.15f), 0.08f);
            _cargoPlankMat = MakeLitMat(urpLit, new Color(0.86f, 0.70f, 0.42f), 0.10f);
            _cargoStoneMat = MakeLitMat(urpLit, new Color(0.74f, 0.73f, 0.69f), 0.12f);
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
