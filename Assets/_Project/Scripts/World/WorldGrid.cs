using System;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.World
{
    public readonly struct CellChangedEvent
    {
        public readonly GridCoord Coord;

        public CellChangedEvent(GridCoord coord)
        {
            Coord = coord;
        }
    }

    /// <summary>
    /// Pure C# square-grid world representation. Holds terrain, elevations, natural resources,
    /// road flags, faction ownership, and building occupancy.
    /// </summary>
    public sealed class WorldGrid
    {
        private readonly GridCell[] _cells;
        private readonly EventBus _eventBus;

        public int Width { get; }
        public int Height { get; }
        public float CellSize { get; }

        public WorldGrid(int width, int height, float cellSize = 2f, EventBus eventBus = null)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            if (cellSize <= 0f) throw new ArgumentOutOfRangeException(nameof(cellSize));

            Width = width;
            Height = height;
            CellSize = cellSize;
            _eventBus = eventBus;
            _cells = new GridCell[width * height];

            for (int z = 0; z < height; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    _cells[ToIndex(x, z)] = new GridCell(new GridCoord(x, z));
                }
            }
        }

        public bool IsInBounds(int x, int z) => x >= 0 && x < Width && z >= 0 && z < Height;
        public bool IsInBounds(GridCoord coord) => IsInBounds(coord.X, coord.Z);

        public GridCell GetCell(int x, int z)
        {
            if (!IsInBounds(x, z))
            {
                throw new ArgumentOutOfRangeException($"Cell ({x}, {z}) is outside grid ({Width}x{Height}).");
            }

            return _cells[ToIndex(x, z)];
        }

        public GridCell GetCell(GridCoord coord) => GetCell(coord.X, coord.Z);

        public bool TryGetCell(GridCoord coord, out GridCell cell)
        {
            if (!IsInBounds(coord))
            {
                cell = null;
                return false;
            }

            cell = _cells[ToIndex(coord.X, coord.Z)];
            return true;
        }

        public GridCoord WorldToGrid(float worldX, float worldZ)
        {
            int x = (int)Math.Floor(worldX / CellSize);
            int z = (int)Math.Floor(worldZ / CellSize);
            return new GridCoord(x, z);
        }

        public void GridToWorldCenter(GridCoord coord, out float worldX, out float worldZ)
        {
            worldX = (coord.X + 0.5f) * CellSize;
            worldZ = (coord.Z + 0.5f) * CellSize;
        }

        public bool CanPlaceFootprint(GridCoord origin, int footprintWidth, int footprintHeight, float maxElevationDelta = 0.6f)
        {
            if (footprintWidth <= 0 || footprintHeight <= 0) return false;
            if (!IsInBounds(origin)) return false;

            float minElev = float.MaxValue;
            float maxElev = float.MinValue;

            for (int dz = 0; dz < footprintHeight; dz++)
            {
                for (int dx = 0; dx < footprintWidth; dx++)
                {
                    GridCoord c = new GridCoord(origin.X + dx, origin.Z + dz);
                    if (!IsInBounds(c)) return false;

                    GridCell cell = GetCell(c);
                    if (!cell.IsBuildable) return false;

                    if (cell.Elevation < minElev) minElev = cell.Elevation;
                    if (cell.Elevation > maxElev) maxElev = cell.Elevation;
                }
            }

            return (maxElev - minElev) <= maxElevationDelta;
        }

        public void NotifyCellChanged(GridCoord coord)
        {
            if (IsInBounds(coord))
            {
                _eventBus?.Publish(new CellChangedEvent(coord));
            }
        }

        private int ToIndex(int x, int z) => z * Width + x;
    }
}
