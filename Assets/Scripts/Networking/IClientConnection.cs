using System;
using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>The client's end of the network: it can send inputs, but never server states.</summary>
    public interface IClientConnection
    {
        event Action<StatePayload> OnStateReceived;
        event Action<WelcomePacket> OnWelcomeReceived;

        /// <summary>This machine's clock in seconds, for timing round trips. It keeps running while the game is paused.</summary>
        float LocalTime { get; }

        void SendInput(InputBatch batch);

        /// <summary>Ask the server for a welcome packet. Either one can be lost.</summary>
        void SendJoinRequest(JoinRequest request);
    }
}
