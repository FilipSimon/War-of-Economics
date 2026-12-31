using System;
using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Logistics
{
    /// <summary>
    /// Settlers 2-inspired Flag & Auto-Routed Road Logistics System.
    /// - Every building has a Flag in front of its entrance; players can also place standalone junction Flags.
    /// - Connecting Flag A -> Flag B automatically builds the optimal A* road segment between them.
    /// - Each road segment automatically spawns a CarrierAgent relaying goods from Flag to Flag.
    /// </summary>
    public sealed class RoadNetwork : ISimulatable
    {
        private readonly WorldGrid _world;
        private readonly EventBus _eventBus;

        private readonly Dictionary<int, FlagNode> _flagsById = new Dictionary<int, FlagNode>();
        private readonly Dictionary<GridCoord, FlagNode> _flagsByCoord = new Dictionary<GridCoord, FlagNode>();
        private readonly Dictionary<int, RoadSegment> _segmentsById = new Dictionary<int, RoadSegment>();
        private readonly List<RoadSegment> _segments = new List<RoadSegment>();
        private readonly List<CarrierAgent> _carriers = new List<CarrierAgent>();
        private readonly HashSet<GridCoord> _roadCells = new HashSet<GridCoord>();

        private int _nextFlagId = 1;
        private int _nextSegmentId = 1;
        private int _nextCarrierId = 1;
        private int _nextGoodId = 1;

        public int FlagCount => _flagsById.Count;
        public int SegmentCount => _segments.Count;
        public int RoadCellCount => _roadCells.Count;
        public int CarrierCount => _carriers.Count;

        public IEnumerable<FlagNode> AllFlags => _flagsById.Values;
        public IReadOnlyList<RoadSegment> AllSegments => _segments;
        public IReadOnlyList<CarrierAgent> AllCarriers => _carriers;

        public RoadNetwork(WorldGrid world, EventBus eventBus)
        {
            _world = world;
            _eventBus = eventBus;
        }

        public FlagNode GetFlag(int flagId)
        {
            return _flagsById.TryGetValue(flagId, out FlagNode f) ? f : null;
        }

        public FlagNode GetFlagAt(GridCoord coord)
        {
            return _flagsByCoord.TryGetValue(coord, out FlagNode f) ? f : null;
        }

        public RoadSegment GetSegment(int segmentId)
        {
            return _segmentsById.TryGetValue(segmentId, out RoadSegment s) ? s : null;
        }

        public bool CanPlaceStandaloneFlag(GridCoord coord)
        {
            if (!_world.TryGetCell(coord, out GridCell cell)) return false;
            if (_flagsByCoord.ContainsKey(coord)) return false;
            if (cell.Terrain == TerrainType.Water || cell.BuildingId >= 0) return false;
            if (cell.ResourceNode != ResourceNodeType.None) return false;
            return true;
        }

        /// <summary>
        /// Creates a standalone Flag (or returns existing Flag at coord).
        /// </summary>
        public FlagNode PlaceOrGetFlag(GridCoord coord, int attachedBuildingId = -1)
        {
            if (_flagsByCoord.TryGetValue(coord, out FlagNode existing))
            {
                if (attachedBuildingId >= 0 && existing.AttachedBuildingId < 0)
                {
                    existing.AttachedBuildingId = attachedBuildingId;
                }
                return existing;
            }

            if (!_world.TryGetCell(coord, out GridCell cell)) return null;
            if (cell.Terrain == TerrainType.Water || cell.BuildingId >= 0) return null;

            // Clear minor obstacle if attaching a mandatory building entrance flag.
            if (attachedBuildingId >= 0 && cell.ResourceNode != ResourceNodeType.None)
            {
                cell.ResourceNode = ResourceNodeType.None;
                cell.ResourceAmount = 0;
            }
            else if (cell.ResourceNode != ResourceNodeType.None)
            {
                return null;
            }

            FlagNode flag = new FlagNode(_nextFlagId++, coord, attachedBuildingId);
            _flagsById[flag.FlagId] = flag;
            _flagsByCoord[coord] = flag;

            if (!cell.HasRoad)
            {
                cell.Terrain = TerrainType.DirtRoad;
            }
            _roadCells.Add(coord);
            _world.NotifyCellChanged(coord);
            _eventBus?.Publish(new FlagPlacedEvent(flag));
            return flag;
        }

        /// <summary>
        /// Computes an A* preview path between a starting Flag and a destination coordinate/Flag.
        /// </summary>
        public List<GridCoord> PreviewRoadPath(int startFlagId, GridCoord targetCoord)
        {
            FlagNode startFlag = GetFlag(startFlagId);
            if (startFlag == null) return null;
            if (startFlag.Coord == targetCoord) return null;
            if (!_world.TryGetCell(targetCoord, out GridCell targetCell)) return null;
            if (targetCell.Terrain == TerrainType.Water || targetCell.BuildingId >= 0) return null;
            if (!_flagsByCoord.ContainsKey(targetCoord) && targetCell.ResourceNode != ResourceNodeType.None) return null;

            return GridPathfinder.FindPath(
                startFlag.Coord,
                targetCoord,
                _world.Width,
                _world.Height,
                isPassable: c => IsRoadBuildableCell(c, startFlag.Coord, targetCoord),
                stepCost: c => GetRoadBuildCost(c)
            );
        }

        /// <summary>
        /// Automatically builds a road segment from startFlagId to targetCoord.
        /// If no Flag exists at targetCoord yet, automatically places a new Flag there!
        /// </summary>
        public bool TryBuildAutoRoad(int startFlagId, GridCoord targetCoord, out RoadSegment createdSegment)
        {
            createdSegment = null;
            FlagNode startFlag = GetFlag(startFlagId);
            if (startFlag == null) return false;

            List<GridCoord> path = PreviewRoadPath(startFlagId, targetCoord);
            if (path == null || path.Count < 2) return false;

            FlagNode endFlag = GetFlagAt(targetCoord);
            if (endFlag == null)
            {
                endFlag = PlaceOrGetFlag(targetCoord, attachedBuildingId: -1);
                if (endFlag == null) return false;
            }

            if (AreDirectlyConnected(startFlag.FlagId, endFlag.FlagId))
            {
                return false;
            }

            RoadSegment segment = new RoadSegment(_nextSegmentId++, startFlag.FlagId, endFlag.FlagId, path, isCobble: false);
            _segmentsById[segment.SegmentId] = segment;
            _segments.Add(segment);

            startFlag.ConnectedSegmentIds.Add(segment.SegmentId);
            endFlag.ConnectedSegmentIds.Add(segment.SegmentId);

            for (int i = 0; i < path.Count; i++)
            {
                GridCoord c = path[i];
                GridCell cell = _world.GetCell(c);
                if (!cell.HasRoad)
                {
                    cell.Terrain = TerrainType.DirtRoad;
                    _roadCells.Add(c);
                    _world.NotifyCellChanged(c);
                }
            }

            // Spawn dedicated Settlers-style relay carrier on this road segment!
            CarrierAgent carrier = new CarrierAgent(_nextCarrierId++, segment.SegmentId);
            segment.Carrier = carrier;
            _carriers.Add(carrier);

            createdSegment = segment;
            _eventBus?.Publish(new RoadSegmentCreatedEvent(segment));
            _eventBus?.Publish(new CarrierSpawnedEvent(carrier, segment));
            _eventBus?.Publish(new RoadNetworkChangedEvent(endFlag.Coord));
            return true;
        }

        public bool AreFlagsConnected(int startFlagId, int destFlagId)
        {
            if (startFlagId == destFlagId) return true;
            return FindNextHopSegment(startFlagId, destFlagId) >= 0;
        }

        /// <summary>
        /// Places a new physical GoodItem onto startFlagId destined for destinationFlagId/destinationBuildingId.
        /// </summary>
        public bool TrySpawnGoodAtFlag(string resourceId, int startFlagId, int destinationFlagId, int destinationBuildingId)
        {
            FlagNode startFlag = GetFlag(startFlagId);
            if (startFlag == null || !startFlag.HasCapacity) return false;
            if (!AreFlagsConnected(startFlagId, destinationFlagId)) return false;

            GoodItem good = new GoodItem(_nextGoodId++, resourceId, startFlagId, destinationFlagId, destinationBuildingId);

            // If start and destination share the exact same flag, deliver immediately.
            if (startFlagId == destinationFlagId)
            {
                _eventBus?.Publish(new GoodDeliveredEvent(good, destinationBuildingId, destinationFlagId));
                return true;
            }

            startFlag.WaitingGoods.Add(good);
            return true;
        }

        /// <summary>
        /// Runs every fixed simulation tick: updates every CarrierAgent walking along its road segment,
        /// picking up routed goods from Flag A/B and dropping them off at the next Flag (or delivering them).
        /// </summary>
        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            for (int i = 0; i < _segments.Count; i++)
            {
                RoadSegment seg = _segments[i];
                CarrierAgent carrier = seg.Carrier;
                if (carrier == null) continue;

                UpdateCarrier(seg, carrier, fixedDeltaTime);
            }
        }

        private void UpdateCarrier(RoadSegment seg, CarrierAgent carrier, float dt)
        {
            float pathLengthCells = Math.Max(1f, seg.PathCells.Count - 1);
            float speed = carrier.BaseSpeedCellsPerSec * (seg.IsCobble ? 1.55f : 1.0f);
            float progressStep = (speed * dt) / pathLengthCells;

            if (carrier.State == CarrierState.IdleAtCenter || carrier.State == CarrierState.ReturningToCenter)
            {
                // Look for any waiting good at Flag A or Flag B whose optimal route uses THIS road segment!
                if (TryAssignPickup(seg, carrier))
                {
                    return;
                }

                if (carrier.State == CarrierState.ReturningToCenter)
                {
                    if (MoveTowards(carrier, 0.5f, progressStep))
                    {
                        carrier.State = CarrierState.IdleAtCenter;
                    }
                }
                return;
            }

            if (carrier.State == CarrierState.WalkingToPickup)
            {
                if (MoveTowards(carrier, carrier.TargetProgress, progressStep))
                {
                    FlagNode pickupFlag = GetFlag(carrier.PendingPickupFlagId);
                    int dropoffFlagId = seg.GetOtherFlagId(carrier.PendingPickupFlagId);
                    FlagNode dropoffFlag = GetFlag(dropoffFlagId);

                    GoodItem good = FindAndTakeGoodForSegment(pickupFlag, seg.SegmentId, dropoffFlag);
                    if (good != null)
                    {
                        carrier.CarriedGood = good;
                        carrier.TargetDropoffFlagId = dropoffFlagId;
                        carrier.TargetProgress = (dropoffFlagId == seg.FlagAId) ? 0f : 1f;
                        carrier.State = CarrierState.CarryingToDropoff;
                    }
                    else
                    {
                        carrier.PendingPickupFlagId = -1;
                        carrier.TargetProgress = 0.5f;
                        carrier.State = CarrierState.ReturningToCenter;
                    }
                }
                return;
            }

            if (carrier.State == CarrierState.CarryingToDropoff)
            {
                if (MoveTowards(carrier, carrier.TargetProgress, progressStep))
                {
                    GoodItem good = carrier.CarriedGood;
                    FlagNode dropoffFlag = GetFlag(carrier.TargetDropoffFlagId);

                    if (good != null && dropoffFlag != null)
                    {
                        if (dropoffFlag.FlagId == good.DestinationFlagId)
                        {
                            // Reached final destination Flag! Deliver directly into the building/stockpile.
                            good.IsBeingCarried = false;
                            good.CurrentFlagId = dropoffFlag.FlagId;
                            carrier.CarriedGood = null;
                            _eventBus?.Publish(new GoodDeliveredEvent(good, good.DestinationBuildingId, dropoffFlag.FlagId));
                        }
                        else if (dropoffFlag.HasCapacity)
                        {
                            // Drop onto intermediate relay Flag for the next segment's carrier.
                            good.IsBeingCarried = false;
                            good.CurrentFlagId = dropoffFlag.FlagId;
                            dropoffFlag.WaitingGoods.Add(good);
                            carrier.CarriedGood = null;
                        }
                        else
                        {
                            // Wait briefly at flag until space clears (authentic Settlers congestion!).
                            return;
                        }
                    }

                    carrier.PendingPickupFlagId = -1;
                    carrier.TargetDropoffFlagId = -1;

                    // Immediately check if there is return cargo waiting right here!
                    if (!TryAssignPickup(seg, carrier))
                    {
                        carrier.TargetProgress = 0.5f;
                        carrier.State = CarrierState.ReturningToCenter;
                    }
                }
            }
        }

        private bool TryAssignPickup(RoadSegment seg, CarrierAgent carrier)
        {
            FlagNode flagA = GetFlag(seg.FlagAId);
            FlagNode flagB = GetFlag(seg.FlagBId);

            bool aHasJob = HasGoodRoutedThrough(flagA, seg.SegmentId, flagB);
            bool bHasJob = HasGoodRoutedThrough(flagB, seg.SegmentId, flagA);

            if (!aHasJob && !bHasJob) return false;

            int chosenFlagId;
            if (aHasJob && bHasJob)
            {
                // Pick whichever flag the carrier is closer to.
                chosenFlagId = (carrier.ProgressAlongPath <= 0.5f) ? seg.FlagAId : seg.FlagBId;
            }
            else
            {
                chosenFlagId = aHasJob ? seg.FlagAId : seg.FlagBId;
            }

            carrier.PendingPickupFlagId = chosenFlagId;
            carrier.TargetProgress = (chosenFlagId == seg.FlagAId) ? 0f : 1f;
            carrier.State = CarrierState.WalkingToPickup;
            return true;
        }

        private bool HasGoodRoutedThrough(FlagNode fromFlag, int segmentId, FlagNode toFlag)
        {
            if (fromFlag == null || toFlag == null) return false;
            for (int i = 0; i < fromFlag.WaitingGoods.Count; i++)
            {
                GoodItem g = fromFlag.WaitingGoods[i];
                if (g.IsBeingCarried) continue;

                // Allow pickup if destination is toFlag itself OR toFlag has waiting space.
                if (toFlag.FlagId != g.DestinationFlagId && !toFlag.HasCapacity) continue;

                int nextSeg = FindNextHopSegment(fromFlag.FlagId, g.DestinationFlagId);
                if (nextSeg == segmentId)
                {
                    return true;
                }
            }
            return false;
        }

        private GoodItem FindAndTakeGoodForSegment(FlagNode fromFlag, int segmentId, FlagNode toFlag)
        {
            if (fromFlag == null || toFlag == null) return null;
            for (int i = 0; i < fromFlag.WaitingGoods.Count; i++)
            {
                GoodItem g = fromFlag.WaitingGoods[i];
                if (g.IsBeingCarried) continue;
                if (toFlag.FlagId != g.DestinationFlagId && !toFlag.HasCapacity) continue;

                int nextSeg = FindNextHopSegment(fromFlag.FlagId, g.DestinationFlagId);
                if (nextSeg == segmentId)
                {
                    fromFlag.WaitingGoods.RemoveAt(i);
                    g.IsBeingCarried = true;
                    return g;
                }
            }
            return null;
        }

        /// <summary>
        /// Dijkstra shortest-path routing over the Flag & RoadSegment graph (weighted by path length & congestion).
        /// Returns the first RoadSegment ID to take from startFlagId toward destFlagId, or -1 if unreachable.
        /// </summary>
        private int FindNextHopSegment(int startFlagId, int destFlagId)
        {
            if (startFlagId == destFlagId) return -1;
            if (!_flagsById.ContainsKey(startFlagId) || !_flagsById.ContainsKey(destFlagId)) return -1;

            Dictionary<int, float> dist = new Dictionary<int, float>();
            Dictionary<int, int> firstHopSeg = new Dictionary<int, int>();
            HashSet<int> visited = new HashSet<int>();
            List<int> open = new List<int>();

            dist[startFlagId] = 0f;
            open.Add(startFlagId);

            while (open.Count > 0)
            {
                int bestIdx = 0;
                float bestDist = dist[open[0]];
                for (int i = 1; i < open.Count; i++)
                {
                    float d = dist[open[i]];
                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestIdx = i;
                    }
                }

                int currentId = open[bestIdx];
                open.RemoveAt(bestIdx);
                if (visited.Contains(currentId)) continue;
                visited.Add(currentId);

                if (currentId == destFlagId)
                {
                    return firstHopSeg.TryGetValue(destFlagId, out int segId) ? segId : -1;
                }

                FlagNode currentFlag = _flagsById[currentId];
                float currentCost = dist[currentId];

                for (int i = 0; i < currentFlag.ConnectedSegmentIds.Count; i++)
                {
                    int segId = currentFlag.ConnectedSegmentIds[i];
                    RoadSegment seg = _segmentsById[segId];
                    int neighborId = seg.GetOtherFlagId(currentId);
                    if (visited.Contains(neighborId)) continue;

                    FlagNode neighborFlag = _flagsById[neighborId];
                    float speedFactor = seg.IsCobble ? 0.65f : 1.0f;
                    float congestionPenalty = neighborFlag.WaitingGoods.Count * 1.2f;
                    float edgeCost = Math.Max(1f, seg.PathCells.Count) * speedFactor + congestionPenalty;
                    float nextCost = currentCost + edgeCost;

                    if (!dist.TryGetValue(neighborId, out float existing) || nextCost < existing)
                    {
                        dist[neighborId] = nextCost;
                        firstHopSeg[neighborId] = (currentId == startFlagId) ? segId : firstHopSeg[currentId];
                        if (!open.Contains(neighborId))
                        {
                            open.Add(neighborId);
                        }
                    }
                }
            }

            return -1;
        }

        private bool AreDirectlyConnected(int flagAId, int flagBId)
        {
            FlagNode a = GetFlag(flagAId);
            if (a == null) return false;
            for (int i = 0; i < a.ConnectedSegmentIds.Count; i++)
            {
                RoadSegment seg = GetSegment(a.ConnectedSegmentIds[i]);
                if (seg != null && seg.GetOtherFlagId(flagAId) == flagBId)
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsRoadBuildableCell(GridCoord coord, GridCoord startCoord, GridCoord goalCoord)
        {
            if (coord == startCoord || coord == goalCoord) return true;
            if (!_world.TryGetCell(coord, out GridCell cell)) return false;
            if (cell.Terrain == TerrainType.Water || cell.BuildingId >= 0) return false;
            if (cell.ResourceNode != ResourceNodeType.None) return false;
            // Don't path straight through an unrelated flag node.
            if (_flagsByCoord.ContainsKey(coord)) return false;
            return true;
        }

        private float GetRoadBuildCost(GridCoord coord)
        {
            if (!_world.TryGetCell(coord, out GridCell cell)) return 10f;
            if (cell.Terrain == TerrainType.RockyGround) return 2.2f;
            if (cell.HasRoad) return 1.15f;
            return 1.0f;
        }

        private static bool MoveTowards(CarrierAgent carrier, float target, float maxDelta)
        {
            float diff = target - carrier.ProgressAlongPath;
            if (Math.Abs(diff) <= maxDelta)
            {
                carrier.ProgressAlongPath = target;
                return true;
            }

            carrier.ProgressAlongPath += Math.Sign(diff) * maxDelta;
            return false;
        }
    }
}
