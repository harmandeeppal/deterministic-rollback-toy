using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using DeterministicRollback.Core;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>
    /// Phase 9: Negative tests for Simulation Controls & UI.
    /// Validates edge cases and boundary conditions.
    /// </summary>
    [TestFixture]
    public class Phase9PlayModeNegativeTests
    {
        [SetUp]
        public void Setup()
        {
            FakeNetworkPipe.Clear();
        }

        [TearDown]
        public void Teardown()
        {
            FakeNetworkPipe.Clear();
        }

        /// <summary>
        /// Test: Auto-Move disabled does not override manual input.
        /// Given: ClientEntity with UseAutoMove = false and InputProvider set
        /// When: Simulating ticks
        /// Then: Input comes from InputProvider, not Auto-Move formula
        /// </summary>
        [Test]
        public void AutoMove_WhenDisabled_DoesNotOverrideInput()
        {
            // Arrange
            var client = new ClientEntity();
            client.Initialize();
            client.UseAutoMove = false;

            // Set manual input provider
            Vector2 manualInput = new Vector2(0.5f, 0.5f);
            client.InputProvider = () => manualInput;

            // Act: Simulate 1 tick
            client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);

            // Assert: Input should be manual, not Auto-Move
            var actualInput = client.InputBuffer[1];
            Assert.AreEqual(1u, actualInput.tick, "Input should be for tick 1");
            Assert.AreEqual(manualInput.x, actualInput.inputVector.x, 0.0001f, "X should match manual input");
            Assert.AreEqual(manualInput.y, actualInput.inputVector.y, 0.0001f, "Y should match manual input");

            // Verify it's NOT the Auto-Move formula
            float autoMoveAngle = 36f * 1f * ClientEntity.FIXED_DELTA_TIME * Mathf.Deg2Rad;
            Vector2 autoMoveInput = new Vector2(Mathf.Cos(autoMoveAngle), Mathf.Sin(autoMoveAngle));
            Assert.AreNotEqual(autoMoveInput.x, actualInput.inputVector.x, "Should NOT match Auto-Move X");
        }

        /// <summary>
        /// Test: FakeNetworkPipe clamps invalid latency/loss values.
        /// Given: FakeNetworkPipe instance
        /// When: Setting extreme/invalid values
        /// Then: Values are clamped to safe bounds without crashes
        /// </summary>
        [Test]
        public void NetworkPipe_ClampsInvalidValues()
        {
            // Arrange
            var pipe = FakeNetworkPipe.Instance;

            // Act & Assert: Test boundary clamping
            pipe.LatencyMs = -999f;
            Assert.AreEqual(0f, pipe.LatencyMs, 0.001f, "Negative latency should clamp to 0");

            pipe.LatencyMs = 999999f;
            Assert.AreEqual(5000f, pipe.LatencyMs, 0.001f, "Extreme latency should clamp to 5000ms");

            pipe.PacketLossChance = -10f;
            Assert.AreEqual(0f, pipe.PacketLossChance, 0.001f, "Negative loss should clamp to 0");

            pipe.PacketLossChance = 10f; // 1000%
            Assert.AreEqual(1.0f, pipe.PacketLossChance, 0.001f, "Extreme loss should clamp to 100%");

            // Act: Send a packet with clamped values (should not crash)
            var batch = new InputBatch { count = 1, i0 = new InputPayload { tick = 1 } };
            Assert.DoesNotThrow(() => FakeNetworkPipe.SendInput(batch, 0f, 0f));
        }

        /// <summary>
        /// Test: ForceDesync on ServerEntity does not crash.
        /// Given: ServerEntity initialized
        /// When: Calling ForceDesync()
        /// Then: Position changes without exceptions
        /// </summary>
        [Test]
        public void ForceDesync_DoesNotCrash()
        {
            // Arrange
            var serverGO = new GameObject("TestServer");
            var server = serverGO.AddComponent<ServerEntity>();
            server.Initialize();

            var originalPos = server.CurrentState.position;

            // Act
            Assert.DoesNotThrow(() => server.ForceDesync());

            // Assert: Position should have changed
            var newPos = server.CurrentState.position;
            Assert.AreEqual(originalPos.x + 1.0f, newPos.x, 0.001f, "X position should increase by 1.0");
            Assert.AreEqual(originalPos.y, newPos.y, 0.001f, "Y position should remain unchanged");

            // Cleanup
            Object.DestroyImmediate(serverGO);
        }

        /// <summary>
        /// Test: Auto-Move toggle can be switched mid-simulation.
        /// Given: ClientEntity running with Auto-Move enabled
        /// When: Toggling UseAutoMove during simulation
        /// Then: Input source switches correctly without crashes
        /// </summary>
        [Test]
        public void AutoMove_ToggleMidSimulation_DoesNotCrash()
        {
            // Arrange
            var client = new ClientEntity();
            client.Initialize();
            client.UseAutoMove = true;
            client.InputProvider = () => Vector2.zero;

            // Act: Simulate 10 ticks with Auto-Move
            for (int i = 0; i < 10; i++)
            {
                client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
            }

            // Toggle off
            client.UseAutoMove = false;

            // Simulate 10 more ticks with manual input
            Assert.DoesNotThrow(() =>
            {
                for (int i = 0; i < 10; i++)
                {
                    client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
                }
            });

            // Assert: Should have 20 total ticks
            Assert.AreEqual(20u, client.CurrentTick, "Should have simulated 20 ticks total");
        }
    }
}
