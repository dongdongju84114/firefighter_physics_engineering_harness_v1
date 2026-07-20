using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Core.Ragdoll
{
    public enum RagdollMode : byte
    {
        Disabled,
        SpawnKinematic,
        Active,
        Limp,
        Recovering,
    }

    public readonly struct RagdollTelemetry
    {
        public RagdollMode Mode { get; }
        public float MaxAnchorError { get; }
        public float MaxAngularError { get; }
        public bool HasFiniteState { get; }

        public RagdollTelemetry(
            RagdollMode mode,
            float maxAnchorError,
            float maxAngularError,
            bool hasFiniteState)
        {
            Mode = mode;
            MaxAnchorError = maxAnchorError;
            MaxAngularError = maxAngularError;
            HasFiniteState = hasFiniteState;
        }
    }

    public readonly struct RagdollTeleportRequest
    {
        public Vector3 RootPosition { get; }
        public Quaternion RootRotation { get; }
        public bool PreserveVelocity { get; }

        public RagdollTeleportRequest(
            Vector3 rootPosition,
            Quaternion rootRotation,
            bool preserveVelocity = false)
        {
            RootPosition = rootPosition;
            RootRotation = rootRotation;
            PreserveVelocity = preserveVelocity;
        }
    }

    public interface IRagdollPoseSource
    {
        int BoneCount { get; }
        bool TryGetLocalRotation(int boneIndex, out Quaternion localRotation);
    }

    public interface IRagdollController : IExternalForceReceiver
    {
        RagdollMode Mode { get; }
        Rigidbody RootBody { get; }
        RagdollTelemetry Telemetry { get; }

        void SetPoseSource(IRagdollPoseSource poseSource);
        void SetGlobalMuscleWeight(float weight01);
        void SetBoneMuscleWeight(int boneIndex, float weight01);
        void RequestMode(RagdollMode mode);
        bool RequestTeleport(in RagdollTeleportRequest request);
    }

    public interface IGroundContactSource
    {
        bool IsGrounded { get; }
        Vector3 GroundNormal { get; }
    }
}
