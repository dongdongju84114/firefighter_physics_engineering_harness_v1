using System;
using System.Collections.Generic;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    public enum GripTargetInvalidationReason : byte
    {
        Disabled,
        Destroyed,
        RegistryShutdown,
        Replaced,
    }

    public readonly struct GripTargetInvalidation
    {
        public ulong StableId { get; }
        public GrippableBody Target { get; }
        public GripTargetInvalidationReason Reason { get; }

        public GripTargetInvalidation(
            ulong stableId,
            GrippableBody target,
            GripTargetInvalidationReason reason)
        {
            StableId = stableId;
            Target = target;
            Reason = reason;
        }
    }

    public readonly struct GripExclusiveLease
    {
        public ulong StableId { get; }
        public int OwnerId { get; }
        public uint Token { get; }
        public bool IsValid => StableId != 0UL && OwnerId != 0 && Token != 0U;

        public GripExclusiveLease(ulong stableId, int ownerId, uint token)
        {
            StableId = stableId;
            OwnerId = ownerId;
            Token = token;
        }
    }

    [DisallowMultipleComponent]
    public sealed class GripTargetRegistry : MonoBehaviour
    {
        private sealed class Registration
        {
            public GrippableBody Target { get; }
            public Collider[] Colliders { get; }
            public int[] ColliderIds { get; }

            public Registration(GrippableBody target, Collider[] colliders)
            {
                Target = target;
                Colliders = colliders;
                ColliderIds = new int[colliders.Length];
                for (var i = 0; i < colliders.Length; i++)
                {
                    ColliderIds[i] = colliders[i] != null
                        ? colliders[i].GetInstanceID()
                        : 0;
                }
            }
        }

        private readonly struct LeaseRecord
        {
            public int OwnerId { get; }
            public uint Token { get; }

            public LeaseRecord(int ownerId, uint token)
            {
                OwnerId = ownerId;
                Token = token;
            }
        }

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        private readonly Dictionary<ulong, Registration> registrations =
            new Dictionary<ulong, Registration>();
        private readonly Dictionary<int, ulong> colliderToStableId =
            new Dictionary<int, ulong>();
        private readonly Dictionary<ulong, LeaseRecord> exclusiveLeases =
            new Dictionary<ulong, LeaseRecord>();

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private uint nextLeaseToken = 1U;
        private bool isShuttingDown;

        public static GripTargetRegistry Instance { get; private set; }

        public static event Action<GripTargetRegistry> RegistryAvailable;

        public int TargetCount => registrations.Count;
        public int ColliderCount => colliderToStableId.Count;
        public int ExclusiveLeaseCount => exclusiveLeases.Count;

        public event Action<GripTargetInvalidation> TargetInvalidated;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            RegistryAvailable = null;
        }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
        }

        private void OnEnable()
        {
            if (Instance == null)
            {
                Instance = this;
                NotifyRegistryAvailable(this);
                BindActiveTargets();
            }
            else if (Instance != this)
            {
                ReportDuplicate("GRIP_DUPLICATE_REGISTRY", GetInstanceID());
            }
        }

        private void OnDisable()
        {
            isShuttingDown = true;
            while (registrations.Count > 0)
            {
                var enumerator = registrations.GetEnumerator();
                enumerator.MoveNext();
                var stableId = enumerator.Current.Key;
                var registration = enumerator.Current.Value;
                enumerator.Dispose();

                RemoveRegistration(stableId, registration);
                NotifyInvalidated(
                    stableId,
                    registration.Target,
                    GripTargetInvalidationReason.RegistryShutdown);
            }

            colliderToStableId.Clear();
            exclusiveLeases.Clear();
            isShuttingDown = false;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void ConfigureDiagnostics(IPhysicsDiagnosticsSink sink)
        {
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
        }

        public bool TryRegister(GrippableBody target, Collider[] colliders)
        {
            if (!isActiveAndEnabled ||
                isShuttingDown ||
                target == null ||
                target.StableId == 0UL)
            {
                return false;
            }

            var stableId = target.StableId;
            if (registrations.TryGetValue(stableId, out var existing))
            {
                if (existing.Target == target)
                {
                    if (!CanMapColliders(stableId, colliders))
                    {
                        ReportDuplicate(
                            "GRIP_DUPLICATE_COLLIDER_ID",
                            target.GetInstanceID(),
                            stableId);
                        return false;
                    }

                    var replacement = new Registration(target, CopyColliders(colliders));
                    UnmapColliders(stableId, existing);
                    registrations[stableId] = replacement;
                    MapColliders(stableId, replacement);
                    return true;
                }

                ReportDuplicate(
                    "GRIP_DUPLICATE_STABLE_ID",
                    target.GetInstanceID(),
                    stableId);
                return false;
            }

            if (!CanMapColliders(stableId, colliders))
            {
                ReportDuplicate(
                    "GRIP_DUPLICATE_COLLIDER_ID",
                    target.GetInstanceID(),
                    stableId);
                return false;
            }

            var registeredColliders = CopyColliders(colliders);
            var registration = new Registration(target, registeredColliders);
            registrations.Add(stableId, registration);
            MapColliders(stableId, registration);

            return true;
        }

        public bool Unregister(
            GrippableBody target,
            GripTargetInvalidationReason reason = GripTargetInvalidationReason.Disabled)
        {
            if (target == null || !TryFindRegistration(target, out var stableId, out var registration))
            {
                return false;
            }

            RemoveRegistration(stableId, registration);
            NotifyInvalidated(stableId, target, reason);
            return true;
        }

        public bool TryResolve(ulong stableId, out GrippableBody target)
        {
            if (isActiveAndEnabled &&
                stableId != 0UL &&
                registrations.TryGetValue(stableId, out var registration) &&
                registration.Target != null &&
                registration.Target.isActiveAndEnabled)
            {
                target = registration.Target;
                return true;
            }

            target = null;
            return false;
        }

        public bool TryResolve(Collider targetCollider, out GrippableBody target)
        {
            if (TryGetStableId(targetCollider, out var stableId))
            {
                return TryResolve(stableId, out target);
            }

            target = null;
            return false;
        }

        public bool TryGetStableId(Collider targetCollider, out ulong stableId)
        {
            stableId = 0UL;
            return targetCollider != null &&
                   targetCollider.enabled &&
                   targetCollider.gameObject.activeInHierarchy &&
                   colliderToStableId.TryGetValue(targetCollider.GetInstanceID(), out stableId);
        }

        public bool TryGetStableId(int colliderId, out ulong stableId)
        {
            stableId = 0UL;
            if (colliderId == 0 ||
                !colliderToStableId.TryGetValue(colliderId, out stableId))
            {
                return false;
            }

            if (TryResolveCollider(colliderId, out _))
            {
                return true;
            }

            colliderToStableId.Remove(colliderId);
            stableId = 0UL;
            return false;
        }

        public bool TryResolveCollider(int colliderId, out Collider targetCollider)
        {
            targetCollider = null;
            if (!colliderToStableId.TryGetValue(colliderId, out var stableId) ||
                !registrations.TryGetValue(stableId, out var registration))
            {
                return false;
            }

            var registeredColliders = registration.Colliders;
            for (var i = 0; i < registeredColliders.Length; i++)
            {
                var candidate = registeredColliders[i];
                if (candidate != null &&
                    candidate.enabled &&
                    candidate.gameObject.activeInHierarchy &&
                    !candidate.isTrigger &&
                    candidate.GetInstanceID() == colliderId)
                {
                    targetCollider = candidate;
                    return true;
                }
            }

            return false;
        }

        public bool TryGetColliders(ulong stableId, out IReadOnlyList<Collider> colliders)
        {
            if (registrations.TryGetValue(stableId, out var registration))
            {
                colliders = registration.Colliders;
                return true;
            }

            colliders = null;
            return false;
        }

        public bool TryAcquireExclusiveLease(
            ulong stableId,
            int ownerId,
            out GripExclusiveLease lease)
        {
            lease = default;
            if (stableId == 0UL || ownerId == 0 || !TryResolve(stableId, out _))
            {
                return false;
            }

            if (exclusiveLeases.TryGetValue(stableId, out var existing))
            {
                if (existing.OwnerId != ownerId)
                {
                    return false;
                }

                lease = new GripExclusiveLease(stableId, ownerId, existing.Token);
                return true;
            }

            var token = NextLeaseToken();
            exclusiveLeases.Add(stableId, new LeaseRecord(ownerId, token));
            lease = new GripExclusiveLease(stableId, ownerId, token);
            return true;
        }

        public bool ReleaseExclusiveLease(in GripExclusiveLease lease)
        {
            if (!lease.IsValid ||
                !exclusiveLeases.TryGetValue(lease.StableId, out var existing) ||
                existing.OwnerId != lease.OwnerId ||
                existing.Token != lease.Token)
            {
                return false;
            }

            return exclusiveLeases.Remove(lease.StableId);
        }

        public bool IsExclusivelyLeasedByOther(ulong stableId, int requestingOwnerId)
        {
            return exclusiveLeases.TryGetValue(stableId, out var lease) &&
                   lease.OwnerId != requestingOwnerId;
        }

        public bool TryGetExclusiveLeaseOwner(ulong stableId, out int ownerId)
        {
            if (exclusiveLeases.TryGetValue(stableId, out var lease))
            {
                ownerId = lease.OwnerId;
                return true;
            }

            ownerId = 0;
            return false;
        }

        private bool CanMapColliders(ulong stableId, Collider[] colliders)
        {
            if (colliders == null)
            {
                return true;
            }

            for (var i = 0; i < colliders.Length; i++)
            {
                var targetCollider = colliders[i];
                if (targetCollider == null)
                {
                    continue;
                }

                var colliderId = targetCollider.GetInstanceID();
                if (colliderToStableId.TryGetValue(colliderId, out var mappedStableId) &&
                    mappedStableId != stableId)
                {
                    if (!TryResolveCollider(colliderId, out _))
                    {
                        colliderToStableId.Remove(colliderId);
                        continue;
                    }

                    return false;
                }
            }

            return true;
        }

        private static Collider[] CopyColliders(Collider[] colliders)
        {
            if (colliders == null || colliders.Length == 0)
            {
                return Array.Empty<Collider>();
            }

            var copy = new Collider[colliders.Length];
            Array.Copy(colliders, copy, colliders.Length);
            return copy;
        }

        private void RemoveRegistration(ulong stableId, Registration registration)
        {
            registrations.Remove(stableId);
            exclusiveLeases.Remove(stableId);

            UnmapColliders(stableId, registration);
        }

        private void MapColliders(ulong stableId, Registration registration)
        {
            var colliderIds = registration.ColliderIds;
            for (var i = 0; i < colliderIds.Length; i++)
            {
                var colliderId = colliderIds[i];
                if (colliderId != 0)
                {
                    colliderToStableId[colliderId] = stableId;
                }
            }
        }

        private void UnmapColliders(ulong stableId, Registration registration)
        {
            var colliderIds = registration.ColliderIds;
            for (var i = 0; i < colliderIds.Length; i++)
            {
                var colliderId = colliderIds[i];
                if (colliderToStableId.TryGetValue(colliderId, out var mappedStableId) &&
                    mappedStableId == stableId)
                {
                    colliderToStableId.Remove(colliderId);
                }
            }
        }

        private bool TryFindRegistration(
            GrippableBody target,
            out ulong stableId,
            out Registration registration)
        {
            stableId = target.StableId;
            if (registrations.TryGetValue(stableId, out registration) &&
                registration.Target == target)
            {
                return true;
            }

            var enumerator = registrations.GetEnumerator();
            while (enumerator.MoveNext())
            {
                if (enumerator.Current.Value.Target != target)
                {
                    continue;
                }

                stableId = enumerator.Current.Key;
                registration = enumerator.Current.Value;
                enumerator.Dispose();
                return true;
            }

            enumerator.Dispose();
            stableId = 0UL;
            registration = null;
            return false;
        }

        private void NotifyInvalidated(
            ulong stableId,
            GrippableBody target,
            GripTargetInvalidationReason reason)
        {
            var handlers = TargetInvalidated?.GetInvocationList();
            if (handlers == null)
            {
                return;
            }

            var invalidation = new GripTargetInvalidation(stableId, target, reason);
            for (var i = 0; i < handlers.Length; i++)
            {
                try
                {
                    ((Action<GripTargetInvalidation>)handlers[i]).Invoke(invalidation);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
            }
        }

        private static void NotifyRegistryAvailable(GripTargetRegistry availableRegistry)
        {
            var handlers = RegistryAvailable?.GetInvocationList();
            if (handlers == null)
            {
                return;
            }

            for (var i = 0; i < handlers.Length; i++)
            {
                try
                {
                    ((Action<GripTargetRegistry>)handlers[i]).Invoke(availableRegistry);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, availableRegistry);
                }
            }
        }

        private void BindActiveTargets()
        {
            var targets = FindObjectsByType<GrippableBody>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.InstanceID);
            for (var i = 0; i < targets.Length; i++)
            {
                targets[i]?.TryBindAvailableRegistry(this);
            }
        }

        private uint NextLeaseToken()
        {
            var token = nextLeaseToken++;
            if (token == 0U)
            {
                token = nextLeaseToken++;
            }

            return token;
        }

        private void ReportDuplicate(string code, int sourceId, ulong stableId = 0UL)
        {
            if (diagnosticsSink != null)
            {
                var sample = new PhysicsDiagnosticSample(
                    sourceId,
                    0U,
                    PhysicsDiagnosticSeverity.Error,
                    code,
                    stableId <= 16777216UL ? stableId : 0f);
                diagnosticsSink.Report(in sample);
                return;
            }

            Debug.LogError(
                $"[Grip:{code}] source={sourceId} stableTargetId={stableId}",
                this);
        }
    }
}
