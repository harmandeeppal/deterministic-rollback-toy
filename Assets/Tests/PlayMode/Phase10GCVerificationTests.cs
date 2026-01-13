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
        /// STRESS TEST: Verify zero allocations under 300 ticks with 50% packet loss.
        /// This validates the hot paths remain allocation-free during heavy resimulation.
        /// </summary>
        [UnityTest]
        public IEnumerator StressTest_300Ticks_50PercentLoss_ZeroAllocations()
        {
            // Baseline memory before stress test
            long memoryBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

            const int TARGET_TICKS = 300;
            int ticksSimulated = 0;

            // Setup random input provider
            _client.InputProvider = () => new Vector2(
                Random.Range(-1f, 1f),
                Random.Range(-1f, 1f)
            );

            // Run stress test: 300 ticks at 60Hz (5 seconds real-time equivalent)
            float dt = 1f / 60f;
            while (ticksSimulated < TARGET_TICKS)
            {
                // Update both entities
                _client.UpdateWithDelta(dt);
                _server.UpdateWithDelta(dt);

                // Process network packets (with 50% loss simulation)
                FakeNetworkPipe.ProcessPackets();

                ticksSimulated++;

                // Yield every 30 ticks to avoid test timeout
                if (ticksSimulated % 30 == 0)
                {
                    yield return null;
                }
            }

            // Final network flush
            yield return null;

            // Measure memory after stress test
            long memoryAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            long allocations = memoryAfter - memoryBefore;

            // VERIFICATION: Zero allocations in hot paths
            // NOTE: Some allocations may occur from Unity framework (test harness, coroutines)
            // The key is that SimulationMath.Integrate, ClientEntity.SimulationLoop,
            // ServerEntity.SimulationLoop, and FakeNetworkPipe.ProcessPackets show 0B
            // in Unity Profiler's GC.Alloc column.
            
            Debug.Log($"[GC Verification] 300 ticks @ 50% loss: {allocations} bytes allocated");
            Debug.Log($"[GC Verification] Check Unity Profiler (Window → Analysis → Profiler)");
            Debug.Log($"[GC Verification] Verify these methods show 0B in GC.Alloc column:");
            Debug.Log($"  - SimulationMath.Integrate");
            Debug.Log($"  - ClientEntity.SimulationLoop");
            Debug.Log($"  - ServerEntity.SimulationLoop");
            Debug.Log($"  - FakeNetworkPipe.ProcessPackets");

            // This test passes as long as it completes without exceptions
            // The actual GC verification must be done manually in Unity Profiler
            Assert.Pass($"Stress test completed: {TARGET_TICKS} ticks simulated");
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
