using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>The physics step shared by client and server.</summary>
    public class SimulationMathTests
    {
        [Test]
        public void Integrate_IsDeterministic()
        {
            var state1 = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 1 };
            var state2 = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 1 };
            var input = new InputPayload { tick = 1, inputVector = Vector2.right };

            SimulationMath.Integrate(ref state1, ref input);
            SimulationMath.Integrate(ref state2, ref input);

            Assert.AreEqual(state1.position.x, state2.position.x, 0.0001f);
            Assert.AreEqual(state1.position.y, state2.position.y, 0.0001f);
            Assert.AreEqual(state1.velocity.x, state2.velocity.x, 0.0001f);
            Assert.AreEqual(state1.velocity.y, state2.velocity.y, 0.0001f);
            Assert.AreEqual(state1.tick, state2.tick);
        }

        [Test]
        public void Integrate_MultipleFrames()
        {
            var state = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 0 };

            // Simulate 60 ticks at 60Hz (1 second) moving right
            for (uint i = 1; i <= 60; i++)
            {
                var input = new InputPayload { tick = i, inputVector = Vector2.right };
                SimulationMath.Integrate(ref state, ref input);
            }

            // After 1 second with force=10, should have moved right
            Assert.Greater(state.position.x, 2f, "Should have moved at least 2 units right");
            Assert.Less(state.position.x, 6f, "Should not have moved more than 6 units right");
            Assert.AreEqual(0f, state.position.y, 0.0001f, "Should not have moved vertically");
            Assert.AreEqual(60u, state.tick, "Tick should match last input tick");
        }

        [Test]
        public void Integrate_ZeroInput()
        {
            var state = new StatePayload { position = Vector2.zero, velocity = Vector2.one, tick = 0 };
            var input = new InputPayload { tick = 1, inputVector = Vector2.zero };

            SimulationMath.Integrate(ref state, ref input);

            Assert.Greater(state.position.x, 0f, "Position should update based on existing velocity");
            Assert.AreEqual(1u, state.tick);
        }

        [Test]
        public void Drag_LimitsSpeedAndStopsTheCubeWhenLetGo()
        {
            var state = new StatePayload();
            for (uint i = 1; i <= 1200; i++) Step(ref state, i, Vector2.right);
            Assert.AreEqual(10f, state.velocity.x, 0.2f, "holding a direction levels off");

            for (uint i = 1201; i <= 1500; i++) Step(ref state, i, Vector2.zero);
            Assert.Less(state.velocity.x, 0.1f, "almost still 5 seconds after letting go");
        }

        private static void Step(ref StatePayload state, uint tick, Vector2 direction)
        {
            var input = new InputPayload { tick = tick, inputVector = direction };
            SimulationMath.Integrate(ref state, ref input);
        }

        [Test]
        public void Integrate_TickUpdate()
        {
            var state = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 5 };
            var input = new InputPayload { tick = 10, inputVector = Vector2.zero };

            SimulationMath.Integrate(ref state, ref input);

            // State tick should match input tick after integration
            Assert.AreEqual(10u, state.tick, "State tick should match input tick");
        }

        [Test]
        public void SimulationMath_Integrate_ExtremeInput_DoesNotProduceNaN()
        {
            var state = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 0, confirmedInputTick = 0 };
            var input = new InputPayload { tick = 1, inputVector = new Vector2(1e30f, -1e30f) };

            SimulationMath.Integrate(ref state, ref input);

            // Ensure resulting components are finite (not NaN or Infinity)
            Assert.IsFalse(float.IsNaN(state.position.x) || float.IsInfinity(state.position.x));
            Assert.IsFalse(float.IsNaN(state.position.y) || float.IsInfinity(state.position.y));
            Assert.IsFalse(float.IsNaN(state.velocity.x) || float.IsInfinity(state.velocity.x));
            Assert.IsFalse(float.IsNaN(state.velocity.y) || float.IsInfinity(state.velocity.y));
        }

        [Test]
        public void SimulationMath_Integrate_PreservesConfirmedInputTick()
        {
            var state = new StatePayload { position = Vector2.zero, velocity = Vector2.zero, tick = 0, confirmedInputTick = 123 };
            var input = new InputPayload { tick = 10, inputVector = Vector2.right };

            SimulationMath.Integrate(ref state, ref input);

            // confirmedInputTick should remain unchanged by pure Integrate
            Assert.AreEqual(123u, state.confirmedInputTick);
        }
    }
}
