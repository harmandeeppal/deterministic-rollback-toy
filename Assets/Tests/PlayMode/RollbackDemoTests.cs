using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using DeterministicRollback.DebugTools;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Tests.PlayMode
{
    /// <summary>Loads the real demo scene and checks that it runs and corrects itself.</summary>
    public class RollbackDemoTests
    {
        [SetUp]
        public void SetUp()
        {
            FakeNetworkPipe.Clear();
        }

        [UnityTest]
        public IEnumerator MainScene_JoinsMovesAndCorrectsAForcedDesync()
        {
            yield return SceneManager.LoadSceneAsync("MainScene", LoadSceneMode.Additive);

            var demo = Object.FindAnyObjectByType<RollbackDemo>();
            Assert.IsNotNull(demo, "MainScene must contain a RollbackDemo");

            yield return new WaitForSeconds(2f);
            ClientEntity client = demo.Client.Client;
            Assert.IsTrue(client.HasJoined);
            Assert.Greater(demo.RenderedCube.position.magnitude, 1f, "Auto-Move should move the rendered cube");

            int rollbacksBefore = client.RollbackCount;
            demo.Server.ForceDesync();
            yield return new WaitForSeconds(2f);

            Assert.Greater(client.RollbackCount, rollbacksBefore);
            Assert.GreaterOrEqual(demo.Graph.History.Peak, 0.9f, "the graph should show the forced 1 unit jump");
            Assert.LessOrEqual(demo.Graph.History.Latest, ClientEntity.RECONCILIATION_TOLERANCE);

            yield return SceneManager.UnloadSceneAsync("MainScene");
        }
    }
}
