using System;
using FireCoop.Core.Hose;
using FireCoop.Core.Networking;
using FireCoop.Hose;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class HoseSnapshotReplicator : MonoBehaviour
    {
        private NetworkObjectId hoseId;
        private NetworkObjectId nozzleId;
        private HoseNozzle registeredNozzle;
        private HoseSnapshot appliedSnapshot;
        private HoseSnapshot pendingSnapshot;
        private float pendingAgeSeconds;
        private float pendingTimeoutSeconds = NetworkPhysicsProfile.DefaultPendingStateTimeoutSeconds;
        private uint lastSequence;
        private uint lastServerTick;
        private bool hasSequence;
        private bool hasAppliedState;
        private bool hasPendingState;

        public NetworkObjectId HoseId => hoseId;
        public NetworkObjectId NozzleId => nozzleId;
        public bool HasAppliedState => hasAppliedState;
        public bool HasPendingState => hasPendingState;
        public byte ReplicatedPressure => hasAppliedState ? appliedSnapshot.Pressure : (byte)0;
        public byte ReplicatedNozzleState =>
            hasAppliedState ? appliedSnapshot.NozzleState : (byte)0;
        public int ReplicatedWobbleSeed =>
            hasAppliedState ? appliedSnapshot.WobbleSeed : 0;
        public uint ReplicatedWobbleTick =>
            hasAppliedState ? appliedSnapshot.WobbleTick : 0U;
        public int DroppedSnapshotCount { get; private set; }
        public int PendingTimeoutCount { get; private set; }
        public int TargetDespawnCleanupCount { get; private set; }

        public event Action<HoseSnapshot> ReplicatedStateChanged;

        public bool Configure(
            in NetworkObjectId networkHoseId,
            in NetworkObjectId networkNozzleId,
            NetworkPhysicsProfile profile)
        {
            if (!networkHoseId.IsValid ||
                !networkNozzleId.IsValid ||
                networkHoseId.SessionEpoch != networkNozzleId.SessionEpoch ||
                profile == null)
            {
                return false;
            }

            hoseId = networkHoseId;
            nozzleId = networkNozzleId;
            pendingTimeoutSeconds = profile.PendingStateTimeoutSeconds;
            registeredNozzle = null;
            ResetReplicatedState();
            DroppedSnapshotCount = 0;
            PendingTimeoutCount = 0;
            TargetDespawnCleanupCount = 0;
            return true;
        }

        public bool RegisterNozzle(in NetworkObjectId networkNozzleId, HoseNozzle nozzle)
        {
            if (networkNozzleId != nozzleId ||
                nozzle == null ||
                nozzle.StableId != networkNozzleId.Value)
            {
                return false;
            }

            registeredNozzle = nozzle;
            ResolvePendingState();
            return true;
        }

        public bool UnregisterNozzle(in NetworkObjectId networkNozzleId)
        {
            if (networkNozzleId != nozzleId || registeredNozzle == null)
            {
                return false;
            }

            registeredNozzle = null;
            if (hasAppliedState && appliedSnapshot.NozzleId == networkNozzleId)
            {
                var previous = appliedSnapshot;
                var previousHeader = previous.Header;
                var cleanup = CreateDisconnectedSnapshot(in previousHeader);
                appliedSnapshot = cleanup;
                hasAppliedState = true;
                TargetDespawnCleanupCount++;
                PublishStateChanged(in cleanup);
            }

            // A later generation must be configured explicitly. Retaining a pending snapshot
            // for the retired generation could bind it to the wrong nozzle.
            if (hasPendingState && pendingSnapshot.NozzleId == networkNozzleId)
            {
                pendingSnapshot = default;
                pendingAgeSeconds = 0f;
                hasPendingState = false;
            }

            return true;
        }

        public bool TryCreateSnapshot(
            in SnapshotHeader header,
            HosePressureController pressureController,
            HoseNozzle nozzle,
            int wobbleSeed,
            uint wobbleTick,
            out HoseSnapshot snapshot)
        {
            snapshot = default;
            if (!IsHeaderValid(in header) ||
                pressureController == null)
            {
                return false;
            }

            if (pressureController.ConnectionState == HoseConnectionState.Disconnected)
            {
                snapshot = CreateDisconnectedSnapshot(in header);
                return true;
            }

            if (nozzle == null || nozzle.StableId != nozzleId.Value)
            {
                return false;
            }

            var pressure = pressureController.CurrentPressure01;
            if (!IsFinite(pressure) || pressure < 0f || pressure > 1f)
            {
                return false;
            }

            var quantizedPressure = (byte)Mathf.Clamp(
                Mathf.RoundToInt(pressure * byte.MaxValue),
                byte.MinValue,
                byte.MaxValue);
            snapshot = new HoseSnapshot(
                in header,
                in hoseId,
                in nozzleId,
                quantizedPressure,
                (byte)pressureController.ConnectionState,
                wobbleSeed,
                wobbleTick);
            return true;
        }

        public bool TryApplySnapshot(in HoseSnapshot snapshot)
        {
            if (!IsSnapshotValid(in snapshot))
            {
                DroppedSnapshotCount++;
                return false;
            }

            if (hasSequence &&
                (!NetworkProtocol.IsNewerSequence(
                     snapshot.Header.Sequence,
                     lastSequence) ||
                 !NetworkProtocol.IsNewerSequence(
                     snapshot.Header.ServerTick,
                     lastServerTick)))
            {
                DroppedSnapshotCount++;
                return false;
            }

            hasSequence = true;
            lastSequence = snapshot.Header.Sequence;
            lastServerTick = snapshot.Header.ServerTick;
            if (IsDisconnectedRepresentation(in snapshot))
            {
                hasPendingState = false;
                pendingSnapshot = default;
                pendingAgeSeconds = 0f;
                ApplyState(in snapshot);
                return true;
            }

            if (registeredNozzle == null)
            {
                var preservedAge = hasPendingState &&
                                   pendingSnapshot.HoseId == snapshot.HoseId &&
                                   pendingSnapshot.NozzleId == snapshot.NozzleId
                    ? pendingAgeSeconds
                    : 0f;
                pendingSnapshot = snapshot;
                pendingAgeSeconds = preservedAge;
                hasPendingState = true;
                return true;
            }

            hasPendingState = false;
            pendingSnapshot = default;
            pendingAgeSeconds = 0f;
            ApplyState(in snapshot);
            return true;
        }

        public void TickPendingState(float deltaTime)
        {
            if (registeredNozzle == null && hasAppliedState &&
                (appliedSnapshot.Pressure != 0 ||
                 appliedSnapshot.NozzleState !=
                 (byte)HoseConnectionState.Disconnected))
            {
                PublishDestroyedNozzleCleanup();
            }

            if (!hasPendingState || !IsFinite(deltaTime) || deltaTime <= 0f)
            {
                return;
            }

            if (registeredNozzle != null)
            {
                ResolvePendingState();
                return;
            }

            pendingAgeSeconds += deltaTime;
            if (pendingAgeSeconds >= pendingTimeoutSeconds)
            {
                var timedOutHeader = pendingSnapshot.Header;
                pendingSnapshot = default;
                pendingAgeSeconds = 0f;
                hasPendingState = false;
                PendingTimeoutCount++;
                var cleanup = CreateDisconnectedSnapshot(in timedOutHeader);
                ApplyState(in cleanup);
            }
        }

        public bool TryGetAppliedState(out HoseSnapshot snapshot)
        {
            snapshot = appliedSnapshot;
            return hasAppliedState;
        }

        public void ResetReplicatedState()
        {
            appliedSnapshot = default;
            pendingSnapshot = default;
            pendingAgeSeconds = 0f;
            lastSequence = 0U;
            lastServerTick = 0U;
            hasSequence = false;
            hasAppliedState = false;
            hasPendingState = false;
        }

        private void ResolvePendingState()
        {
            if (!hasPendingState || registeredNozzle == null)
            {
                return;
            }

            var snapshot = pendingSnapshot;
            pendingSnapshot = default;
            pendingAgeSeconds = 0f;
            hasPendingState = false;
            ApplyState(in snapshot);
        }

        private void ApplyState(in HoseSnapshot snapshot)
        {
            appliedSnapshot = snapshot;
            hasAppliedState = true;
            PublishStateChanged(in snapshot);
        }

        private void PublishDestroyedNozzleCleanup()
        {
            var previous = appliedSnapshot;
            var previousHeader = previous.Header;
            var cleanup = CreateDisconnectedSnapshot(in previousHeader);
            appliedSnapshot = cleanup;
            TargetDespawnCleanupCount++;
            PublishStateChanged(in cleanup);
        }

        private void PublishStateChanged(in HoseSnapshot snapshot)
        {
            try
            {
                ReplicatedStateChanged?.Invoke(snapshot);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private bool IsSnapshotValid(in HoseSnapshot snapshot)
        {
            var header = snapshot.Header;
            if (!IsHeaderValid(in header) ||
                snapshot.NozzleState > (byte)HoseConnectionState.Invalid)
            {
                return false;
            }

            if (IsDisconnectedRepresentation(in snapshot))
            {
                return true;
            }

            return snapshot.HoseId == hoseId &&
                   snapshot.NozzleId == nozzleId &&
                   snapshot.NozzleState != (byte)HoseConnectionState.Disconnected;
        }

        private static bool IsDisconnectedRepresentation(in HoseSnapshot snapshot)
        {
            var emptyId = default(NetworkObjectId);
            return snapshot.HoseId == emptyId &&
                   snapshot.NozzleId == emptyId &&
                   snapshot.Pressure == 0 &&
                   snapshot.NozzleState == (byte)HoseConnectionState.Disconnected &&
                   snapshot.WobbleSeed == 0 &&
                   snapshot.WobbleTick == 0U;
        }

        private static HoseSnapshot CreateDisconnectedSnapshot(
            in SnapshotHeader header)
        {
            var emptyHoseId = default(NetworkObjectId);
            var emptyNozzleId = default(NetworkObjectId);
            return new HoseSnapshot(
                in header,
                in emptyHoseId,
                in emptyNozzleId,
                0,
                (byte)HoseConnectionState.Disconnected,
                0,
                0U);
        }

        private bool IsHeaderValid(in SnapshotHeader header)
        {
            return hoseId.IsValid &&
                   header.IsValid &&
                   header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   header.SessionEpoch == hoseId.SessionEpoch;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
