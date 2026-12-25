using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Behaviours
{
    /// <summary>
    /// MonoBehaviour wrapper for ClientEntity. Joins the server on start and supplies WASD or Auto-Move input.
    /// Latency and packet loss are set on FakeNetworkPipe, for both directions at once.
    /// </summary>
    public class ClientEntityBehaviour : MonoBehaviour
    {
        [Tooltip("Move in a deterministic circle instead of reading WASD.")]
        public bool autoMove = false;
        private ClientEntity _client;

        /// <summary>
        /// Expose the underlying ClientEntity instance for other components and tests.
        /// </summary>
        public ClientEntity Client => _client;

        /// <summary>
        /// Create the client and join the server.
        /// </summary>
        void Start()
        {
            _client = new ClientEntity();
            _client.InputProvider = ReadInput;

            // Touching Instance creates the pipe object, whose Update delivers packets.
            _ = FakeNetworkPipe.Instance;
            _client.Connect();
        }

        /// <summary>
        /// Forward Unity Update() to the testable ClientEntity core.
        /// </summary>
        void Update()
        {
            _client.UseAutoMove = autoMove;
            _client.Update();
        }

        void OnDestroy()
        {
            _client?.Disconnect();
        }

        private Vector2 ReadInput()
        {
            Vector2 v = Vector2.zero;
            if (UnityEngine.Input.GetKey(KeyCode.W)) v.y += 1f;
            if (UnityEngine.Input.GetKey(KeyCode.S)) v.y -= 1f;
            if (UnityEngine.Input.GetKey(KeyCode.A)) v.x -= 1f;
            if (UnityEngine.Input.GetKey(KeyCode.D)) v.x += 1f;
            return v;
        }
    }
}
