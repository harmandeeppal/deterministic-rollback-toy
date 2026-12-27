using NUnit.Framework;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Gaining lead the client is short of, and giving back lead it no longer needs.</summary>
    public class LeadKeeperTests
    {
        private const float Frame = SimulationMath.FixedDeltaTime;

        [Test]
        public void TooMuchSpare_IsTrimmedToTheHeadroom()
        {
            var keeper = new LeadKeeper();
            Observe(keeper, firstTick: 100, count: LeadKeeper.StatesPerCheck, spare: 22);

            Assert.AreEqual(20f, TicksHeldBack(keeper, seconds: 10f, currentTick: 200), 0.01f);
        }

        [Test]
        public void WhileTrimming_TimeRunsATenthSlow()
        {
            var keeper = new LeadKeeper();
            Observe(keeper, firstTick: 100, count: LeadKeeper.StatesPerCheck, spare: 22);

            Assert.AreEqual(Frame * 0.9f, keeper.Pace(Frame, 200), 1e-6f);
        }

        [Test]
        public void OrdinarySpare_IsLeftAlone()
        {
            var keeper = new LeadKeeper();
            Observe(keeper, 100, LeadKeeper.StatesPerCheck, ClientSession.InputBufferHeadroom + LeadKeeper.Tolerance);

            Assert.AreEqual(Frame, keeper.Pace(Frame, 200));
        }

        [Test]
        public void OneTightState_PreventsTrimming()
        {
            var keeper = new LeadKeeper();
            Observe(keeper, firstTick: 100, count: 30, spare: 22);
            Observe(keeper, firstTick: 130, count: 1, spare: 1);
            Observe(keeper, firstTick: 131, count: LeadKeeper.StatesPerCheck - 31, spare: 22);

            Assert.AreEqual(Frame, keeper.Pace(Frame, 200));
        }

        [Test]
        public void StatesFromBeforeTheTrimEnded_AreNotCountedAgain()
        {
            var keeper = new LeadKeeper();
            Observe(keeper, firstTick: 100, count: LeadKeeper.StatesPerCheck, spare: 22);
            TicksHeldBack(keeper, seconds: 10f, currentTick: 800);

            Observe(keeper, firstTick: 741, count: LeadKeeper.StatesPerCheck, spare: 22);
            Assert.AreEqual(Frame, keeper.Pace(Frame, 860), "the server had not reached the trimmed inputs");

            Observe(keeper, firstTick: 801, count: LeadKeeper.StatesPerCheck, spare: 22);
            Assert.Less(keeper.Pace(Frame, 920), Frame);
        }

        [Test]
        public void CatchingUp_GainsExactlyTheTicksAskedFor()
        {
            var keeper = new LeadKeeper();
            keeper.CatchUp(20);

            Assert.AreEqual(Frame * 1.5f, keeper.Pace(Frame, 200), 1e-6f, "runs half as fast again");
            Assert.AreEqual(-19.5f, TicksHeldBack(keeper, seconds: 10f, currentTick: 240), 0.01f);
            Assert.AreEqual(Frame, keeper.Pace(Frame, 241), "and then stops");
        }

        [Test]
        public void CatchingUp_ExcusesLateInputsUntilItTakesEffect()
        {
            var keeper = new LeadKeeper();
            Assert.IsFalse(keeper.IsCatchingUp(100));

            keeper.CatchUp(20);
            Assert.IsTrue(keeper.IsCatchingUp(100));

            TicksHeldBack(keeper, seconds: 10f, currentTick: 240);
            Assert.IsTrue(keeper.IsCatchingUp(240));
            Assert.IsFalse(keeper.IsCatchingUp(241));
        }

        private static void Observe(LeadKeeper keeper, uint firstTick, int count, uint spare)
        {
            for (uint tick = firstTick; tick < firstTick + count; tick++)
            {
                keeper.Observe(new StatePayload { tick = tick, confirmedInputTick = tick + spare });
            }
        }

        private static float TicksHeldBack(LeadKeeper keeper, float seconds, uint currentTick)
        {
            float held = 0f;
            for (float t = 0f; t < seconds; t += Frame) held += Frame - keeper.Pace(Frame, currentTick);
            return held / Frame;
        }
    }
}
