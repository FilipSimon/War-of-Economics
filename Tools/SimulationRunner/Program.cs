using System;
using System.Diagnostics;
using TheWarOfLogistic.Combat;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Economy;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.SimulationRunner
{
    /// <summary>
    /// Headless high-speed simulator running the exact pure-C# game simulation (Core, World,
    /// Logistics, Economy, Combat) outside Unity at thousands of ticks per second.
    /// Used to verify mechanics, detect logistics bottlenecks, and run Bot-vs-Bot balance matches.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            int seed = args.Length > 0 && int.TryParse(args[0], out int s) ? s : 1348;
            int simulatedSeconds = args.Length > 1 && int.TryParse(args[1], out int sec) ? sec : 600; // 10 minutes
            const float ticksPerSecond = 10f;
            int totalTicks = (int)(simulatedSeconds * ticksPerSecond);

            Stopwatch sw = Stopwatch.StartNew();

            EventBus eventBus = new EventBus();
            SimulationClock clock = new SimulationClock(ticksPerSecond);
            WorldGrid world = new WorldGrid(96, 96, 2f, eventBus);
            WorldGenerator.GenerateEuropeanForestValley(world, seed);

            RoadNetwork roadNetwork = new RoadNetwork(world, eventBus);
            EconomySystem economy = new EconomySystem(world, roadNetwork, eventBus);
            CombatSystem combat = new CombatSystem(world, eventBus);

            clock.Register(roadNetwork);
            clock.Register(economy);
            clock.Register(combat);

            int completedBuildings = 0;
            int deliveredGoods = 0;
            eventBus.Subscribe<BuildingCompletedEvent>(_ => completedBuildings++);
            eventBus.Subscribe<GoodDeliveredEvent>(_ => deliveredGoods++);

            // Initialize starting settlement in the central valley.
            GridCoord hqOrigin = new GridCoord(world.Width / 2 - 1, world.Height / 2 - 2);
            economy.InitializeStartingSettlement(hqOrigin);

            // Automated Test Bot places Woodcutter near forest, Sawmill near HQ, and Stonecutter near quarry,
            // then connects all entrance Flags with auto-routed A* roads!
            BuildingInstance woodcutter = PlaceNearResource(economy, world, "woodcutter", ResourceNodeType.Timber, hqOrigin);
            BuildingInstance sawmill = PlaceNearPoint(economy, world, "sawmill", new GridCoord(hqOrigin.X + 5, hqOrigin.Z + 1));
            BuildingInstance stonecutter = PlaceNearResource(economy, world, "stonecutter", ResourceNodeType.Stone, hqOrigin);

            ConnectToHq(roadNetwork, economy.Headquarters, woodcutter);
            ConnectToHq(roadNetwork, economy.Headquarters, sawmill);
            ConnectToHq(roadNetwork, economy.Headquarters, stonecutter);

            int maxFlagQueueSeen = 0;
            for (int t = 0; t < totalTicks; t++)
            {
                clock.Advance(1f / ticksPerSecond);

                foreach (FlagNode flag in roadNetwork.AllFlags)
                {
                    if (flag.WaitingGoods.Count > maxFlagQueueSeen)
                    {
                        maxFlagQueueSeen = flag.WaitingGoods.Count;
                    }
                }
            }

            sw.Stop();

            Console.WriteLine("============================================================");
            Console.WriteLine($" THE WAR OF LOGISTIC - Headless Simulation Report (Seed {seed})");
            Console.WriteLine("============================================================");
            Console.WriteLine($" Simulated time : {simulatedSeconds} s ({totalTicks} ticks)");
            Console.WriteLine($" Real execution : {sw.ElapsedMilliseconds} ms ({(totalTicks / Math.Max(0.001, sw.Elapsed.TotalSeconds)):N0} ticks/sec)");
            Console.WriteLine($" Flags / Roads  : {roadNetwork.FlagCount} flags, {roadNetwork.SegmentCount} road segments, {roadNetwork.CarrierCount} carriers");
            Console.WriteLine($" Buildings      : {economy.Buildings.Count} placed, {completedBuildings} completed, {economy.CountUnconnectedBuildings()} unconnected");
            Console.WriteLine($" Logistics      : {deliveredGoods} physical goods delivered, peak flag queue = {maxFlagQueueSeen}/{FlagNode.MaxQueuedGoods}");
            Console.WriteLine($" Final Stockpile: Timber={economy.GetStock(ResourceIds.Timber)}, Planks={economy.GetStock(ResourceIds.Planks)}, Stone={economy.GetStock(ResourceIds.Stone)}");
            Console.WriteLine("------------------------------------------------------------");
            foreach (BuildingInstance b in economy.Buildings)
            {
                Console.WriteLine($"  - {b.Blueprint.DisplayName,-12} @ {b.OriginCoord} | State: {b.State,-19} | Produced: {b.TotalProduced}");
            }
            Console.WriteLine("============================================================");

            return (completedBuildings >= 4 && deliveredGoods > 0) ? 0 : 1;
        }

        private static void ConnectToHq(RoadNetwork roads, BuildingInstance hq, BuildingInstance b)
        {
            if (hq == null || b == null) return;
            roads.TryBuildAutoRoad(hq.EntranceFlagId, b.EntranceFlagCoord, out _);
        }

        private static BuildingInstance PlaceNearPoint(EconomySystem eco, WorldGrid world, string blueprintId, GridCoord preferred)
        {
            BuildingBlueprint bp = eco.GetBlueprint(blueprintId);
            for (int r = 0; r <= 12; r++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    for (int dx = -r; dx <= r; dx++)
                    {
                        GridCoord c = new GridCoord(preferred.X + dx, preferred.Z + dz);
                        if (eco.ValidatePlacement(bp, c, checkCost: false) == PlacementValidationResult.Valid)
                        {
                            if (eco.TryPlaceBuilding(blueprintId, c, prebuilt: false, out BuildingInstance inst))
                            {
                                return inst;
                            }
                        }
                    }
                }
            }
            return null;
        }

        private static BuildingInstance PlaceNearResource(EconomySystem eco, WorldGrid world, string blueprintId, ResourceNodeType targetType, GridCoord hqOrigin)
        {
            BuildingBlueprint bp = eco.GetBlueprint(blueprintId);
            GridCoord bestCoord = hqOrigin;
            int bestScore = int.MaxValue;
            bool found = false;

            for (int z = 8; z < world.Height - 8; z++)
            {
                for (int x = 8; x < world.Width - 8; x++)
                {
                    GridCoord c = new GridCoord(x, z);
                    if (eco.ValidatePlacement(bp, c, checkCost: false) != PlacementValidationResult.Valid) continue;

                    // Must be within 5 cells of target resource, preferring closest spot to HQ.
                    if (!HasResourceWithin(world, c, targetType, 5)) continue;

                    int distToHq = c.ManhattanDistanceTo(hqOrigin);
                    if (distToHq < bestScore)
                    {
                        bestScore = distToHq;
                        bestCoord = c;
                        found = true;
                    }
                }
            }

            if (found && eco.TryPlaceBuilding(blueprintId, bestCoord, prebuilt: false, out BuildingInstance inst))
            {
                return inst;
            }
            return null;
        }

        private static bool HasResourceWithin(WorldGrid world, GridCoord center, ResourceNodeType type, int radius)
        {
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    GridCoord c = new GridCoord(center.X + dx, center.Z + dz);
                    if (world.TryGetCell(c, out GridCell cell) && cell.ResourceNode == type)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
