using System;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// The client's place on the server's timeline: when to ask to join, where to start, and when the client
    /// has fallen out of step and must ask again. Holds no simulation state.
    /// </summary>
    public class ClientSession
    {
        /// <summary>Spare ticks of lead, so a repeated input still arrives in time after a lost packet.</summary>
        public const uint InputBufferHeadroom = 2;
        /// <summary>Consecutive server states simulated without our input before the client rejoins (0.5s).</summary>
        public const int StarvedStatesBeforeRejoin = 30;

        /// <summary>Most ticks to make up by running fast (1.5s). Further behind than this, jumping is quicker.</summary>
        public const uint MaxCatchUpTicks = 90;

        /// <summary>Seconds to wait for a welcome before asking again, as either packet can be lost.</summary>
        public const float RetrySeconds = 0.5f;
        /// <summary>
        /// A frame longer than this hides how long a packet really took, so a round trip that includes one is measured
        /// again.
        /// </summary>
        public const float SlowFrameSeconds = 0.05f;
        /// <summary>Seconds to hold out for a clean measurement. After that any answer will do, so slow machines can join.</summary>
        public const float CleanMeasurementSeconds = 1f;
        /// <summary>
        /// Most that one frame can add to a measured round trip. Unity's clock jumps while a page loads or after a tab
        /// was hidden, and counting that as latency would start the client far too far ahead.
        /// </summary>
        public const float MaxFrameSeconds = 0.1f;

        /// <summary>True once a welcome packet has placed this client on the server's timeline.</summary>
        public bool HasJoined { get; private set; }

        /// <summary>True while a managed session has yet to join, so there is nothing to simulate from.</summary>
        public bool IsWaitingToJoin => _isManaged && !HasJoined;

        private readonly IClientConnection _network;
        private readonly LeadKeeper _leadKeeper = new LeadKeeper();
        private bool _isManaged; // set by Connect(): join before simulating, rejoin when out of step
        private bool _awaitingWelcome;
        private float _lastRequestAt;
        private float _clock;
        private float _lastLocalTime;
        private float _lastSlowFrameAt;
        private float _waitingSince;
        private uint _startTick;
        private int _starvedStates;

        public ClientSession(IClientConnection network)
        {
            _network = network;
        }

        /// <summary>Ask the server to let this client in, and rejoin from now on when out of step.</summary>
        public void Connect()
        {
            _isManaged = true;
            RequestWelcome();
        }

        public void Disconnect()
        {
            _isManaged = false;
            _awaitingWelcome = false;
        }

        /// <summary>Request a welcome packet, unless unmanaged or already waiting for one.</summary>
        public void RequestWelcome()
        {
            if (!_isManaged || _awaitingWelcome) return;
            _awaitingWelcome = true;
            SendRequest();
            _waitingSince = _lastRequestAt;
        }

        /// <summary>Ask again if the last request has gone unanswered. Call once per frame.</summary>
        public void RetryIfUnanswered()
        {
            if (_awaitingWelcome && ReadClock() - _lastRequestAt >= RetrySeconds) SendRequest();
        }

        private void SendRequest()
        {
            _lastRequestAt = ReadClock();
            _network.SendJoinRequest(new JoinRequest { sentAt = _lastRequestAt });
        }

        /// <summary>Seconds on a clock that leaves out jumps. Only runs correctly while a request is unanswered.</summary>
        private float ReadClock()
        {
            float now = _network.LocalTime;
            float elapsed = now - _lastLocalTime;
            _clock += Math.Min(elapsed, MaxFrameSeconds);
            if (elapsed > SlowFrameSeconds) _lastSlowFrameAt = _clock;
            _lastLocalTime = now;
            return _clock;
        }

        /// <summary>
        /// True if this client is waiting for a welcome and trusts this one's timing. Answers once, however many
        /// requests were sent.
        /// </summary>
        /// <param name="roundTripMs">Measured from the request this answers, so retries do not distort it.</param>
        public bool TakeWelcome(WelcomePacket welcome, out float roundTripMs)
        {
            roundTripMs = 0f;
            if (!_awaitingWelcome) return false;

            float now = ReadClock();
            bool includesSlowFrame = _lastSlowFrameAt > welcome.requestSentAt;
            if (includesSlowFrame && now - _waitingSince < CleanMeasurementSeconds)
            {
                if (_lastSlowFrameAt > _lastRequestAt) SendRequest(); // no clean request is on its way
                return false;
            }

            _awaitingWelcome = false;
            roundTripMs = (now - welcome.requestSentAt) * 1000f;
            return true;
        }

        /// <summary>
        /// Join, or rejoin, far enough ahead of the server that inputs arrive before they are needed. A client that is
        /// only a little short of that catches up by running fast, so the player sees no jump.
        /// </summary>
        /// <param name="serverTick">Server tick when the welcome was sent.</param>
        /// <param name="roundTripMs">Time from request to welcome, in milliseconds.</param>
        /// <param name="currentTick">The client's last simulated tick.</param>
        /// <param name="startTick">Tick to continue from, when this returns true.</param>
        /// <returns>
        /// False if there is nowhere to jump to: we are catching up, or already far enough ahead. Rejoining never moves
        /// the client backwards.
        /// </returns>
        public bool TryStart(uint serverTick, float roundTripMs, uint currentTick, out uint startTick)
        {
            // ceil(RTT / tick length), at least 3. The epsilon stops exact multiples rounding up.
            const double TickMs = 1000.0 / 60.0;
            uint rttTicks = Math.Max(3u, (uint)Math.Ceiling(roundTripMs / TickMs - 1e-9));
            startTick = serverTick + rttTicks + InputBufferHeadroom;

            _starvedStates = 0;
            _leadKeeper.Reset();
            if (HasJoined && startTick <= currentTick) return false;
            if (HasJoined && startTick - currentTick <= MaxCatchUpTicks)
            {
                _leadKeeper.CatchUp(startTick - currentTick);
                return false;
            }

            _startTick = startTick;
            HasJoined = true;
            return true;
        }

        /// <summary>True for states from before this session started, which our history cannot match.</summary>
        public bool Predates(uint serverTick)
        {
            return HasJoined && serverTick < _startTick;
        }

        /// <summary>Time to simulate for a frame. A little more or less than all of it while changing our lead.</summary>
        public float Pace(float deltaTime, uint currentTick) => _leadKeeper.Pace(deltaTime, currentTick);

        /// <summary>
        /// Rejoin after a run of states simulated without our input, as we are no longer far enough ahead.
        /// If inputs arrive much too early instead, start giving the extra lead back.
        /// </summary>
        public void CheckInputsArriveInTime(StatePayload serverState)
        {
            if (serverState.tick <= _startTick) return; // we sent no input for these
            if (_leadKeeper.IsCatchingUp(serverState.tick)) return;

            _starvedStates = serverState.confirmedInputTick < serverState.tick ? _starvedStates + 1 : 0;
            if (_starvedStates >= StarvedStatesBeforeRejoin) RequestWelcome();
            if (_isManaged) _leadKeeper.Observe(serverState);
        }
    }
}
