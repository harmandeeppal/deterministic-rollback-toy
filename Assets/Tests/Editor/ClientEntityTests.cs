using System;
using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>The client's fixed-step loop and input sending.</summary>
    public class ClientEntityTests
    {
        [SetUp]
        public void SetUp()
        {
            // Ensure deterministic starting conditions
            FakeNetworkPipe.Clear();
            Time.timeScale = 1f;
        }

        [Test]
        public void ClientEntity_TickRate()
        {
            var client = new ClientEntity();
            client.Initialize();

            // Run 6000 frames (100 seconds at 60Hz)
            for (int i = 0; i < 6000; i++)
            {
                client.UpdateWithDelta(1f / 60f);
            }

            // currentTick should be 6000 (0 is spawn, 1-6000 simulated)
            Assert.AreEqual(6000u, client.CurrentTick);
        }

        [Test]
        public void ClientEntity_DeterministicPath()
        {
            var client1 = new ClientEntity();
            var client2 = new ClientEntity();

            // Provide deterministic identical input
            client1.InputProvider = () => Vector2.right;
            client2.InputProvider = () => Vector2.right;

            int ticks = 300; // 5 seconds
            for (int i = 0; i < ticks; i++)
            {
                client1.UpdateWithDelta(1f / 60f);
                client2.UpdateWithDelta(1f / 60f);
            }

            // Verify both clients have identical StateBuffer contents
            for (uint t = 0; t <= (uint)ticks; t++)
            {
                var s1 = client1.GetState(t);
                var s2 = client2.GetState(t);

                Assert.AreEqual(s1.position.x, s2.position.x, 0.0001f);
                Assert.AreEqual(s1.position.y, s2.position.y, 0.0001f);
                Assert.AreEqual(s1.velocity.x, s2.velocity.x, 0.0001f);
                Assert.AreEqual(s1.velocity.y, s2.velocity.y, 0.0001f);
            }
        }

        [Test]
        public void ClientEntity_SendsBatchesToNetwork()
        {
            var client = new ClientEntity();
            int received = 0;
            FakeNetworkPipe.Clear();
            FakeNetworkPipe.OnInputBatchReceived += (batch) => received++;

            // Run a few ticks
            for (int i = 0; i < 10; i++)
            {
                client.UpdateWithDelta(1f / 60f);
                // Process pending packets immediately (simulated network)
                FakeNetworkPipe.ProcessPackets();
            }

            Assert.Greater(received, 0);
        }

#if UNITY_EDITOR
        [Test]
        public void ClientEntity_ZeroGC_PerTick()
        {
            // Verify per-tick Update does not allocate memory in hot path
            long allocBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

            var client = new ClientEntity();
            client.UpdateWithDelta(1f / 60f);

            long allocAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            Assert.AreEqual(0L, allocAfter - allocBefore, "Per-tick Update allocated GC memory");
        }
#endif

        [Test]
        public void ClientEntity_SpiralGuard_PreservesAccumulator()
        {
            var client = new ClientEntity();
            client.Initialize();

            // Simulate 20 ticks worth of deltaTime in one frame
            client.UpdateWithDelta(20f / 60f);

            // Should clamp to MAX_TICKS_PER_FRAME (10)
            Assert.AreEqual(10u, client.CurrentTick);

            // Next call with no additional time should process the backlog (remaining 10 ticks)
            client.UpdateWithDelta(0f);
            Assert.AreEqual(20u, client.CurrentTick);
        }
    }
}
