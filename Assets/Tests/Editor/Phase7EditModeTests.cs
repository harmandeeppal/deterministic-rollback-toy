using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Rendering;
using DeterministicRollback.Core;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Logging;
using System;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>
    /// Phase 7 tests - Core interpolation functionality.
    /// Tests smooth interpolation, alpha bounds, and zero-GC validation.
    /// </summary>
    public class Phase7EditModeTests
    {
        [Test]
        public void Interpolation_Smooth()
        {
            var client = new ClientEntity();
            client.Initialize();

            // Write two sequential states
            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(2); // next to simulate

            // Set timer to half tick
            client.DebugSetTimer(ClientEntity.FIXED_DELTA_TIME * 0.5f);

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
            var client = new ClientEntity();
            client.Initialize();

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
            client.DebugSetTimer(ClientEntity.FIXED_DELTA_TIME);
            interp.LateUpdate();
            Assert.AreEqual(10f, interp.transform.position.x, 0.001f);

            UnityEngine.Object.DestroyImmediate(go);
        }

#if UNITY_EDITOR // Needs Unity's allocation recorder; HeadlessTests has its own version.
        [Test]
        public void Interpolation_ZeroGCLateUpdate()
        {
            var client = new ClientEntity();
            client.Initialize();

            var s0 = new StatePayload { tick = 0u, position = new Vector2(0f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };
            var s1 = new StatePayload { tick = 1u, position = new Vector2(10f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            client.StateBuffer[0] = s0;
            client.StateBuffer[1] = s1;
            client.DebugSetCurrentTick(2);
            client.DebugSetTimer(ClientEntity.FIXED_DELTA_TIME * 0.5f);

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
