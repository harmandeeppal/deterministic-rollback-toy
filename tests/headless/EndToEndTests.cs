using System.Collections.Generic;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.HeadlessTests
{
    /// <summary>
    /// Client and server running together over the simulated network, with seeded packet loss.
    /// Prediction error compares what the client showed when it first simulated a tick (or last corrected
    /// it before moving on) with what the server later computed for that same tick.
    /// </summary>
    public class EndToEndTests
    {
        private FakeNetworkPipe _network;
        private const float Dt = SimulationMath.FixedDeltaTime;
        private const int Second = 60;

        private ClientEntity _client;
        private ServerEntity _server;
        private Dictionary<uint, Vector2> _shown;
        private Dictionary<uint, float> _errors;
        private int _serverTicksWithInput;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
            Time.unscaledTime = 0f;
            Random.InitState(12345);

            _server = new ServerEntity(_network);
            _client = new ClientEntity(_network) { UseAutoMove = true };
            _shown = new Dictionary<uint, Vector2>();
            _errors = new Dictionary<uint, float>();
        }

        private void SetNetwork(float latencyMs, float loss)
        {
            _network.LatencyMs = latencyMs;
            _network.PacketLossChance = loss;
        }

        private void Run(int frames)
        {
            _serverTicksWithInput = 0;
            _errors.Clear();
            for (int i = 0; i < frames; i++)
            {
                Time.unscaledTime += Dt;
                _network.ProcessPackets();

                if (_server.ServerInputBuffer.Contains(_server.ServerTick)) _serverTicksWithInput++;
                _server.UpdateWithDelta(Dt);
                uint tick = _server.CurrentState.tick;
                if (_shown.TryGetValue(tick, out Vector2 shown))
                {
                    _errors[tick] = Vector2.Distance(shown, _server.CurrentState.position);
                }

                _client.UpdateWithDelta(Dt);
                _shown[_client.CurrentTick] = _client.GetState(_client.CurrentTick).position;
            }
        }

        private static Vector2 Drawn(InterpolatedEntity view)
        {
            Vector3 position = view.transform.position;
            return new Vector2(position.x, position.z);
        }

        /// <summary>The server and network carry on without the client.</summary>
        private void FreezeClient(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Time.unscaledTime += Dt;
                _network.ProcessPackets();
                _server.UpdateWithDelta(Dt);
            }
        }

        private float WorstError()
        {
            Assert.IsNotEmpty(_errors, "the server never reached a tick the client had predicted");
            float worst = 0f;
            foreach (float error in _errors.Values) worst = System.Math.Max(worst, error);
            return worst;
        }

        [Test]
        public void Client_WaitsForTheWelcomeBeforeSimulating()
        {
            SetNetwork(100f, 0f);
            _client.Connect();

            Run(6); // 100ms: the request has only just arrived
            Assert.IsFalse(_client.HasJoined);
            Assert.AreEqual(0u, _client.CurrentTick);

            Run(10);
            Assert.IsTrue(_client.HasJoined);
            Assert.Greater(_client.CurrentTick, _server.ServerTick);
        }

        [TestCase(0.5f)]
        [TestCase(2.3f)] // what a browser does while the page loads
        [TestCase(60f)]
        public void ClockJumpWhileJoining_DoesNotStartTheClientFarAhead(float seconds)
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Time.unscaledTime += seconds;
            Run(5 * Second);

            Assert.Less(_client.CurrentTick - _server.ServerTick, 15u);
            Run(5 * Second);
            Assert.AreEqual(5 * Second, _serverTicksWithInput);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)] // the request is about to arrive, so all of the slow frame looks like latency
        [TestCase(4)]
        public void SlowFrameWhileJoining_DoesNotLengthenTheLead(int framesBefore)
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(framesBefore);
            Time.unscaledTime += 2.3f;
            Run(5 * Second);

            // 50 ms is 3 ticks, plus 2 spare, plus waiting for the next frame in each direction.
            Assert.That(_client.CurrentTick - _server.ServerTick, Is.InRange(5u, 7u));
            Run(5 * Second);
            Assert.AreEqual(5 * Second, _serverTicksWithInput);
        }

        [Test]
        public void LatencyRisesThenFalls_LeadReturnsToNormal()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);
            uint normalLead = _client.CurrentTick - _server.ServerTick;
            SetNetwork(1000f, 0f);
            Run(10 * Second);
            Assert.Greater(_client.CurrentTick - _server.ServerTick, 60u);
            int rollbacks = _client.RollbackCount;

            SetNetwork(50f, 0f);
            Run(20 * Second);
            Assert.AreEqual(normalLead, _client.CurrentTick - _server.ServerTick, 2);
            Assert.AreEqual(20 * Second, _serverTicksWithInput, "every input must still arrive in time");

            Run(20 * Second);
            Assert.AreEqual(normalLead, _client.CurrentTick - _server.ServerTick, 2, "must settle, not keep shrinking");
            Assert.AreEqual(rollbacks, _client.RollbackCount);
        }

        [Test]
        public void LatencyRisesAgainWhileTrimming_StopsTrimming()
        {
            SetNetwork(1000f, 0f);
            _client.Connect();
            Run(10 * Second);
            SetNetwork(50f, 0f);
            Run(3 * Second);
            Assert.Less(_client.CurrentTick - _server.ServerTick, 60u, "should be giving lead back");

            SetNetwork(1000f, 0f);
            Run(7 * Second); // a late state shows it, then rejoining takes a 2 second round trip
            Run(10 * Second);

            Assert.AreEqual(10 * Second, _serverTicksWithInput);
        }

        [Test]
        public void SteadyLatencyWithLoss_KeepsTheLead()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);
            SetNetwork(50f, 0.3f);
            uint lead = _client.CurrentTick - _server.ServerTick;

            Run(60 * Second);

            Assert.AreEqual(lead, _client.CurrentTick - _server.ServerTick);
        }

        [Test]
        public void StateOvertakenOnTheWay_DoesNotUndoANewerCorrection()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);
            SetNetwork(50f, 1f); // from here, only the states sent by hand arrive
            Run(5);

            _server.ForceDesync();
            Run(1);
            StatePayload older = _server.CurrentState;
            _server.ForceDesync();
            Run(1);
            _network.SendState(_server.CurrentState, 0f, 0f);
            Run(1);
            int rollbacks = _client.RollbackCount;
            Assert.Greater(rollbacks, 0);

            _network.SendState(older, 0f, 0f);
            Run(1);

            Assert.AreEqual(rollbacks, _client.RollbackCount);
        }

        [Test]
        public void OneDesync_CausesOneRollback()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);
            int before = _client.RollbackCount;

            _server.ForceDesync();
            Run(5 * Second);

            Assert.AreEqual(before + 1, _client.RollbackCount);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LostHandshakePacket_IsRetried(bool loseTheRequest)
        {
            SetNetwork(100f, loseTheRequest ? 1f : 0f);
            _client.Connect();
            SetNetwork(100f, 1f); // a request already on its way still arrives, but its answer is lost
            Run(10);
            SetNetwork(100f, 0f);

            Run(10);
            Assert.IsFalse(_client.HasJoined, "the first attempt should have failed");

            Run(Second);
            Assert.IsTrue(_client.HasJoined);
        }

        [TestCase(0f)]
        [TestCase(50f)]
        [TestCase(200f)]
        [TestCase(1000f)]
        public void WithoutLoss_EveryInputArrivesAndPredictionIsExact(float latencyMs)
        {
            SetNetwork(latencyMs, 0f);
            _client.Connect();
            Run(10 * Second); // join and settle

            Run(10 * Second);

            Assert.AreEqual(10 * Second, _serverTicksWithInput);
            Assert.LessOrEqual(WorstError(), ClientEntity.ReconciliationTolerance);
        }

        [TestCase(0.1f)]
        [TestCase(0.5f)]
        public void WithLoss_PredictionStaysClose(float loss)
        {
            SetNetwork(50f, loss);
            _client.Connect();
            Run(5 * Second);

            Run(30 * Second);

            Assert.Less(WorstError(), 0.5f);
        }

        [Test]
        public void ForcedDesync_IsCorrected()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);

            _server.ForceDesync();
            Run(Second / 2);
            Assert.Greater(WorstError(), 0.9f, "the desync should be visible at first");

            Run(5 * Second);
            Assert.LessOrEqual(WorstError(), ClientEntity.ReconciliationTolerance);
        }

        [Test]
        public void LatencyRaisedMidSession_ClientRejoinsAndRecovers()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);

            SetNetwork(300f, 0f);
            Run(8 * Second); // errors too small to correct take a few seconds to add up to one that is not

            Run(5 * Second);
            Assert.AreEqual(5 * Second, _serverTicksWithInput);
            Assert.LessOrEqual(WorstError(), ClientEntity.ReconciliationTolerance);
        }

        [TestCase(150f, 0f)]
        [TestCase(300f, 0f)]
        [TestCase(600f, 0f)]
        [TestCase(1000f, 0f)]
        [TestCase(600f, 0.3f)]
        [TestCase(1000f, 0.5f)]
        public void LatencyOrLossRising_NeverSnapsTheRenderedCube(float latencyMs, float loss)
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            var view = new GameObject("view").AddComponent<InterpolatedEntity>();
            view.DebugSetClient(_client);
            Run(5 * Second);
            view.Render(Dt);

            SetNetwork(latencyMs, loss);
            float longestStep = 0f;
            for (int frame = 0; frame < 25 * Second; frame++)
            {
                Vector2 before = Drawn(view);
                Run(1);
                view.Render(Dt);
                longestStep = System.Math.Max(longestStep, Vector2.Distance(before, Drawn(view)));
            }

            // Top speed is 10 units per second, or 0.17 per frame. The cube is 0.8 wide.
            Assert.Less(longestStep, 0.4f);
        }

        [Test]
        public void RejoiningAfterALongFreeze_NeedsNoSecondJump()
        {
            SetNetwork(200f, 0f);
            _client.Connect();
            Run(10 * Second);
            FreezeClient(3 * Second);

            uint tick = _client.CurrentTick;
            while (_client.CurrentTick < tick + ClientSession.MaxCatchUpTicks) Run(1);

            Vector2 afterJump = _client.TotalCorrection;
            Run(5 * Second);
            Assert.Less(Vector2.Distance(afterJump, _client.TotalCorrection), 0.5f);
        }

        [Test]
        public void ClientStall_ClientRejoinsAndRecovers()
        {
            SetNetwork(50f, 0f);
            _client.Connect();
            Run(5 * Second);

            FreezeClient(2 * Second);
            Run(5 * Second);

            Run(5 * Second);
            Assert.AreEqual(5 * Second, _serverTicksWithInput);
            Assert.LessOrEqual(WorstError(), ClientEntity.ReconciliationTolerance);
        }

        [Test]
        public void SameSeed_GivesIdenticalRuns()
        {
            Vector2 RunOnce()
            {
                SetUp();
                SetNetwork(50f, 0.3f);
                _client.Connect();
                Run(10 * Second);
                return _client.GetState(_client.CurrentTick).position;
            }

            Assert.AreEqual(RunOnce(), RunOnce());
        }

        [Test]
        public void DisconnectedClient_IgnoresTheNetwork()
        {
            _client.Connect();
            _client.Disconnect();
            Run(10);
            Assert.IsFalse(_client.HasJoined);
        }

        [Test]
        public void Interpolation_AllocatesNothing()
        {
            _client.Connect();
            Run(Second);
            var view = new GameObject("view").AddComponent<InterpolatedEntity>();
            view.DebugSetClient(_client);
            view.Render(Dt);

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) view.Render(Dt);
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0, allocated);
        }

        [Test]
        public void ConnectedSession_AllocatesNothing()
        {
            SetNetwork(50f, 0.5f);
            _client.Connect();
            Run(5 * Second);

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                Time.unscaledTime += Dt;
                _network.ProcessPackets();
                _server.UpdateWithDelta(Dt);
                _client.UpdateWithDelta(Dt);
            }

            // Read before asserting: Assert.AreEqual boxes its arguments.
            long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.AreEqual(0, allocated);
        }

        [Test]
        public void TwoSessions_RunSideBySideWithoutInterfering()
        {
            var otherNetwork = new FakeNetworkPipe { LatencyMs = 200f };
            var otherServer = new ServerEntity(otherNetwork);
            var otherClient = new ClientEntity(otherNetwork) { InputProvider = () => Vector2.zero };
            SetNetwork(50f, 0f);
            _client.Connect();
            otherClient.Connect();

            for (int i = 0; i < 5 * Second; i++)
            {
                Run(1);
                otherNetwork.ProcessPackets();
                otherServer.UpdateWithDelta(Dt);
                otherClient.UpdateWithDelta(Dt);
            }

            Assert.IsTrue(_client.HasJoined && otherClient.HasJoined);
            Assert.AreNotEqual(Vector2.zero, _server.CurrentState.position);
            Assert.AreEqual(Vector2.zero, otherServer.CurrentState.position, "it must not receive the first client's input");
            Assert.AreEqual(0, _client.RollbackCount);
            Assert.AreEqual(0, otherClient.RollbackCount);
        }

        [Test]
        public void AfterAnyTrouble_ASessionSettles([NUnit.Framework.Range(0, 39)] int seed)
        {
            // Half the sessions steer by hand, so the server's guesses for missing inputs are often wrong.
            var random = new System.Random(seed);
            Random.InitState(seed);
            Vector2 steering = Vector2.zero;
            _client.UseAutoMove = seed % 2 == 0;
            _client.InputProvider = () => steering;
            _client.Connect();

            for (int change = 0; change < 6; change++)
            {
                SetNetwork(random.Next(0, 1001), random.Next(0, 51) / 100f);
                for (int frame = 0; frame < 5 * Second; frame++)
                {
                    if (random.Next(20) == 0) steering = new Vector2(random.Next(-1, 2), random.Next(-1, 2));
                    if (random.Next(300) == 0) _server.ForceDesync();
                    if (random.Next(600) == 0) Time.unscaledTime += random.Next(1, 5); // the clock jumps
                    Run(1);
                }
            }

            SetNetwork(50f, 0f);
            Run(30 * Second);
            int rollbacks = _client.RollbackCount;
            Run(10 * Second);

            Assert.That(_client.CurrentTick - _server.ServerTick, Is.InRange(4u, 9u), "ticks ahead");
            Assert.AreEqual(rollbacks, _client.RollbackCount, "no more corrections");
            Assert.AreEqual(10 * Second, _serverTicksWithInput, "every input in time");
        }
    }
}
