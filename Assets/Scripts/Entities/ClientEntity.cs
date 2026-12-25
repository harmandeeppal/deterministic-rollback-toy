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
        public const int MAX_TICKS_PER_FRAME = 10;
        public const float FIXED_DELTA_TIME = 1f / 60f;

        // Reconciliation
        public const uint BUFFER_SIZE = 4096u;
        public const uint MAX_RESIM_STEPS = 300u;
        public const float RECONCILIATION_TOLERANCE = 0.01f;

        /// <summary>Last simulated tick. Starts at 0, the spawn state.</summary>
        public uint CurrentTick { get; private set; }

        public RingBuffer<InputPayload> InputBuffer { get; private set; }
        public RingBuffer<StatePayload> StateBuffer { get; private set; }

        public int ticksProcessed = 0;

        /// <summary>Supplies the input vector for each simulated tick.</summary>
        public Func<Vector2> InputProvider = () => Vector2.zero;

        /// <summary>When true, input is a deterministic circle derived from the tick instead of InputProvider.</summary>
        public bool UseAutoMove { get; set; } = false;

        public uint lastServerConfirmedInputTick { get; private set; } = 0;

        /// <summary>True once a welcome packet has placed this client on the server's timeline.</summary>
        public bool HasJoined => _session.HasJoined;

        /// <summary>Times a wrong prediction was rewound and replayed since Initialize. Excludes hard snaps.</summary>
        public int RollbackCount { get; private set; }

        /// <summary>Ticks replayed by the most recent rollback.</summary>
        public int LastRollbackTicks { get; private set; }

        public event Action OnReconciliationPerformed;

        private float _timer = 0f;

        // Newest server state not yet reconciled; older ones are superseded.
        private StatePayload? _latestServerState = null;

        private ClientSession _session;

        public ClientEntity()
        {
            Initialize();
        }

        /// <summary>
        /// Reset to the spawn state and subscribe to the network. Safe to call multiple times.
        /// </summary>
        public void Initialize()
        {
            InputBuffer = new RingBuffer<InputPayload>(BUFFER_SIZE);
            StateBuffer = new RingBuffer<StatePayload>(BUFFER_SIZE);
            StateBuffer[0] = new StatePayload();

            CurrentTick = 0;
            _timer = 0f;
            ticksProcessed = 0;
            lastServerConfirmedInputTick = 0;
            _latestServerState = null;
            RollbackCount = 0;
            LastRollbackTicks = 0;

            _session = new ClientSession();

            // Subscribing allocates, so it happens here and never in the per-frame path.
            Unsubscribe();
            FakeNetworkPipe.OnStateReceived += OnStateReceived;
            FakeNetworkPipe.OnWelcomeReceived += OnWelcomeReceived;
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
        /// Stop listening to the network. Call when discarding the client: the pipe's events are static.
        /// </summary>
        public void Disconnect()
        {
            Unsubscribe();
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
        /// Advance simulation by an explicit delta, up to <see cref="MAX_TICKS_PER_FRAME"/> ticks.
        /// Hot path: must not allocate.
        /// </summary>
        public void UpdateWithDelta(float deltaTime)
        {
            ticksProcessed = 0;
            if (_session.IsWaitingToJoin) return;

            _timer += deltaTime;

            PerformReconciliationIfNeeded();

            // Floor in double with a small epsilon, so float rounding cannot drop a tick.
            const double EPS = 1e-6;
            int availableTicks = (int)Math.Floor(((double)_timer + EPS) / FIXED_DELTA_TIME);
            int toProcess = Math.Min(availableTicks, MAX_TICKS_PER_FRAME);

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
                ticksProcessed++;
            }

#if UNITY_EDITOR
            UnityEngine.Profiling.Profiler.EndSample();
#endif

            // Subtract once to avoid accumulating rounding error, and snap tiny residuals to zero.
            _timer -= toProcess * FIXED_DELTA_TIME;
            if (_timer < (float)EPS) _timer = 0f;

            if (availableTicks > MAX_TICKS_PER_FRAME)
            {
                Debug.LogWarning($"Client simulation spiral: clamped to {MAX_TICKS_PER_FRAME} ticks. Backlog remaining: {_timer:F3}s");
            }
        }

        private Vector2 SampleInput(uint tick)
        {
            if (!UseAutoMove) return InputProvider();

            // 36 degrees per second: one full turn every 10 seconds.
            float angle = 36f * tick * FIXED_DELTA_TIME * Mathf.Deg2Rad;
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

            FakeNetworkPipe.SendInput(batch);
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
            if (lastServerConfirmedInputTick != 0 && InputBuffer.Contains(lastServerConfirmedInputTick))
            {
                input.inputVector = InputBuffer[lastServerConfirmedInputTick].inputVector;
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
        /// Time accumulated towards the next tick, used for render interpolation.
        /// </summary>
        public float Timer => _timer;

        /// <summary>Test helper: set the accumulator directly.</summary>
        public void DebugSetTimer(float t)
        {
            _timer = t;
        }

        /// <summary>Test helper: set the current tick directly.</summary>
        public void DebugSetCurrentTick(uint tick)
        {
            CurrentTick = tick;
        }

        private void Unsubscribe()
        {
            FakeNetworkPipe.OnStateReceived -= OnStateReceived;
            FakeNetworkPipe.OnWelcomeReceived -= OnWelcomeReceived;
        }

        private void OnStateReceived(StatePayload state)
        {
            if (!_latestServerState.HasValue || state.tick > _latestServerState.Value.tick)
            {
                _latestServerState = state;
            }
        }

        private void OnWelcomeReceived(WelcomePacket welcome)
        {
            if (_session.TakeWelcome()) HandleWelcomePacket(welcome, FakeNetworkPipe.ConfiguredLatencyMs);
        }

        /// <summary>
        /// Place the client far enough ahead of the server that its inputs arrive before they are needed.
        /// </summary>
        /// <param name="welcome">Server tick and state when the welcome was sent.</param>
        /// <param name="oneWayMs">One-way latency in milliseconds.</param>
        public void HandleWelcomePacket(WelcomePacket welcome, float oneWayMs)
        {
            if (!_session.TryStart(welcome.startTick, oneWayMs, CurrentTick, out uint clientStartTick)) return;

            // Start from the server's state as the best guess; reconciliation corrects it once the server
            // reaches these ticks. Two entries, because rendering interpolates between two states.
            StatePayload state = welcome.startState;
            state.tick = clientStartTick - 1;
            StateBuffer[clientStartTick - 1] = state;
            state.tick = clientStartTick;
            StateBuffer[clientStartTick] = state;

            lastServerConfirmedInputTick = welcome.startState.confirmedInputTick;
            CurrentTick = clientStartTick;
            _timer = 0f;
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

            Reconcile(serverState);
            OnReconciliationPerformed?.Invoke();
        }

        private void Reconcile(StatePayload serverState)
        {
            lastServerConfirmedInputTick = Math.Max(lastServerConfirmedInputTick, serverState.confirmedInputTick);

            if (CurrentTick == 0)
            {
                // Nothing predicted yet: adopt the server's state as the starting point.
                StateBuffer[serverState.tick] = serverState;
                CurrentTick = serverState.tick;
                _timer = 0f;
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
                if (error <= RECONCILIATION_TOLERANCE) return;
            }

            if (!hasHistory || CurrentTick - serverState.tick > MAX_RESIM_STEPS)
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
            _timer = 0f;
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
