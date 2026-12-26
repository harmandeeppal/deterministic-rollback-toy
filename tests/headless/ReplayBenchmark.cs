using System;
using System.Diagnostics;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;
using NUnit.Framework;
using UnityEngine;

namespace DeterministicRollback.HeadlessTests
{
    /// <summary>
    /// Times one correction: roll back, then replay the given number of ticks. Run on demand:
    /// dotnet test tests/headless -c Release --filter "FullyQualifiedName~ReplayBenchmark" --logger "console;verbosity=detailed"
    /// </summary>
    [Explicit("Timing depends on the machine")]
    public class ReplayBenchmark
    {
        private FakeNetworkPipe _network;

        [SetUp]
        public void SetUp()
        {
            _network = new FakeNetworkPipe();
        }

        // Long enough for .NET to finish optimising the code; shorter warm-ups time a mix of slow and fast versions.
        private const double WarmUpSeconds = 1.5;
        private const int Samples = 5000;

        [TestCase(10u)]
        [TestCase(60u)]
        [TestCase(ClientEntity.MaxResimulationTicks)]
        public void ReplayTicks(uint ticks)
        {
            var client = new ClientEntity(_network) { UseAutoMove = true };
            for (int i = 0; i < 400; i++) client.UpdateWithDelta(SimulationMath.FixedDeltaTime);
            uint serverTick = client.CurrentTick - ticks;

            var warmUp = Stopwatch.StartNew();
            while (warmUp.Elapsed.TotalSeconds < WarmUpSeconds) TimeOneReplay(client, serverTick);

            var microseconds = new double[Samples];
            for (int i = 0; i < Samples; i++) microseconds[i] = TimeOneReplay(client, serverTick);

            Assert.AreEqual(400u, client.CurrentTick, "a hard snap would mean nothing was replayed");
            Array.Sort(microseconds);
            TestContext.Out.WriteLine(
                $"{ticks} ticks: P50 {microseconds[Samples / 2]:F1} us, P95 {microseconds[Samples * 95 / 100]:F1} us, "
                + $"max {microseconds[Samples - 1]:F1} us, n={Samples}");
        }

        private static double TimeOneReplay(ClientEntity client, uint serverTick)
        {
            StatePayload state = client.GetState(serverTick);
            // Always wrong, so every call replays. Alternates direction so positions stay small.
            state.position.x = state.position.x > 0f ? -100f : 100f;

            long start = Stopwatch.GetTimestamp();
            client.DebugInjectServerState(state);
            return (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        }
    }
}
