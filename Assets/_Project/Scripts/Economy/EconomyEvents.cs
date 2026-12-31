using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.Economy
{
    public readonly struct BuildingPlacedEvent
    {
        public readonly BuildingInstance Building;

        public BuildingPlacedEvent(BuildingInstance building)
        {
            Building = building;
        }
    }

    public readonly struct BuildingCompletedEvent
    {
        public readonly BuildingInstance Building;

        public BuildingCompletedEvent(BuildingInstance building)
        {
            Building = building;
        }
    }

    public readonly struct StockpileChangedEvent
    {
        public readonly string ResourceId;
        public readonly int NewAmount;
        public readonly int Delta;

        public StockpileChangedEvent(string resourceId, int newAmount, int delta)
        {
            ResourceId = resourceId;
            NewAmount = newAmount;
            Delta = delta;
        }
    }

    public readonly struct ResourceHarvestedEvent
    {
        public readonly int BuildingInstanceId;
        public readonly GridCoord SourceCoord;
        public readonly string ResourceId;
        public readonly int Amount;

        public ResourceHarvestedEvent(int buildingInstanceId, GridCoord sourceCoord, string resourceId, int amount)
        {
            BuildingInstanceId = buildingInstanceId;
            SourceCoord = sourceCoord;
            ResourceId = resourceId;
            Amount = amount;
        }
    }
}
