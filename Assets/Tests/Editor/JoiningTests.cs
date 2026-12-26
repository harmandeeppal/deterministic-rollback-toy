using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Joining the server through a welcome packet, and the first traffic in each direction.</summary>
    public class JoiningTests
    {
        private const float Dt = SimulationMath.FixedDeltaTime;

        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
        }

        // Expected lead: round trip in ticks, rounded up and at least 3, plus 2 spare. One tick is 16.67 ms.
        [TestCase(0f, 5u)]
        [TestCase(100f, 8u)]
        [TestCase(120f, 10u)]
        [TestCase(200f, 14u)]
        public void Welcome_StartsTheClientAheadByTheRoundTrip(float roundTripMs, uint expectedLead)
        {
            var client = new ClientEntity(_network);

            client.HandleWelcomePacket(Welcome(tick: 200, x: 0f), roundTripMs);

            Assert.AreEqual(200u + expectedLead, client.CurrentTick);
        }

        [Test]
        public void Welcome_ClientContinuesFromTheServerState()
        {
            var client = new ClientEntity(_network);
            WelcomePacket welcome = Welcome(tick: 200, x: 3f);
            welcome.startState.confirmedInputTick = 77;

            client.HandleWelcomePacket(welcome, roundTripMs: 100f);

            // Two states, because rendering interpolates between them.
            foreach (uint tick in new[] { client.CurrentTick - 1, client.CurrentTick })
            {
                Assert.AreEqual(tick, client.GetState(tick).tick);
                Assert.AreEqual(3f, client.GetState(tick).position.x);
            }
            Assert.AreEqual(77u, client.LastServerConfirmedInputTick);
        }

        [Test]
        public void Rejoin_NeverMovesTheClientBackwards()
        {
            var client = new ClientEntity(_network);
            client.HandleWelcomePacket(Welcome(tick: 200, x: 3f), roundTripMs: 100f);
            uint tick = client.CurrentTick;

            client.HandleWelcomePacket(Welcome(tick: 100, x: 9f), roundTripMs: 100f);

            Assert.AreEqual(tick, client.CurrentTick);
            Assert.AreEqual(3f, client.GetState(tick).position.x);
        }

        [Test]
        public void RoundTrip_IsMeasuredFromTheRequest()
        {
            var connection = new ManualConnection { LocalTime = 10f };
            var client = new ClientEntity(connection);
            client.Connect();

            connection.LocalTime = 10.19f;
            connection.Answer(request: 0, serverTick: 200);

            Assert.AreEqual(214u, client.CurrentTick); // 190 ms is 12 ticks, plus 2 spare
        }

        [Test]
        public void NoAnswer_AsksAgainUntilWelcomed()
        {
            var connection = new ManualConnection();
            var client = new ClientEntity(connection);
            client.Connect();

            connection.LocalTime = ClientSession.RetrySeconds * 0.9f;
            client.UpdateWithDelta(Dt);
            Assert.AreEqual(1, connection.Requests.Count, "too soon to ask again");

            connection.LocalTime = ClientSession.RetrySeconds;
            client.UpdateWithDelta(Dt);
            client.UpdateWithDelta(Dt);
            Assert.AreEqual(2, connection.Requests.Count);

            connection.Answer(request: 1, serverTick: 200);
            connection.LocalTime = 10f;
            client.UpdateWithDelta(Dt);
            Assert.IsTrue(client.HasJoined);
            Assert.AreEqual(2, connection.Requests.Count, "no need to ask once welcomed");
        }

        [Test]
        public void SlowAnswerAfterARetry_IsTimedFromItsOwnRequest()
        {
            var connection = new ManualConnection();
            var client = new ClientEntity(connection);
            client.Connect();
            connection.LocalTime = 0.5f;
            client.UpdateWithDelta(Dt);

            connection.LocalTime = 0.59f;
            connection.Answer(request: 0, serverTick: 200);
            Assert.AreEqual(238u, client.CurrentTick, "590 ms is 36 ticks, plus 2 spare");

            connection.Answer(request: 1, serverTick: 900);
            Assert.AreEqual(238u, client.CurrentTick, "the second answer is not needed");
        }

        [Test]
        public void AnswerDelayedByAFreeze_IsIgnoredAndAskedForAgain()
        {
            var connection = new ManualConnection();
            var client = new ClientEntity(connection);
            client.Connect();

            connection.LocalTime = 60f;
            connection.Answer(request: 0, serverTick: 200);
            Assert.IsFalse(client.HasJoined);

            client.UpdateWithDelta(Dt);
            connection.LocalTime = 60.09f;
            connection.Answer(request: 1, serverTick: 300);
            Assert.AreEqual(308u, client.CurrentTick); // 90 ms is 6 ticks, plus 2 spare
        }

        [Test]
        public void ClientInputs_ReachTheServer()
        {
            var client = new ClientEntity(_network) { InputProvider = () => Vector2.right };
            var server = new ServerEntity(_network);

            for (int i = 0; i < 5; i++) client.UpdateWithDelta(Dt);
            _network.ProcessPackets();

            for (uint tick = 1; tick <= 5; tick++)
            {
                Assert.IsTrue(server.ServerInputBuffer.Contains(tick), $"input {tick}");
                Assert.AreEqual(Vector2.right, server.ServerInputBuffer[tick].inputVector);
            }
        }

        [Test]
        public void ServerStates_ReachTheClient()
        {
            var client = new ClientEntity(_network);
            var server = new ServerEntity(_network);
            server.ForceDesync(); // somewhere other than the client's spawn position

            for (int i = 0; i < 10; i++) server.UpdateWithDelta(Dt);
            _network.ProcessPackets();
            client.UpdateWithDelta(0f);

            Assert.AreEqual(server.CurrentState.tick, client.CurrentTick);
            Assert.AreEqual(1f, client.GetState(client.CurrentTick).position.x);
        }

        private static WelcomePacket Welcome(uint tick, float x)
        {
            var state = new StatePayload { tick = tick, position = new Vector2(x, 0f) };
            return new WelcomePacket { startTick = tick, startState = state };
        }

        /// <summary>A connection whose clock and answers the test controls.</summary>
        private class ManualConnection : IClientConnection
        {
            public event Action<WelcomePacket> OnWelcomeReceived;
            public event Action<StatePayload> OnStateReceived { add { } remove { } } // no states here

            public List<JoinRequest> Requests { get; } = new List<JoinRequest>();
            public float LocalTime { get; set; }

            public void SendInput(InputBatch batch) { }
            public void SendJoinRequest(JoinRequest request) => Requests.Add(request);

            public void Answer(int request, uint serverTick)
            {
                WelcomePacket welcome = Welcome(serverTick, x: 0f);
                welcome.requestSentAt = Requests[request].sentAt;
                OnWelcomeReceived?.Invoke(welcome);
            }
        }
    }
}
