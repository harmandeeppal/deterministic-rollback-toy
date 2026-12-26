using UnityEngine;
using DeterministicRollback.Core;

namespace DeterministicRollback.Entities
{
    /// <summary>
    /// Render interpolation MonoBehaviour (Blue Cube).
    /// Interpolates between two completed states using the client's accumulator timer.
    /// Designed to be zero-GC in LateUpdate (no allocations).
    /// </summary>
    public class InterpolatedEntity : MonoBehaviour
    {
        [Tooltip("Reference to the ClientEntityBehaviour that owns the simulation client.")]
        public ClientEntityBehaviour clientBehaviour;

        // Allows tests to inject a ClientEntity directly (non-serialized)
        private ClientEntity _testClient;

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

        // Made public for deterministic unit testing (call directly from tests)
        public void LateUpdate()
        {
            var client = Client;
            if (client == null) return;

            if (client.CurrentTick <= 1)
            {
                // Need at least two completed ticks to interpolate
                return;
            }

            uint renderTick = client.CurrentTick - 1; // last fully completed tick

            // Buffer guard: require both ticks to exist
            if (!client.StateBuffer.Contains(renderTick) || !client.StateBuffer.Contains(renderTick - 1))
            {
                PlaceWithoutHistory(client, renderTick);

                if (!_loggedBufferMiss)
                {
                    Debug.LogWarning($"Interpolation buffer miss at tick {renderTick}. Using extrapolation fallback.");
                    _loggedBufferMiss = true;
                }
                return;
            }

            var prev = client.StateBuffer[renderTick - 1];
            var curr = client.StateBuffer[renderTick];

            float alpha = Mathf.Clamp01(client.Timer / SimulationMath.FixedDeltaTime);

            Vector2 renderPos = Vector2.Lerp(prev.position, curr.position, alpha);
            MoveTo(renderPos);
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
            transform.position = new Vector3(position.x, 0f, position.y);
        }
    }
}
