using System;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Authoritative server simulation core. Runs a fixed-step simulation at 60Hz using an accumulator.
    /// Testable in EditMode by calling UpdateWithDelta(float).
    /// </summary>
    public class ServerEntity : MonoBehaviour
    {
        private const uint InputBufferSize = 4096;

        /// <summary>Next tick to simulate.</summary>
        public uint ServerTick { get; private set; }

        public RingBuffer<InputPayload> ServerInputBuffer { get; private set; }
        public StatePayload CurrentState { get; private set; }

        /// <summary>Ticks simulated by the most recent update.</summary>
        public int TicksProcessed { get; private set; }

        /// <summary>Newest input tick received, sent back to the client with every state.</summary>
        public uint LastConfirmedInputTick { get; private set; }

        /// <summary>Time accumulated towards the next tick.</summary>
        public float Timer => _clock.Accumulated;

        private readonly FixedStepClock _clock = new FixedStepClock();

        void Awake()
        {
            Initialize();
        }

        public void Initialize()
        {
            _clock.Reset();
            ServerInputBuffer = new RingBuffer<InputPayload>(InputBufferSize);
            CurrentState = new StatePayload { tick = 0, position = Vector2.zero, velocity = Vector2.zero, confirmedInputTick = 0 };
            ServerTick = 1;
            LastConfirmedInputTick = 0;

            // Ensure subscription is active for tests that call ProcessPackets immediately
            Subscribe();
        }

        void OnEnable()
        {
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        // Unsubscribes first: Awake and OnEnable both call this, and a second handler would outlive OnDisable.
        private void Subscribe()
        {
            Unsubscribe();
            FakeNetworkPipe.OnInputBatchReceived += OnInputBatchReceived;
            FakeNetworkPipe.OnJoinRequested += OnJoinRequested;
        }

        private void Unsubscribe()
        {
            FakeNetworkPipe.OnInputBatchReceived -= OnInputBatchReceived;
            FakeNetworkPipe.OnJoinRequested -= OnJoinRequested;
        }

        private void OnJoinRequested(JoinRequest request)
        {
            FakeNetworkPipe.SendWelcome(GenerateWelcomePacket());
        }

        private void OnInputBatchReceived(InputBatch batch)
        {
            for (int i = 0; i < batch.count; i++)
            {
                var input = batch.Get(i);
                // Validate tick range and avoid overwriting newer data
                if (input.tick >= ServerTick && input.tick < ServerTick + ServerInputBuffer.Capacity)
                {
                    if (!ServerInputBuffer.Contains(input.tick))
                    {
                        ServerInputBuffer[input.tick] = input;
                    }
                    LastConfirmedInputTick = Math.Max(LastConfirmedInputTick, input.tick);
                }
            }
        }

        void Update()
        {
            UpdateWithDelta(Time.deltaTime);
        }

        public void UpdateWithDelta(float deltaTime)
        {
            _clock.Add(deltaTime);

            TicksProcessed = 0;
            int toProcess = _clock.TakeTicks();

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.BeginSample("ServerEntity.SimulationLoop");
#endif

            for (int i = 0; i < toProcess; i++)
            {
                SimulateTick();
                TicksProcessed++;
            }

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif

            if (_clock.IsBehind)
            {
                Debug.LogWarning($"Server simulation spiral: clamped to {FixedStepClock.MaxTicksPerFrame} ticks. Backlog remaining: {_clock.Accumulated:F3}s");
            }
        }

        private void SimulateTick()
        {
            InputPayload input = GetInputOrPredict(ServerTick);
            StatePayload state = CurrentState;
            SimulationMath.Integrate(ref state, ref input);
            state.confirmedInputTick = LastConfirmedInputTick;

            CurrentState = state;
            FakeNetworkPipe.SendState(state);
            ServerTick++;
        }

        /// <summary>The client's input for a tick or, if it has not arrived, the one before it, or none.</summary>
        private InputPayload GetInputOrPredict(uint tick)
        {
            if (ServerInputBuffer.Contains(tick)) return ServerInputBuffer[tick];

            var input = new InputPayload { tick = tick, inputVector = Vector2.zero };
            if (ServerInputBuffer.Contains(tick - 1)) input.inputVector = ServerInputBuffer[tick - 1].inputVector;
            return input;
        }

        public WelcomePacket GenerateWelcomePacket()
        {
            return new WelcomePacket { startTick = ServerTick, startState = CurrentState };
        }

        /// <summary>
        /// Emit an authoritative state correction (test helper). This sends a StatePayload via the FakeNetworkPipe.
        /// </summary>
        public void EmitStateCorrection(StatePayload correctedState, float latencyMs = 0f, float lossChance = 0f)
        {
            FakeNetworkPipe.SendState(correctedState, latencyMs, lossChance);
        }

        /// <summary>
        /// Teleport the server by one unit, so the client's prediction is wrong and must be rolled back.
        /// </summary>
        public void ForceDesync()
        {
            var state = CurrentState;
            state.position = new Vector2(state.position.x + 1.0f, state.position.y);
            CurrentState = state;
        }
    }
}
