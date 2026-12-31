using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.Buildings
{
    /// <summary>
    /// Renders all simulated BuildingInstances in Unity.
    /// Supports 1-click custom 3D model prefabs (FBX/GLB from Tripo3D/Meshy) with automatic
    /// footprint scaling, falling back to distinct Concept-2-toned blockout structures until models are assigned.
    /// </summary>
    public sealed class BuildingViewManager : MonoBehaviour
    {
        private sealed class ActiveBuildingVisual
        {
            public BuildingInstance Instance;
            public GameObject Root;
            public GameObject Scaffolding;
            public GameObject FinishedModel;
            public Transform RotatingWheel;
        }

        private WorldGrid _grid;
        private EventBus _eventBus;
        private readonly Dictionary<string, GameObject> _customPrefabs = new Dictionary<string, GameObject>();
        private readonly Dictionary<int, ActiveBuildingVisual> _visuals = new Dictionary<int, ActiveBuildingVisual>();

        private Material _stoneMat;
        private Material _plasterMat;
        private Material _timberMat;
        private Material _terracottaMat;
        private Material _shingleMat;
        private Material _slateMat;
        private Material _plankMat;
        private Material _bannerMat;
        private Material _scaffoldMat;

        public void Initialize(WorldGrid grid, EventBus eventBus, Dictionary<string, GameObject> customPrefabs)
        {
            _grid = grid;
            _eventBus = eventBus;

            _customPrefabs.Clear();
            if (customPrefabs != null)
            {
                foreach (KeyValuePair<string, GameObject> kvp in customPrefabs)
                {
                    if (kvp.Value != null)
                    {
                        _customPrefabs[kvp.Key] = kvp.Value;
                    }
                }
            }

            CreateMaterials();
            _eventBus?.Subscribe<BuildingPlacedEvent>(OnBuildingPlaced);
            _eventBus?.Subscribe<BuildingCompletedEvent>(OnBuildingCompleted);
        }

        private void OnDestroy()
        {
            _eventBus?.Unsubscribe<BuildingPlacedEvent>(OnBuildingPlaced);
            _eventBus?.Unsubscribe<BuildingCompletedEvent>(OnBuildingCompleted);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            foreach (ActiveBuildingVisual vis in _visuals.Values)
            {
                if (vis.Instance.State == BuildingState.UnderConstruction)
                {
                    float p = Mathf.Clamp01(vis.Instance.ConstructionProgress);
                    if (vis.FinishedModel != null)
                    {
                        vis.FinishedModel.SetActive(true);
                        vis.FinishedModel.transform.localScale = new Vector3(1f, Mathf.Lerp(0.15f, 1f, p), 1f);
                    }
                }
                else if (vis.Instance.State == BuildingState.Active && vis.RotatingWheel != null)
                {
                    vis.RotatingWheel.Rotate(Vector3.right, 65f * dt, Space.Self);
                }
            }
        }

        private void OnBuildingPlaced(BuildingPlacedEvent evt)
        {
            SpawnBuildingVisual(evt.Building);
        }

        private void OnBuildingCompleted(BuildingCompletedEvent evt)
        {
            if (_visuals.TryGetValue(evt.Building.InstanceId, out ActiveBuildingVisual vis))
            {
                if (vis.Scaffolding != null)
                {
                    vis.Scaffolding.SetActive(false);
                }
                if (vis.FinishedModel != null)
                {
                    vis.FinishedModel.SetActive(true);
                    vis.FinishedModel.transform.localScale = Vector3.one;
                }
            }
        }

        private void SpawnBuildingVisual(BuildingInstance instance)
        {
            if (_visuals.ContainsKey(instance.InstanceId)) return;

            BuildingBlueprint bp = instance.Blueprint;
            Vector3 centerWorld = GetFootprintWorldCenter(instance.OriginCoord, bp.FootprintWidth, bp.FootprintHeight);
            float worldW = bp.FootprintWidth * _grid.CellSize;
            float worldD = bp.FootprintHeight * _grid.CellSize;

            GameObject root = new GameObject($"Building_{bp.BuildingId}_{instance.InstanceId}");
            root.transform.SetParent(transform, false);
            root.transform.position = centerWorld;

            GameObject finished = CreateBuildingModel(bp, worldW, worldD, out Transform wheel);
            finished.transform.SetParent(root.transform, false);

            GameObject scaffolding = null;
            if (instance.State == BuildingState.UnderConstruction)
            {
                scaffolding = CreateScaffolding(worldW, worldD);
                scaffolding.transform.SetParent(root.transform, false);
                finished.transform.localScale = new Vector3(1f, 0.15f, 1f);
            }

            _visuals[instance.InstanceId] = new ActiveBuildingVisual
            {
                Instance = instance,
                Root = root,
                Scaffolding = scaffolding,
                FinishedModel = finished,
                RotatingWheel = wheel
            };
        }

        private GameObject CreateBuildingModel(BuildingBlueprint bp, float worldW, float worldD, out Transform wheel)
        {
            wheel = null;

            // If user assigned a real 3D model prefab (FBX/GLB from Tripo3D/Meshy), spawn & auto-fit it!
            if (_customPrefabs.TryGetValue(bp.BuildingId, out GameObject customPrefab) && customPrefab != null)
            {
                GameObject holder = new GameObject("CustomModelHolder");
                GameObject model = Instantiate(customPrefab, holder.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                FitCustomModelToFootprint(model, worldW * 0.92f, worldD * 0.92f);
                return holder;
            }

            // Otherwise render clean, distinct Concept-2-toned architectural blockout.
            switch (bp.BuildingId)
            {
                case "headquarters":
                    return BuildHeadquartersBlockout(worldW, worldD);
                case "woodcutter":
                    return BuildWoodcutterBlockout(worldW, worldD);
                case "sawmill":
                    return BuildSawmillBlockout(worldW, worldD, out wheel);
                case "stonecutter":
                    return BuildStonecutterBlockout(worldW, worldD);
                default:
                    return BuildGenericBlockout(worldW, worldD);
            }
        }

        private static void FitCustomModelToFootprint(GameObject model, float targetWidth, float targetDepth)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers == null || renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            float maxHorizontal = Mathf.Max(bounds.size.x, bounds.size.z);
            float targetHorizontal = Mathf.Min(targetWidth, targetDepth);
            if (maxHorizontal > 0.001f)
            {
                float uniformScale = targetHorizontal / maxHorizontal;
                model.transform.localScale *= uniformScale;
            }

            // Recompute bounds after scaling to center horizontally and rest cleanly on Y=0.
            renderers = model.GetComponentsInChildren<Renderer>();
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            Vector3 offset = model.transform.position - bounds.center;
            offset.y = model.transform.position.y - bounds.min.y;
            model.transform.localPosition += offset;
        }

        private GameObject BuildHeadquartersBlockout(float w, float d)
        {
            GameObject g = new GameObject("HQ_Blockout");
            CreateBox(g.transform, "StonePlinth", new Vector3(0f, 0.25f, 0f), new Vector3(w * 0.92f, 0.5f, d * 0.92f), _stoneMat);
            CreateBox(g.transform, "StoneWalls", new Vector3(0f, 1.15f, 0f), new Vector3(w * 0.78f, 1.3f, d * 0.74f), _stoneMat);
            CreateBox(g.transform, "TimberWingL", new Vector3(-w * 0.20f, 2.30f, 0.1f), new Vector3(w * 0.36f, 1.1f, d * 0.58f), _plasterMat);
            CreateBox(g.transform, "TimberWingR", new Vector3(w * 0.20f, 2.30f, 0.1f), new Vector3(w * 0.36f, 1.1f, d * 0.58f), _plasterMat);
            CreateBox(g.transform, "RoofL", new Vector3(-w * 0.20f, 3.10f, 0.1f), new Vector3(w * 0.42f, 0.65f, d * 0.64f), _terracottaMat);
            CreateBox(g.transform, "RoofR", new Vector3(w * 0.20f, 3.10f, 0.1f), new Vector3(w * 0.42f, 0.65f, d * 0.64f), _terracottaMat);

            // Central keep tower + red banner.
            CreateBox(g.transform, "CentralTower", new Vector3(0f, 2.85f, -d * 0.10f), new Vector3(w * 0.32f, 5.2f, d * 0.32f), _stoneMat);
            CreateBox(g.transform, "TowerCrown", new Vector3(0f, 5.55f, -d * 0.10f), new Vector3(w * 0.36f, 0.35f, d * 0.36f), _stoneMat);
            CreateBox(g.transform, "Banner", new Vector3(0f, 4.15f, d * 0.08f), new Vector3(0.35f, 1.2f, 0.08f), _bannerMat);
            CreateBox(g.transform, "PorchRoof", new Vector3(0f, 1.45f, d * 0.42f), new Vector3(1.8f, 0.25f, 1.1f), _terracottaMat);
            return g;
        }

        private GameObject BuildWoodcutterBlockout(float w, float d)
        {
            GameObject g = new GameObject("Woodcutter_Blockout");
            CreateBox(g.transform, "Base", new Vector3(0f, 0.15f, 0f), new Vector3(w * 0.90f, 0.3f, d * 0.90f), _stoneMat);
            CreateBox(g.transform, "Cabin", new Vector3(-w * 0.10f, 1.0f, -d * 0.05f), new Vector3(w * 0.56f, 1.4f, d * 0.58f), _plasterMat);
            CreateBox(g.transform, "Roof", new Vector3(-w * 0.10f, 2.0f, -d * 0.05f), new Vector3(w * 0.64f, 0.75f, d * 0.66f), _shingleMat);
            CreateBox(g.transform, "ShedRoof", new Vector3(w * 0.25f, 1.15f, -d * 0.02f), new Vector3(w * 0.28f, 0.18f, d * 0.50f), _timberMat);
            CreateBox(g.transform, "LogStack", new Vector3(w * 0.25f, 0.55f, -d * 0.02f), new Vector3(w * 0.24f, 0.55f, d * 0.42f), _timberMat);
            CreateBox(g.transform, "ChoppingBlock", new Vector3(0.15f, 0.45f, d * 0.30f), new Vector3(0.45f, 0.45f, 0.45f), _timberMat);
            return g;
        }

        private GameObject BuildSawmillBlockout(float w, float d, out Transform wheel)
        {
            GameObject g = new GameObject("Sawmill_Blockout");
            CreateBox(g.transform, "Foundation", new Vector3(0f, 0.20f, 0f), new Vector3(w * 0.92f, 0.4f, d * 0.92f), _stoneMat);
            CreateBox(g.transform, "MainHall", new Vector3(0f, 1.35f, -d * 0.14f), new Vector3(w * 0.70f, 1.9f, d * 0.46f), _plasterMat);
            CreateBox(g.transform, "MainRoof", new Vector3(0f, 2.65f, -d * 0.14f), new Vector3(w * 0.78f, 0.85f, d * 0.52f), _terracottaMat);
            CreateBox(g.transform, "SawBayRoof", new Vector3(0.15f, 1.65f, d * 0.22f), new Vector3(w * 0.62f, 0.45f, d * 0.36f), _terracottaMat);
            CreateBox(g.transform, "PlankStack", new Vector3(-w * 0.20f, 0.62f, d * 0.30f), new Vector3(0.9f, 0.45f, 1.2f), _plankMat);

            // Rotating wooden wheel on the side.
            GameObject wheelPivot = new GameObject("WaterWheelPivot");
            wheelPivot.transform.SetParent(g.transform, false);
            wheelPivot.transform.localPosition = new Vector3(-w * 0.42f, 1.35f, -d * 0.10f);
            CreateBox(wheelPivot.transform, "RimA", Vector3.zero, new Vector3(0.28f, 1.9f, 0.24f), _timberMat);
            CreateBox(wheelPivot.transform, "RimB", Vector3.zero, new Vector3(0.28f, 0.24f, 1.9f), _timberMat);
            GameObject diagA = CreateBox(wheelPivot.transform, "RimC", Vector3.zero, new Vector3(0.26f, 1.8f, 0.22f), _timberMat);
            diagA.transform.localRotation = Quaternion.Euler(45f, 0f, 0f);
            GameObject diagB = CreateBox(wheelPivot.transform, "RimD", Vector3.zero, new Vector3(0.26f, 1.8f, 0.22f), _timberMat);
            diagB.transform.localRotation = Quaternion.Euler(-45f, 0f, 0f);
            wheel = wheelPivot.transform;
            return g;
        }

        private GameObject BuildStonecutterBlockout(float w, float d)
        {
            GameObject g = new GameObject("Stonecutter_Blockout");
            CreateBox(g.transform, "StoneFloor", new Vector3(0f, 0.15f, 0f), new Vector3(w * 0.92f, 0.3f, d * 0.92f), _stoneMat);
            CreateBox(g.transform, "LowerStoneWall", new Vector3(0f, 0.85f, -d * 0.10f), new Vector3(w * 0.66f, 1.1f, d * 0.56f), _stoneMat);
            CreateBox(g.transform, "UpperTimber", new Vector3(0f, 1.75f, -d * 0.10f), new Vector3(w * 0.64f, 0.8f, d * 0.54f), _plasterMat);
            CreateBox(g.transform, "SlateRoof", new Vector3(0f, 2.45f, -d * 0.10f), new Vector3(w * 0.72f, 0.70f, d * 0.62f), _slateMat);
            // Wooden A-frame crane & cut stone blocks.
            CreateBox(g.transform, "CranePostL", new Vector3(-w * 0.32f, 1.15f, d * 0.25f), new Vector3(0.16f, 1.8f, 0.16f), _timberMat);
            CreateBox(g.transform, "CranePostR", new Vector3(-w * 0.12f, 1.15f, d * 0.25f), new Vector3(0.16f, 1.8f, 0.16f), _timberMat);
            CreateBox(g.transform, "CraneBeam", new Vector3(-w * 0.22f, 2.0f, d * 0.25f), new Vector3(w * 0.28f, 0.16f, 0.18f), _timberMat);
            CreateBox(g.transform, "CutStoneBlocks", new Vector3(w * 0.20f, 0.55f, d * 0.26f), new Vector3(0.95f, 0.55f, 0.85f), _plasterMat);
            return g;
        }

        private GameObject BuildGenericBlockout(float w, float d)
        {
            GameObject g = new GameObject("Generic_Blockout");
            CreateBox(g.transform, "Body", new Vector3(0f, 1.0f, 0f), new Vector3(w * 0.8f, 2.0f, d * 0.8f), _plasterMat);
            CreateBox(g.transform, "Roof", new Vector3(0f, 2.25f, 0f), new Vector3(w * 0.86f, 0.6f, d * 0.86f), _terracottaMat);
            return g;
        }

        private GameObject CreateScaffolding(float w, float d)
        {
            GameObject s = new GameObject("Scaffolding");
            float hw = w * 0.45f;
            float hd = d * 0.45f;
            CreateBox(s.transform, "PostFL", new Vector3(-hw, 1.2f, hd), new Vector3(0.14f, 2.4f, 0.14f), _scaffoldMat);
            CreateBox(s.transform, "PostFR", new Vector3(hw, 1.2f, hd), new Vector3(0.14f, 2.4f, 0.14f), _scaffoldMat);
            CreateBox(s.transform, "PostBL", new Vector3(-hw, 1.2f, -hd), new Vector3(0.14f, 2.4f, 0.14f), _scaffoldMat);
            CreateBox(s.transform, "PostBR", new Vector3(hw, 1.2f, -hd), new Vector3(0.14f, 2.4f, 0.14f), _scaffoldMat);
            CreateBox(s.transform, "RailF", new Vector3(0f, 1.6f, hd), new Vector3(w * 0.92f, 0.12f, 0.12f), _scaffoldMat);
            CreateBox(s.transform, "RailB", new Vector3(0f, 1.6f, -hd), new Vector3(w * 0.92f, 0.12f, 0.12f), _scaffoldMat);
            return s;
        }

        private Vector3 GetFootprintWorldCenter(GridCoord origin, int width, int height)
        {
            float sumElev = 0f;
            int count = 0;
            for (int dz = 0; dz < height; dz++)
            {
                for (int dx = 0; dx < width; dx++)
                {
                    GridCoord c = new GridCoord(origin.X + dx, origin.Z + dz);
                    if (_grid.TryGetCell(c, out GridCell cell))
                    {
                        sumElev += cell.Elevation;
                        count++;
                    }
                }
            }

            float avgElev = count > 0 ? sumElev / count : 0f;
            float worldX = (origin.X + width * 0.5f) * _grid.CellSize;
            float worldZ = (origin.Z + height * 0.5f) * _grid.CellSize;
            return new Vector3(worldX, avgElev, worldZ);
        }

        private void CreateMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) urpLit = Shader.Find("Standard");

            _stoneMat = MakeMat(urpLit, new Color(0.56f, 0.55f, 0.50f), 0.12f);
            _plasterMat = MakeMat(urpLit, new Color(0.87f, 0.81f, 0.69f), 0.06f);
            _timberMat = MakeMat(urpLit, new Color(0.39f, 0.26f, 0.16f), 0.08f);
            _terracottaMat = MakeMat(urpLit, new Color(0.69f, 0.34f, 0.21f), 0.14f);
            _shingleMat = MakeMat(urpLit, new Color(0.37f, 0.30f, 0.23f), 0.09f);
            _slateMat = MakeMat(urpLit, new Color(0.33f, 0.36f, 0.40f), 0.18f);
            _plankMat = MakeMat(urpLit, new Color(0.75f, 0.58f, 0.36f), 0.10f);
            _bannerMat = MakeMat(urpLit, new Color(0.68f, 0.16f, 0.14f), 0.10f);
            _scaffoldMat = MakeMat(urpLit, new Color(0.65f, 0.51f, 0.32f), 0.08f);
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localScale = scale;
            Collider col = part.GetComponent<Collider>();
            if (col != null) Destroy(col);
            part.GetComponent<Renderer>().sharedMaterial = mat;
            return part;
        }

        private static Material MakeMat(Shader shader, Color color, float smoothness)
        {
            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }
    }
}
