using UnityEngine;
using DeterministicRollback.Core;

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

        // One-time warning flag for buffer misses
        private bool _loggedBufferMiss;

        /// <summary>
        /// If false, interpolation fallback will NOT apply velocity-based extrapolation on buffer misses.
        /// Default true to preserve existing behaviour; tests may toggle this for negative-case verification.
        /// </summary>
        public bool allowExtrapolation = true;

        /// <summary>
        /// For tests: inject a ClientEntity directly.
        /// </summary>
        public void DebugSetClient(ClientEntity client)
        {
            _testClient = client;
        }

        /// <summary>
        /// Called by UI Toggle or tests to change the extrapolation behaviour.
        /// </summary>
        /// <param name="enabled">True to allow velocity-based extrapolation on buffer misses.</param>
        public void OnExtrapolationToggleChanged(bool enabled)
        {
            allowExtrapolation = enabled;
        }

        private ClientEntity Client => _testClient ?? clientBehaviour?.Client;

        void LateUpdate()
        {
            Render(Time.deltaTime);
        }

        /// <summary>
        /// Place this object for the current frame. Hot path: must not allocate.
        /// </summary>
        /// <param name="deltaTime">Seconds since the last frame, for smoothing corrections.</param>
        public void Render(float deltaTime)
        {
            var client = Client;
            if (client == null || client.CurrentTick == 0) return; // needs two states to draw between

            SmoothCorrections(client, deltaTime);

            if (client.TryGetInterpolatedPosition(out Vector2 position))
            {
                MoveTo(position);
                return;
            }

            PlaceWithoutHistory(client, client.CurrentTick);
            if (!_loggedBufferMiss)
            {
                Debug.LogWarning($"Interpolation buffer miss at tick {client.CurrentTick}. Using extrapolation fallback.");
                _loggedBufferMiss = true;
            }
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

        /// <summary>
        /// Use whichever of the two states exists, carried forward by its velocity if extrapolation is allowed.
        /// </summary>
        private void PlaceWithoutHistory(ClientEntity client, uint renderTick)
        {
            uint tick = client.StateBuffer.Contains(renderTick) ? renderTick : renderTick - 1;
            if (!client.StateBuffer.Contains(tick)) return;

            StatePayload state = client.StateBuffer[tick];
            float age = client.Timer + (renderTick - tick) * SimulationMath.FixedDeltaTime;
            MoveTo(allowExtrapolation ? state.position + state.velocity * age : state.position);
        }

        private void MoveTo(Vector2 position)
        {
            position += _offset;
            transform.position = new Vector3(position.x, 0f, position.y);
        }
    }
}
