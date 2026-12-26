using System;
using DeterministicRollback.Core;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Gives back lead the client no longer needs, such as after latency falls, by running its clock slightly slow.
    /// Every state says which input the server had received by then, so it shows how early our inputs arrive.
    /// </summary>
    public class LeadTrimmer
    {
        /// <summary>States to look at before judging the lead (1 second). Only the tightest one counts.</summary>
        public const int StatesPerCheck = 60;
        /// <summary>Extra spare ticks to leave alone, so ordinary jitter changes nothing.</summary>
        public const uint Tolerance = 2;
        /// <summary>Share of time held back while trimming: slow enough to be hard to notice.</summary>
        public const float SlowDown = 0.1f;

        private uint _leastSpare = uint.MaxValue;
        private int _statesSeen;
        private float _secondsToTrim;
        private uint _trimmedAtTick;

        /// <summary>Start judging afresh. Call when the client joins or rejoins.</summary>
        public void Reset()
        {
            _leastSpare = uint.MaxValue;
            _statesSeen = 0;
            _secondsToTrim = 0f;
            _trimmedAtTick = 0;
        }

        /// <summary>Learn from a server state how many ticks early our inputs arrive.</summary>
        public void Observe(StatePayload state)
        {
            // Until the server reaches inputs sent after the last trim, its states still show the old lead.
            if (_secondsToTrim > 0f || state.tick <= _trimmedAtTick) return;

            uint spare = state.confirmedInputTick > state.tick ? state.confirmedInputTick - state.tick : 0;
            _leastSpare = Math.Min(_leastSpare, spare);
            if (++_statesSeen < StatesPerCheck) return;

            if (_leastSpare > ClientSession.InputBufferHeadroom + Tolerance)
            {
                _secondsToTrim = (_leastSpare - ClientSession.InputBufferHeadroom) * SimulationMath.FixedDeltaTime;
            }
            _leastSpare = uint.MaxValue;
            _statesSeen = 0;
        }

        /// <summary>Time to simulate for a frame: all of it, or slightly less while trimming.</summary>
        public float Pace(float deltaTime, uint currentTick)
        {
            if (_secondsToTrim <= 0f) return deltaTime;

            float held = Math.Min(deltaTime * SlowDown, _secondsToTrim);
            _secondsToTrim -= held;
            _trimmedAtTick = currentTick;
            return deltaTime - held;
        }
    }
}
