using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.Logistics
{
    public readonly struct FlagPlacedEvent
    {
        public readonly FlagNode Flag;

        public FlagPlacedEvent(FlagNode flag)
        {
            Flag = flag;
        }
    }

    public readonly struct RoadSegmentCreatedEvent
    {
        public readonly RoadSegment Segment;

        public RoadSegmentCreatedEvent(RoadSegment segment)
        {
            Segment = segment;
        }
    }

    public readonly struct CarrierSpawnedEvent
    {
        public readonly CarrierAgent Carrier;
        public readonly RoadSegment Segment;

        public CarrierSpawnedEvent(CarrierAgent carrier, RoadSegment segment)
        {
            Carrier = carrier;
            Segment = segment;
        }
    }

    public readonly struct GoodDeliveredEvent
    {
        public readonly GoodItem Good;
        public readonly int BuildingId;
        public readonly int FlagId;

        public GoodDeliveredEvent(GoodItem good, int buildingId, int flagId)
        {
            Good = good;
            BuildingId = buildingId;
            FlagId = flagId;
        }
    }

    public readonly struct RoadNetworkChangedEvent
    {
        public readonly GridCoord Coord;

        public RoadNetworkChangedEvent(GridCoord coord)
        {
            Coord = coord;
        }
    }
}
