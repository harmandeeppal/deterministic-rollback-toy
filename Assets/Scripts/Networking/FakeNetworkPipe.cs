using System;
using System.Collections.Generic;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>
    /// Fake network simulation with latency, packet loss, and time-ordered delivery.
    /// CRITICAL: Uses List (not Queue) to allow out-of-order delivery based on deliveryTime.
    /// UDP allows packets with low latency to overtake high-latency packets (no head-of-line blocking).
    /// Each instance is a separate network, so sessions cannot hear each other.
    /// </summary>
    public class FakeNetworkPipe : IClientConnection, IServerConnection
    {
        private const float MaxLatencyMs = 5000f;

        private float _latencyMs;
        private float _packetLossChance;

        /// <summary>
        /// One-way latency in milliseconds. Clamped to [0, 5000ms] to prevent invalid values.
        /// </summary>
        public float LatencyMs
        {
            get => _latencyMs;
            set => _latencyMs = Mathf.Clamp(value, 0f, MaxLatencyMs);
        }

        /// <summary>
        /// Packet loss chance as a ratio [0.0, 1.0]. Clamped to prevent invalid values.
        /// </summary>
        public float PacketLossChance
        {
            get => _packetLossChance;
            set => _packetLossChance = Mathf.Clamp(value, 0f, 1f);
        }

        // Unreliable channels: input and state
        private readonly List<Packet<InputBatch>> _inputList = new List<Packet<InputBatch>>(1024);
        private readonly List<Packet<StatePayload>> _stateList = new List<Packet<StatePayload>>(1024);

        // Handshake channels: delayed like everything else, but never dropped (a real client would retry)
        private readonly List<Packet<JoinRequest>> _joinList = new List<Packet<JoinRequest>>(4);
        private readonly List<Packet<WelcomePacket>> _welcomeList = new List<Packet<WelcomePacket>>(4);

        public event Action<InputBatch> OnInputBatchReceived;
        public event Action<StatePayload> OnStateReceived;
        public event Action<JoinRequest> OnJoinRequested;
        public event Action<WelcomePacket> OnWelcomeReceived;

        /// <summary>
        /// Get current time for packet delivery calculations.
        /// DESIGN NOTE: Production systems should use ITimeProvider abstraction for testability.
        /// This implementation uses direct Unity API for simplicity in a learning/reference context.
        /// See "Time Abstraction Trade-off" in docs/design-notes.md.
        /// </summary>
        /// <returns>Time.unscaledTime in PlayMode (production), Time.realtimeSinceStartup in EditMode (tests)</returns>
        private static float GetCurrentTime() => Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup;

        /// <summary>Send an input batch under the configured latency and loss.</summary>
        public void SendInput(InputBatch batch) => SendInput(batch, _latencyMs, _packetLossChance);

        /// <summary>Send a state under the configured latency and loss.</summary>
        public void SendState(StatePayload state) => SendState(state, _latencyMs, _packetLossChance);

        /// <summary>Ask the server for a welcome packet.</summary>
        public void SendJoinRequest()
        {
            _joinList.Add(new Packet<JoinRequest> { deliveryTime = GetCurrentTime() + _latencyMs / 1000f });
        }

        /// <summary>Answer a join request.</summary>
        public void SendWelcome(WelcomePacket welcome)
        {
            _welcomeList.Add(new Packet<WelcomePacket>
            {
                payload = welcome,
                deliveryTime = GetCurrentTime() + _latencyMs / 1000f
            });
        }

        /// <summary>
        /// Send input batch with simulated latency and packet loss.
        /// CRITICAL: InputBatch is copied by value into List (snapshot semantics).
        /// </summary>
        public void SendInput(InputBatch batch, float latencyMs, float lossChance)
        {
            // Packet loss simulation
            if (UnityEngine.Random.value < lossChance)
            {
                return; // Packet dropped
            }

            // Calculate delivery time
            float deliveryTime = GetCurrentTime() + (latencyMs / 1000f);

            // Add to list (batch is copied by value)
            _inputList.Add(new Packet<InputBatch>
            {
                payload = batch,
                deliveryTime = deliveryTime
            });
        }

        /// <summary>
        /// Send state with simulated latency and packet loss.
        /// </summary>
        public void SendState(StatePayload state, float latencyMs, float lossChance)
        {
            // Packet loss simulation
            if (UnityEngine.Random.value < lossChance)
            {
                return; // Packet dropped
            }

            // Calculate delivery time
            float deliveryTime = GetCurrentTime() + (latencyMs / 1000f);

            // Add to list
            _stateList.Add(new Packet<StatePayload>
            {
                payload = state,
                deliveryTime = deliveryTime
            });
        }

        /// <summary>
        /// Deliver every packet that is due. Call once per frame.
        /// </summary>
        public void ProcessPackets()
        {
#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.BeginSample("FakeNetworkPipe.ProcessPackets");
#endif

            // PAUSE HANDLING: Skip packet processing when paused
            // Prevents packet accumulation during Time.timeScale = 0 debugging sessions
            if (Time.timeScale == 0f)
            {
#if UNITY_EDITOR
                UnityEngine.Profiling.Profiler.EndSample();
#endif
                return;
            }

            // Get current time for delivery checks
            float currentTime = GetCurrentTime();

            Deliver(_joinList, OnJoinRequested, currentTime);
            Deliver(_inputList, OnInputBatchReceived, currentTime);
            Deliver(_welcomeList, OnWelcomeReceived, currentTime);
            Deliver(_stateList, OnStateReceived, currentTime);

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif
        }

        /// <summary>
        /// Hand over every packet that is due. Iterates backwards so each can be removed by swapping
        /// in the last element.
        /// </summary>
        private static void Deliver<T>(List<Packet<T>> channel, Action<T> receivers, float currentTime) where T : struct
        {
            for (int i = channel.Count - 1; i >= 0; i--)
            {
                if (channel[i].deliveryTime > currentTime) continue;

                receivers?.Invoke(channel[i].payload);

                int lastIndex = channel.Count - 1;
                channel[i] = channel[lastIndex];
                channel.RemoveAt(lastIndex);
            }
        }

        /// <summary>Input batches still in flight.</summary>
        public int PendingInputCount => _inputList.Count;

        /// <summary>States still in flight.</summary>
        public int PendingStateCount => _stateList.Count;
    }
}
