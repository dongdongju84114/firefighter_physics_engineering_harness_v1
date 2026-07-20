using System;
using FireCoop.Core.Networking;
using FireCoop.Core.Surface;
using FireCoop.Surface;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class SurfaceStateReplicator : MonoBehaviour
    {
        private sealed class ClientReplicationState
        {
            public readonly bool[] HasBaseline;
            public readonly ushort[] Wetness;
            public readonly SurfaceState[] States;
            public readonly uint[] LastConfirmedTicks;

            public ulong PeerId;
            public int Cursor;
            public bool HasPendingDelivery;
            public int PendingSurfaceIndex;
            public SurfaceDeltaSnapshot PendingSnapshot;

            public ClientReplicationState(ulong peerId, int surfaceCapacity)
            {
                PeerId = peerId;
                HasBaseline = new bool[surfaceCapacity];
                Wetness = new ushort[surfaceCapacity];
                States = new SurfaceState[surfaceCapacity];
                LastConfirmedTicks = new uint[surfaceCapacity];
            }
        }

        private struct PendingSurfaceState
        {
            public SurfaceDeltaSnapshot Snapshot;
            public float AgeSeconds;
            public bool IsPending;
        }

        private NetworkObjectId[] surfaceIds = Array.Empty<NetworkObjectId>();
        private WettableSurface[] surfaces = Array.Empty<WettableSurface>();
        private uint[] receivedSequences = Array.Empty<uint>();
        private uint[] receivedTicks = Array.Empty<uint>();
        private bool[] hasReceivedSequence = Array.Empty<bool>();
        private PendingSurfaceState[] pendingStates = Array.Empty<PendingSurfaceState>();
        private ClientReplicationState[] clients = Array.Empty<ClientReplicationState>();
        private NetworkPhysicsProfile profile;
        private ulong sessionEpoch;
        private ushort deltaThreshold;
        private uint fullRefreshIntervalTicks;
        private int surfaceCount;
        private int clientCount;

        public int SurfaceCount => surfaceCount;
        public int ClientCount => clientCount;
        public int DroppedSnapshotCount { get; private set; }
        public int PendingTimeoutCount { get; private set; }
        public int PendingStateCount { get; private set; }

        public event Action<SurfaceDeltaSnapshot> ReplicatedStateReset;

        public bool Configure(
            ulong activeSessionEpoch,
            NetworkPhysicsProfile networkProfile,
            int maximumSurfaces = 256,
            int maximumClients = 4,
            uint periodicFullRefreshTicks = 0U)
        {
            if (activeSessionEpoch == 0UL ||
                networkProfile == null ||
                !networkProfile.IsValid(out _) ||
                maximumSurfaces < 1 ||
                maximumClients < 1)
            {
                return false;
            }

            sessionEpoch = activeSessionEpoch;
            profile = networkProfile;
            surfaceIds = new NetworkObjectId[maximumSurfaces];
            surfaces = new WettableSurface[maximumSurfaces];
            receivedSequences = new uint[maximumSurfaces];
            receivedTicks = new uint[maximumSurfaces];
            hasReceivedSequence = new bool[maximumSurfaces];
            pendingStates = new PendingSurfaceState[maximumSurfaces];
            clients = new ClientReplicationState[maximumClients];
            deltaThreshold = (ushort)Mathf.Clamp(
                Mathf.CeilToInt(networkProfile.SurfaceDeltaThreshold * ushort.MaxValue),
                1,
                ushort.MaxValue);
            fullRefreshIntervalTicks = periodicFullRefreshTicks != 0U
                ? periodicFullRefreshTicks
                : (uint)Mathf.Max(1, networkProfile.PhysicsRateHz * 5);
            surfaceCount = 0;
            clientCount = 0;
            DroppedSnapshotCount = 0;
            PendingTimeoutCount = 0;
            PendingStateCount = 0;
            return true;
        }

        public bool RegisterSurface(
            in NetworkObjectId surfaceId,
            WettableSurface surface)
        {
            if (profile == null ||
                !surfaceId.IsValid ||
                surfaceId.SessionEpoch != sessionEpoch ||
                surface == null ||
                surface.StableId != surfaceId.Value)
            {
                return false;
            }

            for (var i = 0; i < surfaceIds.Length; i++)
            {
                if (surfaceIds[i] == surfaceId)
                {
                    surfaces[i] = surface;
                    ResolvePendingState(i);
                    return true;
                }

                if (surfaceIds[i].IsValid &&
                    surfaceIds[i].SessionEpoch == surfaceId.SessionEpoch &&
                    surfaceIds[i].Value == surfaceId.Value)
                {
                    RemoveSurfaceAt(i);
                }
            }

            var freeIndex = FindFreeSurfaceIndex();
            if (freeIndex < 0)
            {
                return false;
            }

            surfaceIds[freeIndex] = surfaceId;
            surfaces[freeIndex] = surface;
            surfaceCount++;
            for (var i = 0; i < clientCount; i++)
            {
                clients[i].HasBaseline[freeIndex] = false;
            }

            ResolvePendingState(freeIndex);
            return true;
        }

        public bool UnregisterSurface(in NetworkObjectId surfaceId)
        {
            var index = FindSurfaceIndex(surfaceId);
            if (index < 0)
            {
                return false;
            }

            RemoveSurfaceAt(index);
            return true;
        }

        public bool RegisterClient(ulong peerId)
        {
            if (peerId == 0UL || profile == null || FindClientIndex(peerId) >= 0 ||
                clientCount >= clients.Length)
            {
                return false;
            }

            clients[clientCount++] = new ClientReplicationState(
                peerId,
                surfaceIds.Length);
            return true;
        }

        public bool UnregisterClient(ulong peerId)
        {
            var index = FindClientIndex(peerId);
            if (index < 0)
            {
                return false;
            }

            for (var i = index; i < clientCount - 1; i++)
            {
                clients[i] = clients[i + 1];
            }

            clientCount--;
            clients[clientCount] = null;
            return true;
        }

        public bool IsClientRegistered(ulong peerId)
        {
            return peerId != 0UL && FindClientIndex(peerId) >= 0;
        }

        public bool RequestFullState(ulong peerId)
        {
            var index = FindClientIndex(peerId);
            if (index < 0)
            {
                return false;
            }

            var client = clients[index];
            Array.Clear(client.HasBaseline, 0, client.HasBaseline.Length);
            client.Cursor = 0;
            client.HasPendingDelivery = false;
            client.PendingSnapshot = default;
            return true;
        }

        public bool TryBuildNextSnapshot(
            ulong peerId,
            in SnapshotHeader header,
            out SurfaceDeltaSnapshot snapshot)
        {
            snapshot = default;
            if (!IsHeaderValid(in header))
            {
                return false;
            }

            var clientIndex = FindClientIndex(peerId);
            if (clientIndex < 0)
            {
                return false;
            }

            var client = clients[clientIndex];
            if (client.HasPendingDelivery)
            {
                snapshot = client.PendingSnapshot;
                return true;
            }

            for (var offset = 0; offset < surfaceIds.Length; offset++)
            {
                var surfaceIndex = (client.Cursor + offset) % surfaceIds.Length;
                var surface = surfaces[surfaceIndex];
                if (!surfaceIds[surfaceIndex].IsValid ||
                    surface == null ||
                    !surface.IsInitialized ||
                    !IsFinite(surface.Wetness01) ||
                    surface.Scheduler == null ||
                    !surface.Scheduler.HasSimulationAuthority)
                {
                    continue;
                }

                var quantizedWetness = QuantizeWetness(surface.Wetness01);
                var isPeriodicRefresh = client.HasBaseline[surfaceIndex] &&
                    HasReached(
                        header.ServerTick,
                        unchecked(client.LastConfirmedTicks[surfaceIndex] +
                                  fullRefreshIntervalTicks));
                var isFullState = !client.HasBaseline[surfaceIndex] || isPeriodicRefresh;
                var changed = isFullState ||
                              client.States[surfaceIndex] != surface.State ||
                              AbsDifference(
                                  client.Wetness[surfaceIndex],
                                  quantizedWetness) >= deltaThreshold;
                if (!changed)
                {
                    continue;
                }

                snapshot = new SurfaceDeltaSnapshot(
                    in header,
                    in surfaceIds[surfaceIndex],
                    quantizedWetness,
                    surface.State,
                    isFullState);
                client.HasPendingDelivery = true;
                client.PendingSurfaceIndex = surfaceIndex;
                client.PendingSnapshot = snapshot;
                client.Cursor = (surfaceIndex + 1) % surfaceIds.Length;
                return true;
            }

            return false;
        }

        public bool ConfirmSnapshotDelivery(
            ulong peerId,
            in NetworkObjectId surfaceId,
            in SnapshotHeader expectedHeader,
            bool delivered)
        {
            var clientIndex = FindClientIndex(peerId);
            if (clientIndex < 0)
            {
                return false;
            }

            var client = clients[clientIndex];
            if (!client.HasPendingDelivery ||
                client.PendingSnapshot.SurfaceId != surfaceId ||
                !HeadersMatch(client.PendingSnapshot.Header, expectedHeader))
            {
                return false;
            }

            if (delivered)
            {
                var surfaceIndex = client.PendingSurfaceIndex;
                client.HasBaseline[surfaceIndex] = true;
                client.Wetness[surfaceIndex] =
                    client.PendingSnapshot.QuantizedWetness;
                client.States[surfaceIndex] = client.PendingSnapshot.State;
                client.LastConfirmedTicks[surfaceIndex] =
                    client.PendingSnapshot.Header.ServerTick;
            }

            client.HasPendingDelivery = false;
            client.PendingSurfaceIndex = 0;
            client.PendingSnapshot = default;
            return true;
        }

        public int CountBacklog(ulong peerId, uint serverTick)
        {
            var clientIndex = FindClientIndex(peerId);
            if (clientIndex < 0)
            {
                return 0;
            }

            var client = clients[clientIndex];
            var count = 0;
            for (var i = 0; i < surfaceIds.Length; i++)
            {
                if (client.HasPendingDelivery && client.PendingSurfaceIndex == i)
                {
                    count++;
                    continue;
                }

                var surface = surfaces[i];
                if (!surfaceIds[i].IsValid ||
                    surface == null ||
                    !surface.IsInitialized ||
                    !IsFinite(surface.Wetness01) ||
                    surface.Scheduler == null ||
                    !surface.Scheduler.HasSimulationAuthority)
                {
                    continue;
                }

                var quantized = QuantizeWetness(surface.Wetness01);
                if (!client.HasBaseline[i] ||
                    client.States[i] != surface.State ||
                    AbsDifference(client.Wetness[i], quantized) >= deltaThreshold ||
                    HasReached(
                        serverTick,
                        unchecked(client.LastConfirmedTicks[i] + fullRefreshIntervalTicks)))
                {
                    count++;
                }
            }

            return count;
        }

        public bool TryApplySnapshot(in SurfaceDeltaSnapshot snapshot)
        {
            if (!IsSnapshotValid(in snapshot))
            {
                DroppedSnapshotCount++;
                return false;
            }

            var surfaceIndex = FindSurfaceIndex(snapshot.SurfaceId);
            if (surfaceIndex < 0)
            {
                return StorePendingSnapshot(in snapshot);
            }

            if (TryGetPendingSnapshot(snapshot.SurfaceId, out var newerPending) &&
                (!NetworkProtocol.IsNewerSequence(
                     snapshot.Header.Sequence,
                     newerPending.Header.Sequence) ||
                 !NetworkProtocol.IsNewerSequence(
                     snapshot.Header.ServerTick,
                     newerPending.Header.ServerTick)))
            {
                DroppedSnapshotCount++;
                return false;
            }

            if (!IsNewerThanAccepted(surfaceIndex, in snapshot))
            {
                DroppedSnapshotCount++;
                return false;
            }

            if (TryApplyToSurface(surfaceIndex, in snapshot))
            {
                RecordAccepted(surfaceIndex, in snapshot);
                return true;
            }

            if (surfaces[surfaceIndex] != null &&
                surfaces[surfaceIndex].Scheduler != null &&
                surfaces[surfaceIndex].Scheduler.HasSimulationAuthority)
            {
                DroppedSnapshotCount++;
                return false;
            }

            return StorePendingSnapshot(in snapshot);
        }

        public void TickPendingStates(float deltaTime)
        {
            if (!IsFinite(deltaTime) || deltaTime <= 0f)
            {
                return;
            }

            for (var i = 0; i < pendingStates.Length; i++)
            {
                var pending = pendingStates[i];
                if (!pending.IsPending)
                {
                    continue;
                }

                var surfaceIndex = FindSurfaceIndex(pending.Snapshot.SurfaceId);
                if (surfaceIndex >= 0 &&
                    !IsNewerThanAccepted(surfaceIndex, in pending.Snapshot))
                {
                    pendingStates[i] = default;
                    PendingStateCount--;
                    DroppedSnapshotCount++;
                    continue;
                }

                if (surfaceIndex >= 0 &&
                    TryApplyToSurface(surfaceIndex, in pending.Snapshot))
                {
                    RecordAccepted(surfaceIndex, in pending.Snapshot);
                    if (pendingStates[i].IsPending)
                    {
                        pendingStates[i] = default;
                        PendingStateCount--;
                    }
                    continue;
                }

                pending.AgeSeconds += deltaTime;
                if (pending.AgeSeconds >= profile.PendingStateTimeoutSeconds)
                {
                    var timedOutSnapshot = pending.Snapshot;
                    pendingStates[i] = default;
                    PendingStateCount--;
                    PendingTimeoutCount++;
                    PublishSafeReset(in timedOutSnapshot);
                }
                else
                {
                    pendingStates[i] = pending;
                }
            }
        }

        private bool StorePendingSnapshot(in SurfaceDeltaSnapshot snapshot)
        {
            for (var i = 0; i < pendingStates.Length; i++)
            {
                if (!pendingStates[i].IsPending ||
                    pendingStates[i].Snapshot.SurfaceId != snapshot.SurfaceId)
                {
                    continue;
                }

                var current = pendingStates[i].Snapshot;
                if (!NetworkProtocol.IsNewerSequence(
                        snapshot.Header.Sequence,
                        current.Header.Sequence) ||
                    !NetworkProtocol.IsNewerSequence(
                        snapshot.Header.ServerTick,
                        current.Header.ServerTick))
                {
                    DroppedSnapshotCount++;
                    return false;
                }

                pendingStates[i] = new PendingSurfaceState
                {
                    Snapshot = snapshot,
                    AgeSeconds = pendingStates[i].AgeSeconds,
                    IsPending = true,
                };
                return true;
            }

            for (var i = 0; i < pendingStates.Length; i++)
            {
                if (pendingStates[i].IsPending)
                {
                    continue;
                }

                pendingStates[i] = new PendingSurfaceState
                {
                    Snapshot = snapshot,
                    AgeSeconds = 0f,
                    IsPending = true,
                };
                PendingStateCount++;
                return true;
            }

            DroppedSnapshotCount++;
            return false;
        }

        private void PublishSafeReset(in SurfaceDeltaSnapshot timedOutSnapshot)
        {
            var header = timedOutSnapshot.Header;
            var surfaceId = timedOutSnapshot.SurfaceId;
            var cleanup = new SurfaceDeltaSnapshot(
                in header,
                in surfaceId,
                0,
                SurfaceState.Dry,
                true);
            var surfaceIndex = FindSurfaceIndex(surfaceId);
            if (surfaceIndex >= 0 && TryApplyToSurface(surfaceIndex, in cleanup))
            {
                RecordAccepted(surfaceIndex, in cleanup);
            }

            try
            {
                ReplicatedStateReset?.Invoke(cleanup);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private bool TryGetPendingSnapshot(
            in NetworkObjectId surfaceId,
            out SurfaceDeltaSnapshot snapshot)
        {
            for (var i = 0; i < pendingStates.Length; i++)
            {
                if (pendingStates[i].IsPending &&
                    pendingStates[i].Snapshot.SurfaceId == surfaceId)
                {
                    snapshot = pendingStates[i].Snapshot;
                    return true;
                }
            }

            snapshot = default;
            return false;
        }

        private void ResolvePendingState(int surfaceIndex)
        {
            for (var i = 0; i < pendingStates.Length; i++)
            {
                var pending = pendingStates[i];
                if (!pending.IsPending ||
                    pending.Snapshot.SurfaceId != surfaceIds[surfaceIndex] ||
                    !IsNewerThanAccepted(surfaceIndex, in pending.Snapshot) ||
                    !TryApplyToSurface(surfaceIndex, in pending.Snapshot))
                {
                    continue;
                }

                RecordAccepted(surfaceIndex, in pending.Snapshot);
                if (pendingStates[i].IsPending)
                {
                    pendingStates[i] = default;
                    PendingStateCount--;
                }
            }
        }

        private bool TryApplyToSurface(
            int surfaceIndex,
            in SurfaceDeltaSnapshot snapshot)
        {
            var surface = surfaces[surfaceIndex];
            if (surface == null)
            {
                return false;
            }

            var wetness = snapshot.QuantizedWetness / (float)ushort.MaxValue;
            var state = new SurfaceWetnessState(
                snapshot.Header.ServerTick,
                snapshot.SurfaceId.Value,
                wetness,
                snapshot.State,
                false,
                true,
                true);
            return surface.TryApplyReplicatedState(in state);
        }

        private bool IsNewerThanAccepted(
            int surfaceIndex,
            in SurfaceDeltaSnapshot snapshot)
        {
            return !hasReceivedSequence[surfaceIndex] ||
                   (NetworkProtocol.IsNewerSequence(
                        snapshot.Header.Sequence,
                        receivedSequences[surfaceIndex]) &&
                    NetworkProtocol.IsNewerSequence(
                        snapshot.Header.ServerTick,
                        receivedTicks[surfaceIndex]));
        }

        private void RecordAccepted(
            int surfaceIndex,
            in SurfaceDeltaSnapshot snapshot)
        {
            hasReceivedSequence[surfaceIndex] = true;
            receivedSequences[surfaceIndex] = snapshot.Header.Sequence;
            receivedTicks[surfaceIndex] = snapshot.Header.ServerTick;
            for (var i = 0; i < pendingStates.Length; i++)
            {
                if (!pendingStates[i].IsPending ||
                    pendingStates[i].Snapshot.SurfaceId != snapshot.SurfaceId)
                {
                    continue;
                }

                var pending = pendingStates[i].Snapshot;
                if (!NetworkProtocol.IsNewerSequence(
                        pending.Header.Sequence,
                        snapshot.Header.Sequence) ||
                    !NetworkProtocol.IsNewerSequence(
                        pending.Header.ServerTick,
                        snapshot.Header.ServerTick))
                {
                    pendingStates[i] = default;
                    PendingStateCount--;
                }
            }
        }

        private void RemoveSurfaceAt(int surfaceIndex)
        {
            var removedId = surfaceIds[surfaceIndex];
            surfaceIds[surfaceIndex] = default;
            surfaces[surfaceIndex] = null;
            receivedSequences[surfaceIndex] = 0U;
            receivedTicks[surfaceIndex] = 0U;
            hasReceivedSequence[surfaceIndex] = false;
            surfaceCount = Mathf.Max(0, surfaceCount - 1);

            for (var i = 0; i < clientCount; i++)
            {
                var client = clients[i];
                client.HasBaseline[surfaceIndex] = false;
                if (client.HasPendingDelivery &&
                    client.PendingSnapshot.SurfaceId == removedId)
                {
                    client.HasPendingDelivery = false;
                    client.PendingSnapshot = default;
                }
            }

            for (var i = 0; i < pendingStates.Length; i++)
            {
                if (pendingStates[i].IsPending &&
                    pendingStates[i].Snapshot.SurfaceId == removedId)
                {
                    pendingStates[i] = default;
                    PendingStateCount--;
                }
            }
        }

        private int FindFreeSurfaceIndex()
        {
            for (var i = 0; i < surfaceIds.Length; i++)
            {
                if (!surfaceIds[i].IsValid)
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindSurfaceIndex(in NetworkObjectId surfaceId)
        {
            for (var i = 0; i < surfaceIds.Length; i++)
            {
                if (surfaceIds[i] == surfaceId)
                {
                    return i;
                }
            }

            return -1;
        }

        private int FindClientIndex(ulong peerId)
        {
            for (var i = 0; i < clientCount; i++)
            {
                if (clients[i].PeerId == peerId)
                {
                    return i;
                }
            }

            return -1;
        }

        private bool IsSnapshotValid(in SurfaceDeltaSnapshot snapshot)
        {
            var header = snapshot.Header;
            return IsHeaderValid(in header) &&
                   snapshot.SurfaceId.IsValid &&
                   snapshot.SurfaceId.SessionEpoch == sessionEpoch &&
                   (byte)snapshot.State <= (byte)SurfaceState.Saturated;
        }

        private bool IsHeaderValid(in SnapshotHeader header)
        {
            return profile != null &&
                   header.IsValid &&
                   header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   header.SessionEpoch == sessionEpoch;
        }

        private static ushort QuantizeWetness(float wetness)
        {
            if (!IsFinite(wetness))
            {
                return 0;
            }

            return (ushort)Mathf.Clamp(
                Mathf.RoundToInt(Mathf.Clamp01(wetness) * ushort.MaxValue),
                ushort.MinValue,
                ushort.MaxValue);
        }

        private static int AbsDifference(ushort first, ushort second)
        {
            return Mathf.Abs((int)first - second);
        }

        private static bool HasReached(uint current, uint target)
        {
            return current == target || NetworkProtocol.IsNewerSequence(current, target);
        }

        private static bool HeadersMatch(
            in SnapshotHeader current,
            in SnapshotHeader expected)
        {
            return current.ProtocolVersion == expected.ProtocolVersion &&
                   current.SessionEpoch == expected.SessionEpoch &&
                   current.ServerTick == expected.ServerTick &&
                   current.Sequence == expected.Sequence;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
