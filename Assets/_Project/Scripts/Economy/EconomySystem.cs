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
        UnknownBlueprint = 5,
        EntranceFlagBlocked = 6
    }

    /// <summary>
    /// Pure C# economy simulation driven by physical Flag-to-Flag goods delivery.
    /// Headquarters dispatches construction materials and raw inputs onto its Flag;
    /// gatherers and processors place produced goods onto their Flags for carriers to transport.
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
        private readonly Dictionary<int, BuildingInstance> _buildingsById = new Dictionary<int, BuildingInstance>();

        private int _nextBuildingId = 1;
        private float _dispatchCooldown;

        public BuildingInstance Headquarters { get; private set; }
        public IReadOnlyList<BuildingBlueprint> BuildableBlueprints => _buildableBlueprints;
        public IReadOnlyList<BuildingInstance> Buildings => _buildings;

        public EconomySystem(WorldGrid world, RoadNetwork roadNetwork, EventBus eventBus)
        {
            _world = world;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;
            RegisterDefaultBlueprints();
            _eventBus?.Subscribe<GoodDeliveredEvent>(OnGoodDelivered);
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
                    new ResourceAmount(ResourceIds.Planks, 3)
                },
                constructionSeconds: 4.5f,
                workIntervalSeconds: 5.0f,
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
                    new ResourceAmount(ResourceIds.Planks, 4),
                    new ResourceAmount(ResourceIds.Stone, 2)
                },
                constructionSeconds: 5.5f,
                workIntervalSeconds: 4.5f,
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
                    new ResourceAmount(ResourceIds.Planks, 3)
                },
                constructionSeconds: 5.0f,
                workIntervalSeconds: 5.5f,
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

        public BuildingInstance GetBuilding(int instanceId)
        {
            return _buildingsById.TryGetValue(instanceId, out BuildingInstance b) ? b : null;
        }

        public void InitializeStartingSettlement(GridCoord hqOrigin)
        {
            AddStock(ResourceIds.Timber, 8);
            AddStock(ResourceIds.Planks, 20);
            AddStock(ResourceIds.Stone, 10);

            BuildingBlueprint hqBp = GetBlueprint("headquarters");
            if (hqBp == null) return;

            // Clear HQ footprint and entrance flag cell cleanly on the central meadow.
            for (int dz = -1; dz < hqBp.FootprintHeight; dz++)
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

            if (TryPlaceBuilding("headquarters", hqOrigin, prebuilt: true, out BuildingInstance hq))
            {
                Headquarters = hq;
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
                    if (!cell.IsBuildable || _roadNetwork.GetFlagAt(c) != null)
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

            // Validate front entrance Flag position (1 cell south of building entrance).
            GridCoord flagCoord = BuildingInstance.GetEntranceFlagCoord(origin, bp);
            if (!_world.TryGetCell(flagCoord, out GridCell flagCell))
            {
                return PlacementValidationResult.EntranceFlagBlocked;
            }
            if (flagCell.Terrain == TerrainType.Water || flagCell.BuildingId >= 0)
            {
                return PlacementValidationResult.EntranceFlagBlocked;
            }
            FlagNode existingFlag = _roadNetwork.GetFlagAt(flagCoord);
            if (existingFlag != null && existingFlag.AttachedBuildingId >= 0)
            {
                return PlacementValidationResult.EntranceFlagBlocked;
            }
            if (existingFlag == null && flagCell.ResourceNode != ResourceNodeType.None)
            {
                return PlacementValidationResult.EntranceFlagBlocked;
            }

            // Allow placing a construction site even if materials will arrive shortly, as long as checkCost isn't enforced strictly.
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

            // Settlers 2 style: you can place a building site anytime; materials are physically carried from HQ once connected!
            PlacementValidationResult check = ValidatePlacement(bp, origin, checkCost: false);
            if (check != PlacementValidationResult.Valid)
            {
                return false;
            }

            int id = _nextBuildingId++;
            BuildingInstance instance = new BuildingInstance(id, bp, origin, prebuilt);

            // Spawn mandatory Settlers-style entrance Flag in front of the building!
            FlagNode entranceFlag = _roadNetwork.PlaceOrGetFlag(instance.EntranceFlagCoord, attachedBuildingId: id);
            if (entranceFlag == null)
            {
                return false;
            }
            instance.EntranceFlagId = entranceFlag.FlagId;

            _buildings.Add(instance);
            _buildingsById[id] = instance;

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

        public int CountUnconnectedBuildings()
        {
            if (Headquarters == null) return 0;
            int count = 0;
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.InstanceId == Headquarters.InstanceId) continue;
                if (!_roadNetwork.AreFlagsConnected(Headquarters.EntranceFlagId, b.EntranceFlagId))
                {
                    count++;
                }
            }
            return count;
        }

        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            _dispatchCooldown -= fixedDeltaTime;
            if (_dispatchCooldown <= 0f)
            {
                _dispatchCooldown = 0.8f;
                DispatchHeadquartersGoods();
            }

            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.State == BuildingState.Paused) continue;

                if (b.State == BuildingState.UnderConstruction)
                {
                    TickConstruction(b, fixedDeltaTime);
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

        /// <summary>
        /// Dispatches physical Planks/Stone to connected construction sites and Timber to connected Sawmills
        /// by placing GoodItems onto Headquarters' entrance Flag for carriers to haul.
        /// </summary>
        private void DispatchHeadquartersGoods()
        {
            if (Headquarters == null) return;
            FlagNode hqFlag = _roadNetwork.GetFlag(Headquarters.EntranceFlagId);
            if (hqFlag == null || !hqFlag.HasCapacity) return;

            // Priority 1: Construction sites connected by roads to HQ.
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.State != BuildingState.UnderConstruction) continue;
                if (!_roadNetwork.AreFlagsConnected(hqFlag.FlagId, b.EntranceFlagId)) continue;

                for (int c = 0; c < b.Blueprint.ConstructionCosts.Length; c++)
                {
                    ResourceAmount cost = b.Blueprint.ConstructionCosts[c];
                    int delivered = b.GetDeliveredConstruction(cost.ResourceId);
                    int inTransit = b.GetInTransitConstruction(cost.ResourceId);
                    if (delivered + inTransit >= cost.Amount) continue;

                    if (GetStock(cost.ResourceId) > 0 && hqFlag.HasCapacity)
                    {
                        if (_roadNetwork.TrySpawnGoodAtFlag(cost.ResourceId, hqFlag.FlagId, b.EntranceFlagId, b.InstanceId))
                        {
                            AddStock(cost.ResourceId, -1);
                            b.InTransitConstruction[cost.ResourceId] = inTransit + 1;
                            return; // Dispatch one item per cycle to keep HQ flag evenly paced.
                        }
                    }
                }
            }

            // Priority 2: Active processor buildings (e.g. Sawmill needing Timber).
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.Blueprint.Role != BuildingRole.Processor) continue;
                if (b.State == BuildingState.UnderConstruction || b.State == BuildingState.Paused) continue;
                if (!_roadNetwork.AreFlagsConnected(hqFlag.FlagId, b.EntranceFlagId)) continue;

                string inputRes = b.Blueprint.InputResourceId;
                int buffered = b.GetInputCount(inputRes) + b.GetInTransitInputCount(inputRes);
                if (buffered >= 3) continue;

                if (GetStock(inputRes) > 0 && hqFlag.HasCapacity)
                {
                    if (_roadNetwork.TrySpawnGoodAtFlag(inputRes, hqFlag.FlagId, b.EntranceFlagId, b.InstanceId))
                    {
                        AddStock(inputRes, -1);
                        b.InTransitInputs[inputRes] = b.GetInTransitInputCount(inputRes) + 1;
                        return;
                    }
                }
            }
        }

        private void TickConstruction(BuildingInstance b, float dt)
        {
            if (!b.HasAllConstructionMaterials())
            {
                return;
            }

            float duration = b.Blueprint.ConstructionSeconds > 0.1f ? b.Blueprint.ConstructionSeconds : 1f;
            b.ConstructionProgress += dt / duration;
            if (b.ConstructionProgress >= 1f)
            {
                b.ConstructionProgress = 1f;
                b.State = BuildingState.Active;
                _eventBus?.Publish(new BuildingCompletedEvent(b));
            }
        }

        private void TickGatherer(BuildingInstance building, float dt)
        {
            FlagNode myFlag = _roadNetwork.GetFlag(building.EntranceFlagId);
            if (myFlag == null || !myFlag.HasCapacity)
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            // Must be connected by road to a valid destination (e.g. Sawmill or HQ).
            if (!FindDestinationForOutput(building.EntranceFlagId, building.Blueprint.OutputResourceId, out int destFlagId, out int destBuildingId))
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            building.WorkTimer += dt;
            if (building.WorkTimer < building.Blueprint.WorkIntervalSeconds)
            {
                building.State = BuildingState.Active;
                return;
            }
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

            for (int n = 0; n < harvest; n++)
            {
                if (_roadNetwork.TrySpawnGoodAtFlag(building.Blueprint.OutputResourceId, building.EntranceFlagId, destFlagId, destBuildingId))
                {
                    ReserveInTransitIfBuildingInput(destBuildingId, building.Blueprint.OutputResourceId);
                }
            }

            building.TotalProduced += harvest;
            _eventBus?.Publish(new ResourceHarvestedEvent(building.InstanceId, targetCell.Coord, building.Blueprint.OutputResourceId, harvest));
        }

        private void TickProcessor(BuildingInstance building, float dt)
        {
            BuildingBlueprint bp = building.Blueprint;
            FlagNode myFlag = _roadNetwork.GetFlag(building.EntranceFlagId);

            if (building.GetInputCount(bp.InputResourceId) < bp.InputAmount || myFlag == null || !myFlag.HasCapacity)
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            if (!FindDestinationForOutput(building.EntranceFlagId, bp.OutputResourceId, out int destFlagId, out int destBuildingId))
            {
                building.State = BuildingState.WaitingForResources;
                return;
            }

            building.State = BuildingState.Active;
            building.WorkTimer += dt;
            if (building.WorkTimer < bp.WorkIntervalSeconds) return;
            building.WorkTimer = 0f;

            building.InputBuffer[bp.InputResourceId] = building.GetInputCount(bp.InputResourceId) - bp.InputAmount;

            for (int n = 0; n < bp.OutputAmount; n++)
            {
                if (FindDestinationForOutput(building.EntranceFlagId, bp.OutputResourceId, out int dFlag, out int dBld))
                {
                    if (_roadNetwork.TrySpawnGoodAtFlag(bp.OutputResourceId, building.EntranceFlagId, dFlag, dBld))
                    {
                        ReserveInTransitIfBuildingInput(dBld, bp.OutputResourceId);
                    }
                }
            }

            building.TotalProduced += bp.OutputAmount;
        }

        private bool FindDestinationForOutput(int sourceFlagId, string resourceId, out int destFlagId, out int destBuildingId)
        {
            // 1. Prefer sending directly to a connected construction site needing this resource!
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.State != BuildingState.UnderConstruction) continue;
                if (b.EntranceFlagId == sourceFlagId) continue;
                if (!_roadNetwork.AreFlagsConnected(sourceFlagId, b.EntranceFlagId)) continue;

                for (int c = 0; c < b.Blueprint.ConstructionCosts.Length; c++)
                {
                    ResourceAmount cost = b.Blueprint.ConstructionCosts[c];
                    if (cost.ResourceId == resourceId &&
                        b.GetDeliveredConstruction(resourceId) + b.GetInTransitConstruction(resourceId) < cost.Amount)
                    {
                        destFlagId = b.EntranceFlagId;
                        destBuildingId = b.InstanceId;
                        return true;
                    }
                }
            }

            // 2. Prefer sending raw input directly to a connected processor (e.g. Timber -> Sawmill)!
            for (int i = 0; i < _buildings.Count; i++)
            {
                BuildingInstance b = _buildings[i];
                if (b.Blueprint.Role != BuildingRole.Processor) continue;
                if (b.State == BuildingState.UnderConstruction || b.State == BuildingState.Paused) continue;
                if (b.Blueprint.InputResourceId != resourceId) continue;
                if (b.GetInputCount(resourceId) + b.GetInTransitInputCount(resourceId) >= 3) continue;
                if (!_roadNetwork.AreFlagsConnected(sourceFlagId, b.EntranceFlagId)) continue;

                destFlagId = b.EntranceFlagId;
                destBuildingId = b.InstanceId;
                return true;
            }

            // 3. Fallback: route to Headquarters stockpile.
            if (Headquarters != null && _roadNetwork.AreFlagsConnected(sourceFlagId, Headquarters.EntranceFlagId))
            {
                destFlagId = Headquarters.EntranceFlagId;
                destBuildingId = Headquarters.InstanceId;
                return true;
            }

            destFlagId = -1;
            destBuildingId = -1;
            return false;
        }

        private void ReserveInTransitIfBuildingInput(int destBuildingId, string resourceId)
        {
            BuildingInstance target = GetBuilding(destBuildingId);
            if (target == null || target == Headquarters) return;

            if (target.State == BuildingState.UnderConstruction)
            {
                target.InTransitConstruction[resourceId] = target.GetInTransitConstruction(resourceId) + 1;
            }
            else if (target.Blueprint.Role == BuildingRole.Processor && target.Blueprint.InputResourceId == resourceId)
            {
                target.InTransitInputs[resourceId] = target.GetInTransitInputCount(resourceId) + 1;
            }
        }

        private void OnGoodDelivered(GoodDeliveredEvent evt)
        {
            BuildingInstance target = GetBuilding(evt.BuildingId);
            if (target == null || target == Headquarters)
            {
                AddStock(evt.Good.ResourceId, 1);
                return;
            }

            string res = evt.Good.ResourceId;
            if (target.State == BuildingState.UnderConstruction)
            {
                target.DeliveredConstruction[res] = target.GetDeliveredConstruction(res) + 1;
                int inTransit = target.GetInTransitConstruction(res);
                target.InTransitConstruction[res] = inTransit > 0 ? inTransit - 1 : 0;
            }
            else if (target.Blueprint.Role == BuildingRole.Processor && target.Blueprint.InputResourceId == res)
            {
                target.InputBuffer[res] = target.GetInputCount(res) + 1;
                int inTransit = target.GetInTransitInputCount(res);
                target.InTransitInputs[res] = inTransit > 0 ? inTransit - 1 : 0;
            }
            else
            {
                // Overflow fallback directly into global stockpile.
                AddStock(res, 1);
            }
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
