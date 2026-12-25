using UnityEngine;
using DeterministicRollback.Core;
using DeterministicRollback.Entities;

namespace DeterministicRollback.DebugTools
{
    /// <summary>
    /// How wrong the client's predictions turned out to be. Remembers where the client first showed itself
    /// on each tick, then measures the distance to where the server later put it on that same tick.
    /// Comparing the live cubes instead would mostly measure how far ahead the client runs.
    /// Allocates only when constructed.
    /// </summary>
    public class PredictionErrorHistory
    {
        private readonly RingBuffer<Vector2> _shown = new RingBuffer<Vector2>(ClientEntity.BUFFER_SIZE);
        private readonly float[] _errors;
        private int _next;
        private uint _lastServerTick;

        public PredictionErrorHistory(int capacity)
        {
            _errors = new float[capacity];
        }

        /// <summary>Number of errors held, up to the capacity.</summary>
        public int Count { get; private set; }

        /// <summary>Error at <paramref name="index"/>, where 0 is the oldest held.</summary>
        public float this[int index]
        {
            get
            {
                if (index < 0 || index >= Count) throw new System.ArgumentOutOfRangeException(nameof(index));
                return _errors[(_next - Count + index + _errors.Length) % _errors.Length];
            }
        }

        public float Latest => Count == 0 ? 0f : this[Count - 1];

        /// <summary>Largest error held.</summary>
        public float Peak
        {
            get
            {
                float peak = 0f;
                for (int i = 0; i < Count; i++) peak = System.Math.Max(peak, this[i]);
                return peak;
            }
        }

        /// <summary>Call once per frame, after the client and server have updated.</summary>
        public void Sample(ClientEntity client, StatePayload serverState)
        {
            for (int back = client.ticksProcessed - 1; back >= 0; back--)
            {
                uint tick = client.CurrentTick - (uint)back;
                _shown[tick] = client.GetState(tick).position;
            }

            // No new server tick this frame, or one the client never predicted (before joining).
            if (serverState.tick == _lastServerTick || !_shown.Contains(serverState.tick)) return;

            _lastServerTick = serverState.tick;
            _errors[_next] = Vector2.Distance(_shown[serverState.tick], serverState.position);
            _next = (_next + 1) % _errors.Length;
            if (Count < _errors.Length) Count++;
        }
    }
}
