using System;
using System.Collections.Generic;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Surface
{
    [DisallowMultipleComponent]
    public sealed class SurfaceUpdateScheduler : MonoBehaviour,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        private static SurfaceUpdateScheduler instance;

        private readonly List<WettableSurface> surfaces =
            new List<WettableSurface>(64);
        private readonly List<WettableSurface> pendingRegistrations =
            new List<WettableSurface>(8);
        private readonly List<WettableSurface> pendingUnregistrations =
            new List<WettableSurface>(8);

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int stableRegistrationId = 7000;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private bool registered;
        private bool isTicking;
        private bool authorityLossQueued;

        public static event Action<SurfaceUpdateScheduler> SchedulerAvailable;

        public static SurfaceUpdateScheduler Instance => instance;
        public int TickOrder => 700;
        public int SurfaceCount => surfaces.Count;
        public int DuplicateStableIdRejectCount { get; private set; }
        public PhysicsTickCoordinator TickCoordinator => tickCoordinator;
        public bool IsCoordinatorRegistered => registered;
        internal bool IsTicking => isTicking;
        public bool HasSimulationAuthority =>
            tickCoordinator != null && tickCoordinator.HasSimulationAuthority;
        public uint SimulationTick =>
            tickCoordinator != null ? tickCoordinator.SimulationTick : 0U;
        public bool RequiresAuthorityLossTick => HasPendingAuthoritativeWork();
        public bool IsAuthorityStateClean => !HasPendingAuthoritativeWork();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            SchedulerAvailable = null;
        }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            if (instance != null && instance != this)
            {
                Debug.LogError(
                    "[SurfaceUpdateScheduler] Only one scheduler may exist per world.",
                    this);
                enabled = false;
                return;
            }

            instance = this;
        }

        private void OnEnable()
        {
            if (instance != null && instance != this)
            {
                Debug.LogError(
                    "[SurfaceUpdateScheduler] Only one scheduler may exist per world.",
                    this);
                enabled = false;
                return;
            }

            instance = this;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            RegisterWithCoordinator();
            NotifySchedulerAvailable();
        }

        private void OnDisable()
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
            authorityLossQueued = false;
            isTicking = false;
            for (var i = 0; i < surfaces.Count; i++)
            {
                if (surfaces[i] != null)
                {
                    surfaces[i].NotifySchedulerShutdown(this);
                }
            }

            for (var i = 0; i < pendingRegistrations.Count; i++)
            {
                if (pendingRegistrations[i] != null)
                {
                    pendingRegistrations[i].NotifySchedulerShutdown(this);
                }
            }

            surfaces.Clear();
            pendingRegistrations.Clear();
            pendingUnregistrations.Clear();
            if (instance == this)
            {
                instance = null;
            }
        }

        public void Configure(
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId = 7000)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            authorityLossQueued = false;
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
                NotifySchedulerAvailable();
            }
        }

        public void ConfigureForTests(
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink = null,
            int registrationId = 7000)
        {
            Configure(coordinator, sink, registrationId);
        }

        public bool RegisterSurface(WettableSurface surface)
        {
            if (!isActiveAndEnabled ||
                !registered ||
                surface == null ||
                surface.StableId == 0UL)
            {
                if (surface != null && surface.StableId == 0UL)
                {
                    Report(
                        surface.GetInstanceID(),
                        PhysicsDiagnosticSeverity.HardFailure,
                        "SURFACE_STABLE_ID_INVALID",
                        0f);
                }

                return false;
            }

            if (ContainsReference(surfaces, surface))
            {
                RemovePendingUnregistration(surface);
                surface.NotifySchedulerRegistered(this);
                return true;
            }

            if (ContainsReference(pendingRegistrations, surface))
            {
                surface.NotifySchedulerRegistered(this);
                return true;
            }

            var duplicate = FindByStableId(surface.StableId);
            if (duplicate != null && duplicate != surface)
            {
                DuplicateStableIdRejectCount++;
                Report(
                    surface.GetInstanceID(),
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_DUPLICATE_STABLE_ID",
                    ToDiagnosticValue(surface.StableId));
                return false;
            }

            if (isTicking)
            {
                pendingRegistrations.Add(surface);
                surface.NotifySchedulerRegistered(this);
                return true;
            }

            surfaces.Add(surface);
            surfaces.Sort(CompareSurfaces);
            surface.NotifySchedulerRegistered(this);
            return true;
        }

        public bool UnregisterSurface(WettableSurface surface)
        {
            if (surface == null)
            {
                return false;
            }

            for (var i = pendingRegistrations.Count - 1; i >= 0; i--)
            {
                if (pendingRegistrations[i] == surface)
                {
                    pendingRegistrations.RemoveAt(i);
                    surface.NotifySchedulerUnregistered(this);
                    return true;
                }
            }

            for (var i = surfaces.Count - 1; i >= 0; i--)
            {
                if (surfaces[i] != surface)
                {
                    continue;
                }

                if (isTicking)
                {
                    if (!ContainsReference(pendingUnregistrations, surface))
                    {
                        pendingUnregistrations.Add(surface);
                    }
                }
                else
                {
                    surfaces.RemoveAt(i);
                }

                surface.NotifySchedulerUnregistered(this);
                return true;
            }

            surface.NotifySchedulerUnregistered(this);
            return false;
        }

        public WettableSurface GetSurfaceAt(int index)
        {
            return index >= 0 && index < surfaces.Count ? surfaces[index] : null;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            isTicking = true;
            try
            {
                for (var i = 0; i < surfaces.Count; i++)
                {
                    var surface = surfaces[i];
                    if (surface == null ||
                        ContainsReference(pendingUnregistrations, surface))
                    {
                        continue;
                    }

                    if (context.HasSimulationAuthority)
                    {
                        surface.ProcessAuthoritySchedulerTick(in context);
                    }
                    else
                    {
                        surface.ProcessNonAuthoritySchedulerTick(in context);
                    }
                }
            }
            finally
            {
                isTicking = false;
                ApplyPendingChanges();
            }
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

            for (var i = 0; i < surfaces.Count; i++)
            {
                if (surfaces[i] != null)
                {
                    surfaces[i].DiscardPendingAuthorityState(context.Tick);
                }
            }

            authorityLossQueued = false;
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
        }

        private bool HasPendingAuthoritativeWork()
        {
            for (var i = 0; i < surfaces.Count; i++)
            {
                if (surfaces[i] != null && surfaces[i].HasPendingAuthorityState)
                {
                    return true;
                }
            }

            return false;
        }

        private void RegisterWithCoordinator()
        {
            if (registered || tickCoordinator == null)
            {
                return;
            }

            if (stableRegistrationId == 0)
            {
                Report(
                    GetInstanceID(),
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_SCHEDULER_REGISTRATION_ID_INVALID",
                    0f);
                return;
            }

            registered = tickCoordinator.Register(this, stableRegistrationId);
            if (!registered)
            {
                Report(
                    GetInstanceID(),
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_SCHEDULER_REGISTRATION_FAILED",
                    stableRegistrationId);
            }
        }

        private void NotifySchedulerAvailable()
        {
            var handlers = SchedulerAvailable;
            if (handlers == null)
            {
                return;
            }

            try
            {
                handlers(this);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void ApplyPendingChanges()
        {
            var addedSurface = false;
            for (var pendingIndex = 0;
                 pendingIndex < pendingUnregistrations.Count;
                 pendingIndex++)
            {
                var pending = pendingUnregistrations[pendingIndex];
                for (var index = surfaces.Count - 1; index >= 0; index--)
                {
                    if (surfaces[index] == pending)
                    {
                        surfaces.RemoveAt(index);
                        break;
                    }
                }
            }

            pendingUnregistrations.Clear();
            for (var i = 0; i < pendingRegistrations.Count; i++)
            {
                var pending = pendingRegistrations[i];
                if (pending == null ||
                    FindRegisteredByStableId(pending.StableId) != null)
                {
                    continue;
                }

                surfaces.Add(pending);
                addedSurface = true;
            }

            pendingRegistrations.Clear();
            if (addedSurface)
            {
                surfaces.Sort(CompareSurfaces);
            }
        }

        private WettableSurface FindRegisteredByStableId(ulong stableId)
        {
            for (var i = 0; i < surfaces.Count; i++)
            {
                var current = surfaces[i];
                if (current != null && current.StableId == stableId)
                {
                    return current;
                }
            }

            return null;
        }

        private WettableSurface FindByStableId(ulong stableId)
        {
            for (var i = 0; i < surfaces.Count; i++)
            {
                var current = surfaces[i];
                if (current != null && current.StableId == stableId)
                {
                    return current;
                }
            }

            for (var i = 0; i < pendingRegistrations.Count; i++)
            {
                var current = pendingRegistrations[i];
                if (current != null && current.StableId == stableId)
                {
                    return current;
                }
            }

            return null;
        }

        private static bool ContainsReference(
            List<WettableSurface> collection,
            WettableSurface surface)
        {
            for (var i = 0; i < collection.Count; i++)
            {
                if (collection[i] == surface)
                {
                    return true;
                }
            }

            return false;
        }

        private bool RemovePendingUnregistration(WettableSurface surface)
        {
            for (var i = pendingUnregistrations.Count - 1; i >= 0; i--)
            {
                if (pendingUnregistrations[i] != surface)
                {
                    continue;
                }

                pendingUnregistrations.RemoveAt(i);
                return true;
            }

            return false;
        }

        private static int CompareSurfaces(
            WettableSurface left,
            WettableSurface right)
        {
            if (left == null)
            {
                return right == null ? 0 : 1;
            }

            if (right == null)
            {
                return -1;
            }

            return left.StableId.CompareTo(right.StableId);
        }

        private void Report(
            int sourceId,
            PhysicsDiagnosticSeverity severity,
            string code,
            float value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                sourceId,
                SimulationTick,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }

        private static float ToDiagnosticValue(ulong value)
        {
            return value <= 16777216UL ? value : value % 16777216UL;
        }
    }
}
