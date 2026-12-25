using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>
    /// Phase 10: GC Verification Tests
    /// Validates zero-GC constraint in hot paths under stress conditions.
    /// </summary>
    public class Phase10GCVerificationTests
    {
        private GameObject _serverObj;
        private ClientEntity _client;
        private ServerEntity _server;

        [SetUp]
        public void SetUp()
        {
            FakeNetworkPipe.Clear();

            // Client is plain class (EditMode testable)
            _client = new ClientEntity();
            _client.Initialize();

            // Server is MonoBehaviour
            _serverObj = new GameObject("TestServer");
            _server = _serverObj.AddComponent<ServerEntity>();

            // Entities subscribe to events internally via Initialize()
            // No need to manually subscribe here

            // Configure for stress test: 50% packet loss, moderate latency
            var pipe = FakeNetworkPipe.Instance;
            pipe.LatencyMs = 100f;
            pipe.PacketLossChance = 0.5f; // 0.5 = 50%
        }

        [TearDown]
        public void TearDown()
        {
            if (_serverObj != null) Object.Destroy(_serverObj);
            FakeNetworkPipe.Clear();
        }

        /// <summary>
        /// Simulate 300 ticks with 50% packet loss and assert that no managed memory is allocated.
        /// Latency is zero so that packets are delivered, and corrections replayed, within the measured block.
        /// </summary>
        [Test]
        public void StressTest_300Ticks_50PercentLoss_ZeroAllocations()
        {
            FakeNetworkPipe.Instance.LatencyMs = 0f;
            _client.InputProvider = () => new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));

            int corrections = 0;
            _client.OnReconciliationPerformed += () => corrections++;

            SimulateTicks(60); // warm up

            Assert.That(() => SimulateTicks(300), Is.Not.AllocatingGCMemory());
            Assert.Greater(corrections, 0, "server states should have reached the client");
        }

        private void SimulateTicks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
                FakeNetworkPipe.ProcessPackets();
                _server.UpdateWithDelta(ServerEntity.FIXED_DELTA_TIME);
            }
        }

        /// <summary>
        /// Verify SimulationMath.Integrate is zero-allocation (pure value types).
        /// </summary>
        [Test]
        public void SimulationMath_Integrate_IsZeroAllocation()
        {
            // Baseline
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            System.GC.Collect();
            long before = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

            // Execute hot path 1000 times
            StatePayload state = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 0 };
            InputPayload input = new InputPayload { tick = 1, inputVector = Vector2.right };

            for (int i = 0; i < 1000; i++)
            {
                input.tick = (uint)i;
                SimulationMath.Integrate(ref state, ref input);
            }

            // Measure
            long after = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            long delta = after - before;

            Debug.Log($"[SimulationMath] 1000 iterations: {delta} bytes allocated");

            // Pure value types should produce zero allocations
            Assert.AreEqual(0, delta, "SimulationMath.Integrate must be zero-allocation");
        }
    }
}
