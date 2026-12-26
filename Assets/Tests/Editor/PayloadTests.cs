using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>The data sent over the network and kept in history.</summary>
    public class PayloadTests
    {
        [Test]
        public void DataStructures_Instantiate()
        {
            var input = new InputPayload { tick = 1, inputVector = Vector2.right };
            var state = new StatePayload { tick = 1, position = Vector2.zero, velocity = Vector2.one, confirmedInputTick = 0 };
            var welcome = new WelcomePacket { startTick = 100, startState = state };

            Assert.AreEqual(1u, input.tick);
            Assert.AreEqual(Vector2.right, input.inputVector);
            Assert.AreEqual(100u, welcome.startTick);
            Assert.AreEqual(1u, welcome.startState.tick);
        }

        [Test]
        public void DataStructures_UnmanagedTypes()
        {
            // Verify structs are unmanaged (no managed references)
            // This test will fail to compile if structs contain managed types
            unsafe
            {
                var input = new InputPayload();
                var state = new StatePayload();
                var welcome = new WelcomePacket();

                // If these compile, structs are unmanaged
                var inputPtr = &input;
                var statePtr = &state;
                var welcomePtr = &welcome;

                Assert.IsTrue(inputPtr != null);
                Assert.IsTrue(statePtr != null);
                Assert.IsTrue(welcomePtr != null);
            }
        }
    }
}
