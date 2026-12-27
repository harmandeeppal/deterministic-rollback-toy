using System;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Authoritative server simulation core. Runs a fixed-step simulation at 60Hz using an accumulator.
    /// A plain class, so it can be tested without a scene.
    /// </summary>
    public class ServerEntity
    {
        private const uint InputBufferSize = 4096;

        /// <summary>Ticks to go on repeating the last known input after hearing nothing (1.5s). Then the player is still.</summary>
        public const int MaxHeldTicks = 90;

        /// <summary>Next tick to simulate.</summary>
        public uint ServerTick { get; private set; } = 1;

        public RingBuffer<InputPayload> ServerInputBuffer { get; } = new RingBuffer<InputPayload>(InputBufferSize);
        public StatePayload CurrentState { get; private set; }

        /// <summary>Ticks simulated by the most recent update.</summary>
        public int TicksProcessed { get; private set; }

        /// <summary>Newest input tick received, sent back to the client with every state.</summary>
        public uint LastConfirmedInputTick { get; private set; }

        /// <summary>Time accumulated towards the next tick.</summary>
        public float Timer => _clock.Accumulated;

        // Stands in for inputs that have not arrived.
        private InputPayload _lastKnownInput;
        private int _ticksSinceHeard;

        private readonly FixedStepClock _clock = new FixedStepClock();
        private readonly IServerConnection _network;

        /// <summary>Start at the spawn state and listen to the network.</summary>
        public ServerEntity(IServerConnection network)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _network.OnInputBatchReceived += OnInputBatchReceived;
            _network.OnJoinRequested += OnJoinRequested;
        }

        /// <summary>
        /// Stop listening to the network. Call when discarding the server while its network lives on.
        /// </summary>
        public void Disconnect()
        {
            _network.OnInputBatchReceived -= OnInputBatchReceived;
            _network.OnJoinRequested -= OnJoinRequested;
        }

        private void OnJoinRequested(JoinRequest request)
        {
            WelcomePacket welcome = GenerateWelcomePacket();
            welcome.requestSentAt = request.sentAt;
            _network.SendWelcome(welcome);
        }

        private void OnInputBatchReceived(InputBatch batch)
        {
            _ticksSinceHeard = 0;
            for (int i = 0; i < batch.count; i++)
            {
                var input = batch.Get(i);
                // Too late for its own tick, but still the best guide to what the player is doing now
                if (input.tick < ServerTick && input.tick > _lastKnownInput.tick) _lastKnownInput = input;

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

        /// <summary>
        /// Advance simulation by Time.deltaTime. Call once per frame.
        /// </summary>
        public void Update()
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
            _ticksSinceHeard++;
            StatePayload state = CurrentState;
            SimulationMath.Integrate(ref state, ref input);
            state.confirmedInputTick = LastConfirmedInputTick;

            CurrentState = state;
            _network.SendState(state);
            ServerTick++;
        }

        /// <summary>The client's input for a tick or, if it has not arrived, the last one known.</summary>
        private InputPayload GetInputOrPredict(uint tick)
        {
            if (ServerInputBuffer.Contains(tick)) return _lastKnownInput = ServerInputBuffer[tick];

            bool isSilent = _ticksSinceHeard >= MaxHeldTicks;
            return new InputPayload { tick = tick, inputVector = isSilent ? Vector2.zero : _lastKnownInput.inputVector };
        }

        public WelcomePacket GenerateWelcomePacket()
        {
            return new WelcomePacket { startTick = ServerTick, startState = CurrentState };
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
