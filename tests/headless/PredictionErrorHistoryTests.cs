using DeterministicRollback.DebugTools;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.HeadlessTests
{
    public class PredictionErrorHistoryTests
    {
        private const float Dt = SimulationMath.FixedDeltaTime;

        private ClientEntity _client;
        private ServerEntity _server;
        private PredictionErrorHistory _history;

        [SetUp]
        public void SetUp()
        {
            FakeNetworkPipe.Clear();
            Time.unscaledTime = 0f;
            Random.InitState(12345);
            FakeNetworkPipe.Instance.LatencyMs = 50f;
            FakeNetworkPipe.Instance.PacketLossChance = 0f;

            _server = new GameObject("server").AddComponent<ServerEntity>();
            _client = new ClientEntity { UseAutoMove = true };
            _history = new PredictionErrorHistory(300);
            _client.Connect();
        }

        private void Run(int frames, float dt = Dt)
        {
            for (int i = 0; i < frames; i++)
            {
                Time.unscaledTime += dt;
                FakeNetworkPipe.ProcessPackets();
                _server.UpdateWithDelta(dt);
                _client.UpdateWithDelta(dt);
                _history.Sample(_client, _server.CurrentState);
            }
        }

        [Test]
        public void BeforeJoining_HoldsNothing()
        {
            Run(3);
            Assert.AreEqual(0, _history.Count);
            Assert.AreEqual(0f, _history.Latest);
            Assert.AreEqual(0f, _history.Peak);
        }

        [TestCase(1f / 30f)]
        [TestCase(1f / 60f)]
        [TestCase(1f / 144f)]
        public void PerfectNetwork_ShowsNoErrorAtAnyFrameRate(float dt)
        {
            Run((int)(5f / dt), dt);
            Assert.Greater(_history.Count, 0);
            Assert.LessOrEqual(_history.Peak, ClientEntity.ReconciliationTolerance);
        }

        [Test]
        public void ForcedDesync_SpikesByOneUnitThenRecoversWithinARoundTrip()
        {
            Run(300);
            int rollbacksBefore = _client.RollbackCount;

            _server.ForceDesync();
            Run(1);
            Assert.AreEqual(1f, _history.Latest, 0.01f);
            Assert.AreEqual(rollbacksBefore, _client.RollbackCount, "the correction has not arrived yet");

            Run(30);
            Assert.AreEqual(rollbacksBefore + 1, _client.RollbackCount);
            Assert.Greater(_client.LastRollbackTicks, 0);
            Assert.LessOrEqual(_history.Latest, ClientEntity.ReconciliationTolerance);
            Assert.AreEqual(1f, _history.Peak, 0.01f);
        }

        [Test]
        public void WhenFull_DropsTheOldest()
        {
            Run(120);
            _server.ForceDesync();
            Run(30);
            Assert.AreEqual(1f, _history.Peak, 0.01f);

            Run(300);
            Assert.AreEqual(300, _history.Count);
            Assert.LessOrEqual(_history.Peak, ClientEntity.ReconciliationTolerance);
        }

        [Test]
        public void Sampling_AllocatesNothing()
        {
            Run(300);

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            Run(600);
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0, allocated);
        }
    }
}
