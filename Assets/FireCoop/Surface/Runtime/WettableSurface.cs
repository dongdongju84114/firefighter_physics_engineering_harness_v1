using System;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    [DisallowMultipleComponent]
    public sealed class WettableSurface : MonoBehaviour, IWettableSurface
    {
        private const float MaximumAbsorbedAccumulatorPerFluid = 60f;

        [SerializeField]
        private ulong stableId = 1UL;

        [SerializeField]
        private Collider targetCollider;

        [SerializeField]
        private SurfaceProfile profile;

        [SerializeField]
        private SurfaceUpdateScheduler scheduler;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private DiscreteMaterialFrictionStrategy frictionStrategy =
            new DiscreteMaterialFrictionStrategy();

        private readonly SurfaceWetnessModel wetnessModel =
            new SurfaceWetnessModel();

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private SurfaceProfile initializedProfile;
        private float waterAbsorbedDoseAccumulator;
        private float foamAbsorbedDoseAccumulator;
        private float agentAbsorbedDoseAccumulator;
        private float unknownAbsorbedDoseAccumulator;
        private float absorbedDoseThisContactTick;
        private float accumulatedDeltaTime;
        private uint doseAccumulatorTick;
        private uint lastReplicatedStateTick;
        private int accumulatedTickCount;
        private bool initialized;
        private bool schedulerRegistered;
        private bool materialNeedsApply = true;
        private bool hasReplicatedStateTick;

        public event Action<SurfaceWetnessState> StateChanged;
        public event Action<SurfaceTelemetry> TelemetryProduced;

        public ulong StableId => stableId;
        public Collider TargetCollider => targetCollider;
        public SurfaceProfile Profile => profile;
        public SurfaceUpdateScheduler Scheduler => scheduler;
        internal DiscreteMaterialFrictionStrategy FrictionStrategy => frictionStrategy;
        internal SurfaceWetnessModel WetnessModel => wetnessModel;
        public bool IsInitialized => initialized;
        public bool IsSchedulerRegistered => schedulerRegistered;
        public bool HasPendingAuthorityState =>
            DoseAccumulator > 0f ||
            accumulatedTickCount > 0 ||
            accumulatedDeltaTime > 0f;
        public float Wetness01 => wetnessModel.Wetness01;
        public SurfaceState State => wetnessModel.State;
        public float DoseAccumulator =>
            waterAbsorbedDoseAccumulator +
            foamAbsorbedDoseAccumulator +
            agentAbsorbedDoseAccumulator +
            unknownAbsorbedDoseAccumulator;
        public int StateTransitionCount { get; private set; }
        public int RejectedDoseCount { get; private set; }
        public int RejectedNonAuthorityDoseCount { get; private set; }
        public int NonAuthorityMutationCount { get; private set; }
        public int MutationCount { get; private set; }
        public int ReplicatedStateApplyCount { get; private set; }
        public int MaterialAssignmentCount =>
            frictionStrategy != null ? frictionStrategy.MaterialAssignmentCount : 0;
        public bool HasSharedAssetMutation =>
            frictionStrategy != null && frictionStrategy.HasSharedAssetMutation();
        public bool HasUnexpectedRuntimeMaterial =>
            frictionStrategy != null && frictionStrategy.HasUnexpectedRuntimeMaterial();
        public uint LastAuthorityMutationTick { get; private set; }
        public SurfaceTelemetry Telemetry { get; private set; }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            scheduler ??= SurfaceUpdateScheduler.Instance;
            InitializeRuntime(true);
        }

        private void OnEnable()
        {
            SurfaceUpdateScheduler.SchedulerAvailable -= HandleSchedulerAvailable;
            SurfaceUpdateScheduler.SchedulerAvailable += HandleSchedulerAvailable;
            scheduler ??= SurfaceUpdateScheduler.Instance;
            InitializeRuntime(false);
            RegisterWithScheduler();
        }

        private void OnDisable()
        {
            SurfaceUpdateScheduler.SchedulerAvailable -= HandleSchedulerAvailable;
            if (schedulerRegistered && scheduler != null)
            {
                scheduler.UnregisterSurface(this);
            }

            schedulerRegistered = false;
            DiscardPendingAuthorityState(
                scheduler != null ? scheduler.SimulationTick : 0U);
            if (profile != null && profile.RestoreOriginalOnDisable)
            {
                frictionStrategy?.RestoreOriginal();
                materialNeedsApply = true;
            }
        }

        private void OnDestroy()
        {
            frictionStrategy?.RestoreOriginal();
        }

        public bool Configure(
            ulong surfaceStableId,
            Collider surfaceCollider,
            SurfaceProfile surfaceProfile,
            SurfaceUpdateScheduler updateScheduler,
            IPhysicsDiagnosticsSink sink)
        {
            if (initialized &&
                (surfaceStableId != stableId || surfaceCollider != targetCollider))
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_IDENTITY_RECONFIGURE_REJECTED",
                    0f);
                return false;
            }

            var reconfigurationScheduler = scheduler ?? updateScheduler;
            if (reconfigurationScheduler != null &&
                reconfigurationScheduler.IsTicking)
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_RECONFIGURE_DURING_TICK_REJECTED",
                    0f);
                return false;
            }

            if ((initialized || schedulerRegistered) &&
                scheduler != null &&
                !scheduler.HasSimulationAuthority)
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_NON_AUTHORITY_RECONFIGURE_REJECTED",
                    0f);
                return false;
            }

            if (schedulerRegistered && scheduler != null)
            {
                scheduler.UnregisterSurface(this);
            }

            schedulerRegistered = false;
            frictionStrategy?.RestoreOriginal();
            stableId = surfaceStableId;
            targetCollider = surfaceCollider;
            profile = surfaceProfile;
            scheduler = updateScheduler;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            initializedProfile = null;
            ResetRuntimeCounters();
            initialized = InitializeRuntime(true);
            if (isActiveAndEnabled)
            {
                RegisterWithScheduler();
            }

            return initialized && (!isActiveAndEnabled || schedulerRegistered);
        }

        public bool ConfigureForTests(
            ulong surfaceStableId,
            Collider surfaceCollider,
            SurfaceProfile surfaceProfile,
            SurfaceUpdateScheduler updateScheduler,
            IPhysicsDiagnosticsSink sink = null)
        {
            return Configure(
                surfaceStableId,
                surfaceCollider,
                surfaceProfile,
                updateScheduler,
                sink);
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            if (!isActiveAndEnabled ||
                !initialized ||
                !schedulerRegistered ||
                scheduler == null)
            {
                RejectDose(
                    "SURFACE_DOSE_RECEIVER_NOT_READY",
                    contact.NormalizedDose,
                    false);
                return;
            }

            if (!scheduler.HasSimulationAuthority)
            {
                RejectDose(
                    "SURFACE_DOSE_NON_AUTHORITY_REJECTED",
                    contact.NormalizedDose,
                    true);
                return;
            }

            if (contact.Tick != scheduler.SimulationTick)
            {
                RejectDose(
                    "SURFACE_DOSE_TICK_MISMATCH",
                    contact.Tick,
                    false);
                return;
            }

            if (contact.ReceiverId != 0UL && contact.ReceiverId != stableId)
            {
                RejectDose(
                    "SURFACE_DOSE_RECEIVER_ID_MISMATCH",
                    contact.NormalizedDose,
                    false);
                return;
            }

            var dose = contact.NormalizedDose;
            if (!IsFinite(dose) || dose < 0f || dose > 1f)
            {
                RejectDose("SURFACE_DOSE_OUT_OF_RANGE", dose, false);
                return;
            }

            if (dose <= 0f)
            {
                return;
            }

            if (doseAccumulatorTick != contact.Tick)
            {
                doseAccumulatorTick = contact.Tick;
                absorbedDoseThisContactTick = 0f;
            }

            var absorption = profile.GetAbsorptionMultiplier(contact.FluidType);
            var requestedAbsorbedDose = dose * absorption;
            if (!IsFinite(absorption) ||
                absorption < 0f ||
                !IsFinite(requestedAbsorbedDose) ||
                requestedAbsorbedDose < 0f)
            {
                RejectDose(
                    "SURFACE_DOSE_ABSORPTION_INVALID",
                    requestedAbsorbedDose,
                    false);
                return;
            }

            var remainingDoseForTick = Mathf.Max(
                0f,
                profile.MaximumDosePerTick - absorbedDoseThisContactTick);
            var acceptedAbsorbedDose = Mathf.Min(
                requestedAbsorbedDose,
                remainingDoseForTick);
            if (acceptedAbsorbedDose <= 0f || absorption <= 0f)
            {
                return;
            }

            absorbedDoseThisContactTick += acceptedAbsorbedDose;

            switch (contact.FluidType)
            {
                case FluidType.Water:
                    waterAbsorbedDoseAccumulator = AddDose(
                        waterAbsorbedDoseAccumulator,
                        acceptedAbsorbedDose);
                    break;
                case FluidType.Foam:
                    foamAbsorbedDoseAccumulator = AddDose(
                        foamAbsorbedDoseAccumulator,
                        acceptedAbsorbedDose);
                    break;
                case FluidType.FireSuppressantAgent:
                    agentAbsorbedDoseAccumulator = AddDose(
                        agentAbsorbedDoseAccumulator,
                        acceptedAbsorbedDose);
                    break;
                default:
                    unknownAbsorbedDoseAccumulator = AddDose(
                        unknownAbsorbedDoseAccumulator,
                        acceptedAbsorbedDose);
                    break;
            }
        }

        public bool TryApplyReplicatedState(in SurfaceWetnessState replicatedState)
        {
            if (!isActiveAndEnabled ||
                !initialized ||
                !schedulerRegistered ||
                scheduler == null ||
                scheduler.HasSimulationAuthority ||
                replicatedState.StableId == 0UL ||
                replicatedState.StableId != stableId ||
                !replicatedState.HasFiniteState ||
                !replicatedState.Accepted ||
                !profile.IsStateConsistent(
                    replicatedState.State,
                    replicatedState.Wetness01) ||
                (hasReplicatedStateTick &&
                 !IsTickNewer(replicatedState.Tick, lastReplicatedStateTick)))
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_REPLICATED_STATE_REJECTED",
                    replicatedState.Wetness01);
                return false;
            }

            var previousState = State;
            var previousWetness = Wetness01;
            if (!EnsureFrictionStrategyInitialized())
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_REPLICATED_MATERIAL_INITIALIZATION_FAILED",
                    replicatedState.Wetness01);
                return false;
            }

            if (!frictionStrategy.TryApplyState(
                    replicatedState.State,
                    replicatedState.Wetness01))
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_REPLICATED_MATERIAL_APPLY_FAILED",
                    Wetness01);
                frictionStrategy.RestoreOriginal();
                materialNeedsApply = true;
                return false;
            }

            if (!wetnessModel.TryApplyReplicatedState(in replicatedState))
            {
                frictionStrategy.TryApplyState(previousState, previousWetness);
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_REPLICATED_MODEL_REJECTED",
                    replicatedState.Wetness01);
                return false;
            }

            materialNeedsApply = false;
            lastReplicatedStateTick = replicatedState.Tick;
            hasReplicatedStateTick = true;
            ReplicatedStateApplyCount++;
            if (previousState != State)
            {
                StateTransitionCount++;
                PublishStateChanged(
                    replicatedState.Tick,
                    true,
                    false,
                    true);
            }

            PublishTelemetry(replicatedState.Tick);
            return true;
        }

        public SurfaceWetnessState CreateSnapshot(uint tick)
        {
            return new SurfaceWetnessState(
                tick,
                stableId,
                Wetness01,
                State,
                false,
                wetnessModel.ReplicationDirty,
                true);
        }

        public void MarkReplicationClean()
        {
            wetnessModel.MarkReplicationClean();
            PublishTelemetry(
                scheduler != null ? scheduler.SimulationTick : 0U);
        }

        internal void ProcessAuthoritySchedulerTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority ||
                !initialized ||
                !schedulerRegistered ||
                profile == null)
            {
                return;
            }

            accumulatedDeltaTime += context.DeltaTime;
            accumulatedTickCount++;
            if (accumulatedTickCount < profile.UpdateTickDivisor)
            {
                return;
            }

            var previousWetness = Wetness01;
            var previousState = State;
            var previousAssignmentCount = frictionStrategy.MaterialAssignmentCount;
            wetnessModel.BeginUpdate(accumulatedTickCount);
            ApplyAccumulatedDose(context.Tick, waterAbsorbedDoseAccumulator);
            ApplyAccumulatedDose(context.Tick, foamAbsorbedDoseAccumulator);
            ApplyAccumulatedDose(context.Tick, agentAbsorbedDoseAccumulator);
            ApplyAccumulatedDose(context.Tick, unknownAbsorbedDoseAccumulator);
            var decayResult = wetnessModel.TickDecay(
                context.Tick,
                accumulatedDeltaTime);
            ClearPendingAccumulators();
            if (!decayResult.Accepted || !decayResult.HasFiniteState)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_WETNESS_MODEL_UPDATE_FAILED",
                    Wetness01);
                FailClosed();
                return;
            }

            var stateChanged = previousState != State;
            if (materialNeedsApply || stateChanged)
            {
                if (!EnsureFrictionStrategyInitialized() ||
                    !frictionStrategy.TryApplyState(State, Wetness01))
                {
                    Report(
                        PhysicsDiagnosticSeverity.HardFailure,
                        "SURFACE_MATERIAL_STATE_APPLY_FAILED",
                        Wetness01);
                    FailClosed();
                    return;
                }

                materialNeedsApply = false;
            }

            var assignmentChanged =
                previousAssignmentCount != frictionStrategy.MaterialAssignmentCount;
            var wetnessChanged = !Mathf.Approximately(previousWetness, Wetness01);
            if (wetnessChanged || stateChanged || assignmentChanged)
            {
                MutationCount++;
                LastAuthorityMutationTick = context.Tick;
            }

            if (stateChanged)
            {
                StateTransitionCount++;
                PublishStateChanged(
                    context.Tick,
                    true,
                    wetnessModel.ReplicationDirty,
                    true);
            }

            PublishTelemetry(context.Tick);
        }

        internal void ProcessNonAuthoritySchedulerTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority && HasPendingAuthorityState)
            {
                DiscardPendingAuthorityState(context.Tick);
                Report(
                    PhysicsDiagnosticSeverity.Warning,
                    "SURFACE_NON_AUTHORITY_PENDING_STATE_DROPPED",
                    0f);
            }
        }

        internal void DiscardPendingAuthorityState(uint tick)
        {
            ClearPendingAccumulators();
            PublishTelemetry(tick);
        }

        internal void NotifySchedulerRegistered(SurfaceUpdateScheduler source)
        {
            if (source == null)
            {
                return;
            }

            scheduler = source;
            schedulerRegistered = true;
        }

        internal void NotifySchedulerUnregistered(SurfaceUpdateScheduler source)
        {
            if (scheduler == source)
            {
                schedulerRegistered = false;
            }
        }

        internal void NotifySchedulerShutdown(SurfaceUpdateScheduler source)
        {
            if (scheduler != source)
            {
                return;
            }

            schedulerRegistered = false;
            scheduler = null;
            ClearPendingAccumulators();
        }

        private bool InitializeRuntime(bool resetModel)
        {
            initialized = false;
            if (stableId == 0UL)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_STABLE_ID_INVALID",
                    0f);
                frictionStrategy?.RestoreOriginal();
                return false;
            }

            if (targetCollider == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_COLLIDER_MISSING",
                    0f);
                frictionStrategy?.RestoreOriginal();
                return false;
            }

            if (profile == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_PROFILE_INVALID",
                    0f);
                frictionStrategy?.RestoreOriginal();
                return false;
            }

            if (profile.ContactModificationEnabled)
            {
                Report(
                    PhysicsDiagnosticSeverity.Warning,
                    "SURFACE_CONTACT_MODIFICATION_FALLBACK_DISCRETE",
                    0f);
            }

            if (!profile.IsValid(out var diagnosticCode))
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    diagnosticCode,
                    0f);
                frictionStrategy?.RestoreOriginal();
                return false;
            }

            frictionStrategy ??= new DiscreteMaterialFrictionStrategy();
            if (resetModel || frictionStrategy.MaterialSet != profile.MaterialSet)
            {
                frictionStrategy.Configure(
                    profile.MaterialSet,
                    diagnosticsSink,
                    GetInstanceID());
            }

            if (resetModel ||
                !wetnessModel.IsInitialized ||
                initializedProfile != profile)
            {
                if (!wetnessModel.Initialize(profile))
                {
                    Report(
                        PhysicsDiagnosticSeverity.HardFailure,
                        "SURFACE_WETNESS_MODEL_INITIALIZATION_FAILED",
                        0f);
                    frictionStrategy.RestoreOriginal();
                    return false;
                }

                initializedProfile = profile;
            }

            if (!EnsureFrictionStrategyInitialized())
            {
                return false;
            }

            materialNeedsApply = true;
            initialized = true;
            PublishTelemetry(scheduler != null ? scheduler.SimulationTick : 0U);
            return true;
        }

        private bool EnsureFrictionStrategyInitialized()
        {
            if (frictionStrategy == null)
            {
                return false;
            }

            if (frictionStrategy.IsInitialized &&
                frictionStrategy.TargetCollider == targetCollider)
            {
                return true;
            }

            if (frictionStrategy.MaterialSet != profile.MaterialSet)
            {
                frictionStrategy.Configure(
                    profile.MaterialSet,
                    diagnosticsSink,
                    GetInstanceID());
            }

            return frictionStrategy.TryInitialize(targetCollider);
        }

        private void RegisterWithScheduler()
        {
            if (schedulerRegistered || !isActiveAndEnabled)
            {
                return;
            }

            if (!initialized && !InitializeRuntime(false))
            {
                return;
            }

            scheduler ??= SurfaceUpdateScheduler.Instance;
            if (scheduler == null || !scheduler.isActiveAndEnabled)
            {
                return;
            }

            schedulerRegistered = scheduler.RegisterSurface(this);
            if (!schedulerRegistered)
            {
                frictionStrategy.RestoreOriginal();
                materialNeedsApply = true;
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_SCHEDULER_REGISTRATION_FAILED",
                    0f);
            }
        }

        private void HandleSchedulerAvailable(SurfaceUpdateScheduler available)
        {
            if (!isActiveAndEnabled ||
                available == null ||
                !available.isActiveAndEnabled)
            {
                return;
            }

            if (schedulerRegistered && scheduler == available)
            {
                return;
            }

            if (schedulerRegistered && scheduler != null)
            {
                scheduler.UnregisterSurface(this);
            }

            scheduler = available;
            schedulerRegistered = false;
            RegisterWithScheduler();
        }

        private void ApplyAccumulatedDose(
            uint tick,
            float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            var result = wetnessModel.ApplyAbsorbedDose(tick, amount);
            if (!result.Accepted)
            {
                RejectedDoseCount++;
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_ACCUMULATED_DOSE_REJECTED",
                    amount);
            }
        }

        private void PublishStateChanged(
            uint tick,
            bool stateChanged,
            bool replicationChanged,
            bool accepted)
        {
            var handlers = StateChanged;
            if (handlers == null)
            {
                return;
            }

            var snapshot = new SurfaceWetnessState(
                tick,
                stableId,
                Wetness01,
                State,
                stateChanged,
                replicationChanged,
                accepted);
            try
            {
                handlers(snapshot);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void PublishTelemetry(uint tick)
        {
            Telemetry = new SurfaceTelemetry(
                tick,
                stableId,
                Wetness01,
                State,
                frictionStrategy != null ? frictionStrategy.CurrentMaterialId : 0,
                frictionStrategy != null
                    ? frictionStrategy.MaterialAssignmentCount
                    : 0,
                DoseAccumulator,
                LastAuthorityMutationTick,
                wetnessModel.ReplicationDirty,
                StateTransitionCount,
                RejectedDoseCount,
                NonAuthorityMutationCount);
            var handlers = TelemetryProduced;
            if (handlers == null)
            {
                return;
            }

            try
            {
                handlers(Telemetry);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void RejectDose(string code, float value, bool nonAuthority)
        {
            RejectedDoseCount++;
            if (nonAuthority)
            {
                RejectedNonAuthorityDoseCount++;
            }

            Report(PhysicsDiagnosticSeverity.Error, code, value);
        }

        private void FailClosed()
        {
            ClearPendingAccumulators();
            frictionStrategy?.RestoreOriginal();
            materialNeedsApply = true;
            initialized = false;
        }

        private void ClearPendingAccumulators()
        {
            waterAbsorbedDoseAccumulator = 0f;
            foamAbsorbedDoseAccumulator = 0f;
            agentAbsorbedDoseAccumulator = 0f;
            unknownAbsorbedDoseAccumulator = 0f;
            accumulatedDeltaTime = 0f;
            accumulatedTickCount = 0;
        }

        private void ResetRuntimeCounters()
        {
            ClearPendingAccumulators();
            StateTransitionCount = 0;
            RejectedDoseCount = 0;
            RejectedNonAuthorityDoseCount = 0;
            NonAuthorityMutationCount = 0;
            MutationCount = 0;
            ReplicatedStateApplyCount = 0;
            LastAuthorityMutationTick = 0U;
            doseAccumulatorTick = 0U;
            lastReplicatedStateTick = 0U;
            absorbedDoseThisContactTick = 0f;
            hasReplicatedStateTick = false;
            Telemetry = default;
            materialNeedsApply = true;
        }

        private static float AddDose(float accumulator, float dose)
        {
            var combined = accumulator + dose;
            return IsFinite(combined)
                ? Mathf.Min(combined, MaximumAbsorbedAccumulatorPerFluid)
                : MaximumAbsorbedAccumulatorPerFluid;
        }

        private static bool IsTickNewer(uint candidate, uint baseline)
        {
            return candidate != baseline && unchecked((int)(candidate - baseline)) > 0;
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
                scheduler != null ? scheduler.SimulationTick : 0U,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
