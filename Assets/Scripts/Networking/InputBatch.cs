using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>
    /// An input and up to two before it, repeated in case their own packets were lost.
    /// Holds copies, not an array, so a packet in flight cannot change and sending one allocates nothing.
    /// </summary>
    public struct InputBatch
    {
        public InputPayload i0;
        public InputPayload i1;
        public InputPayload i2;
        public int count;

        /// <summary>
        /// Get input at index using switch expression.
        /// Returns default if index out of range (0-2).
        /// </summary>
        public InputPayload Get(int index) => index switch
        {
            0 => i0,
            1 => i1,
            2 => i2,
            _ => default
        };
    }
}
