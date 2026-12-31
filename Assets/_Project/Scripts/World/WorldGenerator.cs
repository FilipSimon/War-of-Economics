using System;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.World
{
    /// <summary>
    /// Deterministic procedural generator producing a Central European forested valley
    /// with a central starting meadow, clean winding stream, dense woods, and distinct
    /// harvestable rocky stone/iron quarry outcrops.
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

                    // Gentle rolling Central European hills.
                    float nx = (x + offsetX) * 0.08f;
                    float nz = (z + offsetZ) * 0.08f;
                    float hill =
                        0.55f * (float)Math.Sin(nx) * (float)Math.Cos(nz) +
                        0.30f * (float)Math.Sin(nx * 2.1f + 1.3f) * (float)Math.Sin(nz * 1.9f + 0.7f) +
                        0.15f * (float)Math.Cos(nx * 4.3f - nz * 3.7f);

                    // Single clean winding stream running north-south east of the starting clearing.
                    float streamCenter = centerX + 10f + (float)Math.Sin((z + offsetZ) * 0.11f) * 5.0f;
                    float distToStream = Math.Abs(x - streamCenter);

                    float dxCenter = x - centerX;
                    float dzCenter = z - centerZ;
                    float distToCenter = (float)Math.Sqrt(dxCenter * dxCenter + dzCenter * dzCenter);

                    // Keep dry land cleanly above water surface (~0.58) so no accidental side-puddles flood.
                    float elevation = 1.65f + hill * 1.15f;
                    if (elevation < 0.92f) elevation = 0.92f;

                    if (distToCenter < 9.5f)
                    {
                        float t = distToCenter / 9.5f;
                        elevation = Lerp(1.45f, elevation, t * t);
                    }

                    if (distToStream < 2.0f)
                    {
                        cell.Elevation = 0.0f;
                        cell.Terrain = TerrainType.Water;
                        cell.ResourceNode = ResourceNodeType.None;
                        cell.ResourceAmount = 0;
                        continue;
                    }
                    else if (distToStream < 4.2f)
                    {
                        float bankT = (distToStream - 2.0f) / 2.2f;
                        elevation = Lerp(0.62f, elevation, bankT);
                    }

                    cell.Elevation = elevation;
                    cell.Terrain = TerrainType.Meadow;
                    cell.ResourceNode = ResourceNodeType.None;
                    cell.ResourceAmount = 0;

                    // Keep the central starting clearing open for HQ & first buildings.
                    if (distToCenter < 7.5f)
                    {
                        cell.OwnerFactionId = 1;
                        continue;
                    }

                    // Forest clusters using smooth patch noise.
                    float forestNoise =
                        (float)Math.Sin((x + offsetX * 0.5f) * 0.16f) * (float)Math.Cos((z + offsetZ * 0.5f) * 0.16f) +
                        0.45f * (float)Math.Sin((x - z) * 0.11f);

                    if (forestNoise > 0.04f && distToStream > 3.5f)
                    {
                        cell.Terrain = TerrainType.ForestFloor;
                        if (rng.NextDouble() < 0.62)
                        {
                            cell.ResourceNode = ResourceNodeType.Timber;
                            cell.ResourceAmount = 40;
                        }
                    }
                }
            }

            // Place distinct, unmistakable harvestable stone quarry rock formations around the valley.
            int cx = (int)centerX;
            int cz = (int)centerZ;
            PlaceStoneQuarryCluster(grid, cx - 10, cz - 7, 3.4f, rng, includeIron: false);
            PlaceStoneQuarryCluster(grid, cx - 12, cz + 11, 3.8f, rng, includeIron: true);
            PlaceStoneQuarryCluster(grid, cx + 2, cz + 14, 3.2f, rng, includeIron: false);
            PlaceStoneQuarryCluster(grid, cx + 19, cz - 6, 4.0f, rng, includeIron: true);

            // Short starter dirt road leading out of the central clearing.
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

        private static void PlaceStoneQuarryCluster(WorldGrid grid, int centerX, int centerZ, float radius, Random rng, bool includeIron)
        {
            int r = (int)Math.Ceiling(radius) + 1;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = centerX + dx;
                    int z = centerZ + dz;
                    if (!grid.IsInBounds(x, z)) continue;

                    GridCell cell = grid.GetCell(x, z);
                    if (cell.Terrain == TerrainType.Water) continue;

                    float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                    float edgeNoise = (float)(rng.NextDouble() * 0.85 - 0.35);
                    if (dist + edgeNoise <= radius)
                    {
                        float mound = 1f - (dist / (radius + 0.5f));
                        cell.Elevation += mound * 1.15f;
                        cell.Terrain = TerrainType.RockyGround;

                        if (dist <= radius * 0.78f && rng.NextDouble() < 0.78)
                        {
                            bool iron = includeIron && dist < radius * 0.45f && rng.NextDouble() < 0.35;
                            cell.ResourceNode = iron ? ResourceNodeType.IronOre : ResourceNodeType.Stone;
                            cell.ResourceAmount = 160;
                        }
                        else
                        {
                            cell.ResourceNode = ResourceNodeType.None;
                            cell.ResourceAmount = 0;
                        }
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
