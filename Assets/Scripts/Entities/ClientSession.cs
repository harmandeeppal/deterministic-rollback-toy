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

        /// <summary>Seconds to wait for a welcome before asking again, as either packet can be lost.</summary>
        public const float RetrySeconds = 0.5f;
        /// <summary>
        /// Longest believable round trip. A slower answer means the game was frozen, as in a hidden browser tab, and
        /// would start the client far too far ahead.
        /// </summary>
        public const float MaxRoundTripSeconds = 3f;

        /// <summary>True once a welcome packet has placed this client on the server's timeline.</summary>
        public bool HasJoined { get; private set; }

        /// <summary>True while a managed session has yet to join, so there is nothing to simulate from.</summary>
        public bool IsWaitingToJoin => _isManaged && !HasJoined;

        private readonly IClientConnection _network;
        private bool _isManaged; // set by Connect(): join before simulating, rejoin when out of step
        private bool _awaitingWelcome;
        private float _lastRequestAt;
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
        }

        /// <summary>Ask again if the last request has gone unanswered. Call once per frame.</summary>
        public void RetryIfUnanswered()
        {
            if (_awaitingWelcome && _network.LocalTime - _lastRequestAt >= RetrySeconds) SendRequest();
        }

        private void SendRequest()
        {
            _lastRequestAt = _network.LocalTime;
            _network.SendJoinRequest(new JoinRequest { sentAt = _lastRequestAt });
        }

        /// <summary>
        /// True if this client is waiting for a welcome and can use this one. Answers once, however many requests
        /// were sent.
        /// </summary>
        /// <param name="roundTripMs">Measured from the request this answers, so retries do not distort it.</param>
        public bool TakeWelcome(WelcomePacket welcome, out float roundTripMs)
        {
            float seconds = _network.LocalTime - welcome.requestSentAt;
            roundTripMs = seconds * 1000f;
            if (!_awaitingWelcome || seconds > MaxRoundTripSeconds) return false;

            _awaitingWelcome = false;
            return true;
        }

        /// <summary>
        /// Join, or rejoin, far enough ahead of the server that inputs arrive before they are needed.
        /// </summary>
        /// <param name="serverTick">Server tick when the welcome was sent.</param>
        /// <param name="roundTripMs">Time from request to welcome, in milliseconds.</param>
        /// <param name="currentTick">The client's last simulated tick.</param>
        /// <param name="startTick">Tick to continue from, when this returns true.</param>
        /// <returns>False if already far enough ahead: rejoining never moves the client backwards.</returns>
        public bool TryStart(uint serverTick, float roundTripMs, uint currentTick, out uint startTick)
        {
            // ceil(RTT / tick length), at least 3. The epsilon stops exact multiples rounding up.
            const double TickMs = 1000.0 / 60.0;
            uint rttTicks = Math.Max(3u, (uint)Math.Ceiling(roundTripMs / TickMs - 1e-9));
            startTick = serverTick + rttTicks + InputBufferHeadroom;

            _starvedStates = 0;
            if (HasJoined && startTick <= currentTick) return false;

            _startTick = startTick;
            HasJoined = true;
            return true;
        }

        /// <summary>True for states from before this session started, which our history cannot match.</summary>
        public bool Predates(uint serverTick)
        {
            return HasJoined && serverTick < _startTick;
        }

        /// <summary>
        /// Rejoin after a run of states simulated without our input: we are no longer far enough ahead.
        /// </summary>
        public void CheckInputsArriveInTime(StatePayload serverState)
        {
            if (serverState.tick <= _startTick) return; // we sent no input for these

            _starvedStates = serverState.confirmedInputTick < serverState.tick ? _starvedStates + 1 : 0;
            if (_starvedStates >= StarvedStatesBeforeRejoin) RequestWelcome();
        }
    }
}
