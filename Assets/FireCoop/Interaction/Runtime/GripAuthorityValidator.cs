using System;
using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    public readonly struct GripValidationRejection
    {
        public GripReleaseReason Reason { get; }
        public ulong StableTargetId { get; }
        public int ColliderId { get; }
        public uint Tick { get; }

        public bool IsRejected => Reason != GripReleaseReason.None;

        public GripValidationRejection(
            GripReleaseReason reason,
            ulong stableTargetId,
            int colliderId,
            uint tick)
        {
            Reason = reason;
            StableTargetId = stableTargetId;
            ColliderId = colliderId;
            Tick = tick;
        }
    }

    [DisallowMultipleComponent]
    public sealed class GripAuthorityValidator : MonoBehaviour, IGripAuthorityValidator
    {
        private const int LineOfSightBufferSize = 16;
        private const float LineOfSightSkin = 0.005f;

        [SerializeField]
        private GripTargetRegistry registry;

        [SerializeField]
        private GripProfile profile;

        [SerializeField]
        private MonoBehaviour authoritySource;

        [SerializeField]
        private Rigidbody[] selfBodies = Array.Empty<Rigidbody>();

        private readonly RaycastHit[] lineOfSightHits = new RaycastHit[LineOfSightBufferSize];
        private IPhysicsAuthority authority;

        public GripValidationRejection LastRejection { get; private set; }

        public event Action<GripValidationRejection> Rejected;

        private void Awake()
        {
            authority = authoritySource as IPhysicsAuthority;
        }

        public void Configure(
            GripTargetRegistry targetRegistry,
            GripProfile gripProfile,
            IPhysicsAuthority physicsAuthority,
            Rigidbody[] characterBodies = null)
        {
            registry = targetRegistry;
            profile = gripProfile;
            authority = physicsAuthority;
            authoritySource = physicsAuthority as MonoBehaviour;
            selfBodies = characterBodies ?? Array.Empty<Rigidbody>();
        }

        public bool TryValidate(
            in GripQuery query,
            in GripCandidate candidateHint,
            out GripCandidate validatedCandidate,
            out GripReleaseReason rejectionReason)
        {
            var candidate = candidateHint;
            validatedCandidate = default;
            rejectionReason = GripReleaseReason.None;

            if (!HasSimulationAuthority())
            {
                return Reject(
                    GripReleaseReason.AuthorityLost,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            if (profile == null)
            {
                return Reject(
                    GripReleaseReason.ValidationRejected,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var targetRegistry = registry != null && registry.isActiveAndEnabled
                ? registry
                : GripTargetRegistry.Instance;
            if (targetRegistry == null ||
                candidate.StableTargetId == 0UL ||
                !targetRegistry.TryResolve(candidate.StableTargetId, out var target) ||
                !targetRegistry.TryResolveCollider(candidate.ColliderId, out var resolvedCollider) ||
                !targetRegistry.TryResolve(resolvedCollider, out var colliderTarget) ||
                colliderTarget != target)
            {
                return Reject(
                    GripReleaseReason.TargetInvalid,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var layerMask = GetLayerMask(query.LayerMask);
            if (layerMask == 0 || !ContainsLayer(layerMask, resolvedCollider.gameObject.layer))
            {
                return Reject(
                    GripReleaseReason.LayerRejected,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var policy = target.Policy;
            if (!policy.AllowsHand(query.Hand))
            {
                return Reject(
                    GripReleaseReason.PolicyRejected,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var targetBody = target.Body;
            if (IsSelfBody(targetBody, query.HandBody) ||
                IsSelfBody(resolvedCollider.attachedRigidbody, query.HandBody))
            {
                return Reject(
                    GripReleaseReason.SelfTarget,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            if (targetBody == null)
            {
                if (!policy.AllowStaticWorld || (profile != null && !profile.AllowStaticWorld))
                {
                    return Reject(
                        GripReleaseReason.PolicyRejected,
                        in query,
                        in candidate,
                        out rejectionReason);
                }
            }
            else
            {
                if (targetBody.isKinematic && !policy.AllowKinematic)
                {
                    return Reject(
                        GripReleaseReason.PolicyRejected,
                        in query,
                        in candidate,
                        out rejectionReason);
                }

                if (!IsFinite(targetBody.mass) || targetBody.mass > policy.MaxMass)
                {
                    return Reject(
                        GripReleaseReason.MassExceeded,
                        in query,
                        in candidate,
                        out rejectionReason);
                }
            }

            if (policy.Exclusive &&
                targetRegistry.TryGetExclusiveLeaseOwner(candidate.StableTargetId, out _))
            {
                return Reject(
                    GripReleaseReason.ExclusiveLeaseDenied,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var maximumDistance = GetMaximumDistance(query.MaxDistance);
            if (!IsFinite(query.WorldAnchor) ||
                !IsFinite(query.AimDirection) ||
                maximumDistance <= 0f)
            {
                return Reject(
                    GripReleaseReason.DistanceExceeded,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            var authoritativeQuery = new GripQuery(
                query.Hand,
                query.HandBody,
                query.WorldAnchor,
                query.AimDirection,
                maximumDistance,
                layerMask,
                query.Tick);
            if (!target.TryResolveCandidate(
                    in authoritativeQuery,
                    candidate.ColliderId,
                    candidate.SubtargetId,
                    out validatedCandidate))
            {
                return Reject(
                    GripReleaseReason.TargetInvalid,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            if (!IsFinite(validatedCandidate.Distance) ||
                validatedCandidate.Distance > maximumDistance)
            {
                validatedCandidate = default;
                return Reject(
                    GripReleaseReason.DistanceExceeded,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            if (IsLineOfSightBlocked(
                    query.WorldAnchor,
                    validatedCandidate.WorldPoint,
                    profile.LineOfSightLayerMask.value,
                    query.HandBody,
                    candidate.StableTargetId))
            {
                validatedCandidate = default;
                return Reject(
                    GripReleaseReason.LineOfSightBlocked,
                    in query,
                    in candidate,
                    out rejectionReason);
            }

            LastRejection = default;
            return true;
        }

        private bool Reject(
            GripReleaseReason reason,
            in GripQuery query,
            in GripCandidate candidate,
            out GripReleaseReason rejectionReason)
        {
            rejectionReason = reason;
            LastRejection = new GripValidationRejection(
                reason,
                candidate.StableTargetId,
                candidate.ColliderId,
                query.Tick);
            try
            {
                Rejected?.Invoke(LastRejection);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }

            return false;
        }

        private bool HasSimulationAuthority()
        {
            if (authority == null ||
                (authority is UnityEngine.Object authorityObject && authorityObject == null))
            {
                return false;
            }

            return authority.HasSimulationAuthority;
        }

        private bool IsLineOfSightBlocked(
            Vector3 origin,
            Vector3 targetPoint,
            int layerMask,
            Rigidbody handBody,
            ulong stableTargetId)
        {
            var toTarget = targetPoint - origin;
            var distance = toTarget.magnitude;
            if (!IsFinite(distance) || distance <= LineOfSightSkin)
            {
                return !IsFinite(distance);
            }

            var hitCount = UnityEngine.Physics.RaycastNonAlloc(
                origin,
                toTarget / distance,
                lineOfSightHits,
                distance,
                layerMask,
                QueryTriggerInteraction.Ignore);
            if (hitCount >= lineOfSightHits.Length)
            {
                ClearLineOfSightHits(hitCount);
                return true;
            }

            var blocked = false;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = lineOfSightHits[i];
                lineOfSightHits[i] = default;
                var hitCollider = hit.collider;
                if (hitCollider == null ||
                    hit.distance >= distance - LineOfSightSkin ||
                    IsSelfBody(hitCollider.attachedRigidbody, handBody))
                {
                    continue;
                }

                var targetRegistry = registry != null && registry.isActiveAndEnabled
                    ? registry
                    : GripTargetRegistry.Instance;
                if (targetRegistry != null &&
                    targetRegistry.TryResolve(hitCollider, out var hitTarget) &&
                    hitTarget.StableId == stableTargetId)
                {
                    continue;
                }

                blocked = true;
            }

            return blocked;
        }

        private void ClearLineOfSightHits(int hitCount)
        {
            var boundedCount = Mathf.Min(hitCount, lineOfSightHits.Length);
            for (var i = 0; i < boundedCount; i++)
            {
                lineOfSightHits[i] = default;
            }
        }

        private bool IsSelfBody(Rigidbody body, Rigidbody handBody)
        {
            if (body == null)
            {
                return false;
            }

            if (body == handBody)
            {
                return true;
            }

            var bodyCount = selfBodies != null ? selfBodies.Length : 0;
            for (var i = 0; i < bodyCount; i++)
            {
                if (selfBodies[i] == body)
                {
                    return true;
                }
            }

            return false;
        }

        private float GetMaximumDistance(float requestedDistance)
        {
            var profileDistance = profile.MaximumGripDistance;
            if (!IsFinite(requestedDistance) || requestedDistance <= 0f)
            {
                return 0f;
            }

            return Mathf.Min(requestedDistance, profileDistance);
        }

        private int GetLayerMask(int requestedMask)
        {
            return requestedMask & profile.ScanLayerMask.value;
        }

        private static bool ContainsLayer(int layerMask, int layer)
        {
            return (layerMask & (1 << layer)) != 0;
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
