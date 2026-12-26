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
            client.DebugSetCurrentTick(1);

            // Set timer to half tick
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("Interp");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.Render(SimulationMath.FixedDeltaTime);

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
            client.DebugSetCurrentTick(1);

            var go = new GameObject("InterpAlpha");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // alpha = 0
            client.DebugSetTimer(0f);
            interp.Render(SimulationMath.FixedDeltaTime);
            Assert.AreEqual(0f, interp.transform.position.x, 0.001f);

            // alpha = 1
            client.DebugSetTimer(SimulationMath.FixedDeltaTime);
            interp.Render(SimulationMath.FixedDeltaTime);
            Assert.AreEqual(10f, interp.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_BufferMissFallback()
        {
            var client = new ClientEntity(_network);

            // Only the state before the current tick
            var s0 = new StatePayload { tick = 0u, position = new Vector2(2f, 0f), velocity = new Vector2(1f, 0f), confirmedInputTick = 0 };
            client.StateBuffer[0] = s0;
            client.DebugSetCurrentTick(1);

            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpMiss");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Expect the one-time warning about buffer miss
            LogAssert.Expect(UnityEngine.LogType.Warning, "Interpolation buffer miss at tick 1. Using extrapolation fallback.");
            interp.Render(SimulationMath.FixedDeltaTime);

            // Fallback computes s0.position + s0.velocity * (timer + FixedDeltaTime)
            float expectedX = 2f + 1f * (SimulationMath.FixedDeltaTime * 1.5f);
            Assert.AreEqual(expectedX, interp.transform.position.x, 0.0001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Interpolation_EarlyReturn()
        {
            var client = new ClientEntity(_network);

            client.DebugSetCurrentTick(0); // not enough history

            var go = new GameObject("InterpEarly");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.transform.position = new Vector3(7f, 0f, 0f);
            interp.Render(SimulationMath.FixedDeltaTime);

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

            client.DebugSetCurrentTick(b);
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpWrap");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            interp.Render(SimulationMath.FixedDeltaTime);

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
            client.DebugSetCurrentTick(2);

            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpExtrap");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Default: extrapolation allowed
            interp.allowExtrapolation = true;
            interp.Render(SimulationMath.FixedDeltaTime);
            float movedX = interp.transform.position.x;
            Assert.Greater(movedX, 0f);

            // Disable extrapolation: should snap to available state's position
            interp.transform.position = Vector3.zero;
            interp.allowExtrapolation = false;
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);
            interp.Render(SimulationMath.FixedDeltaTime);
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

            interp.Render(SimulationMath.FixedDeltaTime);

            // Expect immediate authoritative position
            Assert.AreEqual(99f, interp.transform.position.x, 0.0001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Rollback_GlidesToTheCorrectedPosition()
        {
            ClientEntity client = StationaryClient(ticks: 60);
            InterpolatedEntity view = ViewOf(client);

            client.DebugInjectServerState(new StatePayload { tick = 30, position = Vector2.right });

            Assert.AreEqual(1f, client.GetState(60).position.x, "the simulation is corrected at once");
            float previous = 0f;
            for (int frame = 0; frame < 30; frame++)
            {
                view.Render(SimulationMath.FixedDeltaTime);
                float x = view.transform.position.x;
                Assert.GreaterOrEqual(x, previous, "must not overshoot or turn back");
                Assert.Less(x - previous, 0.25f, $"jumped in frame {frame}");
                previous = x;
            }
            Assert.AreEqual(1f, previous, 0.001f);

            UnityEngine.Object.DestroyImmediate(view.gameObject);
        }

        [Test]
        public void HardSnapAndRejoin_StartFromWhereTheyWereDrawn()
        {
            ClientEntity client = StationaryClient(ticks: 400);
            InterpolatedEntity view = ViewOf(client);

            client.DebugInjectServerState(new StatePayload { tick = 10, position = new Vector2(5f, 0f) });
            view.Render(0f);
            Assert.AreEqual(0f, view.transform.position.x, 0.001f, "hard snap");

            var state = new StatePayload { tick = 500, position = new Vector2(9f, 0f) };
            client.HandleWelcomePacket(new WelcomePacket { startTick = 500, startState = state }, roundTripMs: 100f);
            view.Render(0f);
            Assert.AreEqual(0f, view.transform.position.x, 0.001f, "rejoin");

            view.Render(1f);
            Assert.AreEqual(9f, view.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(view.gameObject);
        }

        [Test]
        public void Smoothing_IsTheSameAtAnyFrameRate()
        {
            ClientEntity client = StationaryClient(ticks: 60);
            InterpolatedEntity slow = ViewOf(client);
            InterpolatedEntity fast = ViewOf(client);
            client.DebugInjectServerState(new StatePayload { tick = 30, position = Vector2.right });
            slow.Render(0f);
            fast.Render(0f);

            slow.Render(0.1f);
            for (int i = 0; i < 10; i++) fast.Render(0.01f);

            Assert.Greater(slow.transform.position.x, 0.1f);
            Assert.AreEqual(slow.transform.position.x, fast.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(slow.gameObject);
            UnityEngine.Object.DestroyImmediate(fast.gameObject);
        }

        private ClientEntity StationaryClient(int ticks)
        {
            var client = new ClientEntity(_network);
            for (int i = 0; i < ticks; i++) client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            return client;
        }

        /// <summary>A view that has already drawn the client once.</summary>
        private static InterpolatedEntity ViewOf(ClientEntity client)
        {
            var view = new GameObject("view").AddComponent<InterpolatedEntity>();
            view.DebugSetClient(client);
            view.Render(0f);
            return view;
        }

#if UNITY_EDITOR // Needs Unity's allocation recorder; tests/headless has its own version.
        [Test]
        public void Interpolation_ZeroGCRender()
        {
            var client = new ClientEntity(_network);

            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(1);
            client.DebugSetTimer(SimulationMath.FixedDeltaTime * 0.5f);

            var go = new GameObject("InterpGC");
            var interp = go.AddComponent<InterpolatedEntity>();
            interp.DebugSetClient(client);

            // Warm up
            for (int warm = 0; warm < 10; warm++) interp.Render(SimulationMath.FixedDeltaTime);

            // The editor sometimes adds one allocation of its own to a measurement, so take the cleanest of three.
            // Code that allocates every frame fails all three.
            int fewest = int.MaxValue;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                fewest = Math.Min(fewest, CountAllocations(() =>
                {
                    for (int i = 0; i < 1000; i++) interp.Render(SimulationMath.FixedDeltaTime);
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
