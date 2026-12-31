using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Economy
{
    public readonly struct ResourceAmount
    {
        public readonly string ResourceId;
        public readonly int Amount;

        public ResourceAmount(string resourceId, int amount)
        {
            ResourceId = resourceId;
            Amount = amount;
        }
    }

    public enum PlacementValidationResult
    {
        Valid = 0,
        OutOfBounds = 1,
        BlockedByTerrainOrObject = 2,
        SlopeTooSteep = 3,
        InsufficientResources = 4,
        UnknownBlueprint = 5
    }

    /// <summary>
    /// Pure C# economy simulation module managing blueprints, stockpiles, construction,
    /// natural resource gathering (Woodcutter, Stonecutter), and processing (Sawmill).
    /// </summary>
    public sealed class EconomySystem : ISimulatable
    {
        private readonly WorldGrid _world;
        private readonly RoadNetwork _roadNetwork;
        private readonly EventBus _eventBus;

        private readonly Dictionary<string, int> _stockpile = new Dictionary<string, int>();
        private readonly Dictionary<string, BuildingBlueprint> _blueprints = new Dictionary<string, BuildingBlueprint>();
        private readonly List<BuildingBlueprint> _buildableBlueprints = new List<BuildingBlueprint>();
        private readonly List<BuildingInstance> _buildings = new List<BuildingInstance>();

        private int _nextBuildingId = 1;

        public IReadOnlyList<BuildingBlueprint> BuildableBlueprints => _buildableBlueprints;
        public IReadOnlyList<BuildingInstance> Buildings => _buildings;

        public EconomySystem(WorldGrid world, RoadNetwork roadNetwork, EventBus eventBus)
        {
            _world = world;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;
            RegisterDefaultBlueprints();
        }

        public void RegisterDefaultBlueprints()
        {
            _blueprints.Clear();
            _buildableBlueprints.Clear();

            RegisterBlueprint(new BuildingBlueprint(
                buildingId: "headquarters",
                displayName: "Hlavni hrad",
                role: BuildingRole.Headquarters,
                footprintWidth: 3,
                footprintHeight: 3,
                maxSlopeDelta: 0.9f,
                constructionCosts: new ResourceAmount[0],
                constructionSeconds: 0f
            ), buildableByPlayer: false);

            RegisterBlueprint(new BuildingBlueprint(
                buildingId: "woodcutter",
                displayName: "Drevorubec",
                role: BuildingRole.Gatherer,
                footprintWidth: 2,
                footprintHeight: 2,
                maxSlopeDelta: 0.75f,
                constructionCosts: new ResourceAmount[]
                {
                    new ResourceAmount(ResourceIds.Planks, 4)
                },
                constructionSeconds: 6f,
                workIntervalSeconds: 4.5f,
                gatherNodeType: ResourceNodeType.Timber,
                gatherRadius: 9,
                outputResourceId: ResourceIds.Timber,
                outputAmount: 1
            ), buildableByPlayer: true);

            RegisterBlueprint(new BuildingBlueprint(
                buildingId: "sawmill",
                displayName: "Pila",
                role: BuildingRole.Processor,
                footprintWidth: 2,
                footprintHeight: 3,
                maxSlopeDelta: 0.75f,
                constructionCosts: new ResourceAmount[]
                {
                    new ResourceAmount(ResourceIds.Planks, 6),
                    new ResourceAmount(ResourceIds.Stone, 2)
                },
                constructionSeconds: 8f,
                workIntervalSeconds: 4.0f,
                inputResourceId: ResourceIds.Timber,
                inputAmount: 1,
                outputResourceId: ResourceIds.Planks,
                outputAmount: 2
            ), buildableByPlayer: true);

            RegisterBlueprint(new BuildingBlueprint(
                buildingId: "stonecutter",
                displayName: "Kamenik",
                role: BuildingRole.Gatherer,
                footprintWidth: 2,
                footprintHeight: 2,
                maxSlopeDelta: 0.85f,
                constructionCosts: new ResourceAmount[]
                {
                    new ResourceAmount(ResourceIds.Planks, 5)
                },
                constructionSeconds: 7f,
                workIntervalSeconds: 5.0f,
                gatherNodeType: ResourceNodeType.Stone,
                gatherRadius: 12,
                outputResourceId: ResourceIds.Stone,
                outputAmount: 1
            ), buildableByPlayer: true);
        }

        public void RegisterBlueprint(BuildingBlueprint blueprint, bool buildableByPlayer)
        {
            if (blueprint == null) return;
            _blueprints[blueprint.BuildingId] = blueprint;
            if (buildableByPlayer)
            {
                _buildableBlueprints.Add(blueprint);
            }
        }

        public BuildingBlueprint GetBlueprint(string buildingId)
        {
            return _blueprints.TryGetValue(buildingId, out BuildingBlueprint bp) ? bp : null;
        }

        public void InitializeStartingSettlement(GridCoord hqOrigin)
        {
            AddStock(ResourceIds.Timber, 8);
            AddStock(ResourceIds.Planks, 20);
            AddStock(ResourceIds.Stone, 10);

            // Ensure the starter clearing under the HQ is flat meadow without blocking props.
            BuildingBlueprint hqBp = GetBlueprint("headquarters");
            if (hqBp != null)
            {
                for (int dz = 0; dz < hqBp.FootprintHeight; dz++)
                {
                    for (int dx = 0; dx < hqBp.FootprintWidth; dx++)
                    {
                        GridCoord c = new GridCoord(hqOrigin.X + dx, hqOrigin.Z + dz);
                        if (_world.TryGetCell(c, out GridCell cell))
                        {
                            cell.Terrain = TerrainType.Meadow;
                            cell.ResourceNode = ResourceNodeType.None;
                            cell.ResourceAmount = 0;
                            cell.BuildingId = -1;
                            _world.NotifyCellChanged(c);
                        }
                    }
                }

                TryPlaceBuilding("headquarters", hqOrigin, prebuilt: true, out _);
            }
        }

        public int GetStock(string resourceId)
        {
            return _stockpile.TryGetValue(resourceId, out int amount) ? amount : 0;
        }

        public void AddStock(string resourceId, int delta)
        {
            if (string.IsNullOrEmpty(resourceId) || delta == 0) return;
            int previous = GetStock(resourceId);
            int next = previous + delta;
            if (next < 0) next = 0;
            _stockpile[resourceId] = next;
            _eventBus?.Publish(new StockpileChangedEvent(resourceId, next, next - previous));
        }

        public bool CanAfford(BuildingBlueprint bp)
        {
            if (bp == null) return false;
            for (int i = 0; i < bp.ConstructionCosts.Length; i++)
            {
                ResourceAmount cost = bp.ConstructionCosts[i];
                if (GetStock(cost.ResourceId) < cost.Amount)
                {
                    return false;
                }
            }
            return true;
        }

        public PlacementValidationResult ValidatePlacement(BuildingBlueprint bp, GridCoord origin, bool checkCost = true)
        {
            if (bp == null) return PlacementValidationResult.UnknownBlueprint;

            float minElev = float.MaxValue;
            float maxElev = float.MinValue;

            for (int dz = 0; dz < bp.FootprintHeight; dz++)
            {
                for (int dx = 0; dx < bp.FootprintWidth; dx++)
                {
                    GridCoord c = new GridCoord(origin.X + dx, origin.Z + dz);
                    if (!_world.IsInBounds(c))
                    {
                        return PlacementValidationResult.OutOfBounds;
                    }

                    GridCell cell = _world.GetCell(c);
                    if (!cell.IsBuildable)
                    {
                        return PlacementValidationResult.BlockedByTerrainOrObject;
                    }

                    if (cell.Elevation < minElev) minElev = cell.Elevation;
                    if (cell.Elevation > maxElev) maxElev = cell.Elevation;
                }
            }

            if ((maxElev - minElev) > bp.MaxSlopeDelta)
            {
                return PlacementValidationResult.SlopeTooSteep;
            }

            if (checkCost && !CanAfford(bp))
            {
                return PlacementValidationResult.InsufficientResources;
            }

            return PlacementValidationResult.Valid;
        }

        public bool TryPlaceBuilding(string buildingId, GridCoord origin, bool prebuilt, out BuildingInstance placed)
        {
            placed = null;
            BuildingBlueprint bp = GetBlueprint(buildingId);
            if (bp == null) return false;

            PlacementValidationResult check = ValidatePlacement(bp, origin, checkCost: !prebuilt);
            if (check != PlacementValidationResult.Valid)
            {
                return false;
            }

            if (!prebuilt)
            {
                for (int i = 0; i < bp.ConstructionCosts.Length; i++)
                {
                    ResourceAmount cost = bp.ConstructionCosts[i];
                    AddStock(cost.ResourceId, -cost.Amount);
                }
            }

            int id = _nextBuildingId++;
            BuildingInstance instance = new BuildingInstance(id, bp, origin, prebuilt);
            _buildings.Add(instance);

            for (int dz = 0; dz < bp.FootprintHeight; dz++)
            {
                for (int dx = 0; dx < bp.FootprintWidth; dx++)
                {
                    GridCoord c = new GridCoord(origin.X + dx, origin.Z + dz);
                    GridCell cell = _world.GetCell(c);
                    cell.BuildingId = id;
                    cell.OwnerFactionId = 1;
                    _world.NotifyCellChanged(c);
                }
            }

            placed = instance;
            _eventBus?.Publish(new BuildingPlacedEvent(instance));
            if (prebuilt)
            {
                _eventBus?.Publish(new BuildingCompletedEvent(instance));
            }
            return true;
        }

        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.State == BuildingState.Paused) continue;

                if (b.State == BuildingState.UnderConstruction)
                {
                    float duration = b.Blueprint.ConstructionSeconds > 0.1f ? b.Blueprint.ConstructionSeconds : 1f;
                    b.ConstructionProgress += fixedDeltaTime / duration;
                    if (b.ConstructionProgress >= 1f)
                    {
                        b.ConstructionProgress = 1f;
                        b.State = BuildingState.Active;
                        _eventBus?.Publish(new BuildingCompletedEvent(b));
                    }
                    continue;
                }

                if (b.Blueprint.Role == BuildingRole.Gatherer)
                {
                    TickGatherer(b, fixedDeltaTime);
                }
                else if (b.Blueprint.Role == BuildingRole.Processor)
                {
                    TickProcessor(b, fixedDeltaTime);
                }
            }
        }

        private void TickGatherer(BuildingInstance building, float dt)
        {
            building.WorkTimer += dt;
            if (building.WorkTimer < building.Blueprint.WorkIntervalSeconds) return;
            building.WorkTimer = 0f;

            GridCell targetCell = FindNearestResourceNode(building.CenterCoord, building.Blueprint.GatherNodeType, building.Blueprint.GatherRadius);
            if (targetCell == null)
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            building.State = BuildingState.Active;
            int harvest = building.Blueprint.OutputAmount;
            if (targetCell.ResourceAmount < harvest) harvest = targetCell.ResourceAmount;

            targetCell.ResourceAmount -= harvest;
            if (targetCell.ResourceAmount <= 0)
            {
                targetCell.ResourceAmount = 0;
                targetCell.ResourceNode = ResourceNodeType.None;
                if (targetCell.Terrain == TerrainType.ForestFloor)
                {
                    targetCell.Terrain = TerrainType.Meadow;
                }
                _world.NotifyCellChanged(targetCell.Coord);
            }

            AddStock(building.Blueprint.OutputResourceId, harvest);
            building.TotalProduced += harvest;
            _eventBus?.Publish(new ResourceHarvestedEvent(building.InstanceId, targetCell.Coord, building.Blueprint.OutputResourceId, harvest));
        }

        private void TickProcessor(BuildingInstance building, float dt)
        {
            BuildingBlueprint bp = building.Blueprint;
            if (GetStock(bp.InputResourceId) < bp.InputAmount)
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            building.State = BuildingState.Active;
            building.WorkTimer += dt;
            if (building.WorkTimer < bp.WorkIntervalSeconds) return;
            building.WorkTimer = 0f;

            AddStock(bp.InputResourceId, -bp.InputAmount);
            AddStock(bp.OutputResourceId, bp.OutputAmount);
            building.TotalProduced += bp.OutputAmount;
        }

        private GridCell FindNearestResourceNode(GridCoord center, ResourceNodeType nodeType, int radius)
        {
            GridCell best = null;
            int bestDistSq = int.MaxValue;

            int minX = center.X - radius;
            int maxX = center.X + radius;
            int minZ = center.Z - radius;
            int maxZ = center.Z + radius;

            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (!_world.IsInBounds(x, z)) continue;
                    GridCell cell = _world.GetCell(x, z);
                    if (cell.ResourceNode != nodeType || cell.ResourceAmount <= 0) continue;

                    int dx = x - center.X;
                    int dz = z - center.Z;
                    int distSq = dx * dx + dz * dz;
                    if (distSq <= radius * radius && distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = cell;
                    }
                }
            }

            return best;
        }
    }
}
