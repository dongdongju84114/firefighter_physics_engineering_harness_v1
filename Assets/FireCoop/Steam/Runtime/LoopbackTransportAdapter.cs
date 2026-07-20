using System;
using FireCoop.Core.Networking;

namespace FireCoop.Steam
{
    /// <summary>
    /// Explicitly-owned loopback bus. It contains no Steam SDK calls and no static callback state.
    /// </summary>
    public sealed class LoopbackTransportHub
    {
        private sealed class PacketQueue
        {
            private struct PacketSlot
            {
                public NetworkPacketHeader Header;
                public NetworkPacketKind Kind;
                public NetworkDelivery Delivery;
                public ulong SourcePeerId;
                public ulong DestinationPeerId;
                public byte[] Buffer;
                public int Length;
            }

            private readonly PacketSlot[] slots;
            private int head;
            private int tail;
            private int count;

            public int Count => count;
            public int Capacity => slots.Length;

            public PacketQueue(int capacity, int maximumPacketBytes)
            {
                slots = new PacketSlot[capacity];
                for (var i = 0; i < slots.Length; i++)
                {
                    slots[i].Buffer = new byte[maximumPacketBytes];
                }
            }

            public bool TryEnqueue(in NetworkPacket packet)
            {
                if (count == slots.Length ||
                    !packet.HasValidPayload ||
                    packet.Length > slots[tail].Buffer.Length)
                {
                    return false;
                }

                ref var slot = ref slots[tail];
                Buffer.BlockCopy(packet.Buffer, packet.Offset, slot.Buffer, 0, packet.Length);
                slot.Header = packet.Header;
                slot.Kind = packet.Kind;
                slot.Delivery = packet.Delivery;
                slot.SourcePeerId = packet.SourcePeerId;
                slot.DestinationPeerId = packet.DestinationPeerId;
                slot.Length = packet.Length;
                tail++;
                if (tail == slots.Length)
                {
                    tail = 0;
                }

                count++;
                return true;
            }

            public bool TryDequeue(out NetworkPacket packet)
            {
                if (count == 0)
                {
                    packet = default;
                    return false;
                }

                ref var slot = ref slots[head];
                packet = new NetworkPacket(
                    slot.Header,
                    slot.Kind,
                    slot.Delivery,
                    slot.SourcePeerId,
                    slot.DestinationPeerId,
                    slot.Buffer,
                    0,
                    slot.Length);
                head++;
                if (head == slots.Length)
                {
                    head = 0;
                }

                count--;
                return true;
            }

            public int DiscardPeer(ulong peerId)
            {
                var discarded = 0;
                var originalCount = count;
                for (var i = 0; i < originalCount; i++)
                {
                    TryDequeue(out var packet);
                    if (packet.SourcePeerId == peerId || packet.DestinationPeerId == peerId)
                    {
                        discarded++;
                        continue;
                    }

                    TryEnqueue(packet);
                }

                return discarded;
            }

            public void Clear()
            {
                head = 0;
                tail = 0;
                count = 0;
            }
        }

        private struct Endpoint
        {
            public LoopbackTransportAdapter Adapter;
            public LoopbackTransportAdapter CleanupOwner;
            public PacketQueue Queue;
            public ulong PeerId;
            public ulong SessionEpoch;
            public bool IsServer;
            public bool AwaitingCleanup;
        }

        private readonly Endpoint[] endpoints;
        private int maximumSessionPeers;

        public int Capacity => endpoints.Length;
        public int ConnectedPeerCount { get; private set; }
        public bool HasHost { get; private set; }

