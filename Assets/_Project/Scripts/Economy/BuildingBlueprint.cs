using System;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Economy
{
    public enum BuildingRole
    {
        Headquarters = 0,
        Gatherer = 1,
        Processor = 2
    }

    /// <summary>
    /// Pure C# blueprint describing a buildable structure's footprint, cost, and production logic.
    /// </summary>
    public sealed class BuildingBlueprint
    {
        public string BuildingId { get; }
        public string DisplayName { get; }
        public BuildingRole Role { get; }
        public int FootprintWidth { get; }
        public int FootprintHeight { get; }
        public float MaxSlopeDelta { get; }
        public ResourceAmount[] ConstructionCosts { get; }
        public float ConstructionSeconds { get; }

        // Gatherer parameters
        public ResourceNodeType GatherNodeType { get; }
        public int GatherRadius { get; }

        // Processor / Output parameters
        public string InputResourceId { get; }
        public int InputAmount { get; }
        public string OutputResourceId { get; }
        public int OutputAmount { get; }
        public float WorkIntervalSeconds { get; }

        public BuildingBlueprint(
            string buildingId,
            string displayName,
            BuildingRole role,
            int footprintWidth,
            int footprintHeight,
            float maxSlopeDelta,
            ResourceAmount[] constructionCosts,
            float constructionSeconds,
            float workIntervalSeconds = 0f,
            ResourceNodeType gatherNodeType = ResourceNodeType.None,
            int gatherRadius = 0,
            string inputResourceId = null,
            int inputAmount = 0,
            string outputResourceId = null,
            int outputAmount = 0)
        {
            BuildingId = buildingId ?? throw new ArgumentNullException(nameof(buildingId));
            DisplayName = displayName ?? buildingId;
            Role = role;
            FootprintWidth = footprintWidth;
            FootprintHeight = footprintHeight;
            MaxSlopeDelta = maxSlopeDelta;
            ConstructionCosts = constructionCosts ?? Array.Empty<ResourceAmount>();
            ConstructionSeconds = constructionSeconds;
            WorkIntervalSeconds = workIntervalSeconds;
            GatherNodeType = gatherNodeType;
            GatherRadius = gatherRadius;
            InputResourceId = inputResourceId;
            InputAmount = inputAmount;
            OutputResourceId = outputResourceId;
            OutputAmount = outputAmount;
        }
    }
}
