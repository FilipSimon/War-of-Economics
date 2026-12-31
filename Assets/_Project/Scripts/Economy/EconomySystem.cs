using System.Collections.Generic;
using TheWarOfLogistic.Core;
using TheWarOfLogistic.Logistics;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Economy
{
    public readonly struct ResourceAmount
    {
        public readonly string ResourceId;
        public readonly int Amount;

        public ResourceAmount(string resourceId, int amount)
        {
            ResourceId = resourceId;
            Amount = amount;
        }
    }

    /// <summary>
    /// Pure C# economy simulation module managing stockpiles and production buildings.
    /// Expanded in Phase 2 (building placement, construction sites, woodcutter/sawmill loop).
    /// </summary>
    public sealed class EconomySystem : ISimulatable
    {
        private readonly WorldGrid _world;
        private readonly RoadNetwork _roadNetwork;
        private readonly EventBus _eventBus;
        private readonly Dictionary<string, int> _stockpile = new Dictionary<string, int>();

        public EconomySystem(WorldGrid world, RoadNetwork roadNetwork, EventBus eventBus)
        {
            _world = world;
            _roadNetwork = roadNetwork;
            _eventBus = eventBus;
        }

        public int GetStock(string resourceId)
        {
            return _stockpile.TryGetValue(resourceId, out int amount) ? amount : 0;
        }

        public void AddStock(string resourceId, int delta)
        {
            if (string.IsNullOrEmpty(resourceId) || delta == 0) return;
            int next = GetStock(resourceId) + delta;
            _stockpile[resourceId] = next < 0 ? 0 : next;
        }

        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            // Phase 2: tick production buildings, construction progress, and input/output buffers.
        }
    }
}
