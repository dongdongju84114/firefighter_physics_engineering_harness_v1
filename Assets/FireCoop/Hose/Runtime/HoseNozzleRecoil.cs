using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseNozzleRecoil : MonoBehaviour, IPhysicsTickable
    {
        private const int RecoilDeduplicationKey = 1;

        [SerializeField]
        private HoseNozzle nozzle;

        [SerializeField]
        private HoseProfile profile;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int stableRegistrationId;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private bool registered;

        public int TickOrder => 610;
        public HoseTelemetry Telemetry { get; private set; }
        public int RecoilApplicationCount { get; private set; }
        public int RejectedForceCount { get; private set; }
        public uint LastApplicationTick { get; private set; }
        public int LastRecoilSourceId => nozzle != null ? nozzle.RecoilSourceId : 0;

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
        }

        private void OnEnable()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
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
            HoseNozzle hoseNozzle,
            HoseProfile hoseProfile,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            nozzle = hoseNozzle;
            profile = hoseProfile;
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
            }
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority)
            {
                return;
            }

            if (nozzle == null || profile == null || !nozzle.ValidateDynamicState(true))
            {
                RecordZeroTelemetry(context.Tick);
                return;
            }

            var pressure = nozzle.CurrentPressure01;
            if (!PhysicsMath.IsFinite(pressure))
            {
                RecordZeroTelemetry(context.Tick);
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_RECOIL_PRESSURE_NON_FINITE",
                    pressure);
                return;
            }

            pressure = Mathf.Clamp01(pressure);
            if (pressure <= 0f)
            {
                RecordZeroTelemetry(context.Tick);
                return;
            }

            var outlet = nozzle.Outlet;
            var direction = DeterministicHoseWobble.ApplyToDirection(
                outlet.forward,
                outlet.up,
                context.Tick,
                nozzle.StableId,
                profile.WobbleSeed,
                context.DeltaTime,
                profile.WobbleFrequencyHz,
                profile.WobbleAmplitudeDegrees);
            var applicationPoint = outlet.position;
            var recoil01 = profile.EvaluateRecoil01(pressure);
            var magnitude = Mathf.Min(
                profile.MaximumRecoilForce,
                profile.MaximumRecoilForce * recoil01);
            if (!PhysicsMath.IsFinite(direction) ||
                direction.sqrMagnitude < 0.999f ||
                !PhysicsMath.IsFinite(applicationPoint) ||
                !PhysicsMath.IsFinite(magnitude) ||
                magnitude < 0f)
            {
                RecordZeroTelemetry(context.Tick);
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_RECOIL_INPUT_NON_FINITE",
                    magnitude);
                return;
            }

            var recoilForce = -direction * magnitude;
            if (magnitude <= 0f)
            {
                RecordTelemetry(context.Tick, pressure, Vector3.zero, applicationPoint);
                return;
            }

            var forceReceiver = nozzle.ForceReceiver;
            var request = new PhysicsForceRequest(
                nozzle.PhysicsBodyId,
                nozzle.RecoilSourceId,
                context.Tick,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                recoilForce,
                applicationPoint,
                profile.MaximumRecoilForce,
                RecoilDeduplicationKey);
            if (forceReceiver == null || !forceReceiver.TryQueueForce(in request))
            {
                RejectedForceCount++;
                RecordZeroTelemetry(context.Tick);
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_RECOIL_FORCE_REJECTED",
                    magnitude);
                return;
            }

            RecoilApplicationCount++;
            LastApplicationTick = context.Tick;
            RecordTelemetry(context.Tick, pressure, recoilForce, applicationPoint);
        }

        private void RecordZeroTelemetry(uint tick)
        {
            var point = nozzle != null && nozzle.Outlet != null
                ? nozzle.Outlet.position
                : Vector3.zero;
            RecordTelemetry(tick, nozzle != null ? nozzle.CurrentPressure01 : 0f, Vector3.zero, point);
        }

        private void RecordTelemetry(
            uint tick,
            float pressure,
            Vector3 recoilForce,
            Vector3 applicationPoint)
        {
            var state = nozzle?.PressureSource?.ConnectionState ?? HoseConnectionState.Invalid;
            Telemetry = new HoseTelemetry(
                tick,
                nozzle != null ? nozzle.StableId : 0UL,
                pressure,
                recoilForce,
                applicationPoint,
                state);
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
                    tickCoordinator.SimulationTick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_RECOIL_REGISTRATION_FAILED",
                    registrationId);
            }
        }

        private void Report(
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
                GetInstanceID(),
                tick,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }
    }
}
