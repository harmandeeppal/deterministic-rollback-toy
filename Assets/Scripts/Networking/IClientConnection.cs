using System;
using DeterministicRollback.Core;

namespace DeterministicRollback.Networking
{
    /// <summary>The client's end of the network: it can send inputs, but never server states.</summary>
    public interface IClientConnection
    {
        event Action<StatePayload> OnStateReceived;
        event Action<WelcomePacket> OnWelcomeReceived;

        /// <summary>One-way latency in milliseconds.</summary>
        float LatencyMs { get; }

        void SendInput(InputBatch batch);

        /// <summary>Ask the server for a welcome packet.</summary>
        void SendJoinRequest();
    }
}
