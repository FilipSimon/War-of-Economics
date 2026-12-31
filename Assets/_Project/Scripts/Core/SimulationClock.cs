using System;
using System.Collections.Generic;

namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Fixed-timestep deterministic simulation clock supporting pause and speed multipliers (1x, 2x, 4x).
    /// Decouples simulation speed from Unity's rendering frame rate.
    /// </summary>
    public sealed class SimulationClock
    {
        private readonly List<ISimulatable> _systems = new List<ISimulatable>();
        private float _accumulator;

        public float FixedTickDuration { get; }
        public long CurrentTick { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;
        public bool IsPaused { get; set; }

        public event Action<long> TickCompleted;

        public SimulationClock(float ticksPerSecond = 10f)
        {
            if (ticksPerSecond <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
            }

            FixedTickDuration = 1f / ticksPerSecond;
        }

        public void Register(ISimulatable system)
        {
            if (system != null && !_systems.Contains(system))
            {
                _systems.Add(system);
            }
        }

        public void Unregister(ISimulatable system)
        {
            _systems.Remove(system);
        }

        public void SetSpeed(float multiplier)
        {
            if (multiplier < 0f) multiplier = 0f;
            if (multiplier > 8f) multiplier = 8f;
            SpeedMultiplier = multiplier;
        }

        /// <summary>
        /// Advances the simulation accumulator by real frame deltaTime and executes fixed ticks.
        /// </summary>
        public void Advance(float frameDeltaTime)
        {
            if (IsPaused || SpeedMultiplier <= 0f || frameDeltaTime <= 0f)
            {
                return;
            }

            // Clamp huge frame spikes (e.g. window focus regain) to avoid spiral of death.
            float clampedDelta = frameDeltaTime > 0.25f ? 0.25f : frameDeltaTime;
            _accumulator += clampedDelta * SpeedMultiplier;

            int maxTicksPerFrame = 8;
            int executed = 0;

            while (_accumulator >= FixedTickDuration && executed < maxTicksPerFrame)
            {
                _accumulator -= FixedTickDuration;
                CurrentTick++;

                for (int i = 0; i < _systems.Count; i++)
                {
                    _systems[i].OnTick(CurrentTick, FixedTickDuration);
                }

                TickCompleted?.Invoke(CurrentTick);
                executed++;
            }
        }
    }
}
