using System;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HosePressureController : MonoBehaviour,
        IHosePressureSource,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        private const float PressureEventThreshold = 0.05f;

        [SerializeField]
        private HoseProfile profile;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private HoseConnectionState connectionState = HoseConnectionState.Disconnected;

        [SerializeField]
        private int stableRegistrationId;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private float targetPressure01;
        private float currentPressure01;
        private float timeSinceCommand;
        private float lastEventPressure01;
        private bool hasReceivedCommand;
        private bool registered;
        private bool authorityLossQueued;

        public event Action<float> PressureChanged;

        public int TickOrder => 600;
        public HoseProfile Profile => profile;
        public float CurrentPressure01 => currentPressure01;
        public float TargetPressure01 => targetPressure01;
        public HoseConnectionState ConnectionState => connectionState;
        public int MutationCount { get; private set; }
        public int PressureEventCount { get; private set; }
        public int RejectedCommandCount { get; private set; }
        public bool TimedOut { get; private set; }
        public bool RequiresAuthorityLossTick =>
            currentPressure01 > 0f || targetPressure01 > 0f;
        public bool IsAuthorityStateClean =>
            Mathf.Approximately(currentPressure01, 0f) &&
            Mathf.Approximately(targetPressure01, 0f);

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
            targetPressure01 = 0f;
            currentPressure01 = 0f;
            timeSinceCommand = 0f;
            hasReceivedCommand = false;
            TimedOut = false;
            lastEventPressure01 = 0f;
            authorityLossQueued = false;
        }

        public void Configure(
            HoseProfile hoseProfile,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            HoseConnectionState initialConnectionState,
            int registrationId)
        {
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            profile = hoseProfile;
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            connectionState = initialConnectionState;
            stableRegistrationId = registrationId;
            targetPressure01 = 0f;
            currentPressure01 = 0f;
            timeSinceCommand = 0f;
            lastEventPressure01 = 0f;
            hasReceivedCommand = false;
            TimedOut = false;
            authorityLossQueued = false;
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
            }
        }

        public void SetTargetPressure(float pressure01)
        {
            TrySetTargetPressure(pressure01);
        }

        public bool TrySetTargetPressure(float pressure01)
        {
            if (tickCoordinator != null && !tickCoordinator.HasSimulationAuthority)
            {
                RejectedCommandCount++;
                return false;
            }

            if (!PhysicsMath.IsFinite(pressure01))
            {
                RejectedCommandCount++;
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "HOSE_PRESSURE_INPUT_NON_FINITE",
                    pressure01);
                return false;
            }

            targetPressure01 = Mathf.Clamp01(pressure01);
            timeSinceCommand = 0f;
            hasReceivedCommand = true;
            TimedOut = false;
            return true;
        }

        public bool TryResetPressure()
        {
            if (tickCoordinator != null && !tickCoordinator.HasSimulationAuthority)
            {
                RejectedCommandCount++;
                return false;
            }

            var changed = currentPressure01 > 0f || targetPressure01 > 0f;
            currentPressure01 = 0f;
            targetPressure01 = 0f;
            timeSinceCommand = 0f;
            hasReceivedCommand = false;
            TimedOut = false;
            authorityLossQueued = false;
            if (changed)
            {
                MutationCount++;
                PublishPressureIfNeeded(true);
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

            TryResetPressure();
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
        }

        public void SetConnectionState(HoseConnectionState state)
        {
            TrySetConnectionState(state);
        }

        public bool TrySetConnectionState(HoseConnectionState state)
        {
            if (tickCoordinator != null && !tickCoordinator.HasSimulationAuthority)
            {
                RejectedCommandCount++;
                return false;
            }

            if (state != HoseConnectionState.Disconnected &&
                state != HoseConnectionState.Connecting &&
                state != HoseConnectionState.Connected &&
                state != HoseConnectionState.Invalid)
            {
                RejectedCommandCount++;
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "HOSE_CONNECTION_STATE_INVALID",
                    (byte)state);
                return false;
            }

            connectionState = state;
            if (state != HoseConnectionState.Connected)
            {
                targetPressure01 = 0f;
            }

            return true;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority || profile == null)
            {
                return;
            }

            if (!PhysicsMath.IsFinite(currentPressure01) ||
                !PhysicsMath.IsFinite(targetPressure01))
            {
                currentPressure01 = 0f;
                targetPressure01 = 0f;
                TimedOut = false;
                MutationCount++;
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_PRESSURE_STATE_NON_FINITE",
                    0f);
                PublishPressureIfNeeded(true);
                return;
            }

            if (connectionState != HoseConnectionState.Connected)
            {
                targetPressure01 = 0f;
            }

            if (hasReceivedCommand)
            {
                timeSinceCommand += context.DeltaTime;
                if (profile.InputTimeoutSeconds > 0f &&
                    timeSinceCommand >= profile.InputTimeoutSeconds)
                {
                    targetPressure01 = 0f;
                    TimedOut = true;
                }
            }

            var previous = currentPressure01;
            var rate = targetPressure01 > currentPressure01
                ? profile.PressureRiseRate
                : profile.PressureFallRate;
            currentPressure01 = Mathf.MoveTowards(
                currentPressure01,
                targetPressure01,
                rate * context.DeltaTime);
            currentPressure01 = Mathf.Clamp01(currentPressure01);
            if (!Mathf.Approximately(previous, currentPressure01))
            {
                MutationCount++;
            }

            PublishPressureIfNeeded(Mathf.Approximately(currentPressure01, targetPressure01));
        }

        private void PublishPressureIfNeeded(bool forceFinalValue)
        {
            if (!forceFinalValue &&
                Mathf.Abs(currentPressure01 - lastEventPressure01) < PressureEventThreshold)
            {
                return;
            }

            if (Mathf.Approximately(currentPressure01, lastEventPressure01))
            {
                return;
            }

            lastEventPressure01 = currentPressure01;
            PressureEventCount++;
            var handlers = PressureChanged;
            if (handlers == null)
            {
                return;
            }

            foreach (Action<float> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(currentPressure01);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, this);
                }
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
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "HOSE_PRESSURE_REGISTRATION_FAILED",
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
