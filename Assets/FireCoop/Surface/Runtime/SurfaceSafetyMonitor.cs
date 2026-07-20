using System;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Surface
{
    [DisallowMultipleComponent]
    public sealed class SurfaceSafetyMonitor : MonoBehaviour, IPhysicsTickable
    {
        [SerializeField]
        private WettableSurface[] surfaces = Array.Empty<WettableSurface>();

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int sampleIntervalTicks = 60;

        [SerializeField]
        private int maximumAssignmentsPerSample = 4;

        [SerializeField]
        private int maximumTransitionsPerSample = 2;

        [SerializeField]
        private int physicsMaterialSampleIntervalTicks = 600;

        [SerializeField]
        private int sustainedMaterialGrowthSampleCount = 3;

        [SerializeField]
        private int stableRegistrationId = 19010;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private int[] lastAssignmentCounts = Array.Empty<int>();
        private int[] lastTransitionCounts = Array.Empty<int>();
        private int[] lastMutationCounts = Array.Empty<int>();
        private int lastPhysicsMaterialInstanceCount;
        private int consecutivePhysicsMaterialGrowthSamples;
        private bool registered;

        public int TickOrder => 19010;
        public bool HasHardFailure { get; private set; }
        public int NonFiniteFailureCount { get; private set; }
        public int RangeFailureCount { get; private set; }
        public int ThrashingFailureCount { get; private set; }
        public int SharedAssetMutationFailureCount { get; private set; }
        public int UnexpectedMaterialFailureCount { get; private set; }
        public int NonAuthorityMutationFailureCount { get; private set; }
        public int LargeColliderWetWarningCount { get; private set; }
        public int PhysicsMaterialGrowthFailureCount { get; private set; }

        private void Awake()
        {
            surfaces ??= Array.Empty<WettableSurface>();
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            EnsureCounterBuffers();
            CapturePhysicsMaterialCountBaseline();
        }

        private void OnEnable()
        {
            surfaces ??= Array.Empty<WettableSurface>();
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            EnsureCounterBuffers();
            CaptureCounters();
            CapturePhysicsMaterialCountBaseline();
            RegisterWithCoordinator();
        }

        private void OnDisable()
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
        }

        public void Configure(
            WettableSurface[] monitoredSurfaces,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId = 19010,
            int intervalTicks = 60,
            int maximumAssignments = 4,
            int maximumTransitions = 2)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            surfaces = monitoredSurfaces ?? Array.Empty<WettableSurface>();
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            sampleIntervalTicks = Mathf.Max(1, intervalTicks);
            maximumAssignmentsPerSample = Mathf.Max(0, maximumAssignments);
            maximumTransitionsPerSample = Mathf.Max(0, maximumTransitions);
            ResetFailures();
            EnsureCounterBuffers();
            CaptureCounters();
            CapturePhysicsMaterialCountBaseline();
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
            }
        }

        public void Configure(
            WettableSurface[] monitoredSurfaces,
            SurfaceUpdateScheduler updateScheduler,
            IPhysicsDiagnosticsSink sink,
            int registrationId = 19010)
        {
            Configure(
                monitoredSurfaces,
                updateScheduler != null ? updateScheduler.TickCoordinator : null,
                sink,
                registrationId);
        }

        public void ConfigureForTests(
            WettableSurface[] monitoredSurfaces,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink = null,
            int registrationId = 19010,
            int intervalTicks = 60,
            int maximumAssignments = 4,
            int maximumTransitions = 2)
        {
            Configure(
                monitoredSurfaces,
                coordinator,
                sink,
                registrationId,
                intervalTicks,
                maximumAssignments,
                maximumTransitions);
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            CheckEveryTick(in context);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (context.Tick %
                (uint)Mathf.Max(1, physicsMaterialSampleIntervalTicks) == 0U)
            {
                CheckPhysicsMaterialInstanceTrend(in context);
            }
#endif
            if (context.Tick % (uint)Mathf.Max(1, sampleIntervalTicks) != 0U)
            {
                return;
            }

            CheckSampledState(in context);
        }

        private void CheckEveryTick(in PhysicsTickContext context)
        {
            for (var i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                if (surface == null)
                {
                    continue;
                }

                var telemetry = surface.Telemetry;
                if (!telemetry.HasFiniteState)
                {
                    NonFiniteFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_NON_FINITE_STATE",
                        telemetry.Wetness01);
                }

                if (telemetry.Wetness01 < 0f || telemetry.Wetness01 > 1f)
                {
                    RangeFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_WETNESS_OUT_OF_RANGE",
                        telemetry.Wetness01);
                }

                if (!context.HasSimulationAuthority &&
                    surface.MutationCount > lastMutationCounts[i])
                {
                    NonAuthorityMutationFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_NON_AUTHORITY_MUTATION",
                        surface.MutationCount - lastMutationCounts[i]);
                }

                lastMutationCounts[i] = surface.MutationCount;
            }
        }

        private void CheckSampledState(in PhysicsTickContext context)
        {
            for (var i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                if (surface == null)
                {
                    continue;
                }

                var assignmentDelta =
                    (surface.FrictionStrategy != null
                        ? surface.FrictionStrategy.MaterialAssignmentCount
                        : 0) -
                    lastAssignmentCounts[i];
                if (assignmentDelta > maximumAssignmentsPerSample)
                {
                    ThrashingFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_MATERIAL_ASSIGNMENT_THRASH",
                        assignmentDelta);
                }

                var transitionDelta =
                    surface.StateTransitionCount - lastTransitionCounts[i];
                if (transitionDelta > maximumTransitionsPerSample)
                {
                    ThrashingFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_STATE_THRASH",
                        transitionDelta);
                }

                if (surface.FrictionStrategy == null)
                {
                    UnexpectedMaterialFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_FRICTION_STRATEGY_MISSING",
                        0f);
                    continue;
                }

                if (surface.FrictionStrategy.HasSharedAssetMutation())
                {
                    SharedAssetMutationFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_SHARED_ASSET_MUTATION",
                        0f);
                }

                if (surface.FrictionStrategy.HasUnexpectedRuntimeMaterial())
                {
                    UnexpectedMaterialFailureCount++;
                    ReportHardFailure(
                        surface,
                        context.Tick,
                        "SURFACE_SAFETY_UNEXPECTED_MATERIAL_INSTANCE",
                        surface.FrictionStrategy.CurrentMaterialId);
                }

                if (surface.Wetness01 > 0f &&
                    IsColliderLargerThanTileThreshold(surface))
                {
                    LargeColliderWetWarningCount++;
                    Report(
                        surface,
                        context.Tick,
                        PhysicsDiagnosticSeverity.Warning,
                        "SURFACE_SAFETY_LARGE_COLLIDER_WET",
                        LargestBoundsAxis(surface.TargetCollider.bounds));
                }

                lastAssignmentCounts[i] =
                    surface.FrictionStrategy != null
                        ? surface.FrictionStrategy.MaterialAssignmentCount
                        : 0;
                lastTransitionCounts[i] = surface.StateTransitionCount;
            }
        }

        private bool IsColliderLargerThanTileThreshold(WettableSurface surface)
        {
            return surface.TargetCollider != null &&
                   surface.Profile != null &&
                   LargestBoundsAxis(surface.TargetCollider.bounds) >
                   surface.Profile.TileSizeWarningThreshold;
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
                    null,
                    0U,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_SAFETY_REGISTRATION_ID_INVALID",
                    0f);
                HasHardFailure = true;
                return;
            }

            registered = tickCoordinator.Register(this, stableRegistrationId);
            if (!registered)
            {
                Report(
                    null,
                    tickCoordinator.SimulationTick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_SAFETY_REGISTRATION_FAILED",
                    stableRegistrationId);
                HasHardFailure = true;
            }
        }

        private void EnsureCounterBuffers()
        {
            var count = surfaces != null ? surfaces.Length : 0;
            if (lastAssignmentCounts.Length == count &&
                lastTransitionCounts.Length == count &&
                lastMutationCounts.Length == count)
            {
                return;
            }

            lastAssignmentCounts = new int[count];
            lastTransitionCounts = new int[count];
            lastMutationCounts = new int[count];
        }

        private void CaptureCounters()
        {
            for (var i = 0; i < surfaces.Length; i++)
            {
                var surface = surfaces[i];
                if (surface == null)
                {
                    continue;
                }

                lastAssignmentCounts[i] =
                    surface.FrictionStrategy != null
                        ? surface.FrictionStrategy.MaterialAssignmentCount
                        : 0;
                lastTransitionCounts[i] = surface.StateTransitionCount;
                lastMutationCounts[i] = surface.MutationCount;
            }
        }

        private void ResetFailures()
        {
            HasHardFailure = false;
            NonFiniteFailureCount = 0;
            RangeFailureCount = 0;
            ThrashingFailureCount = 0;
            SharedAssetMutationFailureCount = 0;
            UnexpectedMaterialFailureCount = 0;
            NonAuthorityMutationFailureCount = 0;
            LargeColliderWetWarningCount = 0;
            PhysicsMaterialGrowthFailureCount = 0;
            consecutivePhysicsMaterialGrowthSamples = 0;
        }

        private void CapturePhysicsMaterialCountBaseline()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            lastPhysicsMaterialInstanceCount = CountLoadedPhysicsMaterials();
            consecutivePhysicsMaterialGrowthSamples = 0;
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void CheckPhysicsMaterialInstanceTrend(
            in PhysicsTickContext context)
        {
            var currentCount = CountLoadedPhysicsMaterials();
            if (currentCount > lastPhysicsMaterialInstanceCount)
            {
                consecutivePhysicsMaterialGrowthSamples++;
            }
            else
            {
                consecutivePhysicsMaterialGrowthSamples = 0;
            }

            lastPhysicsMaterialInstanceCount = currentCount;
            if (consecutivePhysicsMaterialGrowthSamples <
                Mathf.Max(1, sustainedMaterialGrowthSampleCount))
            {
                return;
            }

            PhysicsMaterialGrowthFailureCount++;
            consecutivePhysicsMaterialGrowthSamples = 0;
            ReportHardFailure(
                null,
                context.Tick,
                "SURFACE_SAFETY_PHYSICS_MATERIAL_COUNT_GROWTH",
                currentCount);
        }

        private static int CountLoadedPhysicsMaterials()
        {
            return Resources.FindObjectsOfTypeAll<PhysicsMaterial>().Length;
        }
#endif

        private void ReportHardFailure(
            WettableSurface surface,
            uint tick,
            string code,
            float value)
        {
            HasHardFailure = true;
            Report(
                surface,
                tick,
                PhysicsDiagnosticSeverity.HardFailure,
                code,
                value);
        }

        private void Report(
            WettableSurface surface,
            uint tick,
            PhysicsDiagnosticSeverity severity,
            string code,
            float value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                surface != null ? surface.GetInstanceID() : GetInstanceID(),
                tick,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }

        private static float LargestBoundsAxis(Bounds bounds)
        {
            return Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        }
    }
}
