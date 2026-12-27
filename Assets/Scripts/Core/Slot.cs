namespace DeterministicRollback.Core
{
    /// <summary>
    /// One entry of a <see cref="RingBuffer{T}"/>, labelled with its tick. Several ticks share each position, so without
    /// the label a rollback could replay from the wrong tick's data.
    /// </summary>
    public struct Slot<T> where T : struct
    {
        public uint tick;
        public T data;
        public bool isValid;
    }
}
