using NUnit.Framework;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Giving back lead the client no longer needs.</summary>
    public class LeadTrimmerTests
    {
        private const float Frame = SimulationMath.FixedDeltaTime;

        [Test]
        public void TooMuchSpare_IsTrimmedToTheHeadroom()
        {
            var trimmer = new LeadTrimmer();
            Observe(trimmer, firstTick: 100, count: LeadTrimmer.StatesPerCheck, spare: 22);

            Assert.AreEqual(20f, TicksHeldBack(trimmer, seconds: 10f, currentTick: 200), 0.01f);
        }

        [Test]
        public void WhileTrimming_TimeRunsATenthSlow()
        {
            var trimmer = new LeadTrimmer();
            Observe(trimmer, firstTick: 100, count: LeadTrimmer.StatesPerCheck, spare: 22);

            Assert.AreEqual(Frame * 0.9f, trimmer.Pace(Frame, 200), 1e-6f);
        }

        [Test]
        public void OrdinarySpare_IsLeftAlone()
        {
            var trimmer = new LeadTrimmer();
            Observe(trimmer, 100, LeadTrimmer.StatesPerCheck, ClientSession.InputBufferHeadroom + LeadTrimmer.Tolerance);

            Assert.AreEqual(Frame, trimmer.Pace(Frame, 200));
        }

        [Test]
        public void OneTightState_PreventsTrimming()
        {
            var trimmer = new LeadTrimmer();
            Observe(trimmer, firstTick: 100, count: 30, spare: 22);
            Observe(trimmer, firstTick: 130, count: 1, spare: 1);
            Observe(trimmer, firstTick: 131, count: LeadTrimmer.StatesPerCheck - 31, spare: 22);

            Assert.AreEqual(Frame, trimmer.Pace(Frame, 200));
        }

        [Test]
        public void StatesFromBeforeTheTrimEnded_AreNotCountedAgain()
        {
            var trimmer = new LeadTrimmer();
            Observe(trimmer, firstTick: 100, count: LeadTrimmer.StatesPerCheck, spare: 22);
            TicksHeldBack(trimmer, seconds: 10f, currentTick: 800);

            Observe(trimmer, firstTick: 741, count: LeadTrimmer.StatesPerCheck, spare: 22);
            Assert.AreEqual(Frame, trimmer.Pace(Frame, 860), "the server had not reached the trimmed inputs");

            Observe(trimmer, firstTick: 801, count: LeadTrimmer.StatesPerCheck, spare: 22);
            Assert.Less(trimmer.Pace(Frame, 920), Frame);
        }

        private static void Observe(LeadTrimmer trimmer, uint firstTick, int count, uint spare)
        {
            for (uint tick = firstTick; tick < firstTick + count; tick++)
            {
                trimmer.Observe(new StatePayload { tick = tick, confirmedInputTick = tick + spare });
            }
        }

        private static float TicksHeldBack(LeadTrimmer trimmer, float seconds, uint currentTick)
        {
            float held = 0f;
            for (float t = 0f; t < seconds; t += Frame) held += Frame - trimmer.Pace(Frame, currentTick);
            return held / Frame;
        }
    }
}
