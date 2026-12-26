using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Correcting the client when the server disagrees.</summary>
    public class ReconciliationTests
    {
        private const float Dt = SimulationMath.FixedDeltaTime;

        private FakeNetworkPipe _network;
        private ClientEntity _client;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
            _client = new ClientEntity(_network) { InputProvider = () => Vector2.right };
        }

        [Test]
        public void WrongPrediction_IsReplayedUpToTheCurrentTick()
        {
            Run(60);
            float predicted = _client.GetState(60).position.x;

            _client.DebugInjectServerState(ServerState(tick: 30, offset: 5f));

            // Same inputs from a start 5 units over must end 5 units over.
            Assert.AreEqual(predicted + 5f, _client.GetState(60).position.x, 0.001f);
            Assert.AreEqual(60u, _client.CurrentTick);
            Assert.AreEqual(1, _client.RollbackCount);
            Assert.AreEqual(30, _client.LastRollbackTicks);
        }

        [TestCase(0f, 0)]
        [TestCase(0.005f, 0)]
        [TestCase(0.02f, 1)]
        public void OnlyErrorsBeyondTheTolerance_CauseARollback(float offset, int expectedRollbacks)
        {
            Run(60);

            _client.DebugInjectServerState(ServerState(tick: 30, offset));

            Assert.AreEqual(expectedRollbacks, _client.RollbackCount);
        }

        [Test]
        public void ForcedDesync_IsCorrectedOverTheNetwork()
        {
            _client.InputProvider = () => Vector2.zero;
            var server = new ServerEntity(_network);
            Run(20);

            server.ForceDesync();
            for (int i = 0; i < 10; i++) server.UpdateWithDelta(Dt);
            _network.ProcessPackets();
            _client.UpdateWithDelta(0f);

            Assert.AreEqual(1f, _client.GetState(20).position.x, 0.001f);
            Assert.AreEqual(1, _client.RollbackCount);
        }

        [Test]
        public void StateTooOldToReplay_SnapsToTheServer()
        {
            Run((int)ClientEntity.MaxResimulationTicks + 100);

            _client.DebugInjectServerState(ServerState(tick: 1, offset: 100f));

            Assert.AreEqual(2u, _client.CurrentTick, "continues one tick after the server state");
            Assert.AreEqual(100f, _client.GetState(2).position.x, 0.1f);
            Assert.AreEqual(0, _client.RollbackCount, "a snap is not a rollback");
        }

        [Test]
        public void StateFromBeforeJoining_IsIgnored()
        {
            var state = new StatePayload { tick = 200, position = new Vector2(3f, 0f) };
            _client.HandleWelcomePacket(new WelcomePacket { startTick = 200, startState = state }, roundTripMs: 100f);
            uint tick = _client.CurrentTick;

            _client.DebugInjectServerState(new StatePayload { tick = 150, position = new Vector2(9f, 0f) });

            Assert.AreEqual(tick, _client.CurrentTick);
            Assert.AreEqual(3f, _client.GetState(tick).position.x);
        }

        [Test]
        public void Replay_WorksAcrossTheEndOfTheBuffer()
        {
            int ticks = (int)ClientEntity.BufferSize + 10;
            Run(ticks);
            float predicted = _client.GetState((uint)ticks).position.x;

            _client.DebugInjectServerState(ServerState(tick: ClientEntity.BufferSize - 10, offset: 5f));

            Assert.AreEqual(1, _client.RollbackCount);
            Assert.AreEqual(20, _client.LastRollbackTicks);
            Assert.AreEqual(predicted + 5f, _client.GetState((uint)ticks).position.x, 0.01f);
        }

        private void Run(int ticks)
        {
            for (int i = 0; i < ticks; i++) _client.UpdateWithDelta(Dt);
        }

        /// <summary>What the client predicted for a tick, moved sideways.</summary>
        private StatePayload ServerState(uint tick, float offset)
        {
            StatePayload state = _client.GetState(tick);
            state.position += new Vector2(offset, 0f);
            return state;
        }
    }
}
