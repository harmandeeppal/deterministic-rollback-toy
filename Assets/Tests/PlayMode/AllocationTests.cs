using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using UnityEngine.TestTools;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>Hot paths allocate no memory, even under heavy packet loss.</summary>
    public class AllocationTests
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

        private void SimulateTicks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                FakeNetworkPipe.ProcessPackets();
                _server.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            }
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

        /// <summary>
        /// Negative Test: Verify no crash when zero ticks simulated (edge case).
        /// Given: Entities initialized but UpdateWithDelta never called
        /// When: Measuring memory before/after
        /// Then: No crash, no exceptions
        /// </summary>
        [Test]
        public void StressTest_ZeroTicks_DoesNotCrash()
        {
            // Arrange
            long memoryBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

            // Act: No simulation, just measure
            FakeNetworkPipe.ProcessPackets();

            // Assert: No crash, measurement succeeds
            long memoryAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            long delta = memoryAfter - memoryBefore;

            Debug.Log($"[Negative] Zero ticks: {delta} bytes allocated (framework overhead only)");
            Assert.Pass("Zero ticks edge case handled correctly");
        }

        /// <summary>
        /// Negative Test: Verify system handles 100% packet loss without crash.
        /// Given: 100% packet loss configured
        /// When: Simulating 60 ticks
        /// Then: No crash, server runs independently, client never reconciles
        /// </summary>
        [UnityTest]
        public IEnumerator StressTest_100PercentPacketLoss_DoesNotCrash()
        {
            // Arrange: Extreme packet loss
            var pipe = FakeNetworkPipe.Instance;
            pipe.PacketLossChance = 1.0f; // 100% loss

            _client.InputProvider = () => Vector2.right;

            // Act: Simulate 60 ticks (1 second)
            for (int i = 0; i < 60; i++)
            {
                _client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                _server.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                FakeNetworkPipe.ProcessPackets();

                if (i % 20 == 0) yield return null;
            }

            // Assert: Both entities still ticking independently
            Assert.Greater(_client.CurrentTick, 0u, "Client should have simulated ticks");
            Assert.Greater(_server.ServerTick, 0u, "Server should have simulated ticks");

            Debug.Log("[Negative] 100% packet loss: Client and server survived independently");
            Assert.Pass("Extreme packet loss handled gracefully");
        }

        /// <summary>
        /// Negative Test: Verify profiling code runs correctly even without active profiler.
        /// Given: Profiler.BeginSample/EndSample calls in hot paths
        /// When: Running simulation (profiler may or may not be recording)
        /// Then: No crash, simulation proceeds normally
        /// </summary>
        [Test]
        public void Profiler_SamplingDisabled_SimulationStillWorks()
        {
            // Arrange
            _client.InputProvider = () => Vector2.up;

            // Act: Simulate 10 ticks (profiler recording state is undefined in tests)
            for (int i = 0; i < 10; i++)
            {
                _client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                _server.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                FakeNetworkPipe.ProcessPackets();
            }

            // Assert: Simulation advanced correctly
            Assert.AreEqual(10u, _client.CurrentTick, "Client should reach tick 10");
            Assert.Greater(_server.ServerTick, 0u, "Server should have advanced");

            Debug.Log("[Negative] Profiler sampling (enabled or disabled): Simulation unaffected");
            Assert.Pass("Profiling code does not interfere with simulation");
        }
    }
}
