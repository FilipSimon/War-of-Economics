using System;
using TheWarOfLogistic.Core;

namespace TheWarOfLogistic.World
{
    /// <summary>
    /// Deterministic generator producing a lush Central European valley inspired by classic Settlers 2:
    /// - Broad vibrant emerald starting meadow
    /// - Clean curving sunlit river along the west/east flank
    /// - Dramatic sculpted alpine rocky mountain massif in the northeast corner (future mines)
    /// - Dense spruce & oak forest belts
    /// - Natural clustered limestone stone deposits nestled in the meadow for Stonecutters
    /// </summary>
    public static class WorldGenerator
    {
        public static void GenerateEuropeanForestValley(WorldGrid grid, int seed = 1348)
        {
            Random rng = new Random(seed);
            float offsetX = (float)(rng.NextDouble() * 500.0);
            float offsetZ = (float)(rng.NextDouble() * 500.0);

            float centerX = grid.Width * 0.5f;
            float centerZ = grid.Height * 0.5f;

            for (int z = 0; z < grid.Height; z++)
            {
                for (int x = 0; x < grid.Width; x++)
                {
                    GridCell cell = grid.GetCell(x, z);

                    // Soft rolling meadow undulations.
                    float nx = (x + offsetX) * 0.065f;
                    float nz = (z + offsetZ) * 0.065f;
                    float hill =
                        0.55f * (float)Math.Sin(nx) * (float)Math.Cos(nz) +
                        0.30f * (float)Math.Sin(nx * 2.0f + 1.1f) * (float)Math.Sin(nz * 1.8f + 0.5f);

                    // Graceful curving river running north-south west of the starting valley.
                    float riverCenterX = centerX - 18f + (float)Math.Sin((z + 12f) * 0.065f) * 6.5f;
                    float distToRiver = Math.Abs(x - riverCenterX);

                    // Sculpted alpine mountain massif in the northeast corner (high rocky peaks!).
                    float mDx = (x - (grid.Width * 0.86f)) / (grid.Width * 0.24f);
                    float mDz = (z - (grid.Height * 0.84f)) / (grid.Height * 0.24f);
                    float mDist = (float)Math.Sqrt(mDx * mDx + mDz * mDz);
                    float mountainFactor = mDist < 1.15f ? (1.15f - mDist) / 1.15f : 0f;
                    float mountainRidge =
                        (float)Math.Abs(Math.Sin(x * 0.21f + z * 0.14f)) * 0.55f +
                        (float)Math.Abs(Math.Cos(x * 0.13f - z * 0.24f)) * 0.45f;
                    float mountainHeight = mountainFactor * mountainFactor * (9.5f + mountainRidge * 6.0f);

                    float dxCenter = x - centerX;
                    float dzCenter = z - centerZ;
                    float distToCenter = (float)Math.Sqrt(dxCenter * dxCenter + dzCenter * dzCenter);

                    float elevation = 1.45f + hill * 0.65f + mountainHeight;
                    if (elevation < 0.96f) elevation = 0.96f;

                    // Flatten the starting settlement valley gently.
                    if (distToCenter < 13f)
                    {
                        float t = distToCenter / 13f;
                        elevation = Lerp(1.40f, elevation, t * t);
                    }

                    // River channel & gentle sandy banks.
                    if (distToRiver < 2.6f)
                    {
                        cell.Elevation = 0.0f;
                        cell.Terrain = TerrainType.Water;
                        cell.ResourceNode = ResourceNodeType.None;
                        cell.ResourceAmount = 0;
                        continue;
                    }
                    else if (distToRiver < 5.0f)
                    {
                        float bankT = (distToRiver - 2.6f) / 2.4f;
                        elevation = Lerp(0.68f, elevation, bankT);
                    }

                    cell.Elevation = elevation;
                    cell.Terrain = TerrainType.Meadow;
                    cell.ResourceNode = ResourceNodeType.None;
                    cell.ResourceAmount = 0;

                    // Alpine rocky mountain massif.
                    if (mountainHeight > 1.35f)
                    {
                        cell.Terrain = TerrainType.RockyGround;
                        continue;
                    }

                    // Keep the central starting valley clear and open for initial settlement.
                    if (distToCenter < 10.5f)
                    {
                        cell.OwnerFactionId = 1;
                        continue;
                    }

                    // Dense, cohesive forest belts (spruce on foothills/east, oak groves near river/west).
                    float forestNoise =
                        (float)Math.Sin((x + offsetX * 0.4f) * 0.11f) * (float)Math.Cos((z + offsetZ * 0.4f) * 0.11f) +
                        0.40f * (float)Math.Sin((x - z) * 0.08f) +
                        (mountainFactor > 0.05f ? 0.45f : 0f);

                    if (forestNoise > 0.12f && distToRiver > 4.2f)
                    {
                        cell.Terrain = TerrainType.ForestFloor;
                        if (rng.NextDouble() < 0.72)
                        {
                            cell.ResourceNode = ResourceNodeType.Timber;
                            cell.ResourceAmount = 45;
                        }
                    }
                }
            }

            // Place natural harvestable limestone boulder piles nestled cleanly in the meadow around the settlement.
            int cx = (int)centerX;
            int cz = (int)centerZ;
            PlaceNaturalStoneDeposit(grid, cx + 9, cz - 7, 2.8f, rng);
            PlaceNaturalStoneDeposit(grid, cx - 9, cz + 11, 3.0f, rng);
            PlaceNaturalStoneDeposit(grid, cx + 14, cz + 8, 2.8f, rng);
            PlaceNaturalStoneDeposit(grid, cx - 6, cz - 13, 2.6f, rng);
        }

        private static void PlaceNaturalStoneDeposit(WorldGrid grid, int centerX, int centerZ, float radius, Random rng)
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
                    if (dist <= radius)
                    {
                        // Keep meadow grass underneath outer stones so boulders nestle organically into grass!
                        cell.Terrain = (dist < radius * 0.48f) ? TerrainType.RockyGround : TerrainType.Meadow;
                        if (rng.NextDouble() < 0.68)
                        {
                            cell.ResourceNode = ResourceNodeType.Stone;
                            cell.ResourceAmount = 140;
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
