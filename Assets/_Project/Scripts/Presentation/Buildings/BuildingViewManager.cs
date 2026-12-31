using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Presentation.World;
using TheWarOfLogistic.World;
using UnityEngine;

namespace TheWarOfLogistic.Presentation.Buildings
{
    /// <summary>
    /// Renders all simulated BuildingInstances as crisp 2.5D isometric painted sprites
    /// (cut directly from the approved Concept 2 building illustrations) with construction-reveal shader
    /// and real-time ground shadows. Keeps optional 3D prefab override support for future upgrades.
    /// </summary>
    public sealed class BuildingViewManager : MonoBehaviour
    {
        private sealed class ActiveBuildingVisual
        {
            public BuildingInstance Instance;
            public GameObject Root;
            public Material SpriteMaterial;
            public bool IsCustom3D;
            public GameObject CustomModel;
        }

        private WorldGrid _grid;
        private EventBus _eventBus;
        private readonly Dictionary<string, GameObject> _customPrefabs = new Dictionary<string, GameObject>();
        private readonly Dictionary<int, ActiveBuildingVisual> _visuals = new Dictionary<int, ActiveBuildingVisual>();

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
            foreach (ActiveBuildingVisual vis in _visuals.Values)
            {
                if (vis.Instance.State == BuildingState.UnderConstruction)
                {
                    // Show base foundation (18%) while awaiting materials, rising smoothly to 100% as built.
                    float matRatio = ComputeMaterialDeliveryRatio(vis.Instance);
                    float visualProgress = Mathf.Lerp(0.18f, 0.42f, matRatio) + vis.Instance.ConstructionProgress * 0.58f;
                    visualProgress = Mathf.Clamp(visualProgress, 0.18f, 0.99f);

                    if (vis.SpriteMaterial != null && vis.SpriteMaterial.HasProperty("_BuildProgress"))
                    {
                        vis.SpriteMaterial.SetFloat("_BuildProgress", visualProgress);
                    }
                    else if (vis.IsCustom3D && vis.CustomModel != null)
                    {
                        vis.CustomModel.transform.localScale = new Vector3(1f, visualProgress, 1f);
                    }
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
                if (vis.SpriteMaterial != null && vis.SpriteMaterial.HasProperty("_BuildProgress"))
                {
                    vis.SpriteMaterial.SetFloat("_BuildProgress", 1.0f);
                }
                if (vis.IsCustom3D && vis.CustomModel != null)
                {
                    vis.CustomModel.transform.localScale = Vector3.one;
                }
            }
        }

        private void SpawnBuildingVisual(BuildingInstance instance)
        {
            if (_visuals.ContainsKey(instance.InstanceId)) return;

            BuildingBlueprint bp = instance.Blueprint;
            Vector3 centerWorld = GetFootprintWorldCenter(instance.OriginCoord, bp.FootprintWidth, bp.FootprintHeight);

            GameObject root = new GameObject($"Building_{bp.BuildingId}_{instance.InstanceId}");
            root.transform.SetParent(transform, false);
            root.transform.position = centerWorld;

            // Optional 3D model override if user later imports FBX/GLB models.
            if (_customPrefabs.TryGetValue(bp.BuildingId, out GameObject customPrefab) && customPrefab != null)
            {
                GameObject model = Instantiate(customPrefab, root.transform);
                model.transform.localPosition = Vector3.zero;
                _visuals[instance.InstanceId] = new ActiveBuildingVisual
                {
                    Instance = instance,
                    Root = root,
                    IsCustom3D = true,
                    CustomModel = model
                };
                return;
            }

            // Soft painterly contact shadow grounding the building onto the meadow.
            float shadowW = bp.FootprintWidth * _grid.CellSize * 1.48f;
            float shadowD = bp.FootprintHeight * _grid.CellSize * 1.18f;
            IsometricSpriteUtility.CreateGroundShadow(root.transform, shadowW, shadowD, new Vector3(0.24f, 0.03f, -0.24f));

            // 2.5D Isometric Painted Sprite sized exactly to match the projected diamond width of the square grid footprint!
            float projectedWidth = (bp.FootprintWidth + bp.FootprintHeight) * _grid.CellSize * 0.74f;
            string spritePath = GetBuildingSpritePath(bp.BuildingId);

            IsometricSpriteUtility.CreateSpriteCard(
                name: $"{bp.BuildingId}_Sprite",
                parent: root.transform,
                resourcesPath: spritePath,
                worldWidth: projectedWidth,
                useBuildingDiamondAnchor: true,
                sharedMaterial: false, // Per-instance material so _BuildProgress animates independently!
                castShadows: false,
                out Material spriteMat
            );

            if (spriteMat != null && spriteMat.HasProperty("_BuildProgress"))
            {
                spriteMat.SetFloat("_BuildProgress", instance.State == BuildingState.UnderConstruction ? 0.18f : 1.0f);
            }

            _visuals[instance.InstanceId] = new ActiveBuildingVisual
            {
                Instance = instance,
                Root = root,
                SpriteMaterial = spriteMat,
                IsCustom3D = false
            };
        }

        public static string GetBuildingSpritePath(string buildingId)
        {
            switch (buildingId)
            {
                case "headquarters": return "Sprites/Buildings/headquarters";
                case "woodcutter":   return "Sprites/Buildings/woodcutter";
                case "sawmill":      return "Sprites/Buildings/sawmill";
                case "stonecutter":  return "Sprites/Buildings/stonecutter";
                default:             return "Sprites/Buildings/woodcutter";
            }
        }

        private static float ComputeMaterialDeliveryRatio(BuildingInstance b)
        {
            int required = 0;
            int delivered = 0;
            for (int i = 0; i < b.Blueprint.ConstructionCosts.Length; i++)
            {
                ResourceAmount c = b.Blueprint.ConstructionCosts[i];
                required += c.Amount;
                delivered += Mathf.Min(c.Amount, b.GetDeliveredConstruction(c.ResourceId));
            }
            return required > 0 ? (delivered / (float)required) : 1f;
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
    }
}
