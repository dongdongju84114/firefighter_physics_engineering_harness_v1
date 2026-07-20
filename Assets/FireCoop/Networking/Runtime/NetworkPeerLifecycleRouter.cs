using System;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    /// <summary>
    /// Routes transport-owned peer lifecycle events into authoritative gameplay cleanup.
    /// The transport queue and this pump are both fixed-capacity and allocation-free.
    /// </summary>
    public sealed class NetworkPeerLifecycleRouter
    {
        private readonly INetworkTransport transport;
        private readonly ServerPhysicsAuthority serverAuthority;
        private readonly INetworkLateJoinSynchronizer lateJoinSynchronizer;
        private readonly DeterministicNetworkSimulator simulator;
        private readonly int maximumEventsPerPump;
        private NetworkPeerEvent pendingCleanupEvent;
        private bool hasPendingCleanup;

        public int ConnectedEventCount { get; private set; }
        public int DisconnectedEventCount { get; private set; }
        public int CleanupFailureCount { get; private set; }
        public int SynchronizationFailureCount { get; private set; }
        public NetworkPeerEvent LastEvent { get; private set; }
        public bool HasPendingCleanup => hasPendingCleanup;

        public NetworkPeerLifecycleRouter(
            INetworkTransport transport,
            ServerPhysicsAuthority serverAuthority,
            int maximumEventsPerPump = 64,
            INetworkLateJoinSynchronizer lateJoinSynchronizer = null,
            DeterministicNetworkSimulator simulator = null)
        {
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            this.serverAuthority =
                serverAuthority ?? throw new ArgumentNullException(nameof(serverAuthority));
            if (maximumEventsPerPump <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumEventsPerPump));
            }

            this.maximumEventsPerPump = maximumEventsPerPump;
            this.lateJoinSynchronizer = lateJoinSynchronizer;
            this.simulator = simulator;
        }

        public bool Pump()
        {
            var succeeded = true;
            for (var i = 0; i < maximumEventsPerPump; i++)
            {
                var retryingCleanup = hasPendingCleanup;
                var peerEvent = pendingCleanupEvent;
                if (!retryingCleanup && !transport.TryDequeuePeerEvent(out peerEvent))
                {
                    break;
                }

                LastEvent = peerEvent;
                if (!peerEvent.IsValid)
                {
                    CleanupFailureCount++;
                    succeeded = false;
                    continue;
                }

                if (peerEvent.Kind == NetworkPeerEventKind.Connected)
                {
                    ConnectedEventCount++;
                    if (transport.IsPeerConnected(peerEvent.PeerId) &&
                        lateJoinSynchronizer != null &&
                        !lateJoinSynchronizer.TrySynchronizePeer(peerEvent.PeerId))
                    {
                        SynchronizationFailureCount++;
                        succeeded = false;
                    }

                    continue;
                }

                if (!retryingCleanup)
                {
                    DisconnectedEventCount++;
                }

                simulator?.DiscardPeer(peerEvent.PeerId);
                var cleaned = serverAuthority.DisconnectPeer(peerEvent.PeerId);
                if (lateJoinSynchronizer != null &&
                    !lateJoinSynchronizer.TryReleasePeer(peerEvent.PeerId))
                {
                    cleaned = false;
                }

                if (cleaned && !transport.TryReleasePeerReservation(peerEvent.PeerId))
                {
                    cleaned = false;
                }

                if (!cleaned)
                {
                    pendingCleanupEvent = peerEvent;
                    hasPendingCleanup = true;
                    CleanupFailureCount++;
                    succeeded = false;
                    break;
                }

                pendingCleanupEvent = default;
                hasPendingCleanup = false;
            }

            return succeeded;
        }
    }
}
