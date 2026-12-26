using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Simulated network behaviour that does not depend on time passing.</summary>
    public class FakeNetworkPipeTests
    {
        [Test]
        public void FakeNetworkPipe_ClearMethod()
        {
            FakeNetworkPipe.Clear();

            var testBatch = new InputBatch { count = 1 };
            var testState = new StatePayload { tick = 1, confirmedInputTick = 0 };

            // Send packets
            FakeNetworkPipe.SendInput(testBatch, 1000f, 0f); // Long latency
            FakeNetworkPipe.SendState(testState, 1000f, 0f);

            // Verify packets are pending
            Assert.Greater(FakeNetworkPipe.GetPendingInputCount(), 0);
            Assert.Greater(FakeNetworkPipe.GetPendingStateCount(), 0);

            // Clear
            FakeNetworkPipe.Clear();

            // Verify cleared
            Assert.AreEqual(0, FakeNetworkPipe.GetPendingInputCount());
            Assert.AreEqual(0, FakeNetworkPipe.GetPendingStateCount());
        }
    }
}
