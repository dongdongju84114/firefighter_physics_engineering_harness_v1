using System;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Interaction;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class GripSnapshotReplicator : MonoBehaviour
    {
        private struct PendingGripState
        {
            public GripSnapshot Snapshot;
            public float AgeSeconds;
            public bool IsPending;
        }

        private NetworkObjectId[] registeredTargetIds = Array.Empty<NetworkObjectId>();
        private GrippableBody[] registeredTargets = Array.Empty<GrippableBody>();
        private readonly GripSnapshot[] appliedSnapshots = new GripSnapshot[2];
        private readonly PendingGripState[] pendingStates = new PendingGripState[2];
        private readonly uint[] lastSequences = new uint[2];
        private readonly uint[] lastServerTicks = new uint[2];
        private readonly bool[] hasSequence = new bool[2];
        private readonly bool[] hasAppliedState = new bool[2];
        private NetworkObjectId characterId;
        private float pendingTimeoutSeconds = NetworkPhysicsProfile.DefaultPendingStateTimeoutSeconds;
        private int registeredTargetCount;

        public NetworkObjectId CharacterId => characterId;
        public int PendingStateCount =>
            (pendingStates[0].IsPending ? 1 : 0) +
            (pendingStates[1].IsPending ? 1 : 0);
        public int DroppedSnapshotCount { get; private set; }
        public int PendingTimeoutCount { get; private set; }
        public int TargetDespawnCleanupCount { get; private set; }

        public event Action<GripSnapshot> ReplicatedStateChanged;

        public bool Configure(
            in NetworkObjectId networkCharacterId,
            NetworkPhysicsProfile profile,
            int maximumRegisteredTargets = 64)
        {
            if (!networkCharacterId.IsValid ||
                profile == null ||
                maximumRegisteredTargets < 1)
            {
                return false;
            }

            characterId = networkCharacterId;
            pendingTimeoutSeconds = profile.PendingStateTimeoutSeconds;
            registeredTargetIds = new NetworkObjectId[maximumRegisteredTargets];
            registeredTargets = new GrippableBody[maximumRegisteredTargets];
            registeredTargetCount = 0;
            ResetReplicatedState();
            DroppedSnapshotCount = 0;
            PendingTimeoutCount = 0;
            TargetDespawnCleanupCount = 0;
            return true;
        }

        public bool RegisterTarget(in NetworkObjectId targetId, GrippableBody target)
        {
            if (!characterId.IsValid ||
                !targetId.IsValid ||
                targetId.SessionEpoch != characterId.SessionEpoch ||
                target == null ||
                target.StableId != targetId.Value)
            {
                return false;
            }

            for (var i = registeredTargetCount - 1; i >= 0; i--)
            {
                var current = registeredTargetIds[i];
                if (current == targetId)
                {
                    registeredTargets[i] = target;
                    ResolvePendingStates();
                    return true;
                }

                // A reused value must retire its old generation before the new generation can
                // satisfy any pending snapshot.
                if (current.SessionEpoch == targetId.SessionEpoch &&
                    current.Value == targetId.Value)
                {
                    RemoveTargetAt(i, true);
                }
            }

            if (registeredTargetCount >= registeredTargetIds.Length)
            {
                return false;
            }

            registeredTargetIds[registeredTargetCount] = targetId;
            registeredTargets[registeredTargetCount] = target;
            registeredTargetCount++;
            ResolvePendingStates();
            return true;
        }

        public bool UnregisterTarget(in NetworkObjectId targetId)
        {
            for (var i = 0; i < registeredTargetCount; i++)
            {
                if (registeredTargetIds[i] == targetId)
                {
                    RemoveTargetAt(i, true);
                    return true;
                }
            }

            return false;
        }

        public bool TryCreateSnapshot(
            in SnapshotHeader header,
            HandGripController controller,
            out GripSnapshot snapshot)
        {
            snapshot = default;
            if (!IsHeaderValid(in header) || controller == null)
            {
                return false;
            }

            var role = ToNetworkRole(controller.State);
            var targetId = default(NetworkObjectId);
            var localAnchor = Vector3.zero;
            if (role != GripNetworkRole.None)
            {
                if (!TryFindRegisteredId(controller.ActiveTargetId, out targetId))
                {
                    return false;
                }

                localAnchor = controller.ActiveCandidate.LocalAnchor;
                if (!IsFinite(localAnchor))
                {
                    return false;
                }
            }

            var stamina = (byte)Mathf.Clamp(
                Mathf.RoundToInt(controller.Telemetry.Stamina),
                byte.MinValue,
                byte.MaxValue);
            snapshot = new GripSnapshot(
                in header,
                in characterId,
                controller.Hand,
                role,
                controller.State,
                in targetId,
                localAnchor,
                stamina);
            return true;
        }

        public bool TryApplySnapshot(in GripSnapshot snapshot)
        {
            if (!IsSnapshotValid(in snapshot))
            {
                DroppedSnapshotCount++;
                return false;
            }

            var handIndex = (int)snapshot.Hand;
            if (hasSequence[handIndex] &&
                (!NetworkProtocol.IsNewerSequence(
                     snapshot.Header.Sequence,
                     lastSequences[handIndex]) ||
                 !NetworkProtocol.IsNewerSequence(
                     snapshot.Header.ServerTick,
                     lastServerTicks[handIndex])))
            {
                DroppedSnapshotCount++;
                return false;
            }

            hasSequence[handIndex] = true;
            lastSequences[handIndex] = snapshot.Header.Sequence;
            lastServerTicks[handIndex] = snapshot.Header.ServerTick;
            if (RequiresTarget(snapshot.Role) && !TryResolveTarget(snapshot.TargetId, out _))
            {
                var previousPending = pendingStates[handIndex];
                var preservedAge = previousPending.IsPending &&
                                   previousPending.Snapshot.TargetId == snapshot.TargetId
                    ? previousPending.AgeSeconds
                    : 0f;
                pendingStates[handIndex] = new PendingGripState
                {
                    Snapshot = snapshot,
                    AgeSeconds = preservedAge,
                    IsPending = true,
                };
                return true;
            }

            pendingStates[handIndex] = default;
            ApplyState(handIndex, in snapshot);
            return true;
        }

        public void TickPendingStates(float deltaTime)
        {
            CleanupDestroyedTargets();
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

                if (TryResolveTarget(pending.Snapshot.TargetId, out _))
                {
                    pendingStates[i] = default;
                    ApplyState(i, in pending.Snapshot);
                    continue;
                }

                pending.AgeSeconds += deltaTime;
                if (pending.AgeSeconds >= pendingTimeoutSeconds)
                {
                    var timedOutSnapshot = pending.Snapshot;
                    var timedOutHeader = timedOutSnapshot.Header;
                    pendingStates[i] = default;
                    PendingTimeoutCount++;
                    ApplySafeIdle(
                        i,
                        in timedOutHeader,
                        timedOutSnapshot.Stamina);
                }
                else
                {
                    pendingStates[i] = pending;
                }
            }
        }

        public bool TryGetAppliedState(HandSide hand, out GripSnapshot snapshot)
        {
            var index = (int)hand;
            if (index < 0 || index >= appliedSnapshots.Length || !hasAppliedState[index])
            {
                snapshot = default;
                return false;
            }

            snapshot = appliedSnapshots[index];
            return true;
        }

        public void ResetReplicatedState()
        {
            for (var i = 0; i < appliedSnapshots.Length; i++)
            {
                appliedSnapshots[i] = default;
                pendingStates[i] = default;
                lastSequences[i] = 0U;
                lastServerTicks[i] = 0U;
                hasSequence[i] = false;
                hasAppliedState[i] = false;
            }
        }

        private void ResolvePendingStates()
        {
            for (var i = 0; i < pendingStates.Length; i++)
            {
                var pending = pendingStates[i];
                if (!pending.IsPending ||
                    !TryResolveTarget(pending.Snapshot.TargetId, out _))
                {
                    continue;
                }

                pendingStates[i] = default;
                ApplyState(i, in pending.Snapshot);
            }
        }

        private void RemoveTargetAt(int index, bool clearAppliedState)
        {
            var removedId = registeredTargetIds[index];
            for (var i = index; i < registeredTargetCount - 1; i++)
            {
                registeredTargetIds[i] = registeredTargetIds[i + 1];
                registeredTargets[i] = registeredTargets[i + 1];
            }

            registeredTargetCount--;
            registeredTargetIds[registeredTargetCount] = default;
            registeredTargets[registeredTargetCount] = null;

            if (!clearAppliedState)
            {
                return;
            }

            for (var handIndex = 0; handIndex < appliedSnapshots.Length; handIndex++)
            {
                if (hasAppliedState[handIndex] &&
                    appliedSnapshots[handIndex].TargetId == removedId)
                {
                    var previous = appliedSnapshots[handIndex];
                    var previousHeader = previous.Header;
                    var emptyTarget = default(NetworkObjectId);
                    var cleanup = new GripSnapshot(
                        in previousHeader,
                        in characterId,
                        (HandSide)handIndex,
                        GripNetworkRole.None,
                        GripState.Idle,
                        in emptyTarget,
                        Vector3.zero,
                        previous.Stamina);
                    appliedSnapshots[handIndex] = cleanup;
                    hasAppliedState[handIndex] = true;
                    TargetDespawnCleanupCount++;
                    PublishStateChanged(in cleanup);
                }

                if (pendingStates[handIndex].IsPending &&
                    pendingStates[handIndex].Snapshot.TargetId == removedId)
                {
                    pendingStates[handIndex] = default;
                }
            }
        }

        private void ApplyState(int handIndex, in GripSnapshot snapshot)
        {
            appliedSnapshots[handIndex] = snapshot;
            hasAppliedState[handIndex] = true;
            PublishStateChanged(in snapshot);
        }

        private void ApplySafeIdle(
            int handIndex,
            in SnapshotHeader header,
            byte stamina)
        {
            var emptyTarget = default(NetworkObjectId);
            var cleanup = new GripSnapshot(
                in header,
                in characterId,
                (HandSide)handIndex,
                GripNetworkRole.None,
                GripState.Idle,
                in emptyTarget,
                Vector3.zero,
                stamina);
            ApplyState(handIndex, in cleanup);
        }

        private void CleanupDestroyedTargets()
        {
            for (var i = registeredTargetCount - 1; i >= 0; i--)
            {
                if (registeredTargets[i] == null)
                {
                    RemoveTargetAt(i, true);
                }
            }
        }

        private void PublishStateChanged(in GripSnapshot snapshot)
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

        private bool TryResolveTarget(in NetworkObjectId targetId, out GrippableBody target)
        {
            for (var i = 0; i < registeredTargetCount; i++)
            {
                if (registeredTargetIds[i] == targetId && registeredTargets[i] != null)
                {
                    target = registeredTargets[i];
                    return true;
                }
            }

            target = null;
            return false;
        }

        private bool TryFindRegisteredId(ulong featureStableId, out NetworkObjectId targetId)
        {
            for (var i = 0; i < registeredTargetCount; i++)
            {
                if (registeredTargetIds[i].Value == featureStableId &&
                    registeredTargets[i] != null)
                {
                    targetId = registeredTargetIds[i];
                    return true;
                }
            }

            targetId = default;
            return false;
        }

        private bool IsSnapshotValid(in GripSnapshot snapshot)
        {
            var header = snapshot.Header;
            if (!IsHeaderValid(in header) ||
                snapshot.CharacterId != characterId ||
                (snapshot.Hand != HandSide.Left && snapshot.Hand != HandSide.Right) ||
                (byte)snapshot.State > (byte)GripState.Cooldown ||
                !IsFinite(snapshot.LocalAnchor))
            {
                return false;
            }

            var requiresTarget = RequiresTarget(snapshot.Role);
            var emptyTargetId = default(NetworkObjectId);
            if (requiresTarget != snapshot.TargetId.IsValid ||
                (!requiresTarget && snapshot.TargetId != emptyTargetId) ||
                (!requiresTarget && snapshot.LocalAnchor != Vector3.zero) ||
                (snapshot.TargetId.IsValid &&
                 snapshot.TargetId.SessionEpoch != characterId.SessionEpoch))
            {
                return false;
            }

            return snapshot.Role switch
            {
                GripNetworkRole.None =>
                    snapshot.State != GripState.LatchedPrimary &&
                    snapshot.State != GripState.LatchedSecondary,
                GripNetworkRole.Primary => snapshot.State == GripState.LatchedPrimary,
                GripNetworkRole.Secondary => snapshot.State == GripState.LatchedSecondary,
                _ => false,
            };
        }

        private bool IsHeaderValid(in SnapshotHeader header)
        {
            return characterId.IsValid &&
                   header.IsValid &&
                   header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   header.SessionEpoch == characterId.SessionEpoch;
        }

        private static GripNetworkRole ToNetworkRole(GripState state)
        {
            return state switch
            {
                GripState.LatchedPrimary => GripNetworkRole.Primary,
                GripState.LatchedSecondary => GripNetworkRole.Secondary,
                _ => GripNetworkRole.None,
            };
        }

        private static bool RequiresTarget(GripNetworkRole role)
        {
            return role == GripNetworkRole.Primary || role == GripNetworkRole.Secondary;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
