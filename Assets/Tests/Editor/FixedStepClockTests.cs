using NUnit.Framework;
using DeterministicRollback.Core;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Turning frame times into whole ticks.</summary>
    public class FixedStepClockTests
    {
        [Test]
        public void PartialFrames_AddUpToATick()
        {
            var clock = new FixedStepClock();

            clock.Add(SimulationMath.FixedDeltaTime * 0.5f);
            Assert.AreEqual(0, clock.TakeTicks());

            clock.Add(SimulationMath.FixedDeltaTime * 0.5f);
            Assert.AreEqual(1, clock.TakeTicks());
            Assert.AreEqual(0f, clock.Accumulated, 1e-6f);
        }

        [Test]
        public void SlowFrame_IsLimitedAndKeepsTheRestForLater()
        {
            var clock = new FixedStepClock();
            clock.Add(SimulationMath.FixedDeltaTime * (FixedStepClock.MaxTicksPerFrame + 5));

            Assert.AreEqual(FixedStepClock.MaxTicksPerFrame, clock.TakeTicks());
            Assert.IsTrue(clock.IsBehind);

            Assert.AreEqual(5, clock.TakeTicks());
            Assert.IsFalse(clock.IsBehind);
        }

        [Test]
        public void ExactlyTheLimit_IsNotBehind()
        {
            var clock = new FixedStepClock();
            clock.Add(SimulationMath.FixedDeltaTime * FixedStepClock.MaxTicksPerFrame);

            Assert.AreEqual(FixedStepClock.MaxTicksPerFrame, clock.TakeTicks());
            Assert.IsFalse(clock.IsBehind);
        }
    }
}
