using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class GripConstraintAdapter : MonoBehaviour
    {
        private const float IdleBreakThreshold = 1000000000f;
        private const float ProjectionDistance = 0.05f;
        private const float ProjectionAngle = 10f;
        private const float JointBreakMultiplier = 1.5f;

        [SerializeField]
        private Rigidbody handBody;

        [SerializeField]
        private ConfigurableJoint gripJoint;

        [SerializeField]
        private Transform handAnchor;

        private Rigidbody activeConnectedBody;
        private IPhysicsAuthority physicsAuthority;
        private bool activeTargetIsStatic;
        private GripState activeRole = GripState.Idle;
        private bool ownsConfiguredJoint;
        private ConfigurableJoint ownedGripJoint;
        private bool hasMutationTick;
        private uint lastMutationTick;

        public Rigidbody HandBody => handBody;
        public ConfigurableJoint Joint => gripJoint;
        public Transform HandAnchor => handAnchor;
        public GripState ActiveRole => activeRole;
        public int MutationCount { get; private set; }
        public int LatchCount { get; private set; }
        public int ReleaseCount { get; private set; }
        public int RoleMutationCount { get; private set; }
        public bool HasDedicatedJointConfiguration =>
            HasOwnedJointReference &&
            gripJoint == ownedGripJoint &&
            ownedGripJoint.GetComponent<GripJointAuthoring>()?.DedicatedJoint == ownedGripJoint;

        private bool HasOwnedJointReference =>
            ownsConfiguredJoint &&
            handBody != null &&
            ownedGripJoint != null &&
            ownedGripJoint.gameObject == handBody.gameObject &&
            ownedGripJoint.GetComponent<Rigidbody>() == handBody;

        private ConfigurableJoint ReleaseJoint =>
            ownsConfiguredJoint ? ownedGripJoint : gripJoint;

        public bool IsReleased =>
            ReleaseJoint == null ||
            (ReleaseJoint.connectedBody == null &&
             ReleaseJoint.xMotion == ConfigurableJointMotion.Free &&
             ReleaseJoint.yMotion == ConfigurableJointMotion.Free &&
             ReleaseJoint.zMotion == ConfigurableJointMotion.Free &&
             ReleaseJoint.angularXMotion == ConfigurableJointMotion.Free &&
             ReleaseJoint.angularYMotion == ConfigurableJointMotion.Free &&
             ReleaseJoint.angularZMotion == ConfigurableJointMotion.Free &&
             IsZeroDrive(ReleaseJoint.xDrive) &&
             IsZeroDrive(ReleaseJoint.yDrive) &&
             IsZeroDrive(ReleaseJoint.zDrive));

        public bool HasValidActiveConstraint =>
            HasDedicatedJointConfiguration &&
            activeRole != GripState.Idle &&
            (activeTargetIsStatic
                ? gripJoint.connectedBody == null
                : activeConnectedBody != null && gripJoint.connectedBody == activeConnectedBody);

        public Vector3 CurrentForce
        {
            get
            {
                if (gripJoint == null || activeRole == GripState.Idle)
                {
                    return Vector3.zero;
                }

                return gripJoint.currentForce;
            }
        }

        public Vector3 CurrentTorque
        {
            get
            {
                if (gripJoint == null || activeRole == GripState.Idle)
                {
                    return Vector3.zero;
                }

                return gripJoint.currentTorque;
            }
        }

        public float AnchorError
        {
            get
            {
                if (!HasValidActiveConstraint)
                {
                    return 0f;
                }

                var handPoint = handBody.transform.TransformPoint(gripJoint.anchor);
                var targetPoint = activeTargetIsStatic
                    ? gripJoint.connectedAnchor
                    : activeConnectedBody.transform.TransformPoint(gripJoint.connectedAnchor);
                return Vector3.Distance(handPoint, targetPoint);
            }
        }

        private void Reset()
        {
            handBody = GetComponent<Rigidbody>();
            handAnchor = transform;
        }

        private void Awake()
        {
            if (handBody == null)
            {
                handBody = GetComponent<Rigidbody>();
            }

            if (handAnchor == null)
            {
                handAnchor = transform;
            }

            CaptureJointOwnership();
            if (ownsConfiguredJoint)
            {
                ApplyIdleConfiguration(false);
            }
        }

        public void Configure(
            Rigidbody body,
            ConfigurableJoint joint,
            Transform anchor,
            IPhysicsAuthority authority = null)
        {
            if (activeRole != GripState.Idle || !IsReleased)
            {
                return;
            }

            handBody = body;
            gripJoint = joint;
            handAnchor = anchor != null ? anchor : body != null ? body.transform : transform;
            physicsAuthority = authority;
            CaptureJointOwnership();
            if (ownsConfiguredJoint)
            {
                ApplyIdleConfiguration(false);
            }
        }

        public void SetPhysicsAuthority(IPhysicsAuthority authority)
        {
            physicsAuthority = authority;
        }

        public bool TryLatch(
            in GripCandidate candidate,
            GripState role,
            GripProfile profile,
            in PhysicsTickContext context)
        {
            if (!CanMutate(in context) || !CanConfigure(candidate, role, profile))
            {
                return false;
            }

            activeConnectedBody = candidate.ConnectedBody;
            activeTargetIsStatic = candidate.IsStaticWorld;
            gripJoint.autoConfigureConnectedAnchor = false;
            gripJoint.configuredInWorldSpace = false;
            gripJoint.connectedBody = candidate.ConnectedBody;
            gripJoint.anchor = handBody.transform.InverseTransformPoint(handAnchor.position);
            gripJoint.connectedAnchor = candidate.IsStaticWorld
                ? candidate.WorldPoint
                : candidate.LocalAnchor;
            gripJoint.enableCollision = false;
            ApplyRoleConfiguration(role, candidate, profile);
            activeRole = role;
            RecordMutation(context.Tick);
            MutationCount++;
            LatchCount++;
            return true;
        }

        public bool TryChangeRole(
            GripState role,
            in GripCandidate candidate,
            GripProfile profile,
            in PhysicsTickContext context)
        {
            if (!CanMutate(in context) ||
                !CanConfigure(candidate, role, profile) ||
                activeRole == GripState.Idle)
            {
                return false;
            }

            if (activeRole == role)
            {
                return true;
            }

            ApplyRoleConfiguration(role, candidate, profile);
            activeRole = role;
            RecordMutation(context.Tick);
            MutationCount++;
            RoleMutationCount++;
            return true;
        }

        public bool Release(in PhysicsTickContext context)
        {
            if (IsReleased && activeRole == GripState.Idle)
            {
                return true;
            }

            if (!CanMutate(in context))
            {
                return false;
            }

            if (!ApplyIdleConfiguration(true))
            {
                return false;
            }

            RecordMutation(context.Tick);
            return IsReleased && activeRole == GripState.Idle;
        }

        public bool ReleaseForLifecycleTeardown(IPhysicsAuthority authority)
        {
            if (IsReleased && activeRole == GripState.Idle)
            {
                return true;
            }

            if (!object.ReferenceEquals(physicsAuthority, authority) ||
                authority == null ||
                (authority is UnityEngine.Object authorityObject && authorityObject == null) ||
                !authority.HasSimulationAuthority)
            {
                return false;
            }

            if (!ApplyIdleConfiguration(true))
            {
                return false;
            }

            RecordMutation(authority.SimulationTick);
            return IsReleased && activeRole == GripState.Idle;
        }

        private bool CanConfigure(
            in GripCandidate candidate,
            GripState role,
            GripProfile profile)
        {
            return HasDedicatedJointConfiguration &&
                   handAnchor != null &&
                   profile != null &&
                   candidate.StableTargetId != 0UL &&
                   (candidate.IsStaticWorld || candidate.ConnectedBody != handBody) &&
                   (role == GripState.LatchedPrimary || role == GripState.LatchedSecondary) &&
                   PhysicsMath.IsFinite(candidate.WorldPoint) &&
                   PhysicsMath.IsFinite(candidate.LocalAnchor) &&
                   PhysicsMath.IsFinite(candidate.ForceMultiplier) &&
                   PhysicsMath.IsFinite(candidate.TorqueMultiplier);
        }

        private bool CanMutate(in PhysicsTickContext context)
        {
            if (physicsAuthority is UnityEngine.Object authorityObject && authorityObject == null)
            {
                return false;
            }

            return context.HasSimulationAuthority &&
                   physicsAuthority != null &&
                   physicsAuthority.HasSimulationAuthority &&
                   physicsAuthority.SimulationTick == context.Tick &&
                   (!hasMutationTick || lastMutationTick != context.Tick);
        }

        private void RecordMutation(uint tick)
        {
            hasMutationTick = true;
            lastMutationTick = tick;
        }

        private bool ValidateLiveJointOwnership()
        {
            if (handBody == null ||
                gripJoint == null ||
                gripJoint.gameObject != handBody.gameObject ||
                gripJoint.GetComponent<Rigidbody>() != handBody)
            {
                return false;
            }

            var authoring = gripJoint.GetComponent<GripJointAuthoring>();
            return authoring != null && authoring.DedicatedJoint == gripJoint;
        }

        private void CaptureJointOwnership()
        {
            ownsConfiguredJoint = ValidateLiveJointOwnership();
            ownedGripJoint = ownsConfiguredJoint ? gripJoint : null;
        }

        private void ApplyRoleConfiguration(
            GripState role,
            in GripCandidate candidate,
            GripProfile profile)
        {
            gripJoint.angularXMotion = ConfigurableJointMotion.Free;
            gripJoint.angularYMotion = ConfigurableJointMotion.Free;
            gripJoint.angularZMotion = ConfigurableJointMotion.Free;
            gripJoint.projectionMode = JointProjectionMode.PositionAndRotation;
            gripJoint.projectionDistance = ProjectionDistance;
            gripJoint.projectionAngle = ProjectionAngle;

            if (role == GripState.LatchedPrimary)
            {
                gripJoint.xMotion = ConfigurableJointMotion.Locked;
                gripJoint.yMotion = ConfigurableJointMotion.Locked;
                gripJoint.zMotion = ConfigurableJointMotion.Locked;
                gripJoint.xDrive = default;
                gripJoint.yDrive = default;
                gripJoint.zDrive = default;
                var force = profile.PrimaryMaximumForce * Mathf.Max(0f, candidate.ForceMultiplier);
                var torque = profile.PrimaryMaximumTorque * Mathf.Max(0f, candidate.TorqueMultiplier);
                gripJoint.breakForce = Mathf.Max(1f, force * JointBreakMultiplier);
                gripJoint.breakTorque = Mathf.Max(1f, torque * JointBreakMultiplier);
                return;
            }

            gripJoint.xMotion = ConfigurableJointMotion.Limited;
            gripJoint.yMotion = ConfigurableJointMotion.Limited;
            gripJoint.zMotion = ConfigurableJointMotion.Limited;
            var linearLimit = gripJoint.linearLimit;
            linearLimit.limit = profile.SecondaryLinearLimit;
            linearLimit.bounciness = 0f;
            linearLimit.contactDistance = Mathf.Min(
                profile.SecondaryLinearLimit * 0.25f,
                0.01f);
            gripJoint.linearLimit = linearLimit;

            var secondaryForce = profile.SecondaryMaximumForce *
                                 Mathf.Max(0f, candidate.ForceMultiplier);
            var secondaryDrive = new JointDrive
            {
                positionSpring = profile.SecondarySpring,
                positionDamper = profile.SecondaryDamper,
                maximumForce = secondaryForce,
                useAcceleration = false,
            };
            gripJoint.xDrive = secondaryDrive;
            gripJoint.yDrive = secondaryDrive;
            gripJoint.zDrive = secondaryDrive;
            gripJoint.breakForce = Mathf.Max(
                1f,
                secondaryForce * JointBreakMultiplier);
            gripJoint.breakTorque = Mathf.Max(
                1f,
                profile.PrimaryMaximumTorque *
                Mathf.Max(0f, candidate.TorqueMultiplier) *
                JointBreakMultiplier);
        }

        private bool ApplyIdleConfiguration(bool countMutation)
        {
            var jointToRelease = ReleaseJoint;
            if (jointToRelease == null)
            {
                activeConnectedBody = null;
                activeTargetIsStatic = false;
                activeRole = GripState.Idle;
                if (countMutation)
                {
                    MutationCount++;
                    ReleaseCount++;
                }

                return true;
            }

            if (!HasOwnedJointReference)
            {
                return false;
            }

            jointToRelease.xMotion = ConfigurableJointMotion.Free;
            jointToRelease.yMotion = ConfigurableJointMotion.Free;
            jointToRelease.zMotion = ConfigurableJointMotion.Free;
            jointToRelease.angularXMotion = ConfigurableJointMotion.Free;
            jointToRelease.angularYMotion = ConfigurableJointMotion.Free;
            jointToRelease.angularZMotion = ConfigurableJointMotion.Free;
            jointToRelease.xDrive = default;
            jointToRelease.yDrive = default;
            jointToRelease.zDrive = default;
            jointToRelease.angularXDrive = default;
            jointToRelease.angularYZDrive = default;
            jointToRelease.slerpDrive = default;
            jointToRelease.connectedBody = null;
            jointToRelease.anchor = Vector3.zero;
            jointToRelease.connectedAnchor = Vector3.zero;
            jointToRelease.enableCollision = false;
            jointToRelease.projectionMode = JointProjectionMode.None;
            jointToRelease.breakForce = IdleBreakThreshold;
            jointToRelease.breakTorque = IdleBreakThreshold;
            activeConnectedBody = null;
            activeTargetIsStatic = false;
            activeRole = GripState.Idle;
            if (countMutation)
            {
                MutationCount++;
                ReleaseCount++;
            }

            return true;
        }

        private static bool IsZeroDrive(JointDrive drive)
        {
            return Mathf.Approximately(drive.positionSpring, 0f) &&
                   Mathf.Approximately(drive.positionDamper, 0f) &&
                   Mathf.Approximately(drive.maximumForce, 0f);
        }
    }
}
