using System;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class AnimationPoseBuffer : IRagdollPoseSource
    {
        private Quaternion[] readBuffer;
        private Quaternion[] writeBuffer;
        private bool hasValidPose;

        public int BoneCount => readBuffer.Length;

        public AnimationPoseBuffer(int boneCount)
        {
            if (boneCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(boneCount));
            }

            readBuffer = new Quaternion[boneCount];
            writeBuffer = new Quaternion[boneCount];
            for (var i = 0; i < boneCount; i++)
            {
                readBuffer[i] = Quaternion.identity;
                writeBuffer[i] = Quaternion.identity;
            }
        }

        public bool Capture(RagdollBone[] bones)
        {
            if (bones == null || bones.Length != writeBuffer.Length)
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                var target = bones[i].Target;
                if (target == null || !PhysicsMath.IsFinite(target.localRotation))
                {
                    return false;
                }

                writeBuffer[i] = target.localRotation.normalized;
            }

            var previousRead = readBuffer;
            readBuffer = writeBuffer;
            writeBuffer = previousRead;
            hasValidPose = true;
            return true;
        }

        public bool TryGetLocalRotation(int boneIndex, out Quaternion localRotation)
        {
            if (!hasValidPose || boneIndex < 0 || boneIndex >= readBuffer.Length)
            {
                localRotation = Quaternion.identity;
                return false;
            }

            localRotation = readBuffer[boneIndex];
            return true;
        }
    }
}
