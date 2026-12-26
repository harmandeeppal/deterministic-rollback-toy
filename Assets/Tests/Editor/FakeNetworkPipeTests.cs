using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Simulated network behaviour that does not depend on time passing.</summary>
    public class FakeNetworkPipeTests
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
        }

        [Test]
        public void SeparateNetworks_DoNotShareTraffic()
        {
            var other = new FakeNetworkPipe();
            int received = 0, receivedByOther = 0;
            _network.OnStateReceived += _ => received++;
            other.OnStateReceived += _ => receivedByOther++;

            _network.SendState(new StatePayload { tick = 1 }, 0f, 0f);
            _network.ProcessPackets();
            other.ProcessPackets();

            Assert.AreEqual(1, received);
            Assert.AreEqual(0, receivedByOther);
        }

        [Test]
        public void SeparateNetworks_HaveTheirOwnConditions()
        {
            var other = new FakeNetworkPipe();
            _network.LatencyMs = 200f;
            _network.PacketLossChance = 0.5f;

            Assert.AreEqual(0f, other.LatencyMs);
            Assert.AreEqual(0f, other.PacketLossChance);
        }

        [Test]
        public void PendingCounts_IncludePacketsInFlight()
        {
            _network.SendInput(new InputBatch { count = 1 }, 1000f, 0f);
            _network.SendState(new StatePayload { tick = 1 }, 1000f, 0f);

            Assert.AreEqual(1, _network.PendingInputCount);
            Assert.AreEqual(1, _network.PendingStateCount);
        }

        [TestCase(0f, 1)]
        [TestCase(1f, 0)]
        public void JoinRequestsAndWelcomes_CanBeLost(float loss, int expected)
        {
            int requests = 0, welcomes = 0;
            _network.OnJoinRequested += _ => requests++;
            _network.OnWelcomeReceived += _ => welcomes++;
            _network.PacketLossChance = loss;

            _network.SendJoinRequest(new JoinRequest());
            _network.SendWelcome(new WelcomePacket());
            _network.ProcessPackets();

            Assert.AreEqual(expected, requests);
            Assert.AreEqual(expected, welcomes);
        }
    }
}
