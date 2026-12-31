using TheWarOfLogistic.Core;
using TheWarOfLogistic.World;

namespace TheWarOfLogistic.Combat
{
    /// <summary>
    /// Pure C# combat & direct-control squad simulation module.
    /// Expanded in Phase 5 (recruited soldiers, direct RTS commands, territory expansion).
    /// </summary>
    public sealed class CombatSystem : ISimulatable
    {
        private readonly WorldGrid _world;
        private readonly EventBus _eventBus;

        public CombatSystem(WorldGrid world, EventBus eventBus)
        {
            _world = world;
            _eventBus = eventBus;
        }

        public void OnTick(long tickIndex, float fixedDeltaTime)
        {
            // Phase 5: update direct-control soldier squads, engagements, and border capture.
        }
    }
}
