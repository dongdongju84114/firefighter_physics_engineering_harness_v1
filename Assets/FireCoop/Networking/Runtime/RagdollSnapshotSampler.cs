using System;
using FireCoop.Core.Networking;
using FireCoop.Core.Ragdoll;
using FireCoop.Ragdoll;
using UnityEngine;

namespace FireCoop.Networking
{
    [DisallowMultipleComponent]
    public sealed class RagdollSnapshotSampler : MonoBehaviour
    {
        private const uint HashOffsetBasis = 2166136261U;
        private const uint HashPrime = 16777619U;

        [SerializeField]
        private RagdollRigRuntime rigRuntime;

        [SerializeField]
        private ActiveRagdollPoseDriver ragdollController;

        [SerializeField, Min(1)]
        private int rigMappingVersion = 1;

        private Quaternion[] boneRotationBuffer = Array.Empty<Quaternion>();
        private byte[] sleepingFlagBuffer = Array.Empty<byte>();
        private NetworkObjectId characterId;
        private uint rigMappingHash;
        private int rootBoneIndex = -1;

        public NetworkObjectId CharacterId => characterId;
        public uint RigMappingHash => rigMappingHash;
        public ushort RigMappingVersion => (ushort)rigMappingVersion;
        public int BoneCount => boneRotationBuffer.Length;
        public bool IsConfigured =>
            characterId.IsValid &&
            rigRuntime != null &&
            rigRuntime.IsInitialized &&
            ragdollController != null &&
            rootBoneIndex >= 0;

        // The returned snapshot references these persistent buffers. The bridge must serialize
        // or copy it before the next TrySample call.
        public bool RequiresImmediateSerialization => true;

        public bool Configure(
            in NetworkObjectId networkCharacterId,
            RagdollRigRuntime runtime,
            ActiveRagdollPoseDriver controller,
            ushort mappingVersion = 1)
        {
            characterId = networkCharacterId;
            rigRuntime = runtime;
            ragdollController = controller;
            rigMappingVersion = Mathf.Max(1, mappingVersion);
            rootBoneIndex = -1;
            boneRotationBuffer = Array.Empty<Quaternion>();
            sleepingFlagBuffer = Array.Empty<byte>();

            if (!networkCharacterId.IsValid ||
                runtime == null ||
                !runtime.IsInitialized ||
                controller == null)
            {
                rigMappingHash = 0U;
                return false;
            }

            var bones = runtime.Bones;
            if (bones == null ||
                bones.Length == 0 ||
                bones.Length > NetworkProtocol.MaximumRagdollBones)
            {
                rigMappingHash = 0U;
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null ||
                    bones[i].Body == null ||
                    bones[i].ParentIndex < -1 ||
                    bones[i].ParentIndex >= bones.Length)
                {
                    rigMappingHash = 0U;
                    return false;
                }

                if (bones[i].ParentIndex == -1)
                {
                    if (rootBoneIndex >= 0)
                    {
                        rigMappingHash = 0U;
                        return false;
                    }

                    rootBoneIndex = i;
                }
            }

            if (rootBoneIndex < 0)
            {
                rigMappingHash = 0U;
                return false;
            }

            boneRotationBuffer = new Quaternion[bones.Length];
            sleepingFlagBuffer = new byte[bones.Length];
            rigMappingHash = CalculateRigMappingHash(bones, (ushort)rigMappingVersion);
            return rigMappingHash != 0U;
        }

