using System;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    [Serializable]
    public sealed class RagdollBoneAuthoring
    {
        [SerializeField]
        private int boneId;

        [SerializeField]
        private int parentIndex = -1;

        [SerializeField]
        private Transform target;

        [SerializeField]
        private Rigidbody body;

        [SerializeField]
        private ConfigurableJoint joint;

        [SerializeField]
        private BoneDriveProfile driveProfile;

        public int BoneId => boneId;
        public int ParentIndex => parentIndex;
        public Transform Target => target;
        public Rigidbody Body => body;
        public ConfigurableJoint Joint => joint;
        public BoneDriveProfile DriveProfile => driveProfile;

        public void Configure(
            int id,
            int parent,
            Transform targetTransform,
            Rigidbody physicsBody,
            ConfigurableJoint configurableJoint,
            BoneDriveProfile profile)
        {
            boneId = id;
            parentIndex = parent;
            target = targetTransform;
            body = physicsBody;
            joint = configurableJoint;
            driveProfile = profile;
        }
    }

    public sealed class RagdollRigAuthoring : MonoBehaviour
    {
        [SerializeField]
        private Transform targetRigRoot;

        [SerializeField]
        private Transform physicsRigRoot;

        [SerializeField]
        private Animator targetAnimator;

        [SerializeField]
        private RagdollTuningProfile tuningProfile;

        [SerializeField]
        private RagdollBoneAuthoring[] bones = Array.Empty<RagdollBoneAuthoring>();

        public Transform TargetRigRoot => targetRigRoot;
        public Transform PhysicsRigRoot => physicsRigRoot;
        public Animator TargetAnimator => targetAnimator;
        public RagdollTuningProfile TuningProfile => tuningProfile;
        public RagdollBoneAuthoring[] Bones => bones;

        public void Configure(
            Transform targetRoot,
            Transform physicsRoot,
            Animator animator,
            RagdollTuningProfile profile,
            RagdollBoneAuthoring[] boneEntries)
        {
            targetRigRoot = targetRoot;
            physicsRigRoot = physicsRoot;
            targetAnimator = animator;
            tuningProfile = profile;
            bones = boneEntries ?? Array.Empty<RagdollBoneAuthoring>();
        }
    }
}
