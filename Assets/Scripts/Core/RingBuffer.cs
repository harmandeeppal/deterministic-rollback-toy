using System;

namespace DeterministicRollback.Core
{
    /// <summary>
    /// Fixed-size history indexed by tick. Old ticks are overwritten, and asking for one throws instead of returning
    /// another tick's data.
    /// </summary>
    public class RingBuffer<T> where T : struct
    {
        private readonly Slot<T>[] _array;
        private readonly uint _capacity;

        public RingBuffer(uint capacity)
        {
            _capacity = capacity;
            _array = new Slot<T>[capacity];
        }

        /// <summary>Data for a tick. Reading one that is not held throws; check <see cref="Contains"/> first.</summary>
        public T this[uint tick]
        {
            get
            {
                Slot<T> slot = _array[tick % _capacity];
                if (!slot.isValid || slot.tick != tick)
                {
                    throw new InvalidOperationException($"Ghost data detected: requested tick {tick}, found tick {slot.tick} (valid={slot.isValid})");
                }
                return slot.data;
            }
            set
            {
                _array[tick % _capacity] = new Slot<T>
                {
                    tick = tick,
                    data = value,
                    isValid = true
                };
            }
        }

        /// <summary>True if this exact tick is still held.</summary>
        public bool Contains(uint tick)
        {
            Slot<T> slot = _array[tick % _capacity];
            return slot.isValid && slot.tick == tick;
        }

        /// <summary>Most ticks held at once.</summary>
        public uint Capacity => _capacity;
    }
}
