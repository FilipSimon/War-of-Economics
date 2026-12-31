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
    /// Runtime instance of a placed building in the pure C# simulation.
    /// </summary>
    public sealed class BuildingInstance
    {
        public int InstanceId { get; }
        public BuildingBlueprint Blueprint { get; }
        public GridCoord OriginCoord { get; }
        public BuildingState State { get; set; }
        public float ConstructionProgress { get; set; }
        public float WorkTimer { get; set; }
        public int TotalProduced { get; set; }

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
    }
}
