using UnityEngine;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// MonoBehaviour wrapper for ServerEntity. Call <see cref="Configure"/> straight after adding it.
    /// </summary>
    public class ServerEntityBehaviour : MonoBehaviour
    {
        public ServerEntity Server { get; private set; }

        public void Configure(IServerConnection network)
        {
            Server?.Disconnect();
            Server = new ServerEntity(network);
        }

        void Update()
        {
            Server?.Update();
        }

        void OnDestroy()
        {
            Server?.Disconnect();
        }
    }
}
