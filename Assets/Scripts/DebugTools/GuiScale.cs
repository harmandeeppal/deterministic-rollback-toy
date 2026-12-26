using UnityEngine;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// Keeps the on-screen controls readable on high-density displays, where text drawn in plain pixels is tiny.
    /// </summary>
    public static class GuiScale
    {
        private const float StandardDpi = 96f;
        // Smallest layout that fits the controls beside or above the graph.
        private const float MinimumWidth = 380f;
        private const float MinimumHeight = 420f;

        /// <summary>Scale everything drawn in this OnGUI call, and return the size of the screen in scaled units.</summary>
        public static Vector2 Apply()
        {
            float scale = For(Screen.width, Screen.height, Screen.dpi);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            return new Vector2(Screen.width / scale, Screen.height / scale);
        }

        /// <summary>
        /// Match the display's density, but no larger than fits the screen. Never shrinks below normal size.
        /// </summary>
        /// <param name="dpi">Zero if the display does not report it.</param>
        public static float For(float width, float height, float dpi)
        {
            float largestThatFits = Mathf.Min(width / MinimumWidth, height / MinimumHeight);
            return Mathf.Max(1f, Mathf.Min(dpi / StandardDpi, largestThatFits));
        }
    }
}
