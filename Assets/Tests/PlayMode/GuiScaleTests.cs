using NUnit.Framework;
using DeterministicRollback.DebugTools;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>Size of the on-screen controls on different displays.</summary>
    public class GuiScaleTests
    {
        [TestCase(960, 600, 96, 1f, TestName = "Ordinary display")]
        [TestCase(960, 600, 0, 1f, TestName = "Unknown density")]
        [TestCase(1920, 1200, 192, 2f, TestName = "High-density laptop")]
        [TestCase(1082, 2202, 252, 2.625f, TestName = "Phone held upright")]
        [TestCase(2265, 945, 252, 1.853f, TestName = "Phone on its side, limited by height")]
        [TestCase(300, 200, 192, 1f, TestName = "Tiny window")]
        public void Scale_MatchesDensityButFits(float width, float height, float dpi, float expected)
        {
            Assert.AreEqual(expected, GuiScale.For(width, height, dpi), 0.001f);
        }
    }
}
