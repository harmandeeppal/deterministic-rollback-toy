using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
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
        private FakeNetworkPipe _network;
        private ClientEntity _client;
        private ServerEntity _server;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
            _client = new ClientEntity(_network);
            _server = new ServerEntity(_network);

            // Configure for stress test: 50% packet loss, moderate latency
            _network.LatencyMs = 100f;
            _network.PacketLossChance = 0.5f; // 0.5 = 50%
        }

        private void SimulateTicks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                _client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                _network.ProcessPackets();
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
            _network.LatencyMs = 0f;
            _client.InputProvider = () => new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));

            int corrections = 0;
            _client.OnReconciliationPerformed += () => corrections++;

            SimulateTicks(60); // warm up

            Assert.That(() => SimulateTicks(300), Is.Not.AllocatingGCMemory());
            Assert.Greater(corrections, 0, "server states should have reached the client");
        }

        /// <summary>With every packet lost, both sides keep running and neither hears the other.</summary>
        [Test]
        public void StressTest_100PercentLoss_BothSidesRunAlone()
        {
            _network.LatencyMs = 0f; // anything not dropped would arrive at once
            _network.PacketLossChance = 1f;
            _client.InputProvider = () => Vector2.right;
            bool heardServer = false;
            _client.OnReconciliationPerformed += () => heardServer = true;
            uint serverStart = _server.ServerTick;

            SimulateTicks(60);

            Assert.AreEqual(60u, _client.CurrentTick);
            Assert.AreEqual(60u, _server.ServerTick - serverStart);
            Assert.IsFalse(heardServer);
            Assert.AreEqual(0u, _server.LastConfirmedInputTick);
        }
    }
}
