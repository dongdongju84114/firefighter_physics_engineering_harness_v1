using System;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseChainController : MonoBehaviour,
        IHoseChainStateSource,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        private const float SevereAnchorError = 0.15f;
        private const int MaximumIgnoredPairCount = 32;

        private struct ColliderPair
        {
            public Collider First;
            public Collider Second;

            public ColliderPair(Collider first, Collider second)
            {
                First = first;
                Second = second;
            }
        }

        [SerializeField]
        private HoseProfile profile;

        [SerializeField]
        private Rigidbody[] segments = Array.Empty<Rigidbody>();

        [SerializeField]
        private ConfigurableJoint[] joints = Array.Empty<ConfigurableJoint>();

        [SerializeField]
        private ConfigurableJoint attachmentJoint;

        [SerializeField]
        private bool attachmentJointExpected;

        [SerializeField]
        private Collider[] segmentColliders = Array.Empty<Collider>();

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int stableRegistrationId;

        private readonly ColliderPair[] ignoredPairs =
            new ColliderPair[MaximumIgnoredPairCount];
        private readonly int[] severeCounters = new int[HoseProfile.MaximumHoseSegmentCount];
        private IPhysicsDiagnosticsSink diagnosticsSink;
        private int ignoredPairCount;
        private bool registered;
        private bool authorityLossQueued;
        private bool restoreDynamicOnEnable;
        private bool segmentsKinematicByController;

        public int TickOrder => 630;
        public bool IsInitialized { get; private set; }
        public int SegmentCount => segments?.Length ?? 0;
        public int JointCount => joints?.Length ?? 0;
        public ConfigurableJoint AttachmentJoint => attachmentJoint;
        public int IgnoredPairCount => ignoredPairCount;
        public float MaximumAnchorError { get; private set; }
        public int MaximumSevereConsecutiveTicks { get; private set; }
        public bool RequiresAuthorityLossTick =>
            IsInitialized && !AreSegmentsKinematic();
        public bool IsAuthorityStateClean =>
            !IsInitialized || AreSegmentsKinematic();

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
        }

        private void OnEnable()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            if (restoreDynamicOnEnable &&
                tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority)
            {
                SetSegmentsKinematic(false);
            }

            restoreDynamicOnEnable = false;
            IsInitialized = ValidateConfiguration(out var code);
            if (!IsInitialized)
            {
                if (profile != null && profile.HoseChainEnabled)
                {
                    Report(PhysicsDiagnosticSeverity.Error, code, SegmentCount);
                }

                SetSegmentsKinematic(true);
                RestoreCollisionIgnores();
                return;
            }

            if (!ApplyCollisionIgnores())
            {
                FailClosed("HOSE_CHAIN_IGNORE_CAPACITY_EXCEEDED", ignoredPairCount);
                return;
            }

            RegisterWithCoordinator();
            if (!registered)
            {
                FailClosed("HOSE_CHAIN_AUTHORITY_ROUTE_MISSING", stableRegistrationId);
                return;
            }

            if (tickCoordinator != null && !tickCoordinator.HasSimulationAuthority)
            {
                SetSegmentsKinematic(true);
            }
        }

        private void OnDisable()
        {
            var canRestoreDynamic = IsInitialized && registered;
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
            authorityLossQueued = false;
            SetSegmentsKinematic(true);
            restoreDynamicOnEnable =
                canRestoreDynamic && segmentsKinematicByController;
            RestoreCollisionIgnores();
            IsInitialized = false;
        }

        public void Configure(
            HoseProfile hoseProfile,
            Rigidbody[] segmentBodies,
            ConfigurableJoint[] segmentJoints,
            Collider[] colliders,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId,
            ConfigurableJoint externalAttachmentJoint = null)
        {
            if (segmentsKinematicByController &&
                IsReplacingSegments(segmentBodies) &&
                (tickCoordinator == null || !tickCoordinator.HasSimulationAuthority))
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "HOSE_CHAIN_RECONFIGURE_WITHOUT_AUTHORITY",
                    SegmentCount);
                return;
            }

            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            RestoreCollisionIgnores();
            if (segmentsKinematicByController &&
                tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority)
            {
                SetSegmentsKinematic(false);
            }

            segmentsKinematicByController = false;
            profile = hoseProfile;
            segments = segmentBodies ?? Array.Empty<Rigidbody>();
            joints = segmentJoints ?? Array.Empty<ConfigurableJoint>();
            attachmentJoint = externalAttachmentJoint;
            attachmentJointExpected = externalAttachmentJoint != null;
            segmentColliders = colliders ?? Array.Empty<Collider>();
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            MaximumAnchorError = 0f;
            MaximumSevereConsecutiveTicks = 0;
            authorityLossQueued = false;
            restoreDynamicOnEnable = false;
            Array.Clear(severeCounters, 0, severeCounters.Length);

            IsInitialized = ValidateConfiguration(out var code);
            if (!isActiveAndEnabled)
            {
                restoreDynamicOnEnable =
                    IsInitialized &&
                    tickCoordinator != null &&
                    tickCoordinator.HasSimulationAuthority;
                SetSegmentsKinematic(true);
                return;
            }

            if (!IsInitialized)
            {
                if (profile != null && profile.HoseChainEnabled)
                {
                    Report(PhysicsDiagnosticSeverity.Error, code, SegmentCount);
                }

                SetSegmentsKinematic(true);
                return;
            }

            if (!ApplyCollisionIgnores())
            {
                FailClosed("HOSE_CHAIN_IGNORE_CAPACITY_EXCEEDED", ignoredPairCount);
                return;
            }

            RegisterWithCoordinator();
            if (!registered)
            {
                FailClosed("HOSE_CHAIN_AUTHORITY_ROUTE_MISSING", stableRegistrationId);
                return;
            }

            if (tickCoordinator != null && !tickCoordinator.HasSimulationAuthority)
            {
                SetSegmentsKinematic(true);
            }
        }

        public bool ValidateConfiguration(out string errorCode)
        {
            errorCode = string.Empty;
            if (profile == null)
            {
                errorCode = "HOSE_CHAIN_PROFILE_MISSING";
            }
            else if (!profile.HoseChainEnabled)
            {
                errorCode = "HOSE_CHAIN_DISABLED";
            }
            else if (segments == null || joints == null || segmentColliders == null)
            {
                errorCode = "HOSE_CHAIN_ARRAY_MISSING";
            }
            else if (!IsValidSegmentCount(segments.Length, profile.HoseSegmentCount))
            {
                errorCode = "HOSE_CHAIN_SEGMENT_COUNT_INVALID";
            }
            else if (joints.Length != segments.Length - 1)
            {
                errorCode = "HOSE_CHAIN_JOINT_COUNT_INVALID";
            }
            else if (segmentColliders.Length != segments.Length)
            {
                errorCode = "HOSE_CHAIN_COLLIDER_COUNT_INVALID";
            }

            if (errorCode.Length != 0)
            {
                return false;
            }

            var requiresDynamicSegments = tickCoordinator == null ||
                                          tickCoordinator.HasSimulationAuthority;
            for (var i = 0; i < segments.Length; i++)
            {
                if (segments[i] == null ||
                    (requiresDynamicSegments && segments[i].isKinematic) ||
                    segmentColliders[i] == null ||
                    !PhysicsMath.IsFinite(segments[i].mass) ||
                    segments[i].mass <= 0f)
                {
                    errorCode = "HOSE_CHAIN_SEGMENT_INVALID";
                    return false;
                }

                for (var previous = 0; previous < i; previous++)
                {
                    if (segments[previous] == segments[i] ||
                        segmentColliders[previous] == segmentColliders[i])
                    {
                        errorCode = "HOSE_CHAIN_SEGMENT_DUPLICATE";
                        return false;
                    }
                }
            }

            for (var i = 0; i < joints.Length; i++)
            {
                if (joints[i] == null ||
                    joints[i].connectedBody != segments[i] ||
                    joints[i].GetComponent<Rigidbody>() != segments[i + 1])
                {
                    errorCode = "HOSE_CHAIN_JOINT_INVALID";
                    return false;
                }
            }

            if (attachmentJointExpected && attachmentJoint == null)
            {
                errorCode = "HOSE_CHAIN_ATTACHMENT_MISSING";
                return false;
            }

            if (attachmentJoint != null &&
                (attachmentJoint.GetComponent<Rigidbody>() != segments[0] ||
                 attachmentJoint.connectedBody == null ||
                 attachmentJoint.connectedBody == segments[0]))
            {
                errorCode = "HOSE_CHAIN_ATTACHMENT_INVALID";
                return false;
            }

            return true;
        }

        public void QueueAuthorityLossCleanup()
        {
            authorityLossQueued = true;
        }

        public void ExecuteAuthorityLossCleanup(in PhysicsTickContext context)
        {
            if (!authorityLossQueued || !context.HasSimulationAuthority)
            {
                return;
            }

            SetSegmentsKinematic(true);
            authorityLossQueued = false;
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
            if (IsInitialized &&
                registered &&
                isActiveAndEnabled &&
                tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority)
            {
                SetSegmentsKinematic(false);
            }
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority || !IsInitialized)
            {
                return;
            }

            if (attachmentJointExpected && attachmentJoint == null)
            {
                FailClosed("HOSE_CHAIN_ATTACHMENT_MISSING", 0f);
                return;
            }

            var telemetryIndex = 0;
            if (attachmentJoint != null)
            {
                if (!MeasureJoint(attachmentJoint, telemetryIndex++))
                {
                    return;
                }
            }

            for (var i = 0; i < joints.Length; i++)
            {
                if (!MeasureJoint(joints[i], telemetryIndex++))
                {
                    return;
                }
            }
        }

        public static bool IsValidSegmentCount(int count, int profileLimit)
        {
            return count >= HoseProfile.MinimumHoseSegmentCount &&
                   count <= HoseProfile.MaximumHoseSegmentCount &&
                   count == profileLimit;
        }

        public bool TryCopySegmentStates(
            HoseSegmentState[] destination,
            out int count)
        {
            count = SegmentCount;
            if (!isActiveAndEnabled ||
                !IsInitialized ||
                destination == null ||
                destination.Length < count)
            {
                count = 0;
                return false;
            }

            var tick = tickCoordinator != null
                ? tickCoordinator.SimulationTick
                : 0U;
            for (var i = 0; i < count; i++)
            {
                var body = segments[i];
                if (body == null)
                {
                    count = 0;
                    return false;
                }

                destination[i] = new HoseSegmentState(
                    tick,
                    i,
                    body.position,
                    body.rotation,
                    body.linearVelocity,
                    body.angularVelocity,
                    body.isKinematic);
            }

            return true;
        }

        private bool MeasureJoint(ConfigurableJoint joint, int telemetryIndex)
        {
            if (joint == null || joint.connectedBody == null)
            {
                FailClosed("HOSE_CHAIN_JOINT_MISSING", telemetryIndex);
                return false;
            }

            var anchor = joint.transform.TransformPoint(joint.anchor);
            var connectedAnchor = joint.connectedBody.transform.TransformPoint(
                joint.connectedAnchor);
            var error = Vector3.Distance(anchor, connectedAnchor);
            if (!PhysicsMath.IsFinite(error))
            {
                FailClosed("HOSE_CHAIN_ANCHOR_NON_FINITE", telemetryIndex);
                return false;
            }

            MaximumAnchorError = Mathf.Max(MaximumAnchorError, error);
            if (error > SevereAnchorError)
            {
                severeCounters[telemetryIndex]++;
                MaximumSevereConsecutiveTicks = Mathf.Max(
                    MaximumSevereConsecutiveTicks,
                    severeCounters[telemetryIndex]);
            }
            else
            {
                severeCounters[telemetryIndex] = 0;
            }

            return true;
        }

        private bool AreSegmentsKinematic()
        {
            if (segments == null)
            {
                return true;
            }

            for (var i = 0; i < segments.Length; i++)
            {
                if (segments[i] != null && !segments[i].isKinematic)
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsReplacingSegments(Rigidbody[] replacement)
        {
            if (replacement == null ||
                segments == null ||
                replacement.Length != segments.Length)
            {
                return true;
            }

            for (var i = 0; i < segments.Length; i++)
            {
                if (segments[i] != replacement[i])
                {
                    return true;
                }
            }

            return false;
        }

        private void SetSegmentsKinematic(bool value)
        {
            if (segments == null)
            {
                return;
            }

            if (!value && !segmentsKinematicByController)
            {
                return;
            }

            var changedToKinematic = false;
            for (var i = 0; i < segments.Length; i++)
            {
                var body = segments[i];
                if (body == null || body.isKinematic == value)
                {
                    continue;
                }

                if (value)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    changedToKinematic = true;
                }

                body.isKinematic = value;
            }

            if (value)
            {
                segmentsKinematicByController |= changedToKinematic;
            }
            else
            {
                segmentsKinematicByController = false;
            }
        }

        private bool ApplyCollisionIgnores()
        {
            RestoreCollisionIgnores();
            for (var first = 0; first < segmentColliders.Length; first++)
            {
                var maxOffset = profile.IgnoreTwoHopSegmentCollisions ? 2 : 1;
                var last = Mathf.Min(segmentColliders.Length - 1, first + maxOffset);
                for (var second = first + 1; second <= last; second++)
                {
                    if (ignoredPairCount >= ignoredPairs.Length)
                    {
                        return false;
                    }

                    var firstCollider = segmentColliders[first];
                    var secondCollider = segmentColliders[second];
                    UnityEngine.Physics.IgnoreCollision(
                        firstCollider,
                        secondCollider,
                        true);
                    ignoredPairs[ignoredPairCount++] =
                        new ColliderPair(firstCollider, secondCollider);
                }
            }

            return true;
        }

        private void FailClosed(string code, float value)
        {
            Report(PhysicsDiagnosticSeverity.HardFailure, code, value);
            SetSegmentsKinematic(true);
            restoreDynamicOnEnable = false;
            RestoreCollisionIgnores();
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
            authorityLossQueued = false;
            IsInitialized = false;
        }

        private void RestoreCollisionIgnores()
        {
            for (var i = ignoredPairCount - 1; i >= 0; i--)
            {
                var pair = ignoredPairs[i];
                if (pair.First != null && pair.Second != null)
                {
                    UnityEngine.Physics.IgnoreCollision(pair.First, pair.Second, false);
                }

                ignoredPairs[i] = default;
            }

            ignoredPairCount = 0;
        }

        private void RegisterWithCoordinator()
        {
            if (registered || tickCoordinator == null)
            {
                return;
            }

            var registrationId = stableRegistrationId != 0
                ? stableRegistrationId
                : GetInstanceID();
            registered = tickCoordinator.Register(this, registrationId);
            if (!registered)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_CHAIN_REGISTRATION_FAILED",
                    registrationId);
            }
        }

        private void Report(
            PhysicsDiagnosticSeverity severity,
            string code,
            float value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                GetInstanceID(),
                tickCoordinator != null ? tickCoordinator.SimulationTick : 0U,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }
    }
}
