using System;
using System.Collections.Generic;

namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Fast, pure C# 8-directional A* pathfinder over a 2D square grid (cardinal + diagonal
    /// with corner-cutting protection) so Settlers-style roads run straight and smoothly
    /// instead of making ugly 90-degree zig-zags.
    /// </summary>
    public static class GridPathfinder
    {
        private const float Sqrt2 = 1.41421356f;

        public static List<GridCoord> FindPath(
            GridCoord start,
            GridCoord goal,
            int gridWidth,
            int gridHeight,
            Func<GridCoord, bool> isPassable,
            Func<GridCoord, float> stepCost = null,
            int maxExploredNodes = 6144)
        {
            if (start == goal)
            {
                return new List<GridCoord> { start };
            }

            if (isPassable == null) return null;

            Dictionary<GridCoord, float> gScore = new Dictionary<GridCoord, float>();
            Dictionary<GridCoord, float> fScore = new Dictionary<GridCoord, float>();
            Dictionary<GridCoord, GridCoord> cameFrom = new Dictionary<GridCoord, GridCoord>();
            HashSet<GridCoord> closed = new HashSet<GridCoord>();
            List<GridCoord> open = new List<GridCoord>();

            gScore[start] = 0f;
            fScore[start] = OctileHeuristic(start, goal);
            open.Add(start);

            int explored = 0;

            while (open.Count > 0 && explored < maxExploredNodes)
            {
                int bestIndex = 0;
                float bestF = fScore[open[0]];
                for (int i = 1; i < open.Count; i++)
                {
                    float f = fScore[open[i]];
                    if (f < bestF)
                    {
                        bestF = f;
                        bestIndex = i;
                    }
                }

                GridCoord current = open[bestIndex];
                open.RemoveAt(bestIndex);

                if (current == goal)
                {
                    return ReconstructPath(cameFrom, current);
                }

                closed.Add(current);
                explored++;

                float currentG = gScore[current];

                for (int d = 0; d < GridCoord.AllDirections.Length; d++)
                {
                    GridCoord dir = GridCoord.AllDirections[d];
                    GridCoord neighbor = current + dir;
                    if (neighbor.X < 0 || neighbor.X >= gridWidth || neighbor.Z < 0 || neighbor.Z >= gridHeight)
                    {
                        continue;
                    }

                    if (closed.Contains(neighbor)) continue;

                    bool isDiagonal = (dir.X != 0 && dir.Z != 0);
                    if (neighbor != goal && !isPassable(neighbor))
                    {
                        continue;
                    }

                    // Prevent diagonal corner cutting through water, rocks, or buildings.
                    if (isDiagonal)
                    {
                        GridCoord sideA = new GridCoord(current.X + dir.X, current.Z);
                        GridCoord sideB = new GridCoord(current.X, current.Z + dir.Z);
                        if ((sideA != goal && !isPassable(sideA)) || (sideB != goal && !isPassable(sideB)))
                        {
                            continue;
                        }
                    }

                    float baseDist = isDiagonal ? Sqrt2 : 1.0f;
                    float terrainWeight = stepCost != null ? stepCost(neighbor) : 1f;
                    if (terrainWeight < 0.01f) terrainWeight = 0.01f;

                    float moveCost = baseDist * terrainWeight;

                    // Gentle turn penalty produces graceful natural medieval paths.
                    if (cameFrom.TryGetValue(current, out GridCoord prev))
                    {
                        int prevDx = current.X - prev.X;
                        int prevDz = current.Z - prev.Z;
                        if (prevDx != dir.X || prevDz != dir.Z)
                        {
                            moveCost += 0.10f;
                        }
                    }

                    float tentativeG = currentG + moveCost;
                    if (!gScore.TryGetValue(neighbor, out float existingG) || tentativeG < existingG)
                    {
                        cameFrom[neighbor] = current;
                        gScore[neighbor] = tentativeG;
                        fScore[neighbor] = tentativeG + OctileHeuristic(neighbor, goal);

                        if (!open.Contains(neighbor))
                        {
                            open.Add(neighbor);
                        }
                    }
                }
            }

            return null;
        }

        private static float OctileHeuristic(GridCoord a, GridCoord b)
        {
            int dx = Math.Abs(a.X - b.X);
            int dz = Math.Abs(a.Z - b.Z);
            int min = dx < dz ? dx : dz;
            int max = dx > dz ? dx : dz;
            return max + (Sqrt2 - 1f) * min;
        }

        private static List<GridCoord> ReconstructPath(Dictionary<GridCoord, GridCoord> cameFrom, GridCoord current)
        {
            List<GridCoord> path = new List<GridCoord> { current };
            while (cameFrom.TryGetValue(current, out GridCoord prev))
            {
                current = prev;
                path.Add(current);
            }
            path.Reverse();
            return path;
        }
    }
}
