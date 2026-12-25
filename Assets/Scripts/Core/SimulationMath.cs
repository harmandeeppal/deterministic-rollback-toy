namespace DeterministicRollback.Core
{
    /// <summary>
    /// Deterministic simulation engine using pure Newtonian physics.
    /// CRITICAL: This is a stateless pure function - no global tick state.
    /// </summary>
    public static class SimulationMath
    {
        public const float FixedDeltaTime = 1.0f / 60.0f;
        private const float Force = 10.0f;

        /// <summary>
        /// Integrate physics for one tick.
        /// CRITICAL: Pure math only. Does NOT increment global tick.
        /// Returns identical output for identical inputs (deterministic).
        /// </summary>
        public static void Integrate(ref StatePayload current, ref InputPayload input)
        {
#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.BeginSample("SimulationMath.Integrate");
#endif
            // Apply input force
            current.velocity += (input.inputVector * Force) * FixedDeltaTime;

            // Integrate velocity into position
            current.position += current.velocity * FixedDeltaTime;

            // Update tick to match input
            current.tick = input.tick;
#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif
        }
    }
}
