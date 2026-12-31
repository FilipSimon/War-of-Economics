using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Logistics
{
    public readonly struct RoadNetworkChangedEvent
    {
        public readonly GridCoord Coord;

        public RoadNetworkChangedEvent(GridCoord coord)
        {
            Coord = coord;
        }
    }

    public sealed class TransportJob
    {
        public int JobId { get; }
        public string ResourceId { get; }
        public int Amount { get; }
        public GridCoord PickupCoord { get; }
        public GridCoord DropoffCoord { get; }
        public int Priority { get; set; }

        public TransportJob(int jobId, string resourceId, int amount, GridCoord pickupCoord, GridCoord dropoffCoord, int priority = 0)
        {
            JobId = jobId;
            ResourceId = resourceId;
            Amount = amount;
            PickupCoord = pickupCoord;
            DropoffCoord = dropoffCoord;
            Priority = priority;
        }
    }

    /// <summary>
    /// Modern road network & logistics coordinator built over WorldGrid.
    /// Phase 0/1 foundation: tracks road cells and pending transport jobs; Phase 3 adds A* routing & carriers/carts.
    /// </summary>
    public sealed class RoadNetwork : ISimulatable
    {
        private readonly WorldGrid _world;
        private readonly EventBus _eventBus;
        private readonly HashSet<GridCoord> _roadCells = new HashSet<GridCoord>();
        private readonly List<TransportJob> _pendingJobs = new List<TransportJob>();

        public int RoadCellCount => _roadCells.Count;
        public int PendingJobCount => _pendingJobs.Count;

        public RoadNetwork(WorldGrid world, EventBus eventBus)
        {
            _world = world;
            _eventBus = eventBus;
            RebuildFromWorld();
        }

        public void RebuildFromWorld()
        {
            _roadCells.Clear();
            for (int z = 0; z < _world.Height; z++)
            {
                for (int x = 0; x < _world.Width; x++)
                {
                    GridCell cell = _world.GetCell(x, z);
                    if (cell.HasRoad)
                    {
                        _roadCells.Add(cell.Coord);
                    }
                }
            }
        }

        public bool TryBuildRoad(GridCoord coord, TerrainType roadType = TerrainType.DirtRoad)
        {
            if (roadType != TerrainType.DirtRoad && roadType != TerrainType.CobbleRoad)
            {
                return false;
            }

            if (!_world.TryGetCell(coord, out GridCell cell)) return false;
            if (!cell.IsBuildable && !cell.HasRoad) return false;

            cell.Terrain = roadType;
            _roadCells.Add(coord);
            _world.NotifyCellChanged(coord);
            _eventBus?.Publish(new RoadNetworkChangedEvent(coord));
            return true;
        }

        public void EnqueueJob(TransportJob job)
        {
            if (job != null)
            {
                _pendingJobs.Add(job);
            }
        }

        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            // Phase 3: dispatch pending jobs to idle carriers and carts using weighted road-graph pathfinding.
        }
    }
}