        public bool TrySample(
            in SnapshotHeader header,
            in GripSnapshot leftGrip,
            in GripSnapshot rightGrip,
            byte stamina,
            in HoseSnapshot hose,
            RagdollCorrectionFlags correctionFlags,
            out RagdollSnapshot snapshot)
        {
            snapshot = default;
            if (!IsConfigured ||
                !header.IsValid ||
                header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                header.SessionEpoch != characterId.SessionEpoch)
            {
                return false;
            }

            var bones = rigRuntime.Bones;
            if (bones.Length != boneRotationBuffer.Length)
            {
                return false;
            }

            var rootBody = bones[rootBoneIndex].Body;
            if (rootBody == null ||
                ragdollController.RootBody != rootBody ||
                !IsFinite(rootBody.position) ||
                !IsValidRotation(rootBody.rotation) ||
                !IsFinite(rootBody.linearVelocity) ||
                !IsFinite(rootBody.angularVelocity))
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                var body = bone.Body;
                if (body == null ||
                    !IsValidRotation(body.rotation) ||
                    (bone.ParentIndex >= 0 &&
                     (bone.ParentIndex >= bones.Length ||
                      bones[bone.ParentIndex] == null ||
                      bones[bone.ParentIndex].Body == null ||
                      !IsValidRotation(bones[bone.ParentIndex].Body.rotation))))
                {
                    return false;
                }

                var localRotation = bone.ParentIndex < 0
                    ? Quaternion.identity
                    : Quaternion.Inverse(bones[bone.ParentIndex].Body.rotation) * body.rotation;
                if (!IsValidRotation(localRotation))
                {
                    return false;
                }

                boneRotationBuffer[i] = localRotation.normalized;
                sleepingFlagBuffer[i] = body.IsSleeping() ? (byte)1 : (byte)0;
            }

            snapshot = new RagdollSnapshot(
                in header,
                in characterId,
                ragdollController.Mode,
                rigMappingHash,
                (ushort)rigMappingVersion,
                rootBody.position,
                rootBody.rotation.normalized,
                rootBody.linearVelocity,
                rootBody.angularVelocity,
                boneRotationBuffer,
                sleepingFlagBuffer,
                bones.Length,
                in leftGrip,
                in rightGrip,
                stamina,
                in hose,
                correctionFlags);
            return true;
        }

        public static uint CalculateRigMappingHash(RagdollBone[] bones, ushort mappingVersion)
        {
            if (mappingVersion == 0 || bones == null || bones.Length == 0)
            {
                return 0U;
            }

            var hash = HashOffsetBasis;
            Hash(ref hash, mappingVersion);
            Hash(ref hash, (uint)bones.Length);
            var rootCount = 0;
            for (var i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (bone == null ||
                    bone.BoneId == 0 ||
                    bone.ParentIndex < -1 ||
                    bone.ParentIndex >= bones.Length)
                {
                    return 0U;
                }

                rootCount += bone.ParentIndex == -1 ? 1 : 0;
                for (var previousIndex = 0; previousIndex < i; previousIndex++)
                {
                    if (bones[previousIndex] == null ||
                        bones[previousIndex].BoneId == bone.BoneId)
                    {
                        return 0U;
                    }
                }

                Hash(ref hash, (uint)i);
                Hash(ref hash, unchecked((uint)bone.BoneId));
                Hash(ref hash, unchecked((uint)bone.ParentIndex));
            }

            if (rootCount != 1)
            {
                return 0U;
            }

            var visitState = new byte[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                if (HasParentCycle(bones, i, visitState))
                {
                    return 0U;
                }
            }

            return hash != 0U ? hash : 1U;
        }

        private static bool HasParentCycle(
            RagdollBone[] bones,
            int index,
            byte[] visitState)
        {
            if (visitState[index] == 1)
            {
                return true;
            }

            if (visitState[index] == 2)
            {
                return false;
            }

            visitState[index] = 1;
            var parentIndex = bones[index].ParentIndex;
            if (parentIndex >= 0 && HasParentCycle(bones, parentIndex, visitState))
            {
                return true;
            }

            visitState[index] = 2;
            return false;
        }

        private static void Hash(ref uint hash, uint value)
        {
            for (var shift = 0; shift < 32; shift += 8)
            {
                hash ^= (byte)(value >> shift);
                hash *= HashPrime;
            }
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
