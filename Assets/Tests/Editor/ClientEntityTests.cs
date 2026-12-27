using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>The client's fixed-step loop and input sending.</summary>
    public class ClientEntityTests
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            // Ensure deterministic starting conditions
            _network = new FakeNetworkPipe();
            Time.timeScale = 1f;
        }

        [Test]
        public void ClientEntity_TickRate()
        {
            var client = new ClientEntity(_network);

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
            var client1 = new ClientEntity(_network);
            var client2 = new ClientEntity(_network);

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
        public void ClientEntity_SendsEachInputWithTheTwoBefore()
        {
            var client = new ClientEntity(_network);
            int received = 0;
            InputBatch last = default;
            _network.OnInputBatchReceived += batch =>
            {
                received++;
                last = batch;
            };

            for (int i = 0; i < 10; i++)
            {
                client.UpdateWithDelta(1f / 60f);
                _network.ProcessPackets();
            }

            Assert.AreEqual(10, received);
            Assert.AreEqual(3, last.count);
            Assert.AreEqual(10u, last.i0.tick);
            Assert.AreEqual(9u, last.i1.tick);
            Assert.AreEqual(8u, last.i2.tick);
        }

        [Test]
        public void ClientEntity_SpiralGuard_PreservesAccumulator()
        {
            var client = new ClientEntity(_network);

            // Simulate 20 ticks worth of deltaTime in one frame
            client.UpdateWithDelta(20f / 60f);

            // Should clamp to MaxTicksPerFrame (10)
            Assert.AreEqual(10u, client.CurrentTick);

            // Next call with no additional time should process the backlog (remaining 10 ticks)
            client.UpdateWithDelta(0f);
            Assert.AreEqual(20u, client.CurrentTick);
        }
    }
}
