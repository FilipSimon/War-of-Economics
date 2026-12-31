using System.Collections.Generic;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.Logistics
{
    /// <summary>
    /// A single physical resource item moving through the Settlers-style flag & road network.
    /// </summary>
    public sealed class GoodItem
    {
        public int ItemId { get; }
        public string ResourceId { get; }
        public int DestinationFlagId { get; set; }
        public int DestinationBuildingId { get; set; }
        public int CurrentFlagId { get; set; }
        public bool IsBeingCarried { get; set; }

        public GoodItem(int itemId, string resourceId, int startFlagId, int destinationFlagId, int destinationBuildingId)
        {
            ItemId = itemId;
            ResourceId = resourceId;
            CurrentFlagId = startFlagId;
            DestinationFlagId = destinationFlagId;
            DestinationBuildingId = destinationBuildingId;
            IsBeingCarried = false;
        }
    }

    /// <summary>
    /// A Flag (Vlajka) node in the logistics graph. Every building automatically spawns one
    /// in front of its entrance; players can also place standalone junction flags anywhere.
    /// </summary>
    public sealed class FlagNode
    {
        public const int MaxQueuedGoods = 8;

        public int FlagId { get; }
        public GridCoord Coord { get; }

        /// <summary>-1 for standalone junction flags; otherwise the owning BuildingInstance ID.</summary>
        public int AttachedBuildingId { get; set; } = -1;

        public List<int> ConnectedSegmentIds { get; } = new List<int>();
        public List<GoodItem> WaitingGoods { get; } = new List<GoodItem>();

        public FlagNode(int flagId, GridCoord coord, int attachedBuildingId = -1)
        {
            FlagId = flagId;
            Coord = coord;
            AttachedBuildingId = attachedBuildingId;
        }

        public bool HasCapacity => WaitingGoods.Count < MaxQueuedGoods;
    }

    /// <summary>
    /// A road edge connecting two Flags along an auto-routed sequence of grid cells,
    /// served by its own dedicated CarrierAgent.
    /// </summary>
    public sealed class RoadSegment
    {
        public int SegmentId { get; }
        public int FlagAId { get; }
        public int FlagBId { get; }
        public List<GridCoord> PathCells { get; }
        public bool IsCobble { get; set; }
        public CarrierAgent Carrier { get; set; }

        public RoadSegment(int segmentId, int flagAId, int flagBId, List<GridCoord> pathCells, bool isCobble = false)
        {
            SegmentId = segmentId;
            FlagAId = flagAId;
            FlagBId = flagBId;
            PathCells = pathCells;
            IsCobble = isCobble;
        }

        public int GetOtherFlagId(int flagId)
        {
            return flagId == FlagAId ? FlagBId : FlagAId;
        }
    }

    public enum CarrierState
    {
        IdleAtCenter = 0,
        WalkingToPickup = 1,
        CarryingToDropoff = 2,
        ReturningToCenter = 3
    }

    /// <summary>
    /// A Settlers-style carrier patrolling a single RoadSegment between FlagA and FlagB,
    /// relaying goods from one flag to the next along the road path.
    /// </summary>
    public sealed class CarrierAgent
    {
        public int CarrierId { get; }
        public int SegmentId { get; }
        public CarrierState State { get; set; } = CarrierState.IdleAtCenter;

        /// <summary>Normalized position along RoadSegment.PathCells: 0.0 = FlagA, 1.0 = FlagB.</summary>
        public float ProgressAlongPath { get; set; } = 0.5f;

        /// <summary>Target progress: 0.0 = FlagA, 0.5 = Center, 1.0 = FlagB.</summary>
        public float TargetProgress { get; set; } = 0.5f;

        /// <summary>Movement speed in grid cells per second.</summary>
        public float BaseSpeedCellsPerSec { get; set; } = 2.6f;

        public GoodItem CarriedGood { get; set; }
        public int PendingPickupFlagId { get; set; } = -1;
        public int TargetDropoffFlagId { get; set; } = -1;

        public CarrierAgent(int carrierId, int segmentId)
        {
            CarrierId = carrierId;
            SegmentId = segmentId;
        }
    }
}
