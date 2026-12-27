using System;
using DeterministicRollback.Core;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Changes how far ahead of the server the client is without a jump, by running its clock slightly fast or slow.
    /// Too little lead is made up as soon as it is known. Too much, such as after latency falls, is found here: every
    /// state says which input the server had received by then, so it shows how early our inputs arrive.
    /// </summary>
    public class LeadKeeper
    {
        /// <summary>States to look at before judging the lead (1 second). Only the tightest one counts.</summary>
        public const int StatesPerCheck = 60;
        /// <summary>Extra spare ticks to leave alone, so ordinary jitter changes nothing.</summary>
        public const uint Tolerance = 2;
        /// <summary>Share of time held back while giving lead back: slow enough to be hard to notice.</summary>
        public const float SlowDown = 0.1f;
        /// <summary>Share of time added while catching up. Faster, because inputs arrive too late until it is done.</summary>
        public const float SpeedUp = 0.5f;

        private uint _leastSpare = uint.MaxValue;
        private int _statesSeen;
        private float _secondsToGain; // negative while giving lead back
        private uint _adjustedAtTick;
        private uint _caughtUpAtTick;

        /// <summary>Start judging afresh. Call when the client joins or rejoins.</summary>
        public void Reset()
        {
            _leastSpare = uint.MaxValue;
            _statesSeen = 0;
            _secondsToGain = 0f;
            _adjustedAtTick = 0;
            _caughtUpAtTick = 0;
        }

        /// <summary>Run fast until this many ticks have been gained.</summary>
        public void CatchUp(uint ticks)
        {
            Reset();
            _secondsToGain = ticks * SimulationMath.FixedDeltaTime;
        }

        /// <summary>
        /// True while catching up, and for states from before it took effect. Inputs are expected to be late in these, so
        /// they are no reason to rejoin again.
        /// </summary>
        public bool IsCatchingUp(uint serverTick) => _secondsToGain > 0f || serverTick <= _caughtUpAtTick;

        /// <summary>Learn from a server state how many ticks early our inputs arrive.</summary>
        public void Observe(StatePayload state)
        {
            // Until the server reaches inputs sent after the last change, its states still show the old lead.
            if (_secondsToGain != 0f || state.tick <= _adjustedAtTick) return;

            uint spare = state.confirmedInputTick > state.tick ? state.confirmedInputTick - state.tick : 0;
            _leastSpare = Math.Min(_leastSpare, spare);
            if (++_statesSeen < StatesPerCheck) return;

            if (_leastSpare > ClientSession.InputBufferHeadroom + Tolerance)
            {
                _secondsToGain = -(_leastSpare - ClientSession.InputBufferHeadroom) * SimulationMath.FixedDeltaTime;
            }
            _leastSpare = uint.MaxValue;
            _statesSeen = 0;
        }

        /// <summary>Time to simulate for a frame: all of it, or slightly more or less while adjusting.</summary>
        public float Pace(float deltaTime, uint currentTick)
        {
            if (_secondsToGain == 0f) return deltaTime;

            float gained = _secondsToGain > 0f
                ? Math.Min(deltaTime * SpeedUp, _secondsToGain)
                : Math.Max(-deltaTime * SlowDown, _secondsToGain);
            _secondsToGain -= gained;
            _adjustedAtTick = currentTick;
            if (gained > 0f) _caughtUpAtTick = currentTick;
            return deltaTime + gained;
        }
    }
}
