using System;
using NUnit.Framework;
using UnityEngine.TestTools.Logging;
using UnityEngine.TestTools;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Smooth rendering between ticks, and what happens when history is missing.</summary>
    public class InterpolatedEntityTests
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
        }

        [Test]
        public void Interpolation_Smooth()
        {
            var client = new ClientEntity(_network);

            // Write two sequential states
            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(2); // next to simulate

            // Set timer to half tick
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("Interp");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.LateUpdate();

            Assert.AreEqual(5f, interp.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_AlphaBounds()
        {
            var client = new ClientEntity(_network);

            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(2);

            var go = new GameObject("InterpAlpha");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // alpha = 0
            client.DebugSetTimer(0f);
            interp.LateUpdate();
            Assert.AreEqual(0f, interp.transform.position.x, 0.001f);

            // alpha = 1
            client.DebugSetTimer(SimulationMath.FixedDeltaTime);
            interp.LateUpdate();
            Assert.AreEqual(10f, interp.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_BufferMissFallback()
        {
            var client = new ClientEntity(_network);

            // Only have renderTick-1 state
            var s0 = new StatePayload { tick = 0u, position = new Vector2(2f, 0f), velocity = new Vector2(1f, 0f), confirmedInputTick = 0 };
            client.StateBuffer[0] = s0;
            client.DebugSetCurrentTick(2); // renderTick = 1

            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpMiss");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Expect the one-time warning about buffer miss
            LogAssert.Expect(UnityEngine.LogType.Warning, "Interpolation buffer miss at tick 1. Using extrapolation fallback.");
            interp.LateUpdate();

            // Fallback computes s0.position + s0.velocity * (timer + FixedDeltaTime)
            float expectedX = 2f + 1f * (SimulationMath.FixedDeltaTime * 1.5f);
            Assert.AreEqual(expectedX, interp.transform.position.x, 0.0001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_EarlyReturn()
        {
            var client = new ClientEntity(_network);

            client.DebugSetCurrentTick(1); // not enough history

            var go = new GameObject("InterpEarly");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.transform.position = new Vector3(7f, 0f, 0f);
            interp.LateUpdate();

            Assert.AreEqual(7f, interp.transform.position.x, "must stay put until there are two states");

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_WraparoundBufferIndices()
        {
            var client = new ClientEntity(_network);

            uint a = ClientEntity.BufferSize - 1u;
            uint b = a + 1u; // wraps to buffer boundary

            var s0 = new StatePayload { tick = a, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = b, position = new Vector2(20f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[a] = s0;
            client.StateBuffer[b] = s1;

            client.DebugSetCurrentTick(b + 1u);
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpWrap");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.LateUpdate();

            // Expect midpoint (10)
            Assert.AreEqual(10f, interp.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_ExtrapolationToggle()
        {
            var client = new ClientEntity(_network);

            var s0 = new StatePayload { tick = 2u, position = new Vector2(0f, 0f), velocity = new Vector2(1f, 0f), confirmedInputTick = 0 };
            client.StateBuffer[2] = s0;
            client.DebugSetCurrentTick(3); // renderTick = 2

            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpExtrap");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Default: extrapolation allowed
            interp.allowExtrapolation = true;
            interp.LateUpdate();
            float movedX = interp.transform.position.x;
            Assert.Greater(movedX, 0f);

            // Disable extrapolation: should snap to available state's position
            interp.transform.position = Vector3.zero;
            interp.allowExtrapolation = false;
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);
            interp.LateUpdate();
            Assert.AreEqual(0f, interp.transform.position.x, 0.0001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_HardSnapImmediate()
        {
            var client = new ClientEntity(_network);

            // Simulate some progressed tick
            client.DebugSetCurrentTick(10);

            // Create authoritative server state for an older tick with a distinct position
            var serverState = new StatePayload { tick = 2u, position = new Vector2(99f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            // Inject - will trigger missing-history hard-snap and set CurrentTick = serverState.tick + 1
            client.DebugInjectServerState(serverState);

            Assert.AreEqual(3u, client.CurrentTick);

            client.DebugSetTimer(0f);

            var go = new GameObject("InterpSnap");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.LateUpdate();

            // Expect immediate authoritative position
            Assert.AreEqual(99f, interp.transform.position.x, 0.0001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

#if UNITY_EDITOR // Needs Unity's allocation recorder; tests/headless has its own version.
        [Test]
        public void Interpolation_ZeroGCLateUpdate()
        {
            var client = new ClientEntity(_network);

            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(2);
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpGC");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Warm up
            for (int warm = 0; warm < 10; warm++) interp.LateUpdate();

            // The editor sometimes adds one allocation of its own to a measurement, so take the cleanest of three.
            // Code that allocates every frame fails all three.
            int fewest = int.MaxValue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                fewest = Math.Min(fewest, CountAllocations(() =>
                {
                    for (int i = 0; i < 1000; i++) interp.LateUpdate();
                }));
            }
            Assert.AreEqual(0, fewest, "allocations in 1000 updates");

            UnityEngine.Object.DestroyImmediate(go);
        }

        private static int CountAllocations(Action action)
        {
            var recorder = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
            recorder.enabled = false; // discards anything recorded so far
            recorder.FilterToCurrentThread();
            recorder.enabled = true;
            action();
            recorder.enabled = false;
            recorder.CollectFromAllThreads();
            return recorder.sampleBlockCount;
        }
#endif
    }
}
