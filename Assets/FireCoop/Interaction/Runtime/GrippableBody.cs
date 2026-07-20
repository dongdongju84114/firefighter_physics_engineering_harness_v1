using System;
using System.Collections.Generic;
using FireCoop.Core.Interaction;
using UnityEngine;

namespace FireCoop.Interaction
{
    [Serializable]
    public sealed class GrippablePolicySettings
    {
        [SerializeField]
        private bool allowLeftHand = true;

        [SerializeField]
        private bool allowRightHand = true;

        [SerializeField]
        private bool allowStaticWorld = true;

        [SerializeField]
        private bool allowKinematic;

        [SerializeField]
        private bool exclusive;

        [SerializeField]
        private bool ignoreHandCollision = true;

        [SerializeField, Min(0.01f)]
        private float maxMass = 50f;

        [SerializeField]
        private int priority;

        [SerializeField, Min(0f)]
        private float forceMultiplier = 1f;

        [SerializeField, Min(0f)]
        private float torqueMultiplier = 1f;

        public GripPolicy Policy => new GripPolicy(
            allowLeftHand,
            allowRightHand,
            allowStaticWorld,
            allowKinematic,
            exclusive,
            ignoreHandCollision,
            FinitePositiveOrDefault(maxMass, 50f),
            priority,
            FiniteNonNegativeOrDefault(forceMultiplier, 1f),
            FiniteNonNegativeOrDefault(torqueMultiplier, 1f));

        public void Configure(in GripPolicy policy)
        {
            allowLeftHand = policy.AllowLeftHand;
            allowRightHand = policy.AllowRightHand;
            allowStaticWorld = policy.AllowStaticWorld;
            allowKinematic = policy.AllowKinematic;
            exclusive = policy.Exclusive;
            ignoreHandCollision = policy.IgnoreHandCollision;
            maxMass = FinitePositiveOrDefault(policy.MaxMass, 50f);
            priority = policy.Priority;
            forceMultiplier = FiniteNonNegativeOrDefault(policy.ForceMultiplier, 1f);
            torqueMultiplier = FiniteNonNegativeOrDefault(policy.TorqueMultiplier, 1f);
        }

        private static float FinitePositiveOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value > 0f ? value : fallback;
        }

        private static float FiniteNonNegativeOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value >= 0f ? value : fallback;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    [Serializable]
    public sealed class GripPoint
    {
        [SerializeField]
        private Transform anchor;

        [SerializeField]
        private Collider targetCollider;

        [SerializeField]
        private int subtargetId;

        [SerializeField]
        private int priorityOffset;

        [SerializeField]
        private Vector3 localNormal = Vector3.up;

        [SerializeField, Min(0f)]
        private float forceMultiplier = 1f;

        [SerializeField, Min(0f)]
        private float torqueMultiplier = 1f;

        public Transform Anchor => anchor;
        public Collider TargetCollider => targetCollider;
        public int SubtargetId => subtargetId;
        public int PriorityOffset => priorityOffset;
        public Vector3 LocalNormal => localNormal;
        public float ForceMultiplier => FiniteNonNegativeOrDefault(forceMultiplier, 1f);
        public float TorqueMultiplier => FiniteNonNegativeOrDefault(torqueMultiplier, 1f);

        public void Configure(
            Transform pointAnchor,
            Collider pointCollider,
            int pointSubtargetId,
            int pointPriorityOffset = 0,
            Vector3? pointLocalNormal = null,
            float pointForceMultiplier = 1f,
            float pointTorqueMultiplier = 1f)
        {
            anchor = pointAnchor;
            targetCollider = pointCollider;
            subtargetId = pointSubtargetId;
            priorityOffset = pointPriorityOffset;
            localNormal = pointLocalNormal ?? Vector3.up;
            forceMultiplier = FiniteNonNegativeOrDefault(pointForceMultiplier, 1f);
            torqueMultiplier = FiniteNonNegativeOrDefault(pointTorqueMultiplier, 1f);
        }

