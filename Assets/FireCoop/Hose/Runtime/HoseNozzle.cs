using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Interaction;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseNozzle : MonoBehaviour,
        IHoseNozzle,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        [SerializeField]
        private ulong stableId;

        [SerializeField]
        private Rigidbody nozzleBody;

        [SerializeField]
        private Transform outlet;

        [SerializeField]
        private MonoBehaviour pressureSourceComponent;

        [SerializeField]
        private GrippableBody grippableBody;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private PhysicsForceQueue forceQueue;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private int physicsBodyId;

        [SerializeField]
        private int recoilSourceId;

        [SerializeField]
        private int stableRegistrationId;

        private IHosePressureSource pressureSource;
        private IPhysicsDiagnosticsSink diagnosticsSink;
        private string lastValidationCode;
        private bool forceBodyRegistered;
        private bool registered;
        private bool authorityLossQueued;
        private Rigidbody authorityManagedBody;

        public ulong StableId => stableId;
        public Rigidbody NozzleBody => nozzleBody;
        public Transform Outlet => outlet;
        public float CurrentPressure01 => pressureSource?.CurrentPressure01 ?? 0f;
        public IHosePressureSource PressureSource => pressureSource;
        public GrippableBody GrippableBody => grippableBody;
        public int PhysicsBodyId => physicsBodyId;
        public int RecoilSourceId => recoilSourceId;
        public IExternalForceReceiver ForceReceiver => forceQueue;
        public bool IsValidDynamic => ValidateDynamicState(false);
        public string LastValidationCode => lastValidationCode;
        public int TickOrder => 605;
        public bool RequiresAuthorityLossTick =>
            nozzleBody != null && !nozzleBody.isKinematic;
        public bool IsAuthorityStateClean =>
            nozzleBody == null || nozzleBody.isKinematic;

        private void Awake()
        {
            pressureSource = pressureSourceComponent as IHosePressureSource;
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            forceQueue ??= PhysicsForceQueue.Instance;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            ValidateDynamicState(false);
        }

        private void OnEnable()
        {
            forceQueue ??= PhysicsForceQueue.Instance;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            RegisterForceBody();
            RegisterWithCoordinator();
            ApplyCurrentAuthorityState();
            ValidateDynamicState(isActiveAndEnabled);
        }

        private void OnDisable()
        {
            if (forceBodyRegistered && forceQueue != null)
            {
                forceQueue.UnregisterBody(physicsBodyId, nozzleBody);
            }

            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            forceBodyRegistered = false;
            registered = false;
            authorityLossQueued = false;
            MakeNozzleKinematicForAuthorityLoss();
        }

        public void Configure(
            ulong nozzleStableId,
            Rigidbody body,
            Transform outletTransform,
            IHosePressureSource source,
            GrippableBody grippable,
            IPhysicsDiagnosticsSink sink,
            PhysicsForceQueue physicsForceQueue,
            PhysicsTickCoordinator coordinator,
            int stablePhysicsBodyId,
            int stableRecoilSourceId,
            int registrationId)
        {
            if (nozzleBody != null &&
                nozzleBody != body &&
                (tickCoordinator == null || !tickCoordinator.HasSimulationAuthority))
            {
                Report("HOSE_NOZZLE_RECONFIGURE_WITHOUT_AUTHORITY");
                return;
            }

            if (authorityManagedBody != null &&
                tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority)
            {
                RestoreAuthorityManagedBody();
            }

            if (forceBodyRegistered && forceQueue != null)
            {
                forceQueue.UnregisterBody(physicsBodyId, nozzleBody);
                forceBodyRegistered = false;
            }

            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            stableId = nozzleStableId;
            nozzleBody = body;
            outlet = outletTransform;
            pressureSource = source;
            pressureSourceComponent = source as MonoBehaviour;
            grippableBody = grippable;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            forceQueue = physicsForceQueue;
            tickCoordinator = coordinator;
            physicsBodyId = stablePhysicsBodyId;
            recoilSourceId = stableRecoilSourceId;
            stableRegistrationId = registrationId;
            if (isActiveAndEnabled)
            {
                RegisterForceBody();
                RegisterWithCoordinator();
                ApplyCurrentAuthorityState();
            }
            ValidateDynamicState(isActiveAndEnabled);
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            // This registration exists to participate in atomic authority transitions.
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

            MakeNozzleKinematicForAuthorityLoss();
            authorityLossQueued = false;
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
            if (tickCoordinator != null && tickCoordinator.HasSimulationAuthority)
            {
                RestoreAuthorityManagedBody();
            }
        }

        public bool ValidateDynamicState(bool report)
        {
            var code = string.Empty;
            if (stableId == 0UL)
            {
                code = "HOSE_NOZZLE_STABLE_ID_MISSING";
            }
            else if (nozzleBody == null)
            {
                code = "HOSE_NOZZLE_BODY_MISSING";
            }
            else if (nozzleBody.isKinematic && authorityManagedBody != nozzleBody)
            {
                code = "HOSE_NOZZLE_BODY_KINEMATIC";
            }
            else if (outlet == null)
            {
                code = "HOSE_NOZZLE_OUTLET_MISSING";
            }
            else if (pressureSource == null)
            {
                code = "HOSE_NOZZLE_PRESSURE_SOURCE_MISSING";
            }
            else if (forceQueue == null || physicsBodyId == 0 || recoilSourceId == 0)
            {
                code = "HOSE_NOZZLE_FORCE_ROUTE_MISSING";
            }
            else if (!forceBodyRegistered)
            {
                code = "HOSE_NOZZLE_FORCE_BODY_UNREGISTERED";
            }
            else if (tickCoordinator == null || stableRegistrationId == 0 || !registered)
            {
                code = "HOSE_NOZZLE_AUTHORITY_ROUTE_MISSING";
            }

            lastValidationCode = code;
            if (code.Length == 0)
            {
                return true;
            }

            if (report)
            {
                Report(code);
            }

            return false;
        }

        private void RegisterForceBody()
        {
            if (forceBodyRegistered ||
                forceQueue == null ||
                physicsBodyId == 0 ||
                nozzleBody == null)
            {
                return;
            }

            forceBodyRegistered = forceQueue.RegisterBody(physicsBodyId, nozzleBody);
        }

        private void RegisterWithCoordinator()
        {
            if (registered || tickCoordinator == null || stableRegistrationId == 0)
            {
                return;
            }

            registered = tickCoordinator.Register(this, stableRegistrationId);
            if (registered)
            {
                return;
            }

            MakeNozzleKinematicForAuthorityLoss();
            Report("HOSE_NOZZLE_AUTHORITY_REGISTRATION_FAILED");
        }

        private void ApplyCurrentAuthorityState()
        {
            if (tickCoordinator != null &&
                tickCoordinator.HasSimulationAuthority &&
                registered &&
                forceBodyRegistered)
            {
                RestoreAuthorityManagedBody();
            }
            else
            {
                MakeNozzleKinematicForAuthorityLoss();
            }
        }

        private void MakeNozzleKinematicForAuthorityLoss()
        {
            if (nozzleBody == null || nozzleBody.isKinematic)
            {
                return;
            }

            nozzleBody.linearVelocity = Vector3.zero;
            nozzleBody.angularVelocity = Vector3.zero;
            nozzleBody.isKinematic = true;
            authorityManagedBody = nozzleBody;
        }

        private void RestoreAuthorityManagedBody()
        {
            if (authorityManagedBody == null)
            {
                authorityManagedBody = null;
                return;
            }

            authorityManagedBody.isKinematic = false;
            authorityManagedBody = null;
        }

        private void Report(string code)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                GetInstanceID(),
                0U,
                PhysicsDiagnosticSeverity.Error,
                code);
            diagnosticsSink.Report(in sample);
        }
    }
}
