using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using NUnit.Framework;
using UnityEngine;

namespace DeterministicRollback.HeadlessTests
{
    /// <summary>Steering with WASD.</summary>
    public class KeyboardInputTests
    {
        [TearDown]
        public void ReleaseKeys() => Input.Held.Clear();

        [TestCase(KeyCode.W)]
        [TestCase(KeyCode.W, KeyCode.D)]
        [TestCase(KeyCode.S, KeyCode.A)]
        public void EveryDirection_PushesEquallyHard(params KeyCode[] keys)
        {
            var behaviour = new GameObject("Client").AddComponent<ClientEntityBehaviour>();
            behaviour.Configure(new FakeNetworkPipe());

            Input.Held.UnionWith(keys);

            Assert.AreEqual(1f, behaviour.Client.InputProvider().magnitude, 0.0001f);
        }
    }
}
