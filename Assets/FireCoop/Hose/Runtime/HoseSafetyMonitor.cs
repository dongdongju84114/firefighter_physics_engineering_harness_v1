using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseSafetyMonitor : MonoBehaviour, IPhysicsTickable
    {
        private const float DisconnectedPressureEpsilon = 0.001f;

        [SerializeField]
        private HosePressureController pressureController;

        [SerializeField]
        private HoseNozzle nozzle;

        [SerializeField]
        private HoseNozzleRecoil recoil;

        [SerializeField]
        private HoseChainController chain;

        [SerializeField]
        private PhysicsForceQueue forceQueue;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private float maximumNozzleSpeed = 25f;

        [SerializeField]
        private float maximumNozzleAngularSpeed = 30f;

        [SerializeField]
        private int stableRegistrationId;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private HoseConnectionState previousConnectionState;
        private int disconnectGraceTicks;
        private int lastDuplicateRecoilRejectCount;
        private bool registered;

        public int TickOrder => 19000;
        public bool HasHardFailure { get; private set; }
        public int NonFiniteFailureCount { get; private set; }
        public int DuplicateRecoilFailureCount { get; private set; }
        public float MaximumObservedNozzleSpeed { get; private set; }
        public float MaximumObservedNozzleAngularSpeed { get; private set; }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            forceQueue ??= PhysicsForceQueue.Instance;
        }

        private void OnEnable()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            forceQueue ??= PhysicsForceQueue.Instance;
            previousConnectionState = pressureController != null
                ? pressureController.ConnectionState
                : HoseConnectionState.Invalid;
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
            HosePressureController pressure,
            HoseNozzle hoseNozzle,
            HoseNozzleRecoil nozzleRecoil,
            HoseChainController chainController,
            PhysicsForceQueue physicsForceQueue,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            pressureController = pressure;
            nozzle = hoseNozzle;
            recoil = nozzleRecoil;
            chain = chainController;
            forceQueue = physicsForceQueue;
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            previousConnectionState = pressure != null
                ? pressure.ConnectionState
                : HoseConnectionState.Invalid;
            disconnectGraceTicks = 0;
            lastDuplicateRecoilRejectCount =
                forceQueue != null ? forceQueue.DuplicateRecoilRejectCount : 0;
            HasHardFailure = false;
            NonFiniteFailureCount = 0;
            DuplicateRecoilFailureCount = 0;
            MaximumObservedNozzleSpeed = 0f;
            MaximumObservedNozzleAngularSpeed = 0f;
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

            CheckPressure(in context);
            CheckRecoil(in context);
            CheckNozzleBody(in context);
            CheckChain(in context);
        }

        private void CheckPressure(in PhysicsTickContext context)
        {
            if (pressureController == null)
            {
                ReportHardFailure(context.Tick, "HOSE_SAFETY_PRESSURE_MISSING", 0f);
                return;
            }

            var pressure = pressureController.CurrentPressure01;
            if (!PhysicsMath.IsFinite(pressure))
            {
                NonFiniteFailureCount++;
                ReportHardFailure(context.Tick, "HOSE_SAFETY_PRESSURE_NON_FINITE", pressure);
                return;
            }

            var state = pressureController.ConnectionState;
            if (state != previousConnectionState)
            {
                previousConnectionState = state;
                disconnectGraceTicks = state == HoseConnectionState.Connected
                    ? 0
                    : Mathf.CeilToInt(
                        1f / Mathf.Max(
                            0.0001f,
                            (pressureController.Profile != null
                                ? pressureController.Profile.PressureFallRate
                                : 1f) * context.DeltaTime)) + 1;
            }

            if (state == HoseConnectionState.Connected)
            {
                disconnectGraceTicks = 0;
                return;
            }

            if (disconnectGraceTicks > 0)
            {
                disconnectGraceTicks--;
                return;
            }

            if (pressure > DisconnectedPressureEpsilon)
            {
                ReportHardFailure(
                    context.Tick,
                    "HOSE_SAFETY_DISCONNECTED_PRESSURE",
                    pressure);
            }
        }

        private void CheckRecoil(in PhysicsTickContext context)
        {
            if (recoil != null && !recoil.Telemetry.HasFiniteState)
            {
                NonFiniteFailureCount++;
                ReportHardFailure(context.Tick, "HOSE_SAFETY_RECOIL_NON_FINITE", 0f);
            }

            if (forceQueue == null)
            {
                return;
            }

            var duplicateCount = forceQueue.DuplicateRecoilRejectCount;
            if (duplicateCount > lastDuplicateRecoilRejectCount)
            {
                DuplicateRecoilFailureCount += duplicateCount - lastDuplicateRecoilRejectCount;
                ReportHardFailure(
                    context.Tick,
                    "HOSE_SAFETY_DUPLICATE_RECOIL_SOURCE",
                    duplicateCount);
            }

            lastDuplicateRecoilRejectCount = duplicateCount;
        }

        private void CheckNozzleBody(in PhysicsTickContext context)
        {
            var body = nozzle != null ? nozzle.NozzleBody : null;
            if (body == null)
            {
                ReportHardFailure(context.Tick, "HOSE_SAFETY_NOZZLE_BODY_MISSING", 0f);
                return;
            }

            if (!PhysicsMath.IsFinite(body.linearVelocity) ||
                !PhysicsMath.IsFinite(body.angularVelocity))
            {
                NonFiniteFailureCount++;
                ReportHardFailure(context.Tick, "HOSE_SAFETY_BODY_NON_FINITE", 0f);
                return;
            }

            var speed = body.linearVelocity.magnitude;
            var angularSpeed = body.angularVelocity.magnitude;
            MaximumObservedNozzleSpeed = Mathf.Max(MaximumObservedNozzleSpeed, speed);
            MaximumObservedNozzleAngularSpeed = Mathf.Max(
                MaximumObservedNozzleAngularSpeed,
                angularSpeed);
            if (speed > maximumNozzleSpeed)
            {
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.Warning,
                    "HOSE_SAFETY_NOZZLE_SPEED",
                    speed);
            }

            if (angularSpeed > maximumNozzleAngularSpeed)
            {
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.Warning,
                    "HOSE_SAFETY_NOZZLE_ANGULAR_SPEED",
                    angularSpeed);
            }
        }

        private void CheckChain(in PhysicsTickContext context)
        {
            if (chain != null && chain.MaximumSevereConsecutiveTicks > 3)
            {
                ReportHardFailure(
                    context.Tick,
                    "HOSE_SAFETY_CHAIN_ANCHOR_PERSISTENT",
                    chain.MaximumAnchorError);
            }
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
                ReportHardFailure(
                    tickCoordinator.SimulationTick,
                    "HOSE_SAFETY_REGISTRATION_FAILED",
                    registrationId);
            }
        }

        private void ReportHardFailure(uint tick, string code, float value)
        {
            HasHardFailure = true;
            Report(tick, PhysicsDiagnosticSeverity.HardFailure, code, value);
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
