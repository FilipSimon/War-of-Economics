using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.World
{
    /// <summary>
    /// Data for a single square cell on the simulation map.
    /// </summary>
    public sealed class GridCell
    {
        public GridCoord Coord { get; }
        public float Elevation { get; set; }
        public TerrainType Terrain { get; set; }
        public ResourceNodeType ResourceNode { get; set; }
        public int ResourceAmount { get; set; }

        /// <summary>0 = neutral/unclaimed, 1+ = faction/player ID.</summary>
        public int OwnerFactionId { get; set; }

        /// <summary>-1 when no building occupies this cell.</summary>
        public int BuildingId { get; set; } = -1;

        public GridCell(GridCoord coord)
        {
            Coord = coord;
            Terrain = TerrainType.Meadow;
            ResourceNode = ResourceNodeType.None;
        }

        public bool IsWalkable => Terrain != TerrainType.Water && BuildingId < 0;

        public bool IsBuildable =>
            Terrain != TerrainType.Water &&
            Terrain != TerrainType.RockyGround &&
            BuildingId < 0 &&
            ResourceNode == ResourceNodeType.None;

        public bool HasRoad => Terrain == TerrainType.DirtRoad || Terrain == TerrainType.CobbleRoad;
    }
}
