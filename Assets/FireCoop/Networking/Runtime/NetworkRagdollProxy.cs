using System;
using FireCoop.Core.Networking;
using FireCoop.Ragdoll;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class NetworkRagdollProxy : MonoBehaviour
    {
        private struct BufferedFrame
        {
            public uint Tick;
            public uint Sequence;
            public Vector3 RootPosition;
            public Quaternion RootRotation;
            public Vector3 RootLinearVelocity;
            public Vector3 RootAngularVelocity;
            public int RotationOffset;
            public RagdollCorrectionFlags CorrectionFlags;
        }

        [SerializeField]
        private RagdollRigRuntime rigRuntime;

        [SerializeField]
        private NetworkPhysicsProfile profile;

        private BufferedFrame[] frames = Array.Empty<BufferedFrame>();
        private Quaternion[] bufferedRotations = Array.Empty<Quaternion>();
        private byte[] bufferedSleepingFlags = Array.Empty<byte>();
        private Quaternion[] interpolatedRotations = Array.Empty<Quaternion>();
        private bool[] hierarchyApplied = Array.Empty<bool>();
        private NetworkObjectId characterId;
        private INetworkClock networkClock;
        private uint rigMappingHash;
        private ushort rigMappingVersion;
        private uint lastReceivedSequence;
        private uint lastReceivedTick;
        private int frameStart;
        private int frameCount;
        private int boneCount;
        private int rootBoneIndex = -1;
        private bool hasReceivedSnapshot;
        private bool hasAppliedPose;
        private Vector3 lastAppliedRootPosition;
        private Quaternion lastAppliedRootRotation = Quaternion.identity;

        public NetworkObjectId CharacterId => characterId;
        public uint RigMappingHash => rigMappingHash;
        public ushort RigMappingVersion => rigMappingVersion;
        public int BufferedSnapshotCount => frameCount;
        public int DroppedSnapshotCount { get; private set; }
        public int MappingMismatchCount { get; private set; }
        public int TeleportResetCount { get; private set; }
        public int AuthorityViolationCount { get; private set; }
        public uint LastReceivedSequence => lastReceivedSequence;
        public uint LastReceivedTick => lastReceivedTick;
        public bool IsConfigured =>
            characterId.IsValid &&
            rigRuntime != null &&
            rigRuntime.IsInitialized &&
            profile != null &&
            boneCount > 0;

        private void Update()
        {
            if (networkClock != null)
            {
                ApplyPresentation(networkClock.EstimatedServerTick);
            }
        }

        public bool Configure(
            in NetworkObjectId networkCharacterId,
            RagdollRigRuntime runtime,
            NetworkPhysicsProfile networkProfile,
            INetworkClock clock = null,
            ushort mappingVersion = 1)
        {
            characterId = networkCharacterId;
            rigRuntime = runtime;
            profile = networkProfile;
            networkClock = clock;
            rigMappingVersion = mappingVersion == 0 ? (ushort)1 : mappingVersion;
            rootBoneIndex = -1;
            boneCount = 0;
            rigMappingHash = 0U;
            ResetState();

            if (!networkCharacterId.IsValid ||
                runtime == null ||
                !runtime.IsInitialized ||
                networkProfile == null ||
                !networkProfile.IsValid(out _))
            {
                return false;
            }

            var bones = runtime.Bones;
            if (bones == null ||
                bones.Length == 0 ||
                bones.Length > networkProfile.MaximumRagdollBones)
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null || bones[i].Body == null)
                {
                    return false;
                }

                if (bones[i].ParentIndex < -1 ||
                    bones[i].ParentIndex >= bones.Length ||
                    (bones[i].ParentIndex >= 0 && bones[i].Joint == null))
                {
                    return false;
                }

                if (bones[i].ParentIndex == -1)
                {
                    if (rootBoneIndex >= 0)
                    {
                        return false;
                    }

                    rootBoneIndex = i;
                }
            }

            if (rootBoneIndex < 0)
            {
                return false;
            }

            boneCount = bones.Length;
            var capacity = networkProfile.SnapshotBufferCapacity;
            frames = new BufferedFrame[capacity];
            bufferedRotations = new Quaternion[capacity * boneCount];
            bufferedSleepingFlags = new byte[capacity * boneCount];
            interpolatedRotations = new Quaternion[boneCount];
            hierarchyApplied = new bool[boneCount];
            rigMappingHash = RagdollSnapshotSampler.CalculateRigMappingHash(
                bones,
                rigMappingVersion);
            if (rigMappingHash == 0U)
            {
                return false;
            }

            MakeBodiesKinematic(bones);
            return true;
        }

        public bool TryAcceptSnapshot(in RagdollSnapshot snapshot)
        {
            if (!IsConfigured ||
                !CanApplyProxyPose() ||
                !IsValidSnapshot(in snapshot))
            {
                DroppedSnapshotCount++;
                return false;
            }

            if (snapshot.RigMappingHash != rigMappingHash ||
                snapshot.RigMappingVersion != rigMappingVersion)
            {
                MappingMismatchCount++;
                DroppedSnapshotCount++;
                return false;
            }

            if (hasReceivedSnapshot &&
                (!NetworkProtocol.IsNewerSequence(
                     snapshot.Header.Sequence,
                     lastReceivedSequence) ||
                 !NetworkProtocol.IsNewerSequence(
                     snapshot.Header.ServerTick,
                     lastReceivedTick)))
            {
                DroppedSnapshotCount++;
                return false;
            }

            var mustReset = (snapshot.CorrectionFlags &
                             (RagdollCorrectionFlags.Teleport |
                              RagdollCorrectionFlags.AuthorityReset)) != 0;
            if (!mustReset && hasAppliedPose)
            {
                mustReset = Vector3.Distance(
                                lastAppliedRootPosition,
                                snapshot.RootPosition) >
                            profile.TeleportDistanceThreshold ||
                            Quaternion.Angle(
                                lastAppliedRootRotation,
                                snapshot.RootRotation) >
                            profile.TeleportAngleThreshold;
            }

            if (mustReset)
            {
                ClearFrames();
                TeleportResetCount++;
            }

            AppendSnapshot(in snapshot);
            hasReceivedSnapshot = true;
            lastReceivedSequence = snapshot.Header.Sequence;
            lastReceivedTick = snapshot.Header.ServerTick;

            if (mustReset || !hasAppliedPose)
            {
                if (!ApplyFrame(GetFrameIndex(frameCount - 1)))
                {
                    DroppedSnapshotCount++;
                    return false;
                }
            }

            return true;
        }

        public bool ApplyPresentation(uint estimatedServerTick)
        {
            if (!IsConfigured || frameCount == 0)
            {
                return false;
            }

            var delay = (uint)profile.InterpolationDelayTicks;
            var targetTick = unchecked(estimatedServerTick - delay);
            var firstIndex = GetFrameIndex(0);
            var previousIndex = firstIndex;
            var nextIndex = -1;

            if (IsTickAtOrBefore(targetTick, frames[firstIndex].Tick))
            {
                return ApplyFrame(firstIndex);
            }

            for (var i = 1; i < frameCount; i++)
            {
                var candidateIndex = GetFrameIndex(i);
                if (IsTickAtOrBefore(targetTick, frames[candidateIndex].Tick))
                {
                    nextIndex = candidateIndex;
                    break;
                }

                previousIndex = candidateIndex;
            }

            if (nextIndex < 0)
            {
                return ApplyFrame(previousIndex);
            }

            var previous = frames[previousIndex];
            var next = frames[nextIndex];
            var span = unchecked(next.Tick - previous.Tick);
            var elapsed = unchecked(targetTick - previous.Tick);
            var alpha = span > 0U ? Mathf.Clamp01((float)elapsed / span) : 0f;
            return ApplyInterpolated(previousIndex, nextIndex, alpha);
        }

        public void ClearSnapshotBuffer()
        {
            ClearFrames();
        }

        private bool IsValidSnapshot(in RagdollSnapshot snapshot)
        {
            const RagdollCorrectionFlags knownCorrectionFlags =
                RagdollCorrectionFlags.Teleport |
                RagdollCorrectionFlags.AuthorityReset |
                RagdollCorrectionFlags.FullState;
            if (!snapshot.Header.IsValid ||
                snapshot.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                snapshot.Header.SessionEpoch != characterId.SessionEpoch ||
                snapshot.CharacterId != characterId ||
                (byte)snapshot.Mode > (byte)FireCoop.Core.Ragdoll.RagdollMode.Recovering ||
                (snapshot.CorrectionFlags & ~knownCorrectionFlags) != 0 ||
                !snapshot.HasValidBuffers ||
                snapshot.BoneCount != boneCount ||
                !IsFinite(snapshot.RootPosition) ||
                !IsValidRotation(snapshot.RootRotation) ||
                !IsFinite(snapshot.RootLinearVelocity) ||
                !IsFinite(snapshot.RootAngularVelocity))
            {
                return false;
            }

            for (var i = 0; i < boneCount; i++)
            {
                if (!IsValidRotation(snapshot.BoneLocalRotations[i]) ||
                    snapshot.BoneSleepingFlags[i] > 1)
                {
                    return false;
                }
            }

            return true;
        }

        private void AppendSnapshot(in RagdollSnapshot snapshot)
        {
            int slotIndex;
            if (frameCount < frames.Length)
            {
                slotIndex = (frameStart + frameCount) % frames.Length;
                frameCount++;
            }
            else
            {
                slotIndex = frameStart;
                frameStart = (frameStart + 1) % frames.Length;
            }

            var rotationOffset = slotIndex * boneCount;
            for (var i = 0; i < boneCount; i++)
            {
                bufferedRotations[rotationOffset + i] =
                    snapshot.BoneLocalRotations[i].normalized;
                bufferedSleepingFlags[rotationOffset + i] =
                    snapshot.BoneSleepingFlags[i];
            }

            frames[slotIndex] = new BufferedFrame
            {
                Tick = snapshot.Header.ServerTick,
                Sequence = snapshot.Header.Sequence,
                RootPosition = snapshot.RootPosition,
                RootRotation = snapshot.RootRotation.normalized,
                RootLinearVelocity = snapshot.RootLinearVelocity,
                RootAngularVelocity = snapshot.RootAngularVelocity,
                RotationOffset = rotationOffset,
                CorrectionFlags = snapshot.CorrectionFlags,
            };
        }

        private bool ApplyFrame(int frameIndex)
        {
            var frame = frames[frameIndex];
            for (var i = 0; i < boneCount; i++)
            {
                interpolatedRotations[i] =
                    bufferedRotations[frame.RotationOffset + i];
            }

            return ApplyPose(frame.RootPosition, frame.RootRotation);
        }

        private bool ApplyInterpolated(int previousIndex, int nextIndex, float alpha)
        {
            var previous = frames[previousIndex];
            var next = frames[nextIndex];
            for (var i = 0; i < boneCount; i++)
            {
                interpolatedRotations[i] = Quaternion.SlerpUnclamped(
                    bufferedRotations[previous.RotationOffset + i],
                    bufferedRotations[next.RotationOffset + i],
                    alpha);
            }

            return ApplyPose(
                Vector3.LerpUnclamped(
                    previous.RootPosition,
                    next.RootPosition,
                    alpha),
                Quaternion.SlerpUnclamped(
                    previous.RootRotation,
                    next.RootRotation,
                    alpha));
        }

        private bool ApplyPose(Vector3 rootPosition, Quaternion rootRotation)
        {
            if (!CanApplyProxyPose())
            {
                return false;
            }

            var bones = rigRuntime.Bones;
            Array.Clear(hierarchyApplied, 0, hierarchyApplied.Length);

            var root = bones[rootBoneIndex];
            root.Body.position = rootPosition;
            root.Body.rotation = rootRotation;
            if (root.Target != null)
            {
                root.Target.SetPositionAndRotation(rootPosition, rootRotation);
            }

            hierarchyApplied[rootBoneIndex] = true;
            var remaining = boneCount - 1;
            for (var pass = 0; pass < boneCount && remaining > 0; pass++)
            {
                var madeProgress = false;
                for (var i = 0; i < boneCount; i++)
                {
                    if (hierarchyApplied[i])
                    {
                        continue;
                    }

                    var bone = bones[i];
                    if (bone.ParentIndex < 0 || !hierarchyApplied[bone.ParentIndex])
                    {
                        continue;
                    }

                    var parent = bones[bone.ParentIndex];
                    var bodyRotation = parent.Body.rotation * interpolatedRotations[i];
                    var bodyPosition = ResolveChildPosition(parent, bone, bodyRotation);
                    bone.Body.position = bodyPosition;
                    bone.Body.rotation = bodyRotation;
                    if (bone.Target != null)
                    {
                        bone.Target.localRotation = interpolatedRotations[i];
                    }

                    hierarchyApplied[i] = true;
                    remaining--;
                    madeProgress = true;
                }

                if (!madeProgress)
                {
                    break;
                }
            }

            lastAppliedRootPosition = rootPosition;
            lastAppliedRootRotation = rootRotation;
            hasAppliedPose = true;
            return remaining == 0;
        }

        private bool CanApplyProxyPose()
        {
            if (rigRuntime == null || !rigRuntime.IsInitialized)
            {
                return false;
            }

            var bones = rigRuntime.Bones;
            if (bones == null || bones.Length != boneCount)
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (bone == null ||
                    bone.Body == null ||
                    !bone.Body.isKinematic ||
                    bone.ParentIndex < -1 ||
                    bone.ParentIndex >= bones.Length ||
                    (bone.ParentIndex >= 0 && bone.Joint == null) ||
                    (bone.ParentIndex >= 0 &&
                     (bones[bone.ParentIndex] == null ||
                      bones[bone.ParentIndex].Body == null)))
                {
                    AuthorityViolationCount++;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Debug.LogAssertion("NETWORK_PROXY_DYNAMIC_OR_INVALID_RIG", this);
#endif
                    return false;
                }
            }

            return true;
        }

        private static Vector3 ResolveChildPosition(
            RagdollBone parent,
            RagdollBone child,
            Quaternion childRotation)
        {
            if (child.Joint == null)
            {
                return child.Body.position;
            }

            var connectedAnchor = parent.Body.transform.TransformPoint(
                child.Joint.connectedAnchor);
            var scaledAnchor = Vector3.Scale(
                child.Joint.anchor,
                child.Body.transform.lossyScale);
            return connectedAnchor - childRotation * scaledAnchor;
        }

        private void MakeBodiesKinematic(RagdollBone[] bones)
        {
            for (var i = 0; i < bones.Length; i++)
            {
                var body = bones[i].Body;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
            }
        }

        private int GetFrameIndex(int logicalIndex)
        {
            return (frameStart + logicalIndex) % frames.Length;
        }

        private void ClearFrames()
        {
            frameStart = 0;
            frameCount = 0;
        }

        private void ResetState()
        {
            frames = Array.Empty<BufferedFrame>();
            bufferedRotations = Array.Empty<Quaternion>();
            bufferedSleepingFlags = Array.Empty<byte>();
            interpolatedRotations = Array.Empty<Quaternion>();
            hierarchyApplied = Array.Empty<bool>();
            frameStart = 0;
            frameCount = 0;
            hasReceivedSnapshot = false;
            hasAppliedPose = false;
            lastReceivedSequence = 0U;
            lastReceivedTick = 0U;
            DroppedSnapshotCount = 0;
            MappingMismatchCount = 0;
            TeleportResetCount = 0;
            AuthorityViolationCount = 0;
        }

        private static bool IsTickAtOrBefore(uint candidate, uint baseline)
        {
            return candidate == baseline || NetworkProtocol.IsNewerSequence(baseline, candidate);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) &&
                   IsFinite(value.y) &&
                   IsFinite(value.z) &&
                   IsFinite(value.w);
        }

        private static bool IsValidRotation(Quaternion value)
        {
            return IsFinite(value) &&
                   value.x * value.x +
                   value.y * value.y +
                   value.z * value.z +
                   value.w * value.w > 0.000001f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
