namespace DeterministicRollback.Networking
{
    /// <summary>A client's request for a welcome packet.</summary>
    public struct JoinRequest
    {
        /// <summary>The client's own clock when it asked. The server sends it back, so the client can time the trip.</summary>
        public float sentAt;
    }
}
