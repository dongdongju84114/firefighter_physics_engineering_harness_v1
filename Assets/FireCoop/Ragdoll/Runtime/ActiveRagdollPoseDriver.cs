using System;
using FireCoop.Core.Physics;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class ActiveRagdollPoseDriver : MonoBehaviour, IRagdollController, IPhysicsTickable
    {
        [SerializeField]
        private int tickOrder = 100;

        [SerializeField]
        private RagdollRigRuntime rigRuntime;

        [SerializeField]
        private PhysicsTickCoordinator coordinator;

        [SerializeField]
        private PhysicsForceQueue forceQueue;

        [SerializeField]
        private RagdollTeleportService teleportService;

        [SerializeField]
        private int stableRootBodyId = 1001;

        private readonly RagdollModeMachine modeMachine = new RagdollModeMachine();
        private IRagdollPoseSource poseSource;
        private IPhysicsDiagnosticsSink diagnostics;
        private Quaternion[] previousTargets = Array.Empty<Quaternion>();
        private float[] boneMuscleWeights = Array.Empty<float>();
        private bool[] invalidTargetReported = Array.Empty<bool>();
        private float globalMuscleWeight = 1f;
        private RagdollTelemetry telemetry;
        private bool registered;
        private bool forceBodyRegistered;

        public int TickOrder => tickOrder;
        public RagdollMode Mode => modeMachine.Mode;
        public Rigidbody RootBody => rigRuntime != null ? rigRuntime.RootBody : null;
        public RagdollTelemetry Telemetry => telemetry;

        private void Awake()
        {
            coordinator ??= PhysicsTickCoordinator.Instance;
            forceQueue ??= PhysicsForceQueue.Instance;
            InitializeRuntimeState();
        }

        private void OnEnable()
        {
            TryRegister();
            TryRegisterForceBody();
        }

        private void OnDisable()
        {
            if (registered && coordinator != null)
            {
                coordinator.Unregister(this);
            }

            if (forceBodyRegistered && forceQueue != null && RootBody != null)
            {
                forceQueue.UnregisterBody(stableRootBodyId, RootBody);
            }

            registered = false;
            forceBodyRegistered = false;
        }

        public void Configure(
            RagdollRigRuntime runtime,
            PhysicsTickCoordinator tickCoordinator,
            PhysicsForceQueue externalForceQueue,
            RagdollTeleportService teleport,
            IPhysicsDiagnosticsSink diagnosticsSink = null)
        {
            rigRuntime = runtime;
            coordinator = tickCoordinator;
            forceQueue = externalForceQueue;
            teleportService = teleport;
            diagnostics = diagnosticsSink;
            InitializeRuntimeState();
            TryRegister();
            TryRegisterForceBody();
        }

        public void SetStableRootBodyId(int value)
        {
            if (value == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            if (forceBodyRegistered && forceQueue != null && RootBody != null)
            {
                forceQueue.UnregisterBody(stableRootBodyId, RootBody);
                forceBodyRegistered = false;
            }

            stableRootBodyId = value;
            TryRegisterForceBody();
        }

        public void SetPoseSource(IRagdollPoseSource value)
        {
            poseSource = value;
        }

        public void SetGlobalMuscleWeight(float weight01)
        {
            globalMuscleWeight = Mathf.Clamp01(weight01);
        }

        public void SetBoneMuscleWeight(int boneIndex, float weight01)
        {
            if (boneIndex < 0 || boneIndex >= boneMuscleWeights.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(boneIndex));
            }

            boneMuscleWeights[boneIndex] = Mathf.Clamp01(weight01);
        }

        public void RequestMode(RagdollMode mode)
        {
            modeMachine.Request(mode);
        }

        public bool RequestTeleport(in RagdollTeleportRequest request)
        {
            return teleportService != null && teleportService.TryTeleport(in request);
        }

        public bool TryQueueForce(in PhysicsForceRequest request)
        {
            return forceQueue != null && forceQueue.TryQueueForce(in request);
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            modeMachine.Tick(context.DeltaTime);
            if (!context.HasSimulationAuthority ||
                rigRuntime == null ||
                !rigRuntime.IsInitialized ||
                poseSource == null)
            {
                return;
            }

            var maxAnchorError = 0f;
            var maxAngularError = 0f;
            var finite = true;
            var bones = rigRuntime.Bones;

            for (var i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (bone.ParentIndex < 0 || bone.Joint == null)
                {
                    continue;
                }

                var targetRotation = previousTargets[i];
                var jointSpace = bone.JointSpace;
                if (poseSource.TryGetLocalRotation(i, out var localRotation) &&
                    JointSpaceUtility.TryGetTargetRotation(in jointSpace, localRotation, out var calculated))
                {
                    targetRotation = calculated;
                    previousTargets[i] = calculated;
                }
                else
                {
                    finite = false;
                    ReportInvalidTargetOnce(i, context.Tick);
                }

                var weight = globalMuscleWeight *
                             boneMuscleWeights[i] *
                             bone.DriveProfile.MuscleWeight *
                             modeMachine.DriveMultiplier;

                MuscleMath.CalculateDrive(
                    bone.DriveProfile.NaturalFrequencyHz,
                    bone.DriveProfile.DampingRatio,
                    out var spring,
                    out var damper);

                var drive = bone.Joint.slerpDrive;
                drive.useAcceleration = true;
                drive.positionSpring = spring * weight;
                drive.positionDamper = damper * weight;
                drive.maximumForce = bone.DriveProfile.MaximumTorque * weight;

                bone.Joint.rotationDriveMode = RotationDriveMode.Slerp;
                bone.Joint.xMotion = ConfigurableJointMotion.Locked;
                bone.Joint.yMotion = ConfigurableJointMotion.Locked;
                bone.Joint.zMotion = ConfigurableJointMotion.Locked;
                bone.Joint.targetRotation = targetRotation;
                bone.Joint.slerpDrive = drive;

                var anchorWorld = bone.Joint.transform.TransformPoint(bone.Joint.anchor);
                var connectedAnchorWorld = bone.Joint.connectedBody.transform.TransformPoint(bone.Joint.connectedAnchor);
                maxAnchorError = Mathf.Max(maxAnchorError, Vector3.Distance(anchorWorld, connectedAnchorWorld));
                maxAngularError = Mathf.Max(maxAngularError, Quaternion.Angle(bone.Body.rotation, bone.Target.rotation));
            }

            telemetry = new RagdollTelemetry(Mode, maxAnchorError, maxAngularError, finite);
        }

        private void InitializeRuntimeState()
        {
            if (rigRuntime == null || !rigRuntime.IsInitialized)
            {
                return;
            }

            var bones = rigRuntime.Bones;
            previousTargets = new Quaternion[bones.Length];
            boneMuscleWeights = new float[bones.Length];
            invalidTargetReported = new bool[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                previousTargets[i] = Quaternion.identity;
                boneMuscleWeights[i] = 1f;
            }

            var tuning = rigRuntime.Authoring.TuningProfile;
            if (tuning != null)
            {
                globalMuscleWeight = tuning.GlobalMuscleWeight;
                modeMachine.SetRecoveryDuration(tuning.RecoveryDuration);
            }
        }

        private void TryRegister()
        {
            if (registered || coordinator == null || rigRuntime == null || !rigRuntime.IsInitialized)
            {
                return;
            }

            registered = coordinator.Register(this, GetInstanceID());
        }

        private void TryRegisterForceBody()
        {
            if (forceBodyRegistered || forceQueue == null || RootBody == null || stableRootBodyId == 0)
            {
                return;
            }

            forceBodyRegistered = forceQueue.RegisterBody(stableRootBodyId, RootBody);
        }

        private void ReportInvalidTargetOnce(int boneIndex, uint tick)
        {
            if (invalidTargetReported[boneIndex])
            {
                return;
            }

            invalidTargetReported[boneIndex] = true;
            if (diagnostics == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                GetInstanceID(),
                tick,
                PhysicsDiagnosticSeverity.Error,
                "INVALID_TARGET_ROTATION",
                boneIndex);
            diagnostics.Report(in sample);
        }
    }
}
