using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using NUnit.Framework;
using UnityEngine;

namespace DeterministicRollback.HeadlessTests
{
    /// <summary>Single-component regressions.</summary>
    public class RollbackRegressionTests
    {
        private FakeNetworkPipe _network;
        private const float Dt = SimulationMath.FixedDeltaTime;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
            Time.unscaledTime = 0f;
        }

        [Test]
        public void Correction_ReachesTheCurrentTick()
        {
            var client = new ClientEntity(_network);
            for (int i = 0; i < 60; i++) client.UpdateWithDelta(Dt);

            client.DebugInjectServerState(new StatePayload { tick = 30, position = new Vector2(5f, 0f) });

            Assert.AreEqual(5f, client.GetState(client.CurrentTick).position.x, 1e-4f);
            client.UpdateWithDelta(Dt);
            Assert.AreEqual(5f, client.GetState(client.CurrentTick).position.x, 1e-4f, "next tick must build on the correction");
        }

        [TestCase(59u)]
        [TestCase(60u)]
        public void Correction_NextToTheCurrentTick_IsApplied(uint serverTick)
        {
            var client = new ClientEntity(_network);
            for (int i = 0; i < 60; i++) client.UpdateWithDelta(Dt);

            client.DebugInjectServerState(new StatePayload { tick = serverTick, position = new Vector2(5f, 0f) });

            Assert.AreEqual(5f, client.GetState(client.CurrentTick).position.x, 1e-4f);
        }

        [Test]
        public void HardSnap_ContinuesFromTheServerState()
        {
            var client = new ClientEntity(_network) { InputProvider = () => Vector2.right };
            for (int i = 0; i < 400; i++) client.UpdateWithDelta(Dt);

            client.InputProvider = () => Vector2.zero;
            client.DebugInjectServerState(new StatePayload { tick = 10, position = new Vector2(100f, 0f) });
            client.UpdateWithDelta(Dt);

            Assert.AreEqual(12u, client.CurrentTick);
            Assert.AreEqual(100f, client.GetState(12).position.x, 0.1f);
        }

        [Test]
        public void Welcome_ClientCanSimulateStraightAway()
        {
            var client = new ClientEntity(_network);
            client.HandleWelcomePacket(
                new WelcomePacket { startTick = 100, startState = new StatePayload { tick = 99, position = Vector2.one } }, 100f);
            uint start = client.CurrentTick;

            Assert.DoesNotThrow(() => { for (int i = 0; i < 5; i++) client.UpdateWithDelta(Dt); });
            Assert.AreEqual(start + 5, client.CurrentTick);
            Assert.AreEqual(1f, client.GetState(client.CurrentTick).position.x, 1e-4f);
        }

        [Test]
        public void PipeLoss_DropsClientAndServerPackets()
        {
            _network.PacketLossChance = 1f;
            var client = new ClientEntity(_network);
            var server = new ServerEntity(_network);

            for (int i = 0; i < 60; i++) { client.UpdateWithDelta(Dt); server.UpdateWithDelta(Dt); }

            Assert.AreEqual(0, _network.PendingInputCount);
            Assert.AreEqual(0, _network.PendingStateCount);
        }

        [Test]
        public void PipeLatency_DelaysPackets()
        {
            _network.LatencyMs = 100f;
            var client = new ClientEntity(_network);
            client.UpdateWithDelta(Dt);

            Time.unscaledTime = 0.09f;
            _network.ProcessPackets();
            Assert.AreEqual(1, _network.PendingInputCount);

            Time.unscaledTime = 0.11f;
            _network.ProcessPackets();
            Assert.AreEqual(0, _network.PendingInputCount);
        }

        [Test]
        public void DisconnectedServer_IgnoresTheNetwork()
        {
            var server = new ServerEntity(_network);
            server.Disconnect();

            _network.SendInput(new InputBatch { count = 1, i0 = new InputPayload { tick = 5 } }, 0f, 0f);
            _network.ProcessPackets();

            Assert.IsFalse(server.ServerInputBuffer.Contains(5));
        }

        [Test]
        public void HotPath_AllocatesNothing()
        {
            _network.PacketLossChance = 0.5f;
            var client = new ClientEntity(_network) { UseAutoMove = true };
            var server = new ServerEntity(_network);
            void Frame()
            {
                client.UpdateWithDelta(Dt);
                _network.ProcessPackets();
                server.UpdateWithDelta(Dt);
            }
            for (int i = 0; i < 300; i++) Frame(); // warm up

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) Frame();
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0, allocated);
        }
    }
}
