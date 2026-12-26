using System.Collections;
using NUnit.Framework;
using UnityEngine.TestTools;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>Turning extrapolation on and off while playing.</summary>
    public class ExtrapolationToggleTests
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
        }

        [UnityTest]
        public IEnumerator Interpolation_PlayMode_UI_Toggle_Extrapolation()
        {
            var client = new ClientEntity(_network);

            // Only have the current state
            var s0 = new DeterministicRollback.Core.StatePayload { tick = 2u, position = new Vector2(0f, 0f), velocity = new Vector2(1f, 0f), confirmedInputTick = 0 };
            client.StateBuffer[2] = s0;
            client.DebugSetCurrentTick(2);
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            // Setup InterpolatedEntity on a GameObject
            var go = new GameObject("PlayInterp");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // With extrapolation enabled, Render should move the object forward
            interp.OnExtrapolationToggleChanged(true);
            interp.Render(SimulationMath.FixedDeltaTime);
            float withExtrap = interp.transform.position.x;
            Assert.Greater(withExtrap, 0f, "Position should move when extrapolation is enabled");

            // Now disable via the public method and verify it snaps to the available state (no velocity applied)
            interp.OnExtrapolationToggleChanged(false);
            interp.transform.position = Vector3.zero;
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);
            interp.Render(SimulationMath.FixedDeltaTime);

            Assert.AreEqual(0f, interp.transform.position.x, 0.0001f, "Position should snap to available state when extrapolation is disabled");

            UnityEngine.Object.DestroyImmediate(go);

            yield return null;
        }
    }
}