        private static float FiniteNonNegativeOrDefault(float value, float fallback)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f
                ? value
                : fallback;
        }
    }

    [DisallowMultipleComponent]
    public sealed class GrippableBody : MonoBehaviour, IGrippable
    {
        [SerializeField]
        private ulong stableId = 1UL;

        [SerializeField]
        private ulong constraintGroupId;

        [SerializeField]
        private Rigidbody targetBody;

        [SerializeField]
        private Collider[] targetColliders = Array.Empty<Collider>();

        [SerializeField]
        private GrippablePolicySettings policySettings = new GrippablePolicySettings();

        [SerializeField]
        private GripPoint[] gripPoints = Array.Empty<GripPoint>();

        [SerializeField]
        private GripTargetRegistry registry;

        private bool isRegistered;

        public ulong StableId => stableId;
        public ulong ConstraintGroupId => constraintGroupId != 0UL ? constraintGroupId : stableId;
        public Rigidbody Body => targetBody;
        public IReadOnlyList<Collider> Colliders => targetColliders;
        public GripPolicy Policy => policySettings != null ? policySettings.Policy : GripPolicy.Default;

        public event Action<GripEvent> GripEventReceived;

        private void Reset()
        {
            targetBody = GetComponentInParent<Rigidbody>();
            targetColliders = GetComponentsInChildren<Collider>(true);
        }

        private void OnValidate()
        {
            if (stableId == 0UL)
            {
                stableId = 1UL;
            }

            policySettings ??= new GrippablePolicySettings();
            targetColliders ??= Array.Empty<Collider>();
            gripPoints ??= Array.Empty<GripPoint>();
        }

        private void OnEnable()
        {
            SanitizeColliderArray();
            GripTargetRegistry.RegistryAvailable += HandleRegistryAvailable;
            TryRegister(
                registry != null && registry.isActiveAndEnabled
                    ? registry
                    : GripTargetRegistry.Instance);
        }

        private void OnDisable()
        {
            GripTargetRegistry.RegistryAvailable -= HandleRegistryAvailable;
            Unregister(GripTargetInvalidationReason.Disabled);
        }

        private void OnDestroy()
        {
            GripTargetRegistry.RegistryAvailable -= HandleRegistryAvailable;
            Unregister(GripTargetInvalidationReason.Destroyed);
        }

        public void Configure(
            ulong targetStableId,
            Rigidbody body,
            Collider[] colliders,
            in GripPolicy policy,
            GripPoint[] points = null,
            ulong targetConstraintGroupId = 0UL,
            GripTargetRegistry targetRegistry = null)
        {
            var wasActive = isActiveAndEnabled;
            if (wasActive)
            {
                Unregister(GripTargetInvalidationReason.Replaced);
            }

            stableId = targetStableId;
            constraintGroupId = targetConstraintGroupId;
            targetBody = body;
            targetColliders = colliders ?? Array.Empty<Collider>();
            SanitizeColliderArray();
            gripPoints = points ?? Array.Empty<GripPoint>();
            policySettings ??= new GrippablePolicySettings();
            policySettings.Configure(in policy);
            registry = targetRegistry;

            if (wasActive)
            {
                TryRegister(registry != null ? registry : GripTargetRegistry.Instance);
            }
        }

        public bool TryGetGripCandidate(in GripQuery query, out GripCandidate candidate)
        {
            candidate = default;
            if (!CanQuery(in query))
            {
                return false;
            }

            var hasCandidate = false;
            var hasAuthoredGripPoint = false;
            var pointCount = gripPoints != null ? gripPoints.Length : 0;
            for (var i = 0; i < pointCount; i++)
            {
                var gripPoint = gripPoints[i];
                if (gripPoint == null || gripPoint.Anchor == null)
                {
                    continue;
                }

                hasAuthoredGripPoint = true;
                if (gripPoint.SubtargetId == 0)
                {
                    continue;
                }

                var pointCollider = IsRegisteredCollider(gripPoint.TargetCollider)
                    ? gripPoint.TargetCollider
                    : FindNearestCollider(gripPoint.Anchor.position);
                if (!TryCreateCandidate(
                        in query,
                        gripPoint.Anchor.position,
                        TransformNormal(gripPoint.Anchor, gripPoint.LocalNormal),
                        pointCollider,
                        gripPoint.SubtargetId,
                        gripPoint.PriorityOffset,
                        gripPoint.ForceMultiplier,
                        gripPoint.TorqueMultiplier,
                        out var pointCandidate))
                {
                    continue;
                }

                if (!hasCandidate || CompareCandidates(in pointCandidate, in candidate) < 0)
                {
                    candidate = pointCandidate;
                    hasCandidate = true;
                }
            }

            if (hasCandidate || hasAuthoredGripPoint)
            {
                return hasCandidate;
            }

            var colliderCount = targetColliders != null ? targetColliders.Length : 0;
            for (var i = 0; i < colliderCount; i++)
            {
                var targetCollider = targetColliders[i];
                if (!IsUsableCollider(targetCollider))
                {
                    continue;
                }

                var worldPoint = targetCollider.ClosestPoint(query.WorldAnchor);
                var worldNormal = worldPoint - targetCollider.bounds.center;
                if (!TryCreateCandidate(
                        in query,
                        worldPoint,
                        NormalizeOrFallback(worldNormal, -query.AimDirection),
                        targetCollider,
                        0,
                        0,
                        1f,
                        1f,
                        out var colliderCandidate))
                {
                    continue;
                }

                if (!hasCandidate || CompareCandidates(in colliderCandidate, in candidate) < 0)
                {
                    candidate = colliderCandidate;
                    hasCandidate = true;
                }
            }

            return hasCandidate;
        }

        public bool TryResolveCandidate(
            in GripQuery query,
            int colliderId,
            int subtargetId,
            out GripCandidate candidate)
        {
            candidate = default;
            if (!CanQuery(in query) || colliderId == 0)
            {
                return false;
            }

            var hasCandidate = false;
            var hasAuthoredGripPoint = false;
            var pointCount = gripPoints != null ? gripPoints.Length : 0;
            for (var i = 0; i < pointCount; i++)
            {
                var gripPoint = gripPoints[i];
                if (gripPoint == null || gripPoint.Anchor == null)
                {
                    continue;
                }

                hasAuthoredGripPoint = true;
                if (gripPoint.SubtargetId == 0 ||
                    gripPoint.SubtargetId != subtargetId)
                {
                    continue;
                }

                var pointCollider = IsRegisteredCollider(gripPoint.TargetCollider)
                    ? gripPoint.TargetCollider
                    : FindNearestCollider(gripPoint.Anchor.position);
                if (pointCollider == null ||
                    pointCollider.GetInstanceID() != colliderId ||
                    !TryCreateCandidate(
                        in query,
                        gripPoint.Anchor.position,
                        TransformNormal(gripPoint.Anchor, gripPoint.LocalNormal),
                        pointCollider,
                        gripPoint.SubtargetId,
                        gripPoint.PriorityOffset,
                        gripPoint.ForceMultiplier,
                        gripPoint.TorqueMultiplier,
                        out var pointCandidate))
                {
                    continue;
                }

                if (!hasCandidate || CompareCandidates(in pointCandidate, in candidate) < 0)
                {
                    candidate = pointCandidate;
                    hasCandidate = true;
                }
            }

            if (hasCandidate || hasAuthoredGripPoint || subtargetId != 0)
            {
                return hasCandidate;
            }

            var targetCollider = FindCollider(colliderId);
            if (!IsUsableCollider(targetCollider))
            {
                return false;
            }

            var worldPoint = targetCollider.ClosestPoint(query.WorldAnchor);
            var worldNormal = worldPoint - targetCollider.bounds.center;
            return TryCreateCandidate(
                in query,
                worldPoint,
                NormalizeOrFallback(worldNormal, -query.AimDirection),
                targetCollider,
                0,
                0,
                1f,
                1f,
                out candidate);
        }

        public void NotifyGripEvent(in GripEvent gripEvent)
        {
            var handlers = GripEventReceived?.GetInvocationList();
            if (handlers == null)
            {
                return;
            }

            for (var i = 0; i < handlers.Length; i++)
            {
                try
                {
                    ((Action<GripEvent>)handlers[i]).Invoke(gripEvent);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
            }
        }

        public bool ContainsCollider(Collider candidate)
        {
            if (candidate == null || targetColliders == null)
            {
                return false;
            }

            for (var i = 0; i < targetColliders.Length; i++)
            {
                if (targetColliders[i] == candidate)
                {
                    return true;
                }
            }

            return false;
        }

        private void HandleRegistryAvailable(GripTargetRegistry availableRegistry)
        {
            if (!isActiveAndEnabled ||
                availableRegistry == null ||
                !availableRegistry.isActiveAndEnabled ||
                (isRegistered && registry == availableRegistry))
            {
                return;
            }

            if (registry == null ||
                !registry.isActiveAndEnabled ||
                registry == availableRegistry)
            {
                TryRegister(availableRegistry);
            }
        }

        internal void TryBindAvailableRegistry(GripTargetRegistry availableRegistry)
        {
            HandleRegistryAvailable(availableRegistry);
        }

        private void TryRegister(GripTargetRegistry targetRegistry)
        {
            if (targetRegistry == null || stableId == 0UL)
            {
                return;
            }

            if (registry != null && registry != targetRegistry)
            {
                registry.TargetInvalidated -= HandleTargetInvalidated;
            }

            registry = targetRegistry;
            isRegistered = registry.TryRegister(this, targetColliders);
            registry.TargetInvalidated -= HandleTargetInvalidated;
            if (isRegistered)
            {
                registry.TargetInvalidated += HandleTargetInvalidated;
            }
        }

        private void Unregister(GripTargetInvalidationReason reason)
        {
            if (!isRegistered)
            {
                return;
            }

            if (registry != null)
            {
                registry.TargetInvalidated -= HandleTargetInvalidated;
                registry.Unregister(this, reason);
            }

            isRegistered = false;
        }

        private void HandleTargetInvalidated(GripTargetInvalidation invalidation)
        {
            if (invalidation.Target != this)
            {
                return;
            }

            isRegistered = false;
            if (registry != null)
            {
                registry.TargetInvalidated -= HandleTargetInvalidated;
            }
        }

        private bool AllowsBody(in GripPolicy policy)
        {
            if (targetBody == null)
            {
                return policy.AllowStaticWorld;
            }

            if (targetBody.isKinematic && !policy.AllowKinematic)
            {
                return false;
            }

            return IsFinite(targetBody.mass) && targetBody.mass <= policy.MaxMass;
        }

        private bool CanQuery(in GripQuery query)
        {
            var policy = Policy;
            return isActiveAndEnabled &&
                   stableId != 0UL &&
                   policy.AllowsHand(query.Hand) &&
                   IsFinite(query.WorldAnchor) &&
                   IsFinite(query.AimDirection) &&
                   IsFinite(query.MaxDistance) &&
                   query.MaxDistance > 0f &&
                   AllowsBody(in policy);
        }

        private bool TryCreateCandidate(
            in GripQuery query,
            Vector3 worldPoint,
            Vector3 worldNormal,
            Collider pointCollider,
            int subtargetId,
            int priorityOffset,
            float pointForceMultiplier,
            float pointTorqueMultiplier,
            out GripCandidate candidate)
        {
            candidate = default;
            if (!IsFinite(worldPoint) || !IsFinite(worldNormal))
            {
                return false;
            }

            var toPoint = worldPoint - query.WorldAnchor;
            var distance = toPoint.magnitude;
            if (!IsFinite(distance) || distance > query.MaxDistance)
            {
                return false;
            }

            var alignment = ComputeAlignment(query.AimDirection, toPoint);
            var localAnchor = targetBody != null
                ? targetBody.transform.InverseTransformPoint(worldPoint)
                : transform.InverseTransformPoint(worldPoint);
            if (!IsFinite(localAnchor))
            {
                return false;
            }

            var policy = Policy;
            candidate = new GripCandidate(
                stableId,
                targetBody,
                pointCollider,
                pointCollider != null ? pointCollider.GetInstanceID() : 0,
                subtargetId,
                worldPoint,
                NormalizeOrFallback(worldNormal, Vector3.up),
                localAnchor,
                AddWithoutOverflow(policy.Priority, priorityOffset),
                distance,
                alignment,
                MultiplyFiniteOrZero(policy.ForceMultiplier, pointForceMultiplier),
                MultiplyFiniteOrZero(policy.TorqueMultiplier, pointTorqueMultiplier),
                ConstraintGroupId);
            return true;
        }

        private Collider FindNearestCollider(Vector3 worldPoint)
        {
            Collider nearest = null;
            var nearestSqrDistance = float.PositiveInfinity;
            var colliderCount = targetColliders != null ? targetColliders.Length : 0;
            for (var i = 0; i < colliderCount; i++)
            {
                var targetCollider = targetColliders[i];
                if (!IsUsableCollider(targetCollider))
                {
                    continue;
                }

                var closest = targetCollider.ClosestPoint(worldPoint);
                var sqrDistance = (closest - worldPoint).sqrMagnitude;
                if (nearest == null ||
                    sqrDistance < nearestSqrDistance ||
                    (Mathf.Approximately(sqrDistance, nearestSqrDistance) &&
                     targetCollider.GetInstanceID() < nearest.GetInstanceID()))
                {
                    nearest = targetCollider;
                    nearestSqrDistance = sqrDistance;
                }
            }

            return nearest;
        }

        private Collider FindCollider(int colliderId)
        {
            var colliderCount = targetColliders != null ? targetColliders.Length : 0;
            for (var i = 0; i < colliderCount; i++)
            {
                var targetCollider = targetColliders[i];
                if (targetCollider != null && targetCollider.GetInstanceID() == colliderId)
                {
                    return targetCollider;
                }
            }

            return null;
        }

        private bool IsUsableCollider(Collider targetCollider)
        {
            if (targetCollider == null || !targetCollider.enabled || targetCollider.isTrigger)
            {
                return false;
            }

            var attachedBody = targetCollider.attachedRigidbody;
            if (attachedBody != null || targetBody == null)
            {
                return attachedBody == targetBody;
            }

            // Unity does not always populate attachedRigidbody until an inactive
            // authoring hierarchy is activated. Preserve a collider that is
            // already under the explicitly configured target body.
            return targetCollider.GetComponentInParent<Rigidbody>(true) == targetBody;
        }

        private bool IsRegisteredCollider(Collider targetCollider)
        {
            return IsUsableCollider(targetCollider) && ContainsCollider(targetCollider);
        }

        private void SanitizeColliderArray()
        {
            if (targetColliders == null || targetColliders.Length == 0)
            {
                targetColliders = Array.Empty<Collider>();
                return;
            }

            var validCount = 0;
            for (var i = 0; i < targetColliders.Length; i++)
            {
                var targetCollider = targetColliders[i];
                if (!IsUsableCollider(targetCollider) || ContainsBefore(targetColliders, i, targetCollider))
                {
                    continue;
                }

                targetColliders[validCount++] = targetCollider;
            }

            if (validCount == targetColliders.Length)
            {
                return;
            }

            if (validCount == 0)
            {
                targetColliders = Array.Empty<Collider>();
                return;
            }

            var sanitized = new Collider[validCount];
            Array.Copy(targetColliders, sanitized, validCount);
            targetColliders = sanitized;
        }

        private static bool ContainsBefore(Collider[] colliders, int endExclusive, Collider candidate)
        {
            for (var i = 0; i < endExclusive; i++)
            {
                if (colliders[i] == candidate)
                {
                    return true;
                }
            }

            return false;
        }

        private static int CompareCandidates(in GripCandidate left, in GripCandidate right)
        {
            var comparison = right.Priority.CompareTo(left.Priority);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.Distance.CompareTo(right.Distance);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = right.Alignment.CompareTo(left.Alignment);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = left.SubtargetId.CompareTo(right.SubtargetId);
            if (comparison != 0)
            {
                return comparison;
            }

            return left.ColliderId.CompareTo(right.ColliderId);
        }

        private static float ComputeAlignment(Vector3 aimDirection, Vector3 toPoint)
        {
            if (aimDirection.sqrMagnitude <= 0.000001f || toPoint.sqrMagnitude <= 0.000001f)
            {
                return 1f;
            }

            return Mathf.Clamp(Vector3.Dot(aimDirection.normalized, toPoint.normalized), -1f, 1f);
        }

        private static Vector3 TransformNormal(Transform point, Vector3 localNormal)
        {
            return NormalizeOrFallback(point.TransformDirection(localNormal), point.up);
        }

        private static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback)
        {
            if (IsFinite(value) && value.sqrMagnitude > 0.000001f)
            {
                return value.normalized;
            }

            if (IsFinite(fallback) && fallback.sqrMagnitude > 0.000001f)
            {
                return fallback.normalized;
            }

            return Vector3.up;
        }

        private static int AddWithoutOverflow(int left, int right)
        {
            var sum = (long)left + right;
            return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, sum));
        }

        private static float MultiplyFiniteOrZero(float left, float right)
        {
            var product = left * right;
            return IsFinite(product) && product >= 0f ? product : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }
    }
}
