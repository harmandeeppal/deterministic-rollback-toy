using UnityEngine;
using DeterministicRollback.Networking;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// MonoBehaviour wrapper for ClientEntity. Joins the server on start and supplies WASD or Auto-Move input.
    /// Call <see cref="Configure"/> straight after adding it.
    /// </summary>
    public class ClientEntityBehaviour : MonoBehaviour
    {
        [Tooltip("Move in a deterministic circle instead of reading WASD.")]
        public bool autoMove;

        /// <summary>
        /// Expose the underlying ClientEntity instance for other components and tests.
        /// </summary>
        public ClientEntity Client { get; private set; }

        public void Configure(IClientConnection network)
        {
            Client?.Disconnect();
            Client = new ClientEntity(network) { InputProvider = ReadInput };
        }

        // Joins here and not in Configure, so that everything created in the same frame is ready first.
        void Start()
        {
            Client?.Connect();
        }

        void Update()
        {
            if (Client == null) return;
            Client.UseAutoMove = autoMove;
            Client.Update();
        }

        void OnDestroy()
        {
            Client?.Disconnect();
        }

        private Vector2 ReadInput()
        {
            Vector2 v = Vector2.zero;
            if (UnityEngine.Input.GetKey(KeyCode.W)) v.y += 1f;
            if (UnityEngine.Input.GetKey(KeyCode.S)) v.y -= 1f;
            if (UnityEngine.Input.GetKey(KeyCode.A)) v.x -= 1f;
            if (UnityEngine.Input.GetKey(KeyCode.D)) v.x += 1f;
            return Vector2.ClampMagnitude(v, 1f); // so diagonals are not faster
        }
    }
}
