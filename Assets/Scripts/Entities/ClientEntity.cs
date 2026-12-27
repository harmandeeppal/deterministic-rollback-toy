using System;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Client-side prediction and reconciliation, as a plain class so it can be tested without a scene.
    /// Runs a fixed 60Hz simulation from an accumulator. Joining and rejoining live in <see cref="ClientSession"/>.
    ///
    /// Invariant: <see cref="CurrentTick"/> is the last simulated tick, and StateBuffer always holds its state.
    /// </summary>
    public class ClientEntity
    {
        public const uint BufferSize = 4096u;
        public const uint MaxResimulationTicks = 300u;
        public const float ReconciliationTolerance = 0.01f;

        /// <summary>Last simulated tick. Starts at 0, the spawn state.</summary>
        public uint CurrentTick { get; private set; }

        public RingBuffer<InputPayload> InputBuffer { get; } = new RingBuffer<InputPayload>(BufferSize);
        public RingBuffer<StatePayload> StateBuffer { get; } = new RingBuffer<StatePayload>(BufferSize);

        /// <summary>Ticks simulated by the most recent update.</summary>
        public int TicksProcessed { get; private set; }

        /// <summary>Supplies the input vector for each simulated tick.</summary>
        public Func<Vector2> InputProvider { get; set; } = () => Vector2.zero;

        /// <summary>When true, input is a deterministic circle derived from the tick instead of InputProvider.</summary>
        public bool UseAutoMove { get; set; }

        /// <summary>Newest input tick the server has said it received.</summary>
        public uint LastServerConfirmedInputTick { get; private set; }

        /// <summary>True once a welcome packet has placed this client on the server's timeline.</summary>
        public bool HasJoined => _session.HasJoined;

        /// <summary>Times a wrong prediction was rewound and replayed. Excludes hard snaps.</summary>
        public int RollbackCount { get; private set; }

        /// <summary>Ticks replayed by the most recent rollback.</summary>
        public int LastRollbackTicks { get; private set; }

        /// <summary>
        /// Sum of every jump that corrections and rejoins have made in the position to draw. Rendering compares it
        /// with the last value it saw to smooth the jump out. The simulation never uses it.
        /// </summary>
        public Vector2 TotalCorrection { get; private set; }

        public event Action OnReconciliationPerformed;

        private readonly FixedStepClock _clock = new FixedStepClock();

        // Newest server state not yet reconciled; older ones are superseded.
        private StatePayload? _latestServerState;
        private uint _newestStateTick; // also remembers states already reconciled

        private readonly IClientConnection _network;
        private readonly ClientSession _session;

        /// <summary>Start at the spawn state and listen to the network.</summary>
        public ClientEntity(IClientConnection network)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            _session = new ClientSession(network);
            StateBuffer[0] = new StatePayload();

            // Subscribing allocates, so it happens here and never in the per-frame path.
            _network.OnStateReceived += OnStateReceived;
            _network.OnWelcomeReceived += OnWelcomeReceived;
        }

        /// <summary>
        /// Ask the server to let this client in. Simulation waits for the welcome packet, and the client
        /// rejoins by itself if it later falls out of step (for example when latency rises).
        /// </summary>
        public void Connect()
        {
            _session.Connect();
        }

        /// <summary>
        /// Stop listening to the network. Call when discarding the client while its network lives on.
        /// </summary>
        public void Disconnect()
        {
            _network.OnStateReceived -= OnStateReceived;
            _network.OnWelcomeReceived -= OnWelcomeReceived;
            _session.Disconnect();
        }

        /// <summary>
        /// Advance simulation by Time.deltaTime. Call once per frame.
        /// </summary>
        public void Update()
        {
            UpdateWithDelta(Time.deltaTime);
        }

        /// <summary>
        /// Advance simulation by an explicit delta, up to <see cref="FixedStepClock.MaxTicksPerFrame"/> ticks.
        /// Hot path: must not allocate.
        /// </summary>
        public void UpdateWithDelta(float deltaTime)
        {
            TicksProcessed = 0;
            _session.RetryIfUnanswered();
            if (_session.IsWaitingToJoin) return;

            _clock.Add(_session.Pace(deltaTime, CurrentTick));

            PerformReconciliationIfNeeded();

            int toProcess = _clock.TakeTicks();

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.BeginSample("ClientEntity.SimulationLoop");
#endif

            for (int i = 0; i < toProcess; i++)
            {
                uint tick = CurrentTick + 1;
                InputBuffer[tick] = new InputPayload { tick = tick, inputVector = SampleInput(tick) };
                SendRecentInputs(tick);
                SimulateTick(tick);
                CurrentTick = tick;
                TicksProcessed++;
            }

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif

            if (_clock.IsBehind)
            {
                Debug.LogWarning($"Client simulation spiral: clamped to {FixedStepClock.MaxTicksPerFrame} ticks. Backlog remaining: {_clock.Accumulated:F3}s");
            }
        }

        private Vector2 SampleInput(uint tick)
        {
            if (!UseAutoMove) return InputProvider();

            // 36 degrees per second: one full turn every 10 seconds.
            float angle = 36f * tick * SimulationMath.FixedDeltaTime * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>
        /// Send this tick's input plus up to two previous ones, so a single lost packet costs nothing.
        /// There are fewer to repeat just after spawning, joining or skipping ahead.
        /// </summary>
        private void SendRecentInputs(uint tick)
        {
            var batch = new InputBatch { i0 = InputBuffer[tick], count = 1 };
            if (tick >= 2 && InputBuffer.Contains(tick - 1))
            {
                batch.i1 = InputBuffer[tick - 1];
                batch.count = 2;

                if (tick >= 3 && InputBuffer.Contains(tick - 2))
                {
                    batch.i2 = InputBuffer[tick - 2];
                    batch.count = 3;
                }
            }

            _network.SendInput(batch);
        }

        /// <summary>
        /// Compute the state for <paramref name="tick"/> from the state before it and the recorded input.
        /// </summary>
        private void SimulateTick(uint tick)
        {
            InputPayload input = GetInputForReplay(tick);
            StatePayload state = StateBuffer[tick - 1];
            SimulationMath.Integrate(ref state, ref input);
            StateBuffer[tick] = state;
        }

        private InputPayload GetInputForReplay(uint tick)
        {
            if (InputBuffer.Contains(tick)) return InputBuffer[tick];

            // No local record: repeat the last input the server confirmed, or none.
            var input = new InputPayload { tick = tick, inputVector = Vector2.zero };
            if (LastServerConfirmedInputTick != 0 && InputBuffer.Contains(LastServerConfirmedInputTick))
            {
                input.inputVector = InputBuffer[LastServerConfirmedInputTick].inputVector;
            }
            return input;
        }

        /// <summary>
        /// State recorded for a tick, or default(StatePayload) if history does not contain it.
        /// </summary>
        public StatePayload GetState(uint tick)
        {
            return StateBuffer.Contains(tick) ? StateBuffer[tick] : default;
        }

        /// <summary>
        /// Position to draw now: between the last two simulated ticks, so one tick behind the prediction.
        /// </summary>
        /// <returns>False if history does not hold both ticks.</returns>
        public bool TryGetInterpolatedPosition(out Vector2 position)
        {
            position = default;
            if (CurrentTick == 0 || !StateBuffer.Contains(CurrentTick) || !StateBuffer.Contains(CurrentTick - 1))
            {
                return false;
            }

            float alpha = Mathf.Clamp01(Timer / SimulationMath.FixedDeltaTime);
            position = Vector2.Lerp(StateBuffer[CurrentTick - 1].position, StateBuffer[CurrentTick].position, alpha);
            return true;
        }

        /// <summary>
        /// Time accumulated towards the next tick, used for render interpolation.
        /// </summary>
        public float Timer => _clock.Accumulated;

        /// <summary>Test helper: set the accumulator directly.</summary>
        public void DebugSetTimer(float t)
        {
            _clock.Reset(t);
        }

        /// <summary>Test helper: set the current tick directly.</summary>
        public void DebugSetCurrentTick(uint tick)
        {
            CurrentTick = tick;
        }

        private void OnStateReceived(StatePayload state)
        {
            // One overtaken on the way knows less than the state we already used, and could undo its correction.
            if (state.tick <= _newestStateTick) return;

            _newestStateTick = state.tick;
            _latestServerState = state;
        }

        private void OnWelcomeReceived(WelcomePacket welcome)
        {
            if (_session.TakeWelcome(welcome, out float roundTripMs)) HandleWelcomePacket(welcome, roundTripMs);
        }

        /// <summary>
        /// Place the client far enough ahead of the server that its inputs arrive before they are needed.
        /// </summary>
        /// <param name="welcome">Server tick and state when the welcome was sent.</param>
        /// <param name="roundTripMs">Time from request to welcome, in milliseconds.</param>
        public void HandleWelcomePacket(WelcomePacket welcome, float roundTripMs)
        {
            if (!_session.TryStart(welcome.startTick, roundTripMs, CurrentTick, out uint clientStartTick)) return;

            bool wasDrawn = TryGetInterpolatedPosition(out Vector2 drawnBefore);

            // Work out where the server will be by our first tick. Until then it repeats the last input it knows from us, or
            // none if we are new. Reconciliation corrects any error once the server gets there.
            InputPayload held = InputBuffer.Contains(CurrentTick) ? InputBuffer[CurrentTick] : default;
            StatePayload state = welcome.startState;
            for (uint tick = welcome.startTick; tick <= clientStartTick; tick++)
            {
                held.tick = tick;
                SimulationMath.Integrate(ref state, ref held);
                StateBuffer[tick] = state;
            }

            LastServerConfirmedInputTick = welcome.startState.confirmedInputTick;
            CurrentTick = clientStartTick;
            _clock.Reset();

            if (wasDrawn) RecordJumpFrom(drawnBefore);
        }

        /// <summary>
        /// Reconcile with the newest server state, if one arrived since the last call.
        /// </summary>
        private void PerformReconciliationIfNeeded()
        {
            if (!_latestServerState.HasValue) return;

            StatePayload serverState = _latestServerState.Value;
            _latestServerState = null;

            if (_session.Predates(serverState.tick)) return;

            bool wasDrawn = TryGetInterpolatedPosition(out Vector2 drawnBefore);
            Reconcile(serverState);
            if (wasDrawn) RecordJumpFrom(drawnBefore);

            OnReconciliationPerformed?.Invoke();
        }

        private void RecordJumpFrom(Vector2 drawnBefore)
        {
            if (TryGetInterpolatedPosition(out Vector2 drawnNow)) TotalCorrection += drawnNow - drawnBefore;
        }

        private void Reconcile(StatePayload serverState)
        {
            LastServerConfirmedInputTick = Math.Max(LastServerConfirmedInputTick, serverState.confirmedInputTick);

            if (CurrentTick == 0)
            {
                // Nothing predicted yet: adopt the server's state as the starting point.
                StateBuffer[serverState.tick] = serverState;
                CurrentTick = serverState.tick;
                _clock.Reset();
                return;
            }

            if (serverState.tick > CurrentTick)
            {
                // The server has overtaken us, so our inputs can only arrive late.
                _session.RequestWelcome();
                return;
            }

            _session.CheckInputsArriveInTime(serverState);

            bool hasHistory = StateBuffer.Contains(serverState.tick);
            if (hasHistory)
            {
                float error = Vector2.Distance(StateBuffer[serverState.tick].position, serverState.position);
                if (error <= ReconciliationTolerance) return;
            }

            if (!hasHistory || CurrentTick - serverState.tick > MaxResimulationTicks)
            {
                HardSnap(serverState);
                return;
            }

            // Roll back to the server's state, then replay our inputs up to and including the current tick.
            StateBuffer[serverState.tick] = serverState;
            for (uint tick = serverState.tick + 1; tick <= CurrentTick; tick++)
            {
                SimulateTick(tick);
            }

            RollbackCount++;
            LastRollbackTicks = (int)(CurrentTick - serverState.tick);
        }

        /// <summary>
        /// Too far apart to replay: discard the prediction and continue from the server's state.
        /// </summary>
        private void HardSnap(StatePayload serverState)
        {
            StateBuffer[serverState.tick] = serverState;
            CurrentTick = serverState.tick + 1;
            SimulateTick(CurrentTick);
            _clock.Reset();
            _session.RequestWelcome();
        }

        /// <summary>Test helper: deliver a server state and reconcile immediately.</summary>
        public void DebugInjectServerState(StatePayload state)
        {
            _latestServerState = state;
            PerformReconciliationIfNeeded();
        }
    }
}
