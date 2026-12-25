using UnityEngine;
using DeterministicRollback.Behaviours;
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
        [SerializeField] private ClientEntityBehaviour _client;
        [SerializeField] private ServerEntity _serverEntity;

        // UI state
        private float _latencyMs = 50f;
        private float _packetLoss = 0f; // 0.0 to 0.5 (0-50%)

        private GUIStyle _labelStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _toggleStyle;
        private bool _stylesInitialized = false;

        /// <summary>Set the references from code, for scenes built at runtime.</summary>
        public void Configure(ClientEntityBehaviour client, ServerEntity server)
        {
            _client = client;
            _serverEntity = server;
        }

        // Runs before any Start, so the client joins with the latency shown on the slider.
        void Awake()
        {
            ApplyNetworkConditions();
        }

        private void ApplyNetworkConditions()
        {
            FakeNetworkPipe.Instance.LatencyMs = _latencyMs;
            FakeNetworkPipe.Instance.PacketLossChance = _packetLoss;
        }

        void OnGUI()
        {
            InitializeStyles();

            GUILayout.BeginArea(new Rect(10, 10, 360, 440));
            GUILayout.Label("=== SIMULATION CONTROLS ===", _labelStyle);

            // One-Way Latency Slider
            GUILayout.Space(10);
            GUILayout.Label($"One-Way Latency: {_latencyMs:F0} ms", _labelStyle);
            _latencyMs = GUILayout.HorizontalSlider(_latencyMs, 0f, 1000f);

            // Packet Loss Slider (0-50%)
            GUILayout.Space(10);
            GUILayout.Label($"Packet Loss: {(_packetLoss * 100f):F1}%", _labelStyle);
            _packetLoss = GUILayout.HorizontalSlider(_packetLoss, 0f, 0.5f);

            ApplyNetworkConditions();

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
            if (_client != null)
            {
                _client.autoMove = GUILayout.Toggle(_client.autoMove, " Auto-Move (off: use WASD)", _toggleStyle);
            }
            else
            {
                GUILayout.Label("Auto-Move unavailable: assign the client in the inspector", _labelStyle);
            }

            // Status Display
            GUILayout.Space(20);
            GUILayout.Label("=== STATUS ===", _labelStyle);

            if (_serverEntity != null)
            {
                GUILayout.Label($"Server Tick: {_serverEntity.ServerTick}", _labelStyle);
            }

            if (_client != null && _client.Client != null)
            {
                GUILayout.Label($"Client Tick: {_client.Client.CurrentTick}", _labelStyle);
                GUILayout.Label($"Rollbacks: {_client.Client.RollbackCount} (last replayed {_client.Client.LastRollbackTicks} ticks)", _labelStyle);
            }

            GUILayout.Space(10);
            GUILayout.Label("Red: server   Green: predicted   Blue: rendered", _labelStyle);

            GUILayout.EndArea();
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

            // Built on the toggle skin: a label style draws no checkbox.
            _toggleStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 14 };
            _toggleStyle.normal.textColor = _toggleStyle.onNormal.textColor = Color.white;
            _toggleStyle.hover.textColor = _toggleStyle.onHover.textColor = Color.white;

            _stylesInitialized = true;
        }
    }
}
