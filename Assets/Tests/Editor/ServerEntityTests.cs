using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>The server's fixed-step loop and input handling.</summary>
    public class ServerEntityTests
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            // Ensure FakeNetworkPipe is clean and time is running
            _network = new FakeNetworkPipe();
            Time.timeScale = 1f;
        }

        [Test]
        public void ServerEntity_TickRate()
        {
            var server = new ServerEntity(_network);

            uint initial = server.ServerTick;
            for (int i = 0; i < 6000; i++)
            {
                server.UpdateWithDelta(1f / 60f);
            }

            Assert.AreEqual(6000u, server.ServerTick - initial);
        }

        [Test]
        public void ServerEntity_ReceiveInputBatch()
        {
            var server = new ServerEntity(_network);

            var batch = new InputBatch { i0 = new InputPayload { tick = 5, inputVector = Vector2.right }, count = 1 };
            _network.SendInput(batch, 0f, 0f);
            // Deliver immediately in EditMode tests (run twice to avoid timing flakiness)
            _network.ProcessPackets();
            _network.ProcessPackets();

            Assert.IsTrue(server.ServerInputBuffer.Contains(5));
        }

        [Test]
        public void ServerEntity_MissingInput_RepeatsTheLastOneUntilTheClientGoesSilent()
        {
            var server = new ServerEntity(_network);
            var batch = new InputBatch { i0 = new InputPayload { tick = 1, inputVector = Vector2.right }, count = 1 };
            _network.SendInput(batch, 0f, 0f);
            _network.ProcessPackets();

            float speed = 0f;
            for (int tick = 1; tick <= ServerEntity.MaxHeldTicks; tick++)
            {
                server.UpdateWithDelta(1f / 60f);
                Assert.Greater(server.CurrentState.velocity.x, speed, $"still pushed at tick {tick}");
                speed = server.CurrentState.velocity.x;
            }

            server.UpdateWithDelta(1f / 60f);
            Assert.Less(server.CurrentState.velocity.x, speed, "nobody is there any more");
        }

        [Test]
        public void ServerEntity_LateInput_GuidesTheTicksThatFollow()
        {
            var server = new ServerEntity(_network);
            for (int i = 0; i < 10; i++) server.UpdateWithDelta(1f / 60f);
            Assert.AreEqual(0f, server.CurrentState.velocity.x);

            _network.SendInput(new InputBatch { i0 = new InputPayload { tick = 5, inputVector = Vector2.right }, count = 1 }, 0f, 0f);
            _network.ProcessPackets();
            server.UpdateWithDelta(1f / 60f);

            Assert.Greater(server.CurrentState.velocity.x, 0f);
            Assert.AreEqual(0u, server.LastConfirmedInputTick, "late inputs are not confirmed, so the client can tell");
        }

        [Test]
        public void ServerEntity_InputConfirmation()
        {
            var server = new ServerEntity(_network);

            var batch1 = new InputBatch { i0 = new InputPayload { tick = 5, inputVector = Vector2.right }, count = 1 };
            var batch2 = new InputBatch { i0 = new InputPayload { tick = 7, inputVector = Vector2.right }, count = 1 };
            var batch3 = new InputBatch { i0 = new InputPayload { tick = 9, inputVector = Vector2.right }, count = 1 };

            _network.SendInput(batch1, 0f, 0f);
            _network.SendInput(batch2, 0f, 0f);
            _network.SendInput(batch3, 0f, 0f);
            _network.ProcessPackets();

            // Process a few ticks to let server apply confirmations
            for (int i = 0; i < 5; i++) server.UpdateWithDelta(1f / 60f);

            Assert.AreEqual(9u, server.LastConfirmedInputTick);
        }

        [Test]
        public void ServerEntity_SpiralGuard_PreservesAccumulator()
        {
            var server = new ServerEntity(_network);

            // Provide a huge delta that would require > MaxTicksPerFrame
            server.UpdateWithDelta(1.0f); // 1 second ~ 60 ticks

            Assert.AreEqual(FixedStepClock.MaxTicksPerFrame, server.TicksProcessed);

            // Timer should not be reset to zero (some backlog remains)
            Assert.Greater(server.Timer, 0f);
        }

        [Test]
        public void ServerEntity_InputBuffer_RejectsOldTicks()
        {
            var server = new ServerEntity(_network);

            // Attempt to insert an old tick (less than serverTick)
            var oldInput = new InputPayload { tick = 0, inputVector = Vector2.right };
            // Simulate receiving directly via event
            var batch = new InputBatch { i0 = oldInput, count = 1 };
            _network.SendInput(batch, 0f, 0f);
            _network.ProcessPackets();
            _network.ProcessPackets();

            Assert.IsFalse(server.ServerInputBuffer.Contains(0));
        }

        [Test]
        public void ServerEntity_InputBuffer_RejectsFutureTicks()
        {
            var server = new ServerEntity(_network);

            // Insert a tick far in the future (beyond buffer capacity)
            var futureInput = new InputPayload { tick = server.ServerTick + 5000, inputVector = Vector2.right };
            var batch = new InputBatch { i0 = futureInput, count = 1 };
            _network.SendInput(batch, 0f, 0f);
            _network.ProcessPackets();

            Assert.IsFalse(server.ServerInputBuffer.Contains(futureInput.tick));
        }

        [Test]
        public void ServerEntity_ConfirmedInputTick_NeverDecreases()
        {
            var server = new ServerEntity(_network);

            var batch1 = new InputBatch { i0 = new InputPayload { tick = 5 }, count = 1 };
            var batch2 = new InputBatch { i0 = new InputPayload { tick = 3 }, count = 1 };

            _network.SendInput(batch1, 0f, 0f);
            _network.SendInput(batch2, 0f, 0f);
            _network.ProcessPackets();

            // Process a few ticks to update LastConfirmedInputTick
            for (int i = 0; i < 3; i++) server.UpdateWithDelta(1f / 60f);

            Assert.GreaterOrEqual(server.LastConfirmedInputTick, 5u);
        }
    }
}
