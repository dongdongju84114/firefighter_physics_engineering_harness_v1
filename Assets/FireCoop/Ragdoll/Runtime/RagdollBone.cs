using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollBone
    {
        public int BoneId { get; }
        public int Index { get; }
        public int ParentIndex { get; }
        public Transform Target { get; }
        public Rigidbody Body { get; }
        public ConfigurableJoint Joint { get; }
        public BoneDriveProfile DriveProfile { get; }
        public Quaternion BindLocalRotation { get; }
        public JointSpaceCache JointSpace { get; }

        public RagdollBone(
            int boneId,
            int index,
            int parentIndex,
            Transform target,
            Rigidbody body,
            ConfigurableJoint joint,
            BoneDriveProfile driveProfile,
            Quaternion bindLocalRotation,
            JointSpaceCache jointSpace)
        {
            BoneId = boneId;
            Index = index;
            ParentIndex = parentIndex;
            Target = target;
            Body = body;
            Joint = joint;
            DriveProfile = driveProfile;
            BindLocalRotation = bindLocalRotation;
            JointSpace = jointSpace;
        }
    }
}
