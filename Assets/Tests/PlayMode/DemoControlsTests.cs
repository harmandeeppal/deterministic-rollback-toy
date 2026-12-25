using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>Auto-Move, Force Desync and the network settings behind the sliders.</summary>
    public class DemoControlsTests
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
        /// Test: Auto-Move produces deterministic circular input based on tick.
        /// Given: ClientEntity with UseAutoMove = true
        /// When: Simulating to tick 60
        /// Then: Input vector at tick 60 matches expected circular formula
        /// </summary>
        [Test]
        public void AutoMove_IsDeterministic()
        {
            // Arrange
            var client = new ClientEntity();
            client.Initialize();
            client.UseAutoMove = true;

            // Act: Simulate exactly 60 ticks (1 second at 60Hz)
            for (int i = 0; i < 60; i++)
            {
                client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            }

            // Assert: Tick 60 should produce specific vector
            // Formula: angle = 36 * 60 * (1/60) * Deg2Rad = 36 * Deg2Rad = 0.6283 radians
            // Vector: (Cos(0.6283), Sin(0.6283)) ≈ (0.809, 0.588)
            float expectedAngle = 36f * 60f * SimulationMath.FixedDeltaTime * Mathf.Deg2Rad;
            Vector2 expectedInput = new Vector2(Mathf.Cos(expectedAngle), Mathf.Sin(expectedAngle));

            // Retrieve the input stored at tick 60
            var actualInput = client.InputBuffer[60];

            Assert.AreEqual(60u, actualInput.tick, "Input should be for tick 60");
            Assert.AreEqual(expectedInput.x, actualInput.inputVector.x, 0.0001f, "Auto-Move X component mismatch");
            Assert.AreEqual(expectedInput.y, actualInput.inputVector.y, 0.0001f, "Auto-Move Y component mismatch");
        }

        /// <summary>
        /// Test: UI controls update FakeNetworkPipe parameters.
        /// Given: FakeNetworkPipe instance
        /// When: Setting LatencyMs and PacketLossChance properties
        /// Then: Values are applied and clamped correctly
        /// </summary>
        [Test]
        public void UI_Controls_UpdateNetwork()
        {
            // Arrange
            var pipe = FakeNetworkPipe.Instance;

            // Act: Set latency to 250ms
            pipe.LatencyMs = 250f;
            Assert.AreEqual(250f, pipe.LatencyMs, 0.001f, "Latency should be 250ms");

            // Act: Set packet loss to 30%
            pipe.PacketLossChance = 0.3f;
            Assert.AreEqual(0.3f, pipe.PacketLossChance, 0.001f, "Packet loss should be 30%");

            // Act: Attempt to set invalid values (should clamp)
            pipe.LatencyMs = -100f; // Invalid
            Assert.AreEqual(0f, pipe.LatencyMs, 0.001f, "Negative latency should clamp to 0");

            pipe.LatencyMs = 10000f; // Exceeds max
            Assert.AreEqual(5000f, pipe.LatencyMs, 0.001f, "Excessive latency should clamp to 5000ms");

            pipe.PacketLossChance = 2.0f; // Exceeds max (200%)
            Assert.AreEqual(1.0f, pipe.PacketLossChance, 0.001f, "Excessive loss should clamp to 100%");

            pipe.PacketLossChance = -0.5f; // Invalid
            Assert.AreEqual(0f, pipe.PacketLossChance, 0.001f, "Negative loss should clamp to 0");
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
            client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            // Assert: Input should be manual, not Auto-Move
            var actualInput = client.InputBuffer[1];
            Assert.AreEqual(1u, actualInput.tick, "Input should be for tick 1");
            Assert.AreEqual(manualInput.x, actualInput.inputVector.x, 0.0001f, "X should match manual input");
            Assert.AreEqual(manualInput.y, actualInput.inputVector.y, 0.0001f, "Y should match manual input");

            // Verify it's NOT the Auto-Move formula
            float autoMoveAngle = 36f * 1f * SimulationMath.FixedDeltaTime * Mathf.Deg2Rad;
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
                client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            }

            // Toggle off
            client.UseAutoMove = false;

            // Simulate 10 more ticks with manual input
            Assert.DoesNotThrow(() =>
            {
                for (int i = 0; i < 10; i++)
                {
                    client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
                }
            });

            // Assert: Should have 20 total ticks
            Assert.AreEqual(20u, client.CurrentTick, "Should have simulated 20 ticks total");
        }
    }
}
