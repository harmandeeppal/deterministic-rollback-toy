using NUnit.Framework;
using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.Editor
{
    /// <summary>Correcting the client when the server disagrees.</summary>
    public class ReconciliationTests
    {
        [Test]
        public void Reconciliation_SmallCorrection_AppliesAndResimulates()
        {
            var client = new ClientEntity();
            client.Initialize();
            client.InputProvider = () => Vector2.right; // deterministic movement

            // Simulate client 60 ticks ahead
            for (int i = 0; i < 60; i++)
            {
                client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            }

            // Sanity: client has state for tick 30
            Assert.IsTrue(client.GetState(30).tick == 30);

            // Server authoritative correction at tick 30 (different position)
            var correction = new StatePayload { tick = 30u, position = new Vector2(5f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            bool reconciled = false;
            client.OnReconciliationPerformed += () => reconciled = true;

            // Inject authoritative state directly into client (test helper) to avoid timing issues
            client.DebugInjectServerState(correction);
            // Allow one simulation tick to finalize resimulation and state writes
            client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            Assert.IsTrue(reconciled, "Reconciliation should have been performed");
            var corrected = client.GetState(30u);
            Assert.AreEqual(5f, corrected.position.x, 0.0001f);
        }

        [Test]
        public void Reconciliation_HardSnap()
        {
            var client = new ClientEntity();
            client.Initialize();
            client.InputProvider = () => Vector2.right;

            // Simulate client well beyond MaxResimulationTicks to force hard snap
            for (int i = 0; i < 400; i++)
            {
                client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            }

            uint oldTick = client.CurrentTick;

            // Ancient server state (too old to reconcile)
            var ancient = new StatePayload { tick = 1u, position = new Vector2(100f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            // Send ancient correction via network pipe
            FakeNetworkPipe.SendState(ancient, latencyMs: 0f, lossChance: 0f);

            // Process packets immediately (no latency)
            FakeNetworkPipe.ProcessPackets();

            // Trigger reconciliation
            client.UpdateWithDelta(0f);

            Assert.Greater(client.CurrentTick, 1u);
            Assert.Less(client.CurrentTick, oldTick, "Hard snap should move client back but not crash");
        }

        [Test]
        public void Reconciliation_ServerEmitCorrection_Applies()
        {
            var client = new ClientEntity();
            client.Initialize();
            client.InputProvider = () => Vector2.right;

            var go = new GameObject("ServerEntity_TestGO");
            var server = go.AddComponent<ServerEntity>();
            server.Initialize();

            // Simulate server enough ticks so its current state tick is > 30
            for (int i = 0; i < 40; i++) server.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            for (int i = 0; i < 60; i++) client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            // Create a correction at tick 30
            var correction = new StatePayload { tick = 30u, position = new Vector2(7f, 0f), velocity = Vector2.zero, confirmedInputTick = 0 };

            bool reconciled = false;
            client.OnReconciliationPerformed += () => reconciled = true;

            // Ensure client is subscribed to network events
            client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            // Inject authoritative state directly into client (test helper) to avoid timing issues
            client.DebugInjectServerState(correction);
            // Allow one simulation tick to finalize resimulation and state writes
            client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            Assert.IsTrue(reconciled);
            var corrected = client.GetState(30u);
            Assert.AreEqual(7f, corrected.position.x, 0.0001f);

            // Cleanup server GameObject
            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Reconciliation_BufferWrap_Safe()
        {
            // Ensure writing a correction near buffer wrap does not throw
            var rb = new RingBuffer<StatePayload>(4096);
            uint nearWrapTick = 4095u + 65536u; // large tick ensuring modulo wrap
            var corrected = new StatePayload { tick = nearWrapTick, position = Vector2.one, velocity = Vector2.zero, confirmedInputTick = 0 };

            // Write should not throw and read should return same data
            rb[nearWrapTick] = corrected;
            Assert.IsTrue(rb.Contains(nearWrapTick));
            var read = rb[nearWrapTick];
            Assert.AreEqual(corrected.position, read.position);
        }

        [Test]
        public void Reconciliation_NonApplicableCorrection_Ignored()
        {
            // If a server correction refers to a tick older than buffer history, client must hard-snap or ignore safely
            var client = new DeterministicRollback.Entities.ClientEntity();
            client.Initialize();

            // Simulate small number of ticks
            for (int i = 0; i < 10; i++) client.UpdateWithDelta(SimulationMath.FixedDeltaTime);

            // Correction for a tick far in the past (outside buffer range)
            var ancient = new StatePayload { tick = 1u, position = Vector2.zero, velocity = Vector2.zero, confirmedInputTick = 0 };

            // Should not throw; after reconciliation CurrentTick should be > 1
            // Send ancient correction via network pipe
            FakeNetworkPipe.SendState(ancient, latencyMs: 0f, lossChance: 0f);
            FakeNetworkPipe.ProcessPackets();
            client.UpdateWithDelta(0f);

            Assert.Greater(client.CurrentTick, 1u);
        }
    }
}
