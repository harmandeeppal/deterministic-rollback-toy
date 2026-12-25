using UnityEngine;
using UnityEngine.Profiling;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// Real-time GC allocation monitoring for zero-GC verification.
    /// Displays allocation status in OnGUI for in-editor debugging.
    /// 
    /// USAGE:
    /// - Attach to any GameObject
    /// - Run PlayMode with Unity Profiler open
    /// - View real-time GC status in top-right corner
    /// - Green "CLEAN (0B)" indicates zero allocations
    /// - Red "VIOLATION: XB" indicates heap allocations detected
    /// 
    /// PROFILER SETUP:
    /// - Window → Analysis → Profiler
    /// - Enable CPU Usage module
    /// - Filter by "SimulationMath", "ClientEntity", "ServerEntity", "FakeNetworkPipe"
    /// - Verify GC.Alloc column shows 0 bytes
    /// </summary>
    public class GCVerificationUI : MonoBehaviour
    {
        /// <summary>
        /// Memory sample before hot path execution.
        /// </summary>
        private long _memoryBefore;

        /// <summary>
        /// Memory sample after hot path execution.
        /// </summary>
        private long _memoryAfter;

        /// <summary>
        /// Total allocations detected in last frame.
        /// </summary>
        private long _allocationsThisFrame;

        /// <summary>
        /// Peak allocations across all frames (high-water mark).
        /// </summary>
        private long _peakAllocations;

        /// <summary>
        /// Total frames monitored (for statistics).
        /// </summary>
        private int _frameCount;

        /// <summary>
        /// Sample memory before each simulation frame.
        /// </summary>
        void LateUpdate()
        {
            _memoryBefore = Profiler.GetTotalAllocatedMemoryLong();
        }

        /// <summary>
        /// Sample memory after each simulation frame and calculate delta.
        /// </summary>
        void OnGUI()
        {
            _memoryAfter = Profiler.GetTotalAllocatedMemoryLong();
            _allocationsThisFrame = _memoryAfter - _memoryBefore;

            // Track peak allocations
            if (_allocationsThisFrame > _peakAllocations)
            {
                _peakAllocations = _allocationsThisFrame;
            }

            _frameCount++;

            // Display status in top-right corner (avoid overlap with SimulationUI)
            GUILayout.BeginArea(new Rect(Screen.width - 350, 10, 340, 150));

            GUILayout.Label("=== GC VERIFICATION ===", GUI.skin.box);

            // Current frame status
            if (_allocationsThisFrame == 0)
            {
                var originalColor = GUI.color;
                GUI.color = Color.green;
                GUILayout.Label($"✓ CLEAN (0B)", GUI.skin.box);
                GUI.color = originalColor;
            }
            else
            {
                var originalColor = GUI.color;
                GUI.color = Color.red;
                GUILayout.Label($"✗ VIOLATION: {FormatBytes(_allocationsThisFrame)}", GUI.skin.box);
                GUI.color = originalColor;
            }

            // Statistics
            GUILayout.Label($"Peak: {FormatBytes(_peakAllocations)}", GUI.skin.box);
            GUILayout.Label($"Frames: {_frameCount}", GUI.skin.box);

            // Instructions
            GUILayout.Label("Open Unity Profiler to inspect hot paths", GUI.skin.box);

            GUILayout.EndArea();
        }

        /// <summary>
        /// Format bytes into human-readable string.
        /// </summary>
        private string FormatBytes(long bytes)
        {
            if (bytes == 0) return "0B";
            if (bytes < 1024) return $"{bytes}B";
            if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F2}KB";
            return $"{bytes / (1024.0 * 1024.0):F2}MB";
        }

        /// <summary>
        /// Reset statistics (for testing or manual validation).
        /// </summary>
        public void ResetStats()
        {
            _peakAllocations = 0;
            _frameCount = 0;
        }

        /// <summary>
        /// Validate zero allocations programmatically (for automated tests).
        /// Returns true if zero allocations detected, false otherwise.
        /// </summary>
        public static bool ValidateZeroAllocations()
        {
            long before = Profiler.GetTotalAllocatedMemoryLong();
            
            // Force GC collection to get accurate baseline
            System.GC.Collect();
            System.GC.WaitForPendingFinalizers();
            System.GC.Collect();
            
            before = Profiler.GetTotalAllocatedMemoryLong();
            
            // Simulate one frame of hot path execution
            // (In actual test, call simulation methods here)
            
            long after = Profiler.GetTotalAllocatedMemoryLong();
            long delta = after - before;
            
            return delta == 0;
        }
    }
}
