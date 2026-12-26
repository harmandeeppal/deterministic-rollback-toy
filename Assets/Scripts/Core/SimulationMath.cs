namespace DeterministicRollback.Core
{
    /// <summary>
    /// The one physics step, shared by client and server: a point mass pushed by the input, with no friction.
    /// </summary>
    public static class SimulationMath
    {
        public const float FixedDeltaTime = 1.0f / 60.0f;
        private const float Force = 10.0f;

        /// <summary>
        /// Advance a state by one tick. Identical inputs give identical results, which rollback depends on.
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
