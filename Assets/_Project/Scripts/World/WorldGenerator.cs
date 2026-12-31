using System;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.World
{
    /// <summary>
    /// Deterministic procedural generator producing a Central European forested valley
    /// with a central starting meadow, winding stream, dense woods, and rocky outcrops.
    /// </summary>
    public static class WorldGenerator
    {
        public static void GenerateEuropeanForestValley(WorldGrid grid, int seed = 1348)
        {
            Random rng = new Random(seed);
            float offsetX = (float)(rng.NextDouble() * 1000.0);
            float offsetZ = (float)(rng.NextDouble() * 1000.0);

            float centerX = grid.Width * 0.5f;
            float centerZ = grid.Height * 0.5f;

            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    GridCell cell = grid.GetCell(x, z);

                    // Multi-octave trigonometric value noise (pure C#, deterministic across platforms).
                    float nx = (x + offsetX) * 0.08f;
                    float nz = (z + offsetZ) * 0.08f;
                    float hill =
                        0.55f * (float)Math.Sin(nx) * (float)Math.Cos(nz) +
                        0.30f * (float)Math.Sin(nx * 2.1f + 1.3f) * (float)Math.Sin(nz * 1.9f + 0.7f) +
                        0.15f * (float)Math.Cos(nx * 4.3f - nz * 3.7f);

                    // Winding stream running roughly north-south offset slightly from center.
                    float streamCenter = centerX + 7f + (float)Math.Sin((z + offsetZ) * 0.12f) * 5.5f;
                    float distToStream = Math.Abs(x - streamCenter);

                    // Gentle flattening around the starting clearing in the center.
                    float dxCenter = x - centerX;
                    float dzCenter = z - centerZ;
                    float distToCenter = (float)Math.Sqrt(dxCenter * dxCenter + dzCenter * dzCenter);

                    float elevation = 1.6f + hill * 1.8f;

                    if (distToCenter < 9f)
                    {
                        float t = distToCenter / 9f;
                        elevation = Lerp(1.4f, elevation, t * t);
                    }

                    if (distToStream < 2.2f)
                    {
                        cell.Elevation = 0.0f;
                        cell.Terrain = TerrainType.Water;
                        cell.ResourceNode = ResourceNodeType.None;
                        cell.ResourceAmount = 0;
                        continue;
                    }
                    else if (distToStream < 4.5f)
                    {
                        float bankT = (distToStream - 2.2f) / 2.3f;
                        elevation = Lerp(0.35f, elevation, bankT);
                    }

                    cell.Elevation = elevation;
                    cell.Terrain = TerrainType.Meadow;
                    cell.ResourceNode = ResourceNodeType.None;
                    cell.ResourceAmount = 0;

                    // Keep the central starting clearing open for HQ & first buildings.
                    if (distToCenter < 6.5f)
                    {
                        cell.OwnerFactionId = 1;
                        continue;
                    }

                    // Rocky hills on high elevation.
                    if (elevation > 2.65f)
                    {
                        cell.Terrain = TerrainType.RockyGround;
                        if (rng.NextDouble() < 0.42)
                        {
                            cell.ResourceNode = rng.NextDouble() < 0.25 ? ResourceNodeType.IronOre : ResourceNodeType.Stone;
                            cell.ResourceAmount = 120;
                        }
                        continue;
                    }

                    // Forest clusters using smooth patch noise.
                    float forestNoise =
                        (float)Math.Sin((x + offsetX * 0.5f) * 0.16f) * (float)Math.Cos((z + offsetZ * 0.5f) * 0.16f) +
                        0.45f * (float)Math.Sin((x - z) * 0.11f);

                    if (forestNoise > 0.05f && distToStream > 3.2f)
                    {
                        cell.Terrain = TerrainType.ForestFloor;
                        if (rng.NextDouble() < 0.62)
                        {
                            cell.ResourceNode = ResourceNodeType.Timber;
                            cell.ResourceAmount = 40;
                        }
                    }
                    else if (rng.NextDouble() < 0.03 && distToStream > 3.5f)
                    {
                        cell.ResourceNode = ResourceNodeType.Stone;
                        cell.ResourceAmount = 60;
                    }
                }
            }

            // Carve a short starter dirt road leading out of the central clearing to demonstrate grid roads.
            int cx = (int)centerX;
            int cz = (int)centerZ;
            for (int i = -4; i <= 4; i++)
            {
                GridCoord c = new GridCoord(cx + i, cz);
                if (grid.IsInBounds(c))
                {
                    GridCell cell = grid.GetCell(c);
                    if (cell.Terrain != TerrainType.Water)
                    {
                        cell.Terrain = TerrainType.DirtRoad;
                        cell.ResourceNode = ResourceNodeType.None;
                        cell.ResourceAmount = 0;
                    }
                }
            }
        }

        private static float Lerp(float a, float b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return a + (b - a) * t;
        }
    }
}
