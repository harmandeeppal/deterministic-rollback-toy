using System;

namespace DeterministicRollback.Core
{
    /// <summary>
    /// Turns uneven frame times into whole simulation ticks, so the client and server count time identically.
    /// </summary>
    public class FixedStepClock
    {
        /// <summary>Most ticks to simulate in one frame. Stops a slow frame causing ever slower ones.</summary>
        public const int MaxTicksPerFrame = 10;

        private const double Epsilon = 1e-6; // so float rounding cannot drop a tick

        /// <summary>Seconds accumulated towards ticks not yet taken.</summary>
        public float Accumulated { get; private set; }

        /// <summary>True if the last <see cref="TakeTicks"/> hit the limit and left whole ticks for later.</summary>
        public bool IsBehind { get; private set; }

        public void Add(float deltaTime) => Accumulated += deltaTime;

        public void Reset(float accumulated = 0f)
        {
            Accumulated = accumulated;
            IsBehind = false;
        }

        /// <summary>Remove the whole ticks that are due, up to the limit, and return how many to simulate.</summary>
        public int TakeTicks()
        {
            int due = (int)Math.Floor((Accumulated + Epsilon) / SimulationMath.FixedDeltaTime);
            int taken = Math.Min(due, MaxTicksPerFrame);
            IsBehind = due > taken;

            // Subtract once to avoid accumulating rounding error, and snap tiny residuals to zero.
            Accumulated -= taken * SimulationMath.FixedDeltaTime;
            if (Accumulated < (float)Epsilon) Accumulated = 0f;
            return taken;
        }
    }
}
