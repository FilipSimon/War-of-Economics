using System.Collections.Generic;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.Economy
{
    public enum BuildingState
    {
        UnderConstruction = 0,
        Active = 1,
        WaitingForResources = 2,
        Paused = 3
    }

    /// <summary>
    /// Runtime instance of a placed building in the pure C# simulation,
    /// linked to its mandatory Settlers-style entrance FlagNode.
    /// </summary>
    public sealed class BuildingInstance
    {
        public int InstanceId { get; }
        public BuildingBlueprint Blueprint { get; }
        public GridCoord OriginCoord { get; }
        public int EntranceFlagId { get; set; } = -1;
        public BuildingState State { get; set; }
        public float ConstructionProgress { get; set; }
        public float WorkTimer { get; set; }
        public int TotalProduced { get; set; }

        public Dictionary<string, int> DeliveredConstruction { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> InTransitConstruction { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> InputBuffer { get; } = new Dictionary<string, int>();
        public Dictionary<string, int> InTransitInputs { get; } = new Dictionary<string, int>();

        public BuildingInstance(int instanceId, BuildingBlueprint blueprint, GridCoord originCoord, bool prebuilt)
        {
            InstanceId = instanceId;
            Blueprint = blueprint;
            OriginCoord = originCoord;
            State = prebuilt ? BuildingState.Active : BuildingState.UnderConstruction;
            ConstructionProgress = prebuilt ? 1f : 0f;
        }

        public GridCoord CenterCoord => new GridCoord(
            OriginCoord.X + Blueprint.FootprintWidth / 2,
            OriginCoord.Z + Blueprint.FootprintHeight / 2
        );

        public GridCoord EntranceFlagCoord => GetEntranceFlagCoord(OriginCoord, Blueprint);

        public static GridCoord GetEntranceFlagCoord(GridCoord origin, BuildingBlueprint bp)
        {
            return new GridCoord(origin.X + bp.FootprintWidth / 2, origin.Z - 1);
        }

        public int GetDeliveredConstruction(string resourceId)
        {
            return DeliveredConstruction.TryGetValue(resourceId, out int v) ? v : 0;
        }

        public int GetInTransitConstruction(string resourceId)
        {
            return InTransitConstruction.TryGetValue(resourceId, out int v) ? v : 0;
        }

        public int GetInputCount(string resourceId)
        {
            return InputBuffer.TryGetValue(resourceId, out int v) ? v : 0;
        }

        public int GetInTransitInputCount(string resourceId)
        {
            return InTransitInputs.TryGetValue(resourceId, out int v) ? v : 0;
        }

        public bool HasAllConstructionMaterials()
        {
            for (int i = 0; i < Blueprint.ConstructionCosts.Length; i++)
            {
                ResourceAmount cost = Blueprint.ConstructionCosts[i];
                if (GetDeliveredConstruction(cost.ResourceId) < cost.Amount)
                {
                    return false;
                }
            }
            return true;
        }
    }
}
