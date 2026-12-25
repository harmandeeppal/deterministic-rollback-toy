using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using DeterministicRollback.Core;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>
    /// Phase 9: Positive tests for Simulation Controls & UI.
    /// Validates deterministic Auto-Move and UI control functionality.
    /// </summary>
    [TestFixture]
    public class Phase9PlayModeTests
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
                client.UpdateWithDelta(ClientEntity.FIXED_DELTA_TIME);
            }

            // Assert: Tick 60 should produce specific vector
            // Formula: angle = 36 * 60 * (1/60) * Deg2Rad = 36 * Deg2Rad = 0.6283 radians
            // Vector: (Cos(0.6283), Sin(0.6283)) ≈ (0.809, 0.588)
            float expectedAngle = 36f * 60f * ClientEntity.FIXED_DELTA_TIME * Mathf.Deg2Rad;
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
    }
}