        public LoopbackTransportHub(
            int maximumPeerCapacity = 5,
            int queueCapacityPerPeer = 512,
            int maximumPacketBytes = 8192)
        {
            if (maximumPeerCapacity < 2)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumPeerCapacity));
            }

            if (queueCapacityPerPeer <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(queueCapacityPerPeer));
            }

            if (maximumPacketBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumPacketBytes));
            }

            endpoints = new Endpoint[maximumPeerCapacity];
            for (var i = 0; i < endpoints.Length; i++)
            {
                endpoints[i].Queue = new PacketQueue(queueCapacityPerPeer, maximumPacketBytes);
            }
        }

        internal bool TryRegisterServer(
            LoopbackTransportAdapter adapter,
            ulong peerId,
            ulong sessionEpoch,
            int maximumPeerCount)
        {
            if (adapter == null ||
                peerId == 0UL ||
                sessionEpoch == 0UL ||
                maximumPeerCount < 2 ||
                maximumPeerCount > endpoints.Length ||
                ConnectedPeerCount != 0 ||
                HasReservedPeerCleanup())
            {
                return false;
            }

            endpoints[0].Adapter = adapter;
            endpoints[0].CleanupOwner = null;
            endpoints[0].PeerId = peerId;
            endpoints[0].SessionEpoch = sessionEpoch;
            endpoints[0].IsServer = true;
            endpoints[0].AwaitingCleanup = false;
            endpoints[0].Queue.Clear();
            maximumSessionPeers = maximumPeerCount;
            ConnectedPeerCount = 1;
            HasHost = true;
            return true;
        }

        internal bool TryRegisterClient(
            LoopbackTransportAdapter adapter,
            ulong peerId,
            ulong sessionEpoch)
        {
            if (adapter == null ||
                peerId == 0UL ||
                sessionEpoch == 0UL ||
                !HasHost ||
                endpoints[0].SessionEpoch != sessionEpoch ||
                ConnectedPeerCount >= maximumSessionPeers ||
                FindReservedPeer(peerId) >= 0)
            {
                return false;
            }

            for (var i = 1; i < endpoints.Length; i++)
            {
                if (endpoints[i].Adapter != null || endpoints[i].AwaitingCleanup)
                {
                    continue;
                }

                var connectedEvent = new NetworkPeerEvent(
                    NetworkPeerEventKind.Connected,
                    peerId,
                    NetworkSessionEndReason.None);
                if (!endpoints[0].Adapter.TryEnqueuePeerEvent(connectedEvent))
                {
                    return false;
                }

                endpoints[i].Adapter = adapter;
                endpoints[i].CleanupOwner = null;
                endpoints[i].PeerId = peerId;
                endpoints[i].SessionEpoch = sessionEpoch;
                endpoints[i].IsServer = false;
                endpoints[i].AwaitingCleanup = false;
                endpoints[i].Queue.Clear();
                ConnectedPeerCount++;
                return true;
            }

            return false;
        }

        internal bool TrySend(LoopbackTransportAdapter sender, in NetworkPacket packet)
        {
            var senderIndex = FindAdapter(sender);
            if (senderIndex < 0 ||
                !packet.HasValidPayload ||
                packet.SourcePeerId != endpoints[senderIndex].PeerId ||
                packet.Header.SessionEpoch != endpoints[senderIndex].SessionEpoch)
            {
                return false;
            }

            if (packet.DestinationPeerId != 0UL)
            {
                var destinationIndex = FindEndpoint(packet.DestinationPeerId);
                return destinationIndex >= 0 &&
                       endpoints[destinationIndex].SessionEpoch == packet.Header.SessionEpoch &&
                       endpoints[destinationIndex].Queue.TryEnqueue(packet);
            }

            // Destination 0 is an explicit broadcast. Capacity is preflighted for atomic delivery.
            for (var i = 0; i < endpoints.Length; i++)
            {
                if (i == senderIndex || endpoints[i].Adapter == null)
                {
                    continue;
                }

                if (endpoints[i].Queue.Count >= endpoints[i].Queue.Capacity)
                {
                    return false;
                }
            }

            var delivered = false;
            for (var i = 0; i < endpoints.Length; i++)
            {
                if (i == senderIndex || endpoints[i].Adapter == null)
                {
                    continue;
                }

                delivered |= endpoints[i].Queue.TryEnqueue(packet);
            }

            return delivered;
        }

        internal bool IsPeerConnected(LoopbackTransportAdapter requester, ulong peerId)
        {
            var requesterIndex = FindAdapter(requester);
            if (requesterIndex < 0)
            {
                return false;
            }

            if (peerId != 0UL)
            {
                var peerIndex = FindEndpoint(peerId);
                return peerIndex >= 0 &&
                       endpoints[peerIndex].SessionEpoch == endpoints[requesterIndex].SessionEpoch;
            }

            for (var i = 0; i < endpoints.Length; i++)
            {
                if (i != requesterIndex &&
                    endpoints[i].Adapter != null &&
                    endpoints[i].SessionEpoch == endpoints[requesterIndex].SessionEpoch)
                {
                    return true;
                }
            }

            return false;
        }

        internal bool TryReceive(LoopbackTransportAdapter receiver, out NetworkPacket packet)
        {
            var endpointIndex = FindAdapter(receiver);
            if (endpointIndex < 0)
            {
                packet = default;
                return false;
            }

            return endpoints[endpointIndex].Queue.TryDequeue(out packet);
        }

        internal void DisconnectPeer(LoopbackTransportAdapter requester, ulong peerId)
        {
            var requesterIndex = FindAdapter(requester);
            if (requesterIndex < 0 || !endpoints[requesterIndex].IsServer)
            {
                return;
            }

            var targetIndex = FindEndpoint(peerId);
            if (targetIndex <= 0)
            {
                return;
            }

            var disconnectedEvent = new NetworkPeerEvent(
                NetworkPeerEventKind.Disconnected,
                peerId,
                NetworkSessionEndReason.Kicked);
            var serverAdapter = endpoints[requesterIndex].Adapter;
            var adapter = endpoints[targetIndex].Adapter;
            if (!serverAdapter.TryEnqueuePeerEvent(disconnectedEvent))
            {
                return;
            }

            ReserveEndpointCleanup(targetIndex, serverAdapter);
            adapter.HandleHubShutdown(NetworkSessionEndReason.Kicked);
        }

        internal bool TryUnregister(
            LoopbackTransportAdapter adapter,
            NetworkSessionEndReason reason)
        {
            var index = FindAdapter(adapter);
            if (index < 0)
            {
                return false;
            }

            if (!endpoints[index].IsServer)
            {
                var serverAdapter = endpoints[0].Adapter;
                if (serverAdapter != null)
                {
                    var disconnectedEvent = new NetworkPeerEvent(
                        NetworkPeerEventKind.Disconnected,
                        endpoints[index].PeerId,
                        reason);
                    if (!serverAdapter.TryEnqueuePeerEvent(disconnectedEvent))
                    {
                        return false;
                    }

                    ReserveEndpointCleanup(index, serverAdapter);
                }
                else
                {
                    RemoveEndpoint(index);
                }

                return true;
            }

            for (var i = 1; i < endpoints.Length; i++)
            {
                var client = endpoints[i].Adapter;
                if (client == null)
                {
                    continue;
                }

                var disconnectedEvent = new NetworkPeerEvent(
                    NetworkPeerEventKind.Disconnected,
                    endpoints[i].PeerId,
                    reason);
                if (!adapter.TryEnqueuePeerEvent(disconnectedEvent))
                {
                    return false;
                }

                ReserveEndpointCleanup(i, adapter);
                client.HandleHubShutdown(NetworkSessionEndReason.HostDisconnected);
            }

            RemoveEndpoint(index);
            HasHost = false;
            maximumSessionPeers = 0;
            return true;
        }

        internal bool TryReleasePeerReservation(
            LoopbackTransportAdapter requester,
            ulong peerId)
        {
            if (requester == null || peerId == 0UL)
            {
                return false;
            }

            for (var i = 1; i < endpoints.Length; i++)
            {
                if (!endpoints[i].AwaitingCleanup ||
                    endpoints[i].PeerId != peerId ||
                    !ReferenceEquals(endpoints[i].CleanupOwner, requester))
                {
                    continue;
                }

                RemoveEndpoint(i);
                return true;
            }

            return false;
        }

        private int FindAdapter(LoopbackTransportAdapter adapter)
        {
            if (adapter == null)
            {
                return -1;
            }

            for (var i = 0; i < endpoints.Length; i++)
            {
                if (ReferenceEquals(endpoints[i].Adapter, adapter))
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindEndpoint(ulong peerId)
        {
            for (var i = 0; i < endpoints.Length; i++)
            {
                if (endpoints[i].Adapter != null && endpoints[i].PeerId == peerId)
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindReservedPeer(ulong peerId)
        {
            for (var i = 0; i < endpoints.Length; i++)
            {
                if ((endpoints[i].Adapter != null || endpoints[i].AwaitingCleanup) &&
                    endpoints[i].PeerId == peerId)
                {
                    return i;
                }
            }

            return -1;
        }

        private bool HasReservedPeerCleanup()
        {
            for (var i = 1; i < endpoints.Length; i++)
            {
                if (endpoints[i].AwaitingCleanup)
                {
                    return true;
                }
            }

            return false;
        }

        private void ReserveEndpointCleanup(
            int index,
            LoopbackTransportAdapter cleanupOwner)
        {
            var peerId = endpoints[index].PeerId;
            PurgePeerPackets(peerId);
            endpoints[index].Adapter = null;
            endpoints[index].CleanupOwner = cleanupOwner;
            endpoints[index].IsServer = false;
            endpoints[index].AwaitingCleanup = true;
            ConnectedPeerCount = Math.Max(0, ConnectedPeerCount - 1);
        }

        private void PurgePeerPackets(ulong peerId)
        {
            for (var i = 0; i < endpoints.Length; i++)
            {
                endpoints[i].Queue.DiscardPeer(peerId);
            }
        }

        private void RemoveEndpoint(int index)
        {
            var wasConnected = endpoints[index].Adapter != null;
            endpoints[index].Queue.Clear();
            endpoints[index].Adapter = null;
            endpoints[index].CleanupOwner = null;
            endpoints[index].PeerId = 0UL;
            endpoints[index].SessionEpoch = 0UL;
            endpoints[index].IsServer = false;
            endpoints[index].AwaitingCleanup = false;
            if (wasConnected)
            {
                ConnectedPeerCount = Math.Max(0, ConnectedPeerCount - 1);
            }
        }
    }

    /// <summary>
    /// Compile-safe transport boundary used when no concrete networking or Steam SDK is installed.
    /// </summary>
    public sealed class LoopbackTransportAdapter : INetworkTransport
    {
        private const int PeerEventCapacity = 64;

        private readonly LoopbackTransportHub hub;
        private readonly ulong configuredServerPeerId;
        private readonly NetworkPeerEvent[] peerEvents = new NetworkPeerEvent[PeerEventCapacity];
        private int peerEventHead;
        private int peerEventTail;
        private int peerEventCount;

        public bool IsRunning { get; private set; }
        public bool IsServer { get; private set; }
        public ulong LocalPeerId { get; private set; }
        public ulong SessionEpoch { get; private set; }
        public NetworkSessionEndReason LastEndReason { get; private set; }
        public int PendingPeerEventCount => peerEventCount;
        public int DroppedPeerEventCount { get; private set; }

        public LoopbackTransportAdapter(
            LoopbackTransportHub hub,
            ulong serverPeerId = 1UL)
        {
            this.hub = hub ?? throw new ArgumentNullException(nameof(hub));
            if (serverPeerId == 0UL)
            {
                throw new ArgumentOutOfRangeException(nameof(serverPeerId));
            }

            configuredServerPeerId = serverPeerId;
        }

        public bool TryStartServer(ulong sessionEpoch, int maximumPeerCount)
        {
            if (IsRunning)
            {
                return false;
            }

            if (!hub.TryRegisterServer(
                    this,
                    configuredServerPeerId,
                    sessionEpoch,
                    maximumPeerCount))
            {
                return false;
            }

            ClearPeerEvents();
            IsRunning = true;
            IsServer = true;
            LocalPeerId = configuredServerPeerId;
            SessionEpoch = sessionEpoch;
            LastEndReason = NetworkSessionEndReason.None;
            return true;
        }

        public bool TryStartClient(ulong sessionEpoch, ulong localPeerId)
        {
            if (IsRunning)
            {
                return false;
            }

            if (!hub.TryRegisterClient(this, localPeerId, sessionEpoch))
            {
                return false;
            }

            ClearPeerEvents();
            IsRunning = true;
            IsServer = false;
            LocalPeerId = localPeerId;
            SessionEpoch = sessionEpoch;
            LastEndReason = NetworkSessionEndReason.None;
            return true;
        }

        public bool TrySend(in NetworkPacket packet)
        {
            return IsRunning && hub.TrySend(this, packet);
        }

        public bool IsPeerConnected(ulong peerId)
        {
            return IsRunning && hub.IsPeerConnected(this, peerId);
        }

        public bool TryReceive(out NetworkPacket packet)
        {
            if (!IsRunning)
            {
                packet = default;
                return false;
            }

            return hub.TryReceive(this, out packet);
        }

        public bool TryDequeuePeerEvent(out NetworkPeerEvent peerEvent)
        {
            if (peerEventCount == 0)
            {
                peerEvent = default;
                return false;
            }

            peerEvent = peerEvents[peerEventHead];
            peerEvents[peerEventHead] = default;
            peerEventHead++;
            if (peerEventHead == peerEvents.Length)
            {
                peerEventHead = 0;
            }

            peerEventCount--;
            return true;
        }

        public bool TryReleasePeerReservation(ulong peerId)
        {
            return hub.TryReleasePeerReservation(this, peerId);
        }

        public void DisconnectPeer(ulong peerId)
        {
            if (IsRunning && IsServer)
            {
                hub.DisconnectPeer(this, peerId);
            }
        }

        public bool Shutdown(NetworkSessionEndReason reason)
        {
            if (!IsRunning)
            {
                LastEndReason = reason;
                return true;
            }

            if (hub.TryUnregister(this, reason))
            {
                HandleHubShutdown(reason);
                return true;
            }

            LastEndReason = reason;
            return false;
        }

        internal void HandleHubShutdown(NetworkSessionEndReason reason)
        {
            IsRunning = false;
            IsServer = false;
            LocalPeerId = 0UL;
            SessionEpoch = 0UL;
            LastEndReason = reason;
        }

        internal bool TryEnqueuePeerEvent(in NetworkPeerEvent peerEvent)
        {
            if (!peerEvent.IsValid || peerEventCount == peerEvents.Length)
            {
                DroppedPeerEventCount++;
                return false;
            }

            peerEvents[peerEventTail] = peerEvent;
            peerEventTail++;
            if (peerEventTail == peerEvents.Length)
            {
                peerEventTail = 0;
            }

            peerEventCount++;
            return true;
        }

        private void ClearPeerEvents()
        {
            Array.Clear(peerEvents, 0, peerEvents.Length);
            peerEventHead = 0;
            peerEventTail = 0;
            peerEventCount = 0;
            DroppedPeerEventCount = 0;
        }
    }
}
