using UnityEngine;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Render interpolation MonoBehaviour (Blue Cube).
    /// Draws between the client's last two ticks, and glides through corrections instead of jumping.
    /// Only the drawing is smoothed: the simulation is always corrected at once.
    /// </summary>
    public class InterpolatedEntity : MonoBehaviour
    {
        /// <summary>How fast a correction is absorbed: 95% within 0.2 seconds.</summary>
        private const float CorrectionSpeed = 15f;

        [Tooltip("Reference to the ClientEntityBehaviour that owns the simulation client.")]
        public ClientEntityBehaviour clientBehaviour;

        // Allows tests to inject a ClientEntity directly (non-serialized)
        private ClientEntity _testClient;

        private bool _hasRendered;
        private Vector2 _seenCorrection;
        private Vector2 _offset; // where we draw, relative to the corrected position

        /// <summary>
        /// For tests: inject a ClientEntity directly.
        /// </summary>
        public void DebugSetClient(ClientEntity client)
        {
            _testClient = client;
        }

        private ClientEntity Client => _testClient ?? clientBehaviour?.Client;

        void LateUpdate()
        {
            Render(Time.deltaTime);
        }

        /// <summary>
        /// Place this object for the current frame, or leave it alone until there are two states to draw between.
        /// Hot path: must not allocate.
        /// </summary>
        /// <param name="deltaTime">Seconds since the last frame, for smoothing corrections.</param>
        public void Render(float deltaTime)
        {
            ClientEntity client = Client;
            if (client == null || !client.TryGetInterpolatedPosition(out Vector2 position)) return;

            SmoothCorrections(client, deltaTime);
            position += _offset;
            transform.position = new Vector3(position.x, 0f, position.y);
        }

        /// <summary>
        /// Start each correction from where this object already was, then close the gap at the same speed at any
        /// frame rate.
        /// </summary>
        private void SmoothCorrections(ClientEntity client, float deltaTime)
        {
            if (!_hasRendered)
            {
                // Nothing has been shown yet, so there is no jump to hide.
                _hasRendered = true;
                _seenCorrection = client.TotalCorrection;
            }

            _offset *= Mathf.Exp(-CorrectionSpeed * deltaTime);
            _offset -= client.TotalCorrection - _seenCorrection;
            _seenCorrection = client.TotalCorrection;
        }
    }
}
