using System;
using System.Collections.Generic;

namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Fast, pure C# A* pathfinder over a 2D square grid using cardinal movement.
    /// Reusable for auto-routed Settlers-style road building, logistics, and RTS units.
    /// </summary>
    public static class GridPathfinder
    {
        public static List<GridCoord> FindPath(
            GridCoord start,
            GridCoord goal,
            int gridWidth,
            int gridHeight,
            Func<GridCoord, bool> isPassable,
            Func<GridCoord, float> stepCost = null,
            int maxExploredNodes = 4096)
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
            fScore[start] = start.ManhattanDistanceTo(goal);
            open.Add(start);

            int explored = 0;

            while (open.Count > 0 && explored < maxExploredNodes)
            {
                // Pick node in open set with smallest fScore.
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

                for (int d = 0; d < GridCoord.CardinalDirections.Length; d++)
                {
                    GridCoord neighbor = current + GridCoord.CardinalDirections[d];
                    if (neighbor.X < 0 || neighbor.X >= gridWidth || neighbor.Z < 0 || neighbor.Z >= gridHeight)
                    {
                        continue;
                    }

                    if (closed.Contains(neighbor)) continue;

                    // Always allow stepping into the exact goal coord (e.g. a destination flag).
                    if (neighbor != goal && !isPassable(neighbor))
                    {
                        continue;
                    }

                    float moveCost = stepCost != null ? stepCost(neighbor) : 1f;
                    if (moveCost < 0.01f) moveCost = 0.01f;

                    // Tiny straight-line preference prevents unnecessary zig-zagging in Settlers roads.
                    if (cameFrom.TryGetValue(current, out GridCoord prev))
                    {
                        int prevDx = current.X - prev.X;
                        int prevDz = current.Z - prev.Z;
                        int nextDx = neighbor.X - current.X;
                        int nextDz = neighbor.Z - current.Z;
                        if (prevDx != nextDx || prevDz != nextDz)
                        {
                            moveCost += 0.06f;
                        }
                    }

                    float tentativeG = currentG + moveCost;
                    if (!gScore.TryGetValue(neighbor, out float existingG) || tentativeG < existingG)
                    {
                        cameFrom[neighbor] = current;
                        gScore[neighbor] = tentativeG;
                        fScore[neighbor] = tentativeG + neighbor.ManhattanDistanceTo(goal);

                        if (!open.Contains(neighbor))
                        {
                            open.Add(neighbor);
                        }
                    }
                }
            }

            return null;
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
