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
    /// Renders Settlers 2-style logistics in pure 2.5D Orthographic Isometric style:
    /// - Silky-smooth curved medieval road ribbons (waypoint simplification + 4-pass Chaikin corner-cutting:
    ///   ZERO sharp 90-degree grid angles!)
    /// - Compact painted heraldic flags
    /// - Proportionally scaled painted 2D miniature settlers walking smoothly along the curves carrying cargo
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
            public List<Vector3> CurvePoints;
            public GameObject MeshObject;
        }

        private sealed class CarrierVisual
        {
            public CarrierAgent Agent;
            public RoadVisual Road;
            public GameObject Root;
            public Transform SpriteTransform;
            public Transform CarryAnchor;
            public GameObject CurrentCarryProp;
            public string CurrentCarryResourceId;
            public float BaseWidth;
        }

        private const float RoadHalfWidth = 0.62f; // Includes soft feathered grass-blending margins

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

        public void Initialize(WorldGrid grid, WorldGridView gridView, RoadNetwork roadNetwork, EventBus eventBus, GameObject customCarrierPrefab = null)
        {
            _grid = grid;
            _gridView = gridView;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;

            _flagNormalMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_normal");
            _flagSelectedMat = IsometricSpriteUtility.GetSharedSpriteMaterial("Sprites/Logistics/flag_selected");
            CreateMaterials();

            _roadsRoot = new GameObject("CurvedRoadRibbons").transform;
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

            List<Vector3> pts = path.Count >= 2
                ? BuildSmoothCurvedPath(path, chaikinPasses: 3)
                : new List<Vector3> { CellCenterPos(path[0]) };

            // Resample preview markers evenly (~1.0 world unit apart) for clean dotted arc preview.
            List<Vector3> sampled = ResampleEvenly(pts, spacing: 1.0f);

            while (_roadPreviewPool.Count < sampled.Count)
            {
                GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
                marker.name = "RoadPreviewDot";
                marker.transform.SetParent(_previewRoot, false);
                marker.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                marker.transform.localScale = new Vector3(0.48f, 0.48f, 1f);
                Destroy(marker.GetComponent<Collider>());
                marker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                marker.SetActive(false);
                _roadPreviewPool.Add(marker);
            }

            Material mat = isValid ? _previewValidMat : _previewInvalidMat;
            for (int i = 0; i < _roadPreviewPool.Count; i++)
            {
                GameObject marker = _roadPreviewPool[i];
                if (i < sampled.Count)
                {
                    Vector3 p = sampled[i];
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

            GameObject card = IsometricSpriteUtility.CreateSpriteCard(
                name: "FlagSprite",
                parent: root.transform,
                resourcesPath: flag.FlagId == _selectedFlagId ? "Sprites/Logistics/flag_selected" : "Sprites/Logistics/flag_normal",
                worldWidth: 1.15f,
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

        private void SpawnRoadVisual(RoadSegment seg)
        {
            if (seg == null || _roadVisuals.ContainsKey(seg.SegmentId)) return;

            List<Vector3> curve = BuildSmoothCurvedPath(seg.PathCells, chaikinPasses: 4);
            List<Vector3> pts = ResampleEvenly(curve, spacing: 0.45f);
            if (pts.Count < 2) return;

            int count = pts.Count;
            Vector3[] verts = new Vector3[count * 2];
            Vector2[] uvs = new Vector2[count * 2];
            int[] tris = new int[(count - 1) * 6];

            float accumDist = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector3 center = pts[i];
                Vector3 forward;
                if (i == 0) forward = (pts[1] - pts[0]);
                else if (i == count - 1) forward = (pts[count - 1] - pts[count - 2]);
                else forward = (pts[i + 1] - pts[i - 1]);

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

                if (i > 0) accumDist += Vector3.Distance(pts[i - 1], center);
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

            Mesh mesh = new Mesh { name = $"CurvedRoad_{seg.SegmentId}" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject go = new GameObject($"CurvedRoad_{seg.SegmentId}");
            go.transform.SetParent(_roadsRoot, false);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = seg.IsCobble ? _cobbleRoadRibbonMat : _dirtRoadRibbonMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _roadVisuals[seg.SegmentId] = new RoadVisual
            {
                Segment = seg,
                CurvePoints = pts,
                MeshObject = go
            };
        }

        private void SpawnCarrierVisual(CarrierAgent carrier, RoadSegment segment)
        {
            if (carrier == null || segment == null || _carrierVisuals.ContainsKey(carrier.CarrierId)) return;
            if (!_roadVisuals.TryGetValue(segment.SegmentId, out RoadVisual roadVis)) return;

            GameObject root = new GameObject($"Carrier_{carrier.CarrierId}");
            root.transform.SetParent(transform, false);

            // Delicate, well-proportioned painted miniature settler (matches our 2.5D isometric scale!).
            float settlerWidth = 0.88f;
            GameObject spriteCard = IsometricSpriteUtility.CreateSpriteCard(
                name: "SettlerSprite",
                parent: root.transform,
                resourcesPath: "Sprites/Characters/carrier",
                worldWidth: settlerWidth,
                useBuildingDiamondAnchor: false,
                sharedMaterial: true,
                castShadows: true,
                out _
            );

            GameObject anchor = new GameObject("CarryAnchor");
            anchor.transform.SetParent(root.transform, false);
            anchor.transform.localPosition = new Vector3(0f, 0.44f, -0.14f);

            CarrierVisual cv = new CarrierVisual
            {
                Agent = carrier,
                Road = roadVis,
                Root = root,
                SpriteTransform = spriteCard.transform,
                CarryAnchor = anchor.transform,
                BaseWidth = settlerWidth
            };

            _carrierVisuals[carrier.CarrierId] = cv;
            UpdateCarrierVisual(cv, Time.time);
        }

        private void UpdateCarrierVisual(CarrierVisual cv, float time)
        {
            List<Vector3> pts = cv.Road.CurvePoints;
            if (pts == null || pts.Count == 0) return;

            Vector3 pos = EvaluateCurve(pts, cv.Agent.ProgressAlongPath, out Vector3 tangent);
            cv.Root.transform.position = pos;

            bool isWalking = cv.Agent.State != CarrierState.IdleAtCenter;
            if (cv.SpriteTransform != null)
            {
                float bob = isWalking ? Mathf.Abs(Mathf.Sin(time * 10.5f + cv.Agent.CarrierId)) * 0.08f : 0f;
                cv.SpriteTransform.localPosition = new Vector3(0f, bob, 0f);

                if (isWalking && tangent.sqrMagnitude > 0.0001f)
                {
                    float moveSign = cv.Agent.TargetProgress >= cv.Agent.ProgressAlongPath ? 1f : -1f;
                    Vector3 vel = tangent * moveSign;
                    float screenRightDot = vel.x * 0.707f - vel.z * 0.707f;
                    Vector3 s = cv.SpriteTransform.localScale;
                    s.x = (screenRightDot < -0.01f) ? -cv.BaseWidth : cv.BaseWidth;
                    cv.SpriteTransform.localScale = s;
                }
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
                    cv.CurrentCarryProp = CreateCargoSprite(desiredRes, cv.CarryAnchor, 0.52f);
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
                float radius = 0.52f;
                Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, 0.03f, Mathf.Sin(angle) * radius);

                GameObject prop = CreateCargoSprite(goods[i].ResourceId, vis.GoodsRoot, 0.52f);
                prop.transform.localPosition = localPos;
            }
        }

        /// <summary>
        /// Simplifies rigid A* grid steps into clean waypoints and applies multi-pass Chaikin corner-cutting
        /// so every road is a graceful, sweeping natural curve with ZERO right-angle grid corners!
        /// </summary>
        private List<Vector3> BuildSmoothCurvedPath(List<GridCoord> cells, int chaikinPasses)
        {
            List<Vector3> raw = new List<Vector3>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                raw.Add(CellCenterPos(cells[i]));
            }
            if (raw.Count <= 2) return raw;

            // Step 1: Simplify staircase grid points with Douglas-Peucker (epsilon = 1.1 world units).
            List<Vector3> simplified = SimplifyDouglasPeucker(raw, epsilon: 1.1f);

            // Step 2: If the simplified path is a straight 2-point line over a medium/long distance,
            // add a gentle organic curve midpoint so it feels like a natural trodden footpath!
            if (simplified.Count == 2)
            {
                Vector3 a = simplified[0];
                Vector3 b = simplified[1];
                float dist = Vector3.Distance(a, b);
                if (dist > 4.5f)
                {
                    Vector3 dir = (b - a).normalized;
                    Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                    float side = ((cells[0].X + cells[cells.Count - 1].Z) % 2 == 0) ? 1f : -1f;
                    Vector3 mid = (a + b) * 0.5f + perp * (Mathf.Min(1.25f, dist * 0.09f) * side);
                    mid.y = SampleTerrainY(mid.x, mid.z);
                    simplified.Insert(1, mid);
                }
            }

            // Step 3: Multi-pass Chaikin corner-cutting rounds every corner into a silky smooth arc!
            List<Vector3> current = simplified;
            for (int pass = 0; pass < chaikinPasses; pass++)
            {
                if (current.Count < 3) break;
                List<Vector3> next = new List<Vector3>(current.Count * 2);
                next.Add(current[0]); // Keep exact start Flag anchor.

                for (int i = 0; i < current.Count - 1; i++)
                {
                    Vector3 p0 = current[i];
                    Vector3 p1 = current[i + 1];
                    Vector3 q = Vector3.Lerp(p0, p1, 0.25f);
                    Vector3 r = Vector3.Lerp(p0, p1, 0.75f);
                    q.y = SampleTerrainY(q.x, q.z);
                    r.y = SampleTerrainY(r.x, r.z);
                    next.Add(q);
                    next.Add(r);
                }

                next.Add(current[current.Count - 1]); // Keep exact end Flag anchor.
                current = next;
            }

            return current;
        }

        private static List<Vector3> SimplifyDouglasPeucker(List<Vector3> pts, float epsilon)
        {
            if (pts.Count <= 2) return new List<Vector3>(pts);

            float maxDist = 0f;
            int splitIndex = 0;
            Vector3 start = pts[0];
            Vector3 end = pts[pts.Count - 1];

            for (int i = 1; i < pts.Count - 1; i++)
            {
                float d = PerpendicularDistanceXZ(pts[i], start, end);
                if (d > maxDist)
                {
                    maxDist = d;
                    splitIndex = i;
                }
            }

            if (maxDist > epsilon)
            {
                List<Vector3> left = SimplifyDouglasPeucker(pts.GetRange(0, splitIndex + 1), epsilon);
                List<Vector3> right = SimplifyDouglasPeucker(pts.GetRange(splitIndex, pts.Count - splitIndex), epsilon);
                left.RemoveAt(left.Count - 1);
                left.AddRange(right);
                return left;
            }

            return new List<Vector3> { start, end };
        }

        private static float PerpendicularDistanceXZ(Vector3 p, Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float lenSq = dx * dx + dz * dz;
            if (lenSq < 0.0001f)
            {
                return Mathf.Sqrt((p.x - a.x) * (p.x - a.x) + (p.z - a.z) * (p.z - a.z));
            }

            float t = Mathf.Clamp01(((p.x - a.x) * dx + (p.z - a.z) * dz) / lenSq);
            float projX = a.x + t * dx;
            float projZ = a.z + t * dz;
            return Mathf.Sqrt((p.x - projX) * (p.x - projX) + (p.z - projZ) * (p.z - projZ));
        }

        private List<Vector3> ResampleEvenly(List<Vector3> pts, float spacing)
        {
            if (pts.Count <= 2) return pts;
            List<Vector3> res = new List<Vector3> { pts[0] };
            float accum = 0f;

            for (int i = 1; i < pts.Count; i++)
            {
                Vector3 prev = pts[i - 1];
                Vector3 curr = pts[i];
                float segLen = Vector3.Distance(prev, curr);
                if (segLen < 0.001f) continue;

                float d = spacing - accum;
                while (d <= segLen)
                {
                    Vector3 sample = Vector3.Lerp(prev, curr, d / segLen);
                    sample.y = SampleTerrainY(sample.x, sample.z);
                    res.Add(sample);
                    d += spacing;
                }
                accum = segLen - (d - spacing);
            }

            Vector3 last = pts[pts.Count - 1];
            if (Vector3.Distance(res[res.Count - 1], last) > 0.1f)
            {
                res.Add(last);
            }
            return res;
        }

        private static Vector3 EvaluateCurve(List<Vector3> pts, float t, out Vector3 tangent)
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

        private void CreateMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (urpUnlit == null) urpUnlit = Shader.Find("Unlit/Color");

            Shader roadShader = Shader.Find("Custom/PainterlyRoadURP");
            if (roadShader == null) roadShader = Resources.Load<Shader>("Shaders/PainterlyRoadURP");
            Shader roadBase = roadShader != null ? roadShader : urpLit;

            _dirtRoadRibbonMat = MakeLitMat(roadBase, new Color(0.98f, 0.90f, 0.72f), 0.05f);
            Texture2D dirtTex = Resources.Load<Texture2D>("Environment/tex_dirt_road");
            if (dirtTex != null)
            {
                _dirtRoadRibbonMat.mainTexture = dirtTex;
                if (_dirtRoadRibbonMat.HasProperty("_MainTex")) _dirtRoadRibbonMat.SetTexture("_MainTex", dirtTex);
                if (_dirtRoadRibbonMat.HasProperty("_BaseMap")) _dirtRoadRibbonMat.SetTexture("_BaseMap", dirtTex);
            }

            _cobbleRoadRibbonMat = MakeLitMat(roadBase, new Color(0.88f, 0.87f, 0.82f), 0.12f);
            Texture2D rockTex = Resources.Load<Texture2D>("Environment/tex_rock_ground");
            if (rockTex != null)
            {
                _cobbleRoadRibbonMat.mainTexture = rockTex;
                if (_cobbleRoadRibbonMat.HasProperty("_MainTex")) _cobbleRoadRibbonMat.SetTexture("_MainTex", rockTex);
                if (_cobbleRoadRibbonMat.HasProperty("_BaseMap")) _cobbleRoadRibbonMat.SetTexture("_BaseMap", rockTex);
            }

            _previewValidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.98f, 0.86f, 0.30f, 0.78f));
            _previewInvalidMat = MakeTransparentUnlitMat(urpUnlit, new Color(0.92f, 0.24f, 0.20f, 0.70f));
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
