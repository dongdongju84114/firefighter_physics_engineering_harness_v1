using System;
using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    [DisallowMultipleComponent]
    public sealed class HandGripController : MonoBehaviour,
        IGripController,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        private const int MaximumIgnoredPairCount = 64;

        private struct IgnoredColliderPair
        {
            public Collider HandCollider;
            public Collider TargetCollider;

            public IgnoredColliderPair(Collider handCollider, Collider targetCollider)
            {
                HandCollider = handCollider;
                TargetCollider = targetCollider;
            }
        }

        [SerializeField]
        private HandSide hand;

        [SerializeField]
        private Rigidbody handBody;

        [SerializeField]
        private Transform handAnchor;

        [SerializeField]
        private Collider[] handColliders = Array.Empty<Collider>();

        [SerializeField]
        private GripProfile profile;

        [SerializeField]
        private GripTargetScanner scanner;

        [SerializeField]
        private MonoBehaviour authorityValidatorSource;

        [SerializeField]
        private GripConstraintAdapter constraintAdapter;

        [SerializeField]
        private GripTargetRegistry targetRegistry;

        [SerializeField]
        private CollisionIgnoreRegistry collisionIgnoreRegistry;

        [SerializeField]
        private DualGripCoordinator dualGripCoordinator;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int stableRegistrationId;

        private readonly GripStrengthModel strengthModel = new GripStrengthModel();
        private readonly IgnoredColliderPair[] ignoredPairs =
            new IgnoredColliderPair[MaximumIgnoredPairCount];

        private IGripAuthorityValidator authorityValidator;
        private IPhysicsDiagnosticsSink diagnosticsSink;
        private GripIntent currentIntent;
        private GripCandidate activeCandidate;
        private GrippableBody activeTarget;
        private GripExclusiveLease exclusiveLease;
        private GripReleaseReason pendingReleaseReason;
        private GripReleaseReason lastReleaseReason;
        private GripTelemetry telemetry;
        private bool hasIntent;
        private bool hasAttemptedIntent;
        private bool authorityLossReported;
        private bool authorityLossQueued;
        private uint lastAcceptedIntentSequence;
        private uint lastAttemptedIntentSequence;
        private uint lastRoleTransactionEpoch;
        private uint latchTick;
        private ulong activeConstraintGroupId;
        private int ignoredPairCount;
        private bool activeTargetWasStatic;
        private bool isDualCoordinatorRegistered;

        public HandSide Hand => hand;
        public GripState State { get; private set; } = GripState.Idle;
        public GripTelemetry Telemetry => telemetry;
        public GripReleaseReason LastReleaseReason => lastReleaseReason;
        public GripCandidate ActiveCandidate => activeCandidate;
        public ulong ActiveTargetId => activeCandidate.StableTargetId;
        public ulong ActiveConstraintGroupId => IsLatched ? activeConstraintGroupId : 0UL;
        public uint LatchTick => latchTick;
        public bool IsLatched =>
            State == GripState.LatchedPrimary || State == GripState.LatchedSecondary;
        public int TickOrder => 500;
        public int ScanAttemptCount { get; private set; }
        public int LatchCount { get; private set; }
        public int ReleaseCount { get; private set; }
        public int IgnoredPairCount => ignoredPairCount;
        public bool CanPromoteToPrimary =>
            State == GripState.LatchedSecondary &&
            pendingReleaseReason == GripReleaseReason.None &&
            (!hasIntent || (currentIntent.Held && !currentIntent.Released));
        public bool RequiresAuthorityLossTick =>
            IsLatched ||
            ignoredPairCount != 0 ||
            exclusiveLease.IsValid ||
            (constraintAdapter != null && !constraintAdapter.IsReleased);
        public bool IsAuthorityStateClean =>
            !IsLatched &&
            ignoredPairCount == 0 &&
            !exclusiveLease.IsValid &&
            (constraintAdapter == null || constraintAdapter.IsReleased);

        private void Awake()
        {
            authorityValidator = authorityValidatorSource as IGripAuthorityValidator;
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            constraintAdapter?.SetPhysicsAuthority(tickCoordinator);
            strengthModel.Reset(profile);
            UpdateTelemetry();
        }

        private void OnEnable()
        {
            GripTargetRegistry.RegistryAvailable -= HandleRegistryAvailable;
            GripTargetRegistry.RegistryAvailable += HandleRegistryAvailable;
            if (tickCoordinator == null)
            {
                tickCoordinator = PhysicsTickCoordinator.Instance;
            }

            if (targetRegistry == null || !targetRegistry.isActiveAndEnabled)
            {
                targetRegistry = GripTargetRegistry.Instance;
            }

            if (targetRegistry != null)
            {
                targetRegistry.TargetInvalidated -= HandleTargetInvalidated;
                targetRegistry.TargetInvalidated += HandleTargetInvalidated;
            }

            constraintAdapter?.SetPhysicsAuthority(tickCoordinator);
            RegisterWithTickCoordinator();
            RegisterWithDualCoordinator();
        }

        private void OnDisable()
        {
            GripTargetRegistry.RegistryAvailable -= HandleRegistryAvailable;
            if (targetRegistry != null)
            {
                targetRegistry.TargetInvalidated -= HandleTargetInvalidated;
            }

            if (!IsAuthorityStateClean)
            {
                if (tickCoordinator != null && tickCoordinator.HasSimulationAuthority)
                {
                    TryExecuteLifecycleTeardown(GripReleaseReason.Disabled);
                }
                else
                {
                    Report(
                        0U,
                        PhysicsDiagnosticSeverity.HardFailure,
                        "GRIP_AUTHORITY_LOSS_UNCLEAN");
                }
            }

            dualGripCoordinator?.Unregister(this);
            isDualCoordinatorRegistered = false;
            tickCoordinator?.Unregister(this);
        }

        private void OnDestroy()
        {
            if (!IsAuthorityStateClean &&
                tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority)
            {
                TryExecuteLifecycleTeardown(GripReleaseReason.Disabled);
            }
        }

        public void Configure(
            HandSide side,
            Rigidbody body,
            Transform anchor,
            Collider[] selfColliders,
            GripProfile gripProfile,
            GripTargetScanner targetScanner,
            IGripAuthorityValidator validator,
            GripConstraintAdapter constraint,
            GripTargetRegistry registry,
            CollisionIgnoreRegistry ignoreRegistry,
            DualGripCoordinator coordinator,
            PhysicsTickCoordinator physicsCoordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId)
        {
            if (IsLatched)
            {
                Report(
                    tickCoordinator != null ? tickCoordinator.SimulationTick : 0U,
                    PhysicsDiagnosticSeverity.Error,
                    "GRIP_CONFIGURE_WHILE_LATCHED");
                return;
            }

            var wasEnabled = isActiveAndEnabled;
            if (wasEnabled)
            {
                if (targetRegistry != null)
                {
                    targetRegistry.TargetInvalidated -= HandleTargetInvalidated;
                }
                dualGripCoordinator?.Unregister(this);
                isDualCoordinatorRegistered = false;
                tickCoordinator?.Unregister(this);
            }

            hand = side;
            handBody = body;
            handAnchor = anchor != null ? anchor : body != null ? body.transform : transform;
            handColliders = selfColliders ?? Array.Empty<Collider>();
            profile = gripProfile;
            scanner = targetScanner;
            authorityValidator = validator;
            authorityValidatorSource = validator as MonoBehaviour;
            constraintAdapter = constraint;
            targetRegistry = registry;
            collisionIgnoreRegistry = ignoreRegistry;
            dualGripCoordinator = coordinator;
            tickCoordinator = physicsCoordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            constraintAdapter?.SetPhysicsAuthority(tickCoordinator);
            strengthModel.Reset(profile);
            UpdateTelemetry();

            if (wasEnabled)
            {
                if (targetRegistry != null)
                {
                    targetRegistry.TargetInvalidated += HandleTargetInvalidated;
                }

                RegisterWithTickCoordinator();
                RegisterWithDualCoordinator();
            }
        }

        public void SetIntent(in GripIntent intent)
        {
            if (hasIntent && !IsSequenceNewer(intent.Sequence, lastAcceptedIntentSequence))
            {
                return;
            }

            currentIntent = intent;
            hasIntent = true;
            lastAcceptedIntentSequence = intent.Sequence;
        }

        public void ForceRelease(GripReleaseReason reason)
        {
            if (reason == GripReleaseReason.None)
            {
                return;
            }

            pendingReleaseReason = reason;
        }

        public void QueueAuthorityLossCleanup()
        {
            authorityLossQueued = true;
            if (IsLatched)
            {
                pendingReleaseReason = GripReleaseReason.AuthorityLost;
            }
        }

        public void ExecuteAuthorityLossCleanup(in PhysicsTickContext context)
        {
            if (!authorityLossQueued || !context.HasSimulationAuthority)
            {
                return;
            }

            if (IsLatched)
            {
                ReleaseNow(GripReleaseReason.AuthorityLost, in context);
                return;
            }

            TryExecuteResidualAuthorityCleanup(in context);
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority)
            {
                if (IsLatched && !authorityLossReported)
                {
                    authorityLossReported = true;
                    Report(
                        context.Tick,
                        PhysicsDiagnosticSeverity.HardFailure,
                        "GRIP_AUTHORITY_LOSS_UNCLEAN");
                }

                return;
            }

            authorityLossReported = false;
            if (profile == null ||
                handBody == null ||
                handAnchor == null ||
                constraintAdapter == null)
            {
                if (IsLatched)
                {
                    ReleaseNow(GripReleaseReason.ConstraintMissing, in context);
                }
                else
                {
                    Report(
                        context.Tick,
                        PhysicsDiagnosticSeverity.Error,
                        "GRIP_CONTROLLER_MISCONFIGURED");
                }

                return;
            }

            if (IsLatched)
            {
                TickLatched(in context);
                return;
            }

            if (authorityLossQueued)
            {
                UpdateTelemetry();
                return;
            }

            TickIdleOrCooldown(in context);
        }

        public bool TryPromoteToPrimary(
            in PhysicsTickContext context,
            uint transactionEpoch)
        {
            if (!CanPromoteToPrimary ||
                !context.HasSimulationAuthority ||
                transactionEpoch == 0U ||
                transactionEpoch == lastRoleTransactionEpoch ||
                tickCoordinator == null ||
                !tickCoordinator.HasSimulationAuthority)
            {
                return false;
            }

            if (constraintAdapter == null ||
                !constraintAdapter.TryChangeRole(
                    GripState.LatchedPrimary,
                    in activeCandidate,
                    profile,
                    in context))
            {
                ForceRelease(GripReleaseReason.ConstraintMissing);
                return false;
            }

            var previousState = State;
            State = GripState.LatchedPrimary;
            lastRoleTransactionEpoch = transactionEpoch;
            NotifyTarget(previousState, State, GripReleaseReason.None, context.Tick);
            return true;
        }

        public bool TryExecuteLifecycleTeardown(GripReleaseReason reason)
        {
            if (IsAuthorityStateClean)
            {
                pendingReleaseReason = GripReleaseReason.None;
                return true;
            }

            if (reason == GripReleaseReason.None)
            {
                reason = GripReleaseReason.Disabled;
            }

            if (tickCoordinator == null || !tickCoordinator.HasSimulationAuthority)
            {
                Report(
                    tickCoordinator != null ? tickCoordinator.SimulationTick : 0U,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "GRIP_LIFECYCLE_RELEASE_FAILED");
                return false;
            }

            if (!IsLatched)
            {
                if (constraintAdapter != null &&
                    !constraintAdapter.IsReleased &&
                    !constraintAdapter.ReleaseForLifecycleTeardown(tickCoordinator))
                {
                    Report(
                        tickCoordinator.SimulationTick,
                        PhysicsDiagnosticSeverity.HardFailure,
                        "GRIP_LIFECYCLE_RELEASE_FAILED");
                    return false;
                }

                CompleteResidualAuthorityCleanup();
                return IsAuthorityStateClean;
            }

            if (constraintAdapter == null ||
                !constraintAdapter.ReleaseForLifecycleTeardown(tickCoordinator))
            {
                Report(
                    tickCoordinator.SimulationTick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "GRIP_LIFECYCLE_RELEASE_FAILED");
                return false;
            }

            CompleteRelease(
                reason,
                tickCoordinator.SimulationTick,
                State,
                ActiveConstraintGroupId,
                activeCandidate.StableTargetId);
            return true;
        }

        private bool TryExecuteResidualAuthorityCleanup(in PhysicsTickContext context)
        {
            if (constraintAdapter != null &&
                !constraintAdapter.IsReleased &&
                !constraintAdapter.Release(in context))
            {
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "GRIP_CONSTRAINT_RELEASE_FAILED");
                return false;
            }

            CompleteResidualAuthorityCleanup();
            return IsAuthorityStateClean;
        }

        private void CompleteResidualAuthorityCleanup()
        {
            ReleaseIgnoredCollisions();
            ReleaseLease();
            activeTarget = null;
            activeCandidate = default;
            latchTick = 0U;
            activeConstraintGroupId = 0UL;
            activeTargetWasStatic = false;
            pendingReleaseReason = GripReleaseReason.None;
            UpdateTelemetry();
        }

        private void TickLatched(in PhysicsTickContext context)
        {
            var requestedRelease = ResolveRequestedRelease();
            if (requestedRelease != GripReleaseReason.None)
            {
                ReleaseNow(requestedRelease, in context);
                return;
            }

            if (targetRegistry == null ||
                !targetRegistry.TryResolve(activeCandidate.StableTargetId, out var registeredTarget) ||
                registeredTarget != activeTarget ||
                !targetRegistry.TryResolveCollider(
                    activeCandidate.ColliderId,
                    out var registeredCollider) ||
                registeredCollider != activeCandidate.Collider)
            {
                ReleaseNow(GripReleaseReason.TargetInvalid, in context);
                return;
            }

            var policy = activeTarget.Policy;
            if (!constraintAdapter.HasValidActiveConstraint)
            {
                ReleaseNow(GripReleaseReason.ConstraintMissing, in context);
                return;
            }

            if (!activeTargetWasStatic && activeCandidate.ConnectedBody == null)
            {
                ReleaseNow(GripReleaseReason.TargetInvalid, in context);
                return;
            }

            if (!activeTargetWasStatic &&
                activeCandidate.ConnectedBody.isKinematic &&
                !policy.AllowKinematic)
            {
                ReleaseNow(GripReleaseReason.TargetInvalid, in context);
                return;
            }

            var targetPoint = activeTargetWasStatic
                ? activeCandidate.WorldPoint
                : activeCandidate.ConnectedBody.transform.TransformPoint(activeCandidate.LocalAnchor);
            var distance = Vector3.Distance(handAnchor.position, targetPoint);
            if (!PhysicsMath.IsFinite(distance) || distance > profile.MaximumGripDistance)
            {
                ReleaseNow(GripReleaseReason.DistanceExceeded, in context);
                return;
            }

            var currentForce = constraintAdapter.CurrentForce;
            var currentTorque = constraintAdapter.CurrentTorque;
            var anchorError = constraintAdapter.AnchorError;
            var allowedForce = State == GripState.LatchedPrimary
                ? profile.PrimaryMaximumForce
                : profile.SecondaryMaximumForce;
            allowedForce *= Mathf.Max(0.0001f, activeCandidate.ForceMultiplier);
            var allowedTorque = profile.PrimaryMaximumTorque *
                                Mathf.Max(0.0001f, activeCandidate.TorqueMultiplier);
            var releaseReason = strengthModel.Tick(
                profile,
                true,
                currentForce,
                currentTorque,
                anchorError,
                allowedForce,
                allowedTorque,
                context.DeltaTime);
            UpdateTelemetry(currentForce, currentTorque, anchorError);
            if (releaseReason != GripReleaseReason.None)
            {
                ReleaseNow(releaseReason, in context);
            }
        }

        private void TickIdleOrCooldown(in PhysicsTickContext context)
        {
            strengthModel.Tick(
                profile,
                false,
                Vector3.zero,
                Vector3.zero,
                0f,
                Mathf.Max(0.0001f, profile.PrimaryMaximumForce),
                Mathf.Max(0.0001f, profile.PrimaryMaximumTorque),
                context.DeltaTime);

            if (State == GripState.Cooldown)
            {
                UpdateTelemetry();
                if (strengthModel.CooldownRemaining > 0f)
                {
                    return;
                }

                State = GripState.Idle;
            }

            var requestedRelease = ResolveRequestedRelease();
            if (requestedRelease != GripReleaseReason.None)
            {
                pendingReleaseReason = GripReleaseReason.None;
                lastReleaseReason = requestedRelease;
                UpdateTelemetry();
                return;
            }

            if (!ShouldAttemptLatch())
            {
                UpdateTelemetry();
                return;
            }

            hasAttemptedIntent = true;
            lastAttemptedIntentSequence = currentIntent.Sequence;
            State = GripState.Seeking;
            ScanAttemptCount++;
            var query = CreateQuery(context.Tick);
            var candidateHint = default(GripCandidate);
            var validatedCandidate = default(GripCandidate);
            var rejectionReason = GripReleaseReason.None;
            if (scanner == null ||
                authorityValidator == null ||
                !scanner.TryScan(in query, out candidateHint) ||
                !authorityValidator.TryValidate(
                    in query,
                    in candidateHint,
                    out validatedCandidate,
                    out rejectionReason))
            {
                State = GripState.Idle;
                lastReleaseReason = rejectionReason != GripReleaseReason.None
                    ? rejectionReason
                    : GripReleaseReason.ValidationRejected;
                UpdateTelemetry();
                return;
            }

            TryLatch(in validatedCandidate, in context);
        }

        private bool TryLatch(
            in GripCandidate candidate,
            in PhysicsTickContext context)
        {
            if (dualGripCoordinator == null ||
                !isDualCoordinatorRegistered ||
                !dualGripCoordinator.IsControllerRegistered(this))
            {
                State = GripState.Idle;
                lastReleaseReason = GripReleaseReason.PolicyRejected;
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "GRIP_DUAL_COORDINATOR_REQUIRED");
                return false;
            }

            if (targetRegistry == null ||
                !targetRegistry.isActiveAndEnabled ||
                !targetRegistry.TryResolve(candidate.StableTargetId, out var target))
            {
                State = GripState.Idle;
                lastReleaseReason = GripReleaseReason.TargetInvalid;
                return false;
            }

            var policy = target.Policy;
            if (policy.Exclusive &&
                !targetRegistry.TryAcquireExclusiveLease(
                    candidate.StableTargetId,
                    GetInstanceID(),
                    out exclusiveLease))
            {
                State = GripState.Idle;
                lastReleaseReason = GripReleaseReason.ExclusiveTargetOccupied;
                return false;
            }

            if (profile.IgnoreTargetCollision &&
                policy.IgnoreHandCollision &&
                !AcquireIgnoredCollisions(candidate.StableTargetId))
            {
                ReleaseLease();
                State = GripState.Idle;
                lastReleaseReason = GripReleaseReason.PolicyRejected;
                return false;
            }

            var role = dualGripCoordinator.ResolveLatchRole(
                this,
                in candidate,
                out var effectiveGroupId);
            if (constraintAdapter == null ||
                !constraintAdapter.TryLatch(in candidate, role, profile, in context))
            {
                ReleaseIgnoredCollisions();
                ReleaseLease();
                State = GripState.Idle;
                lastReleaseReason = GripReleaseReason.ConstraintMissing;
                return false;
            }

            var previousState = State;
            activeCandidate = candidate;
            activeTarget = target;
            State = role;
            latchTick = context.Tick;
            activeConstraintGroupId = effectiveGroupId;
            activeTargetWasStatic = candidate.IsStaticWorld;
            lastReleaseReason = GripReleaseReason.None;
            strengthModel.BeginGrip();
            LatchCount++;
            UpdateTelemetry();
            NotifyTarget(previousState, State, GripReleaseReason.None, context.Tick);
            return true;
        }

        private bool ReleaseNow(
            GripReleaseReason reason,
            in PhysicsTickContext context)
        {
            if (!IsLatched)
            {
                pendingReleaseReason = GripReleaseReason.None;
                return true;
            }

            var previousRole = State;
            var releasedGroupId = ActiveConstraintGroupId;
            var releasedTargetId = activeCandidate.StableTargetId;
            if (constraintAdapter == null || !constraintAdapter.Release(in context))
            {
                pendingReleaseReason = reason;
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "GRIP_CONSTRAINT_RELEASE_FAILED");
                return false;
            }

            CompleteRelease(
                reason,
                context.Tick,
                previousRole,
                releasedGroupId,
                releasedTargetId);
            return true;
        }

        private void CompleteRelease(
            GripReleaseReason reason,
            uint tick,
            GripState previousRole,
            ulong releasedGroupId,
            ulong releasedTargetId)
        {
            var releasedTarget = activeTarget;
            var releasedHand = hand;
            State = GripState.Releasing;
            ReleaseIgnoredCollisions();
            ReleaseLease();
            activeTarget = null;
            activeCandidate = default;
            latchTick = 0U;
            activeConstraintGroupId = 0UL;
            activeTargetWasStatic = false;
            pendingReleaseReason = GripReleaseReason.None;
            lastReleaseReason = reason;
            strengthModel.BeginCooldown(profile);
            State = strengthModel.CooldownRemaining > 0f
                ? GripState.Cooldown
                : GripState.Idle;
            ReleaseCount++;
            UpdateTelemetry();
            dualGripCoordinator?.NotifyReleased(
                this,
                previousRole,
                releasedGroupId,
                tick);
            if (releasedTarget != null)
            {
                var gripEvent = new GripEvent(
                    releasedHand,
                    previousRole,
                    State,
                    reason,
                    releasedTargetId,
                    tick);
                releasedTarget.NotifyGripEvent(in gripEvent);
            }

            if (releasedTargetId == 0UL)
            {
                Report(
                    tick,
                    PhysicsDiagnosticSeverity.Error,
                    "GRIP_RELEASE_MISSING_TARGET");
            }
        }

        private GripReleaseReason ResolveRequestedRelease()
        {
            if (pendingReleaseReason != GripReleaseReason.None)
            {
                return pendingReleaseReason;
            }

            if (!hasIntent)
            {
                return GripReleaseReason.None;
            }

            return currentIntent.Released || !currentIntent.Held
                ? GripReleaseReason.IntentReleased
                : GripReleaseReason.None;
        }

        private bool ShouldAttemptLatch()
        {
            if (!hasIntent || !currentIntent.Held || currentIntent.Released || !strengthModel.CanLatch)
            {
                return false;
            }

            if (!hasAttemptedIntent)
            {
                return true;
            }

            return currentIntent.Pressed &&
                   IsSequenceNewer(currentIntent.Sequence, lastAttemptedIntentSequence);
        }

        private GripQuery CreateQuery(uint tick)
        {
            var aimDirection = handAnchor != null ? handAnchor.forward : transform.forward;
            if (!PhysicsMath.IsFinite(aimDirection) || aimDirection.sqrMagnitude < 0.000001f)
            {
                aimDirection = Vector3.forward;
            }

            return new GripQuery(
                hand,
                handBody,
                handAnchor != null ? handAnchor.position : transform.position,
                aimDirection.normalized,
                profile.MaximumGripDistance,
                profile.ScanLayerMask.value,
                tick);
        }

        private bool AcquireIgnoredCollisions(ulong targetId)
        {
            if (collisionIgnoreRegistry == null ||
                !targetRegistry.TryGetColliders(targetId, out var targetColliders))
            {
                return false;
            }

            var selfColliderCount = handColliders != null ? handColliders.Length : 0;
            for (var handIndex = 0; handIndex < selfColliderCount; handIndex++)
            {
                var selfCollider = handColliders[handIndex];
                if (selfCollider == null)
                {
                    continue;
                }

                for (var targetIndex = 0; targetIndex < targetColliders.Count; targetIndex++)
                {
                    var targetCollider = targetColliders[targetIndex];
                    if (targetCollider == null || targetCollider == selfCollider)
                    {
                        continue;
                    }

                    if (ignoredPairCount >= ignoredPairs.Length ||
                        !collisionIgnoreRegistry.Acquire(selfCollider, targetCollider))
                    {
                        ReleaseIgnoredCollisions();
                        Report(0U, PhysicsDiagnosticSeverity.Error, "GRIP_IGNORE_CAPACITY");
                        return false;
                    }

                    ignoredPairs[ignoredPairCount++] =
                        new IgnoredColliderPair(selfCollider, targetCollider);
                }
            }

            return true;
        }

        private void ReleaseIgnoredCollisions()
        {
            for (var i = ignoredPairCount - 1; i >= 0; i--)
            {
                var pair = ignoredPairs[i];
                if (collisionIgnoreRegistry != null &&
                    pair.HandCollider != null &&
                    pair.TargetCollider != null)
                {
                    collisionIgnoreRegistry.Release(pair.HandCollider, pair.TargetCollider);
                }

                ignoredPairs[i] = default;
            }

            ignoredPairCount = 0;
            collisionIgnoreRegistry?.PurgeStalePairs();
        }

        private void ReleaseLease()
        {
            if (exclusiveLease.IsValid && targetRegistry != null)
            {
                targetRegistry.ReleaseExclusiveLease(in exclusiveLease);
            }

            exclusiveLease = default;
        }

        private void NotifyTarget(
            GripState previousState,
            GripState nextState,
            GripReleaseReason reason,
            uint tick)
        {
            if (activeTarget == null)
            {
                return;
            }

            var gripEvent = new GripEvent(
                hand,
                previousState,
                nextState,
                reason,
                activeCandidate.StableTargetId,
                tick);
            activeTarget.NotifyGripEvent(in gripEvent);
        }

        private void HandleTargetInvalidated(GripTargetInvalidation invalidation)
        {
            if (IsLatched && invalidation.StableId == activeCandidate.StableTargetId)
            {
                pendingReleaseReason = GripReleaseReason.TargetInvalid;
            }
        }

        private void HandleRegistryAvailable(GripTargetRegistry availableRegistry)
        {
            if (!isActiveAndEnabled ||
                availableRegistry == null ||
                !availableRegistry.isActiveAndEnabled ||
                targetRegistry == availableRegistry)
            {
                return;
            }

            if (targetRegistry != null)
            {
                targetRegistry.TargetInvalidated -= HandleTargetInvalidated;
            }

            targetRegistry = availableRegistry;
            targetRegistry.TargetInvalidated -= HandleTargetInvalidated;
            targetRegistry.TargetInvalidated += HandleTargetInvalidated;
        }

        private void UpdateTelemetry()
        {
            UpdateTelemetry(Vector3.zero, Vector3.zero, 0f);
        }

        private void UpdateTelemetry(Vector3 force, Vector3 torque, float anchorError)
        {
            var finite = PhysicsMath.IsFinite(force) &&
                         PhysicsMath.IsFinite(torque) &&
                         PhysicsMath.IsFinite(anchorError);
            telemetry = new GripTelemetry(
                activeCandidate.StableTargetId,
                force,
                torque,
                anchorError,
                strengthModel.Load01,
                strengthModel.Stamina,
                strengthModel.OverloadConsecutiveTicks,
                strengthModel.SevereErrorConsecutiveTicks,
                finite);
        }

        private int ResolveRegistrationId()
        {
            return stableRegistrationId != 0
                ? stableRegistrationId
                : GetInstanceID();
        }

        private void RegisterWithTickCoordinator()
        {
            if (tickCoordinator == null ||
                tickCoordinator.Register(this, ResolveRegistrationId()))
            {
                return;
            }

            Report(
                tickCoordinator.SimulationTick,
                PhysicsDiagnosticSeverity.HardFailure,
                "GRIP_CONTROLLER_REGISTRATION_FAILED");
        }

        private void RegisterWithDualCoordinator()
        {
            isDualCoordinatorRegistered = false;
            if (dualGripCoordinator != null && dualGripCoordinator.Register(this))
            {
                isDualCoordinatorRegistered = true;
                return;
            }

            Report(
                tickCoordinator != null ? tickCoordinator.SimulationTick : 0U,
                PhysicsDiagnosticSeverity.HardFailure,
                "GRIP_DUAL_REGISTRATION_FAILED");
        }

        private void Report(
            uint tick,
            PhysicsDiagnosticSeverity severity,
            string code)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                GetInstanceID(),
                tick,
                severity,
                code);
            diagnosticsSink.Report(in sample);
        }

        private static bool IsSequenceNewer(uint candidate, uint baseline)
        {
            return unchecked((int)(candidate - baseline)) > 0;
        }
    }
}
