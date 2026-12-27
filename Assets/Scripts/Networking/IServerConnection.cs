using System;
using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>The server's end of the network.</summary>
    public interface IServerConnection
    {
        event Action<InputBatch> OnInputBatchReceived;
        event Action<JoinRequest> OnJoinRequested;

        void SendState(StatePayload state);

        /// <summary>Answer a join request.</summary>
        void SendWelcome(WelcomePacket welcome);
    }
}
