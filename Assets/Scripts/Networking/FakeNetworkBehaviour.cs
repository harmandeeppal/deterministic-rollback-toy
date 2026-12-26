using UnityEngine;

namespace DeterministicRollback.Networking
{
    /// <summary>Owns one simulated network and delivers its packets every frame, before anything simulates.</summary>
    [DefaultExecutionOrder(-100)]
    public class FakeNetworkBehaviour : MonoBehaviour
    {
        public FakeNetworkPipe Network { get; } = new FakeNetworkPipe();

        void Update()
        {
            Network.ProcessPackets();
        }
    }
}
