// Minimal stand-in for the parts of UnityEngine the simulation uses, so it can be compiled and
// tested without the Unity editor. Time and randomness are controlled by the tests.
using System;

namespace UnityEngine
{
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 right => new Vector2(1f, 0f);
        public static Vector2 left => new Vector2(-1f, 0f);
        public static Vector2 up => new Vector2(0f, 1f);
        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator *(Vector2 a, float s) => new Vector2(a.x * s, a.y * s);
        public static bool operator ==(Vector2 a, Vector2 b) => a.Equals(b);
        public static bool operator !=(Vector2 a, Vector2 b) => !a.Equals(b);
        public static Vector2 ClampMagnitude(Vector2 v, float max) => v.magnitude > max ? v * (max / v.magnitude) : v;
        public float magnitude => MathF.Sqrt(x * x + y * y);
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) => a + (b - a) * Mathf.Clamp01(t);
        public bool Equals(Vector2 other) => x == other.x && y == other.y;
        public override bool Equals(object obj) => obj is Vector2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public override string ToString() => $"({x}, {y})";
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0f, 0f, 0f);
    }

    public static class Mathf
    {
        public const float Deg2Rad = MathF.PI / 180f;
        public static float Cos(float f) => MathF.Cos(f);
        public static float Sin(float f) => MathF.Sin(f);
        public static float Exp(float power) => MathF.Exp(power);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Clamp(float v, float min, float max) => Math.Clamp(v, min, max);
        public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
    }

    public static class Time
    {
        public static float deltaTime;
        public static float unscaledTime;
        public static float timeScale = 1f;
        public static float realtimeSinceStartup => unscaledTime;
    }

    public static class Screen
    {
        public static int width => 960;
        public static int height => 600;
        public static float dpi => 96f;
    }

    public struct Matrix4x4
    {
        public static Matrix4x4 Scale(Vector3 scale) => default;
    }

    public static class GUI
    {
        public static Matrix4x4 matrix;
    }

    public static class Application
    {
        public static bool isPlaying => true;
    }

    public static class Random
    {
        private static System.Random _random = new System.Random(0);
        public static void InitState(int seed) => _random = new System.Random(seed);
        public static float value => (float)_random.NextDouble();
    }

    public enum LogType { Error, Assert, Warning, Log, Exception }

    public static class Debug
    {
        public static void Log(object message) => Console.WriteLine(message);
        public static void LogWarning(object message) => Console.WriteLine("Warning: " + message);
    }

    public enum KeyCode { W, A, S, D }

    public static class Input
    {
        /// <summary>Keys the test is holding down.</summary>
        public static readonly System.Collections.Generic.HashSet<KeyCode> Held = new System.Collections.Generic.HashSet<KeyCode>();
        public static bool GetKey(KeyCode key) => Held.Contains(key);
    }

    public class Object
    {
        public static void DontDestroyOnLoad(Object target) { }
        public static void DestroyImmediate(Object target) => (target as GameObject)?.DisableComponents();
    }

    public class Transform
    {
        public Vector3 position;
    }

    public class MonoBehaviour : Object
    {
        public GameObject gameObject { get; internal set; }
        public Transform transform { get; } = new Transform();
    }

    /// <summary>Runs Awake, OnEnable and OnDisable like Play Mode does.</summary>
    public class GameObject : Object
    {
        private readonly System.Collections.Generic.List<MonoBehaviour> _components =
            new System.Collections.Generic.List<MonoBehaviour>();

        public GameObject(string name) { }

        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T { gameObject = this };
            _components.Add(component);
            Send(component, "Awake");
            Send(component, "OnEnable");
            return component;
        }

        internal void DisableComponents()
        {
            foreach (var component in _components) Send(component, "OnDisable");
            _components.Clear();
        }

        private static void Send(MonoBehaviour target, string message)
        {
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            target.GetType().GetMethod(message, Flags)?.Invoke(target, null);
        }
    }

    [AttributeUsage(AttributeTargets.Class)]
    public class DefaultExecutionOrderAttribute : Attribute { public DefaultExecutionOrderAttribute(int order) { } }

    [AttributeUsage(AttributeTargets.Field)]
    public class TooltipAttribute : Attribute { public TooltipAttribute(string text) { } }

    [AttributeUsage(AttributeTargets.Field)]
    public class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
}

namespace UnityEngine.Profiling
{
    public static class Profiler
    {
        /// <summary>Managed bytes allocated by this thread: stricter than Unity's native-heap total.</summary>
        public static long GetTotalAllocatedMemoryLong() => GC.GetAllocatedBytesForCurrentThread();
    }
}

namespace UnityEngine.TestTools
{
    public static class LogAssert
    {
        public static void Expect(LogType type, string message) { }
    }
}

namespace UnityEngine.TestTools.Logging { }
