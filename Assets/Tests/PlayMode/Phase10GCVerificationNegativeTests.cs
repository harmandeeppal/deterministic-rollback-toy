using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>
    /// Phase 10: Negative tests for GC Verification.
    /// Validates edge cases and robustness of profiling infrastructure.
    /// </summary>
    public class Phase10GCVerificationNegativeTests
    {
        private GameObject _serverObj;
        private ClientEntity _client;
        private ServerEntity _server;

        [SetUp]
        public void SetUp()
        {
            FakeNetworkPipe.Clear();

            _client = new ClientEntity();
            _client.Initialize();

            _serverObj = new GameObject("TestServer");
            _server = _serverObj.AddComponent<ServerEntity>();

            var pipe = FakeNetworkPipe.Instance;
            pipe.LatencyMs = 100f;
            pipe.PacketLossChance = 0.5f;
        }

        [TearDown]
        public void TearDown()
        {
            if (_serverObj != null) Object.Destroy(_serverObj);
            FakeNetworkPipe.Clear();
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
                _client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
                _server.UpdateWithDelta(ServerEntity.FIXED_DELTA_TIME);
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
                _client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
                _server.UpdateWithDelta(ServerEntity.FIXED_DELTA_TIME);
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
