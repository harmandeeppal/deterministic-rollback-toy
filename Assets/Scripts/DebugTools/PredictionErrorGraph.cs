using UnityEngine;
using DeterministicRollback.Behaviours;
using DeterministicRollback.Entities;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// Live bar graph of prediction error along the bottom of the screen, newest sample on the right.
    /// </summary>
    public class PredictionErrorGraph : MonoBehaviour
    {
        private const int SampleCount = 300; // 5 seconds at 60Hz
        private const float Margin = 10f;
        private const float Height = 120f;
        private const float HeaderHeight = 24f;
        private const float MinimumScale = 0.1f; // stops harmless rounding error filling the graph

        [SerializeField] private ClientEntityBehaviour _client;
        [SerializeField] private ServerEntity _server;

        public PredictionErrorHistory History { get; } = new PredictionErrorHistory(SampleCount);

        public void Configure(ClientEntityBehaviour client, ServerEntity server)
        {
            _client = client;
            _server = server;
        }

        void LateUpdate()
        {
            if (_client == null || _client.Client == null || _server == null) return;
            History.Sample(_client.Client, _server.CurrentState);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;

            float peak = History.Peak;
            float scale = Mathf.Max(peak, MinimumScale);
            var panel = new Rect(Margin, Screen.height - Height - Margin, Screen.width - 2f * Margin, Height);

            Fill(panel, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(new Rect(panel.x + 8f, panel.y + 2f, panel.width, HeaderHeight),
                $"Prediction error, last 5 s    now {History.Latest:F3}    peak {peak:F3}    full height = {scale:F2} units");

            float barWidth = panel.width / SampleCount;
            float barSpace = panel.height - HeaderHeight;
            for (int i = 0; i < History.Count; i++)
            {
                float error = History[i];
                if (error <= ClientEntity.RECONCILIATION_TOLERANCE) continue; // too small for the client to correct

                float height = error / scale * barSpace;
                float x = panel.xMax - (History.Count - i) * barWidth;
                Fill(new Rect(x, panel.yMax - height, barWidth, height), new Color(1f, 0.45f, 0.2f));
            }
        }

        private static void Fill(Rect area, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
