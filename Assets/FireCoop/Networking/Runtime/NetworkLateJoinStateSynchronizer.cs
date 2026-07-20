using System;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    /// <summary>
    /// Compile-safe lifecycle boundary used by the transport router when a peer joins.
    /// A concrete SDK adapter only needs to surface a Connected peer event.
    /// </summary>
    public interface INetworkLateJoinSynchronizer
    {
        bool TrySynchronizePeer(ulong peerId);

        bool TryReleasePeer(ulong peerId);
    }

    /// <summary>
    /// Supplies authoritative character state without coupling the network layer to a concrete
    /// character prefab. Returned snapshots must reference persistent buffers until the call
    /// returns because the synchronizer serializes them immediately.
    /// </summary>
    public interface INetworkLateJoinRagdollStateSource
    {
        int CharacterCount { get; }

        bool TryCreateFullStateSnapshot(
            int characterIndex,
            in SnapshotHeader header,
            out RagdollSnapshot snapshot);
    }

    /// <summary>
    /// Sends a targeted character full state and every registered surface baseline through the
    /// production bridge serializers. This implementation is framework-independent and is usable
    /// with the loopback transport when no multiplayer or Steam SDK is installed.
    /// </summary>
    public sealed class NetworkLateJoinStateSynchronizer : INetworkLateJoinSynchronizer
    {
        private readonly INetworkPhysicsBridge bridge;
        private readonly SurfaceStateReplicator surfaceReplicator;
        private readonly INetworkLateJoinRagdollStateSource ragdollStateSource;
        private readonly INetworkClock clock;
        private readonly int maximumCharacterSnapshots;
        private readonly int maximumSurfaceSnapshots;
        private uint manualServerTick = 1U;
        private uint nextSequence;

        public ulong LastSynchronizedPeerId { get; private set; }
        public int SynchronizedPeerCount { get; private set; }
        public int PublishedRagdollSnapshotCount { get; private set; }
        public int PublishedSurfaceSnapshotCount { get; private set; }
        public int FailureCount { get; private set; }

        public NetworkLateJoinStateSynchronizer(
            INetworkPhysicsBridge bridge,
            SurfaceStateReplicator surfaceReplicator,
            INetworkLateJoinRagdollStateSource ragdollStateSource,
            INetworkClock clock = null,
            int maximumCharacterSnapshots = 4,
            int maximumSurfaceSnapshots = 256)
        {
            this.bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            this.surfaceReplicator = surfaceReplicator ??
                throw new ArgumentNullException(nameof(surfaceReplicator));
            this.ragdollStateSource = ragdollStateSource ??
                throw new ArgumentNullException(nameof(ragdollStateSource));
            if (maximumCharacterSnapshots < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumCharacterSnapshots));
            }

            if (maximumSurfaceSnapshots < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumSurfaceSnapshots));
            }

            this.clock = clock;
            this.maximumCharacterSnapshots = maximumCharacterSnapshots;
            this.maximumSurfaceSnapshots = maximumSurfaceSnapshots;
        }

        public void SetManualServerTick(uint serverTick)
        {
            manualServerTick = serverTick;
        }

        public bool TrySynchronizePeer(ulong peerId)
        {
            if (!bridge.HasSimulationAuthority ||
                bridge.SessionEpoch == 0UL ||
                peerId == 0UL ||
                peerId == bridge.LocalPeerId ||
                ragdollStateSource.CharacterCount < 0 ||
                ragdollStateSource.CharacterCount > maximumCharacterSnapshots)
            {
                return Fail();
            }

            if (!surfaceReplicator.RegisterClient(peerId) &&
                !surfaceReplicator.RequestFullState(peerId))
            {
                return Fail();
            }

            if (!surfaceReplicator.RequestFullState(peerId))
            {
                return Fail();
            }

            for (var i = 0; i < ragdollStateSource.CharacterCount; i++)
            {
                var header = NextHeader();
                if (!ragdollStateSource.TryCreateFullStateSnapshot(
                        i,
                        in header,
                        out var snapshot))
                {
                    return Fail();
                }

                var snapshotHeader = snapshot.Header;
                if (!HeadersMatch(in header, in snapshotHeader) ||
                    (snapshot.CorrectionFlags & RagdollCorrectionFlags.FullState) == 0 ||
                    !bridge.TryPublishFullSnapshotToPeer(in snapshot, peerId))
                {
                    return Fail();
                }

                PublishedRagdollSnapshotCount++;
            }

            for (var i = 0; i < maximumSurfaceSnapshots; i++)
            {
                var serverTick = CurrentServerTick;
                if (surfaceReplicator.CountBacklog(peerId, serverTick) == 0)
                {
                    LastSynchronizedPeerId = peerId;
                    SynchronizedPeerCount++;
                    return true;
                }

                var header = NextHeader();
                if (!surfaceReplicator.TryBuildNextSnapshot(
                        peerId,
                        in header,
                        out var snapshot) ||
                    !snapshot.IsFullState)
                {
                    return Fail();
                }

                var published = bridge.TryPublishFullSurfaceState(in snapshot, peerId);
                var surfaceId = snapshot.SurfaceId;
                var snapshotHeader = snapshot.Header;
                if (!surfaceReplicator.ConfirmSnapshotDelivery(
                        peerId,
                        in surfaceId,
                        in snapshotHeader,
                        published) ||
                    !published)
                {
                    return Fail();
                }

                PublishedSurfaceSnapshotCount++;
            }

            if (surfaceReplicator.CountBacklog(peerId, CurrentServerTick) != 0)
            {
                return Fail();
            }

            LastSynchronizedPeerId = peerId;
            SynchronizedPeerCount++;
            return true;
        }

        public bool TryReleasePeer(ulong peerId)
        {
            return peerId != 0UL &&
                   (!surfaceReplicator.IsClientRegistered(peerId) ||
                    surfaceReplicator.UnregisterClient(peerId));
        }

        private uint CurrentServerTick
        {
            get
            {
                var current = clock != null ? clock.LocalTick : manualServerTick;
                return current != 0U ? current : 1U;
            }
        }

        private SnapshotHeader NextHeader()
        {
            nextSequence = unchecked(nextSequence + 1U);
            if (nextSequence == 0U)
            {
                nextSequence = 1U;
            }

            return new SnapshotHeader(
                NetworkProtocol.CurrentVersion,
                bridge.SessionEpoch,
                CurrentServerTick,
                nextSequence);
        }

        private bool Fail()
        {
            FailureCount++;
            return false;
        }

        private static bool HeadersMatch(
            in SnapshotHeader expected,
            in SnapshotHeader actual)
        {
            return expected.ProtocolVersion == actual.ProtocolVersion &&
                   expected.SessionEpoch == actual.SessionEpoch &&
                   expected.ServerTick == actual.ServerTick &&
                   expected.Sequence == actual.Sequence;
        }
    }
}
