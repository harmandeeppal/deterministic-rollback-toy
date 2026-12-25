using System;
using System.Collections.Generic;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>A client's request for a welcome packet. Carries no data: there is one client.</summary>
    public struct JoinRequest { }

    /// <summary>
    /// Fake network simulation with latency, packet loss, and time-ordered delivery.
    /// CRITICAL: Uses List (not Queue) to allow out-of-order delivery based on deliveryTime.
    /// UDP allows packets with low latency to overtake high-latency packets (no head-of-line blocking).
    /// </summary>
    public class FakeNetworkPipe : MonoBehaviour
    {
        // Runtime-configurable network parameters (Phase 9: UI Controls)
        // Static because sending is static; this is the only place network conditions are stored.
        private static float _latencyMs = 0f;
        private static float _packetLossChance = 0f;

        /// <summary>One-way latency applied to all traffic, readable without creating the pipe object.</summary>
        public static float ConfiguredLatencyMs => _latencyMs;

        /// <summary>
        /// One-way latency in milliseconds. Clamped to [0, 5000ms] to prevent invalid values.
        /// </summary>
        public float LatencyMs
        {
            get => _latencyMs;
            set => _latencyMs = Mathf.Clamp(value, 0f, 5000f);
        }

        /// <summary>
        /// Packet loss chance as a ratio [0.0, 1.0]. Clamped to prevent invalid values.
        /// </summary>
        public float PacketLossChance
        {
            get => _packetLossChance;
            set => _packetLossChance = Mathf.Clamp(value, 0f, 1f);
        }
        // Singleton instance
        private static FakeNetworkPipe _instance;
        public static FakeNetworkPipe Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("FakeNetworkPipe");
                    _instance = go.AddComponent<FakeNetworkPipe>();
                    
                    // Only use DontDestroyOnLoad in PlayMode
                    if (Application.isPlaying)
                    {
                        DontDestroyOnLoad(go);
                    }
                }
                return _instance;
            }
        }

        // Unreliable channels: input and state
        private static List<Packet<InputBatch>> _inputList = new List<Packet<InputBatch>>(1024);
        private static List<Packet<StatePayload>> _stateList = new List<Packet<StatePayload>>(1024);

        // Handshake channels: delayed like everything else, but never dropped (a real client would retry)
        private static List<Packet<JoinRequest>> _joinList = new List<Packet<JoinRequest>>(4);
        private static List<Packet<WelcomePacket>> _welcomeList = new List<Packet<WelcomePacket>>(4);

        // Static events for subscribers
        public static event Action<InputBatch> OnInputBatchReceived;
        public static event Action<StatePayload> OnStateReceived;
        public static event Action<JoinRequest> OnJoinRequested;
        public static event Action<WelcomePacket> OnWelcomeReceived;

        /// <summary>
        /// Get current time for packet delivery calculations.
        /// DESIGN NOTE: Production systems should use ITimeProvider abstraction for testability.
        /// This implementation uses direct Unity API for simplicity in a learning/reference context.
        /// See README Time Abstraction Trade-off section.
        /// </summary>
        /// <returns>Time.unscaledTime in PlayMode (production), Time.realtimeSinceStartup in EditMode (tests)</returns>
        private static float GetCurrentTime() => Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup;

        /// <summary>Send an input batch under the configured latency and loss.</summary>
        public static void SendInput(InputBatch batch) => SendInput(batch, _latencyMs, _packetLossChance);

        /// <summary>Send a state under the configured latency and loss.</summary>
        public static void SendState(StatePayload state) => SendState(state, _latencyMs, _packetLossChance);

        /// <summary>Ask the server for a welcome packet.</summary>
        public static void SendJoinRequest()
        {
            _joinList.Add(new Packet<JoinRequest> { deliveryTime = GetCurrentTime() + _latencyMs / 1000f });
        }

        /// <summary>Answer a join request.</summary>
        public static void SendWelcome(WelcomePacket welcome)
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
        public static void SendInput(InputBatch batch, float latencyMs, float lossChance)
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
        public static void SendState(StatePayload state, float latencyMs, float lossChance)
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
        /// Process packets in time-order (not insertion-order).
        /// CRITICAL: Pause handling prevents packet accumulation during debugging.
        /// </summary>
        private void Update()
        {
            ProcessPackets();
        }

        /// <summary>
        /// Process packets manually (for tests and Update()).
        /// </summary>
        public static void ProcessPackets()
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

        /// <summary>
        /// Reset the network: pending packets, subscribers, latency and loss (for testing).
        /// </summary>
        public static void Clear()
        {
            _inputList.Clear();
            _stateList.Clear();
            _joinList.Clear();
            _welcomeList.Clear();
            _latencyMs = 0f;
            _packetLossChance = 0f;

            // Clear event handlers to prevent cross-test contamination
            OnInputBatchReceived = null;
            OnStateReceived = null;
            OnJoinRequested = null;
            OnWelcomeReceived = null;
        }

        /// <summary>
        /// Get pending packet counts (for debugging/testing).
        /// </summary>
        public static int GetPendingInputCount() => _inputList.Count;
        public static int GetPendingStateCount() => _stateList.Count;
    }
}
