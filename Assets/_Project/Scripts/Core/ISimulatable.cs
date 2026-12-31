namespace TheWarOfLogistic.Core
{
    /// <summary>
    /// Implemented by simulation subsystems driven at a fixed tick rate.
    /// </summary>
    public interface ISimulatable
    {
        void OnTick(long tickIndex, float fixedDeltaTime);
    }
}
