namespace DeterministicRollback.Networking
{
    /// <summary>
    /// A payload in flight, and the time it arrives.
    /// </summary>
    public struct Packet<T> where T : struct
    {
        public T payload;
        public float deliveryTime;
    }
}
