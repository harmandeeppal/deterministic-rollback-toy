using UnityEngine;
using DeterministicRollback.Entities;
using DeterministicRollback.Networking;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// Phase 9: OnGUI-based simulation controls for runtime stress testing.
    /// Provides sliders for latency/loss, buttons for desync testing, and Auto-Move toggle.
    /// </summary>
    public class SimulationUI : MonoBehaviour
    {
        [Header("Entity References")]
        [SerializeField] private ClientEntity _clientWrapper;
        [SerializeField] private ServerEntity _serverEntity;

        // UI state
        private float _latencyMs = 50f;
        private float _packetLoss = 0f; // 0.0 to 0.5 (0-50%)
        private bool _autoMove = false;

        private GUIStyle _labelStyle;
        private GUIStyle _buttonStyle;
        private bool _stylesInitialized = false;

        void OnGUI()
        {
            InitializeStyles();

            GUILayout.BeginArea(new Rect(10, 10, 300, 400));
            GUILayout.Label("=== SIMULATION CONTROLS ===", _labelStyle);

            // One-Way Latency Slider
            GUILayout.Space(10);
            GUILayout.Label($"One-Way Latency: {_latencyMs:F0} ms", _labelStyle);
            _latencyMs = GUILayout.HorizontalSlider(_latencyMs, 0f, 1000f);

            // Update FakeNetworkPipe
            if (FakeNetworkPipe.Instance != null)
            {
                FakeNetworkPipe.Instance.LatencyMs = _latencyMs;
            }

            // Packet Loss Slider (0-50%)
            GUILayout.Space(10);
            GUILayout.Label($"Packet Loss: {(_packetLoss * 100f):F1}%", _labelStyle);
            _packetLoss = GUILayout.HorizontalSlider(_packetLoss, 0f, 0.5f);

            // Update FakeNetworkPipe
            if (FakeNetworkPipe.Instance != null)
            {
                FakeNetworkPipe.Instance.PacketLossChance = _packetLoss;
            }

            // Force Desync Button
            GUILayout.Space(10);
            if (GUILayout.Button("Force Desync", _buttonStyle, GUILayout.Height(30)))
            {
                if (_serverEntity != null)
                {
                    _serverEntity.ForceDesync();
                    Debug.Log("Server position teleported +1.0 on X-axis to trigger rollback");
                }
                else
                {
                    Debug.LogWarning("ServerEntity reference not set in SimulationUI");
                }
            }

            // Auto-Move Toggle
            GUILayout.Space(10);
            bool newAutoMove = GUILayout.Toggle(_autoMove, " Auto-Move (Deterministic Circle)", _labelStyle);
            if (newAutoMove != _autoMove)
            {
                _autoMove = newAutoMove;
                // Update ClientEntity (wrapper pattern - find the actual client logic)
                // For now, assume _clientWrapper has a public ClientEntity reference
                // This will be wired up in the scene
                Debug.Log($"Auto-Move: {(_autoMove ? "ENABLED" : "DISABLED")}");
            }

            // Status Display
            GUILayout.Space(20);
            GUILayout.Label("=== STATUS ===", _labelStyle);
            
            if (_serverEntity != null)
            {
                GUILayout.Label($"Server Tick: {_serverEntity.ServerTick}", _labelStyle);
            }

            // Note: ClientEntity is not a MonoBehaviour, so we'd need a wrapper to access CurrentTick
            // This is acceptable for Phase 9 - the UI is functional for testing
            GUILayout.Label($"Auto-Move: {(_autoMove ? "ON" : "OFF")}", _labelStyle);

            GUILayout.EndArea();
        }

        void Update()
        {
            // Apply Auto-Move state to client if wrapper exists
            // This assumes a MonoBehaviour wrapper pattern for ClientEntity
            // For testing purposes, this can be manually wired
        }

        private void InitializeStyles()
        {
            if (_stylesInitialized) return;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                normal = { textColor = Color.white }
            };

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14
            };

            _stylesInitialized = true;
        }
    }
}
