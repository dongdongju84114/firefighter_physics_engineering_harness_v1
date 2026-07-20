using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Physics
{
    public sealed class PhysicsSafetyMonitor : MonoBehaviour, IPhysicsTickable
    {
        private const float AnchorFailureThreshold = 0.15f;
        private const int AnchorFailureTicks = 3;

        [SerializeField]
        private int tickOrder = 20000;

        [SerializeField]
        private int sourceId = 1;

        [SerializeField]
        private Rigidbody[] bodies = System.Array.Empty<Rigidbody>();

        [SerializeField]
        private ConfigurableJoint[] joints = System.Array.Empty<ConfigurableJoint>();

        [SerializeField]
        private float maximumLinearSpeed = 30f;

        [SerializeField]
        private float maximumAngularSpeed = 25f;

        private int[] anchorFailureCounters = System.Array.Empty<int>();
        private Vector3[] nonAuthorityPositions = System.Array.Empty<Vector3>();
        private Quaternion[] nonAuthorityRotations = System.Array.Empty<Quaternion>();
        private IPhysicsDiagnosticsSink diagnostics;
        private bool nonAuthoritySnapshotValid;
        private PhysicsTickCoordinator coordinator;
        private bool registered;

        public int TickOrder => tickOrder;
        public bool HasHardFailure { get; private set; }
        public float MaximumObservedAnchorError { get; private set; }

        private void Awake()
        {
            ResetRuntimeState();
            coordinator ??= PhysicsTickCoordinator.Instance;
        }

        private void OnEnable()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            if (registered && coordinator != null)
            {
                coordinator.Unregister(this);
            }

            registered = false;
        }

        public void Configure(
            Rigidbody[] monitoredBodies,
            ConfigurableJoint[] monitoredJoints,
            IPhysicsDiagnosticsSink diagnosticsSink,
            PhysicsTickCoordinator tickCoordinator = null)
        {
            bodies = monitoredBodies ?? System.Array.Empty<Rigidbody>();
            joints = monitoredJoints ?? System.Array.Empty<ConfigurableJoint>();
            diagnostics = diagnosticsSink;
            ResetRuntimeState();
            coordinator = tickCoordinator ?? coordinator ?? PhysicsTickCoordinator.Instance;
            TryRegister();
        }

        private void ResetRuntimeState()
        {
            bodies ??= System.Array.Empty<Rigidbody>();
            joints ??= System.Array.Empty<ConfigurableJoint>();
            anchorFailureCounters = new int[joints.Length];
            nonAuthorityPositions = new Vector3[bodies.Length];
            nonAuthorityRotations = new Quaternion[bodies.Length];
            nonAuthoritySnapshotValid = false;
            HasHardFailure = false;
            MaximumObservedAnchorError = 0f;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            CheckBodies(in context);
            CheckJoints(in context);
#endif
        }

        private void CheckBodies(in PhysicsTickContext context)
        {
            for (var i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (body == null)
                {
                    continue;
                }

                var finite = PhysicsMath.IsFinite(body.position) &&
                             PhysicsMath.IsFinite(body.rotation) &&
                             PhysicsMath.IsFinite(body.linearVelocity) &&
                             PhysicsMath.IsFinite(body.angularVelocity);
                if (!finite)
                {
                    ReportHardFailure(context.Tick, "NON_FINITE_BODY", i);
                    continue;
                }

                if (body.linearVelocity.sqrMagnitude > maximumLinearSpeed * maximumLinearSpeed)
                {
                    Report(context.Tick, PhysicsDiagnosticSeverity.Warning, "LINEAR_SPEED_CAP", body.linearVelocity.magnitude);
                }

                if (body.angularVelocity.sqrMagnitude > maximumAngularSpeed * maximumAngularSpeed)
                {
                    Report(context.Tick, PhysicsDiagnosticSeverity.Warning, "ANGULAR_SPEED_CAP", body.angularVelocity.magnitude);
                }

                if (!context.HasSimulationAuthority && nonAuthoritySnapshotValid)
                {
                    if ((body.position - nonAuthorityPositions[i]).sqrMagnitude > 0.00000001f ||
                        Quaternion.Angle(body.rotation, nonAuthorityRotations[i]) > 0.001f)
                    {
                        ReportHardFailure(context.Tick, "NON_AUTHORITY_MUTATION", i);
                    }
                }

                nonAuthorityPositions[i] = body.position;
                nonAuthorityRotations[i] = body.rotation;
            }

            nonAuthoritySnapshotValid = !context.HasSimulationAuthority;
        }

        private void CheckJoints(in PhysicsTickContext context)
        {
            for (var i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                if (joint == null || joint.connectedBody == null)
                {
                    continue;
                }

                var anchorWorld = joint.transform.TransformPoint(joint.anchor);
                var connectedAnchorWorld = joint.connectedBody.transform.TransformPoint(joint.connectedAnchor);
                var error = Vector3.Distance(anchorWorld, connectedAnchorWorld);
                MaximumObservedAnchorError = Mathf.Max(MaximumObservedAnchorError, error);

                if (error > AnchorFailureThreshold)
                {
                    anchorFailureCounters[i]++;
                    if (anchorFailureCounters[i] >= AnchorFailureTicks)
                    {
                        ReportHardFailure(context.Tick, "ANCHOR_ERROR_PERSISTENT", error);
                    }
                }
                else
                {
                    anchorFailureCounters[i] = 0;
                }
            }
        }

        private void ReportHardFailure(uint tick, string code, float value)
        {
            HasHardFailure = true;
            Report(tick, PhysicsDiagnosticSeverity.HardFailure, code, value);
        }

        private void Report(uint tick, PhysicsDiagnosticSeverity severity, string code, float value)
        {
            if (diagnostics == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(sourceId, tick, severity, code, value);
            diagnostics.Report(in sample);
        }

        private void TryRegister()
        {
            if (registered || coordinator == null)
            {
                return;
            }

            registered = coordinator.Register(this, GetInstanceID());
        }
    }
}
