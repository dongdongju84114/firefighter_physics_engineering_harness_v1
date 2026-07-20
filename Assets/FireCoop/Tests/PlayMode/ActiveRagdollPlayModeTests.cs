using System;
using System.Collections;
using FireCoop.Core.Physics;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.PlayMode
{
    public sealed class ActiveRagdollPlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int TestSeed = 20260720;

        [UnityTest]
        public IEnumerator StandingPose_ThirtySimulatedSeconds_MeetsStartingGates()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);

            var anchorErrors = new float[1500];
            var angularErrors = new float[1500];
            for (var i = 0; i < anchorErrors.Length; i++)
            {
                scenario.Simulate(1);
                anchorErrors[i] = scenario.AnchorError;
                angularErrors[i] = scenario.AngularPoseError;
            }

            var anchorP95 = Percentile95(anchorErrors);
            var anchorMax = Max(anchorErrors);
            var angularP95 = Percentile95(angularErrors);
            Debug.Log(
                $"[HARNESS_STEP1] seed={TestSeed} profile=DefaultRagdollTuning-v1 " +
                $"anchorP95={anchorP95:F6} anchorMax={anchorMax:F6} angularP95={angularP95:F4}");

            Assert.That(anchorP95, Is.LessThan(0.03f));
            Assert.That(anchorMax, Is.LessThan(0.08f));
            Assert.That(angularP95, Is.LessThan(15f));
            Assert.That(scenario.HasFiniteState, Is.True);
            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InitialYaw_AllCardinalDirections_TrackTheSamePose()
        {
            var yaws = new[] { 0f, 90f, 180f, 270f };
            for (var i = 0; i < yaws.Length; i++)
            {
                using var scenario = RagdollScenario.Create(yaws[i]);
                scenario.Simulate(600);

                Assert.That(scenario.HasFiniteState, Is.True, $"yaw={yaws[i]}");
                Assert.That(scenario.AnchorError, Is.LessThan(0.08f), $"yaw={yaws[i]}");
                Assert.That(scenario.AngularPoseError, Is.LessThan(15f), $"yaw={yaws[i]}");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator DropsImpulseAndTemporaryPinch_DoNotCreateNonFiniteState()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);

            var heights = new[] { 0.5f, 1.5f, 3f };
            var orientations = new[]
            {
                Quaternion.identity,
                Quaternion.Euler(0f, 0f, 90f),
                Quaternion.Euler(180f, 0f, 0f),
            };
            var bodyCount = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length;
            var jointCount = Object.FindObjectsByType<ConfigurableJoint>(FindObjectsSortMode.None).Length;
            for (var i = 0; i < heights.Length; i++)
            {
                for (var orientation = 0; orientation < orientations.Length; orientation++)
                {
                    for (var repeat = 0; repeat < 20; repeat++)
                    {
                        scenario.ResetForDrop(heights[i], orientations[orientation]);
                        scenario.Simulate(360);
                        Assert.That(
                            scenario.HasFiniteState,
                            Is.True,
                            $"drop={heights[i]}m orientation={orientation} repeat={repeat}");
                        Assert.That(
                            Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None).Length,
                            Is.EqualTo(bodyCount));
                        Assert.That(
                            Object.FindObjectsByType<ConfigurableJoint>(FindObjectsSortMode.None).Length,
                            Is.EqualTo(jointCount));
                    }
                }
            }

            var impulse = new PhysicsForceRequest(
                RagdollScenario.PelvisBodyId,
                9001,
                scenario.Coordinator.SimulationTick,
                ForceMode.Impulse,
                PhysicsForceCategory.Impact,
                new Vector3(3f, 1f, 0f),
                10f,
                7301);
            Assert.That(scenario.ForceQueue.TryQueueForce(in impulse), Is.True);
            scenario.Simulate(300);
            Assert.That(scenario.HasFiniteState, Is.True);

            scenario.CreateTemporaryPinch();
            scenario.Simulate(180);
            scenario.RemoveTemporaryPinch();
            scenario.Simulate(300);
            Assert.That(scenario.HasFiniteState, Is.True);
            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            Debug.Log(
                $"[HARNESS_STEP1] seed={TestSeed} repeatedDrops=180 " +
                $"maximumObservedAnchorError={scenario.SafetyMonitor.MaximumObservedAnchorError:F6}");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TargetPoseSpeeds_TrackWithoutQuaternionFlip()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);
            var speeds = new[] { 0.5f, 1f, 1.5f };

            for (var speedIndex = 0; speedIndex < speeds.Length; speedIndex++)
            {
                var ticks = Mathf.CeilToInt(120f / speeds[speedIndex]);
                for (var tick = 0; tick < ticks; tick++)
                {
                    var phase = tick / (float)(ticks - 1);
                    var angle = Mathf.Sin(phase * Mathf.PI * 2f) * 45f;
                    scenario.SetTargetChestLocalRotation(Quaternion.Euler(angle * 0.35f, angle, angle * 0.2f));
                    scenario.Simulate(1);
                    Assert.That(scenario.HasFiniteState, Is.True, $"speed={speeds[speedIndex]} tick={tick}");
                }
            }

            scenario.SetTargetChestLocalRotation(Quaternion.identity);
            scenario.Simulate(300);
            Assert.That(scenario.AngularPoseError, Is.LessThan(15f));
            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CollisionMasses_FiveTwentyFiftyKilograms_RemainFinite()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);
            var masses = new[] { 5f, 20f, 50f };

            for (var i = 0; i < masses.Length; i++)
            {
                scenario.ResetForDrop(0f, Quaternion.identity);
                using (var impact = scenario.CreateImpactBody(masses[i]))
                {
                    scenario.Simulate(360);
                }

                scenario.Simulate(180);
                Assert.That(scenario.HasFiniteState, Is.True, $"impactMass={masses[i]}kg");
            }

            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NonAuthorityTicks_DoNotMutateBodiesOrJointDrive()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);
            var pelvisPosition = scenario.Pelvis.position;
            var pelvisRotation = scenario.Pelvis.rotation;
            var chestPosition = scenario.Chest.position;
            var chestRotation = scenario.Chest.rotation;
            var jointTarget = scenario.SpineJoint.targetRotation;

            scenario.Coordinator.SetSimulationAuthority(false);
            for (var i = 0; i < 10; i++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            Assert.That(Vector3.Distance(scenario.Pelvis.position, pelvisPosition), Is.LessThan(0.000001f));
            Assert.That(Quaternion.Angle(scenario.Pelvis.rotation, pelvisRotation), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(scenario.Chest.position, chestPosition), Is.LessThan(0.000001f));
            Assert.That(Quaternion.Angle(scenario.Chest.rotation, chestRotation), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(scenario.SpineJoint.targetRotation, jointTarget), Is.LessThan(0.0001f));
            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FiveMinuteSimulation_DoesNotLeakOrAllocateInPoseTick()
        {
            using var scenario = RagdollScenario.Create(0f);
            scenario.Simulate(300);

            var jointCount = Object.FindObjectsByType<ConfigurableJoint>(FindObjectsSortMode.None).Length;
            var materialCount = Resources.FindObjectsOfTypeAll<Material>().Length;
            GC.Collect();
            var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 2000; i++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            var allocationAfter = GC.GetAllocatedBytesForCurrentThread();
            var allocatedBytes = allocationAfter - allocationBefore;
            Debug.Log($"[HARNESS_STEP1] seed={TestSeed} fixedTickManagedAllocationBytes={allocatedBytes}");
            Assert.That(allocatedBytes, Is.Zero, "Steady fixed ticks must allocate 0 B.");

            scenario.Simulate(18000, assertEveryTicks: 600);

            Assert.That(scenario.HasFiniteState, Is.True);
            Assert.That(
                Object.FindObjectsByType<ConfigurableJoint>(FindObjectsSortMode.None).Length,
                Is.EqualTo(jointCount));
            Assert.That(Resources.FindObjectsOfTypeAll<Material>().Length, Is.EqualTo(materialCount));
            Assert.That(scenario.SafetyMonitor.HasHardFailure, Is.False);
            yield return null;
        }

        private static float Percentile95(float[] samples)
        {
            Array.Sort(samples);
            var index = Mathf.Clamp(Mathf.CeilToInt(samples.Length * 0.95f) - 1, 0, samples.Length - 1);
            return samples[index];
        }

        private static float Max(float[] samples)
        {
            var maximum = float.MinValue;
            for (var i = 0; i < samples.Length; i++)
            {
                maximum = Mathf.Max(maximum, samples[i]);
            }

            return maximum;
        }

        private sealed class RagdollScenario : IDisposable, IGroundContactSource
        {
            public const int PelvisBodyId = 1001;

            private readonly SimulationMode previousSimulationMode;
            private readonly GameObject worldRoot;
            private readonly GameObject characterRoot;
            private readonly GameObject ground;
            private readonly BoneDriveProfile driveProfile;
            private readonly RagdollTuningProfile tuningProfile;
            private GameObject pinchLeft;
            private GameObject pinchRight;

            private RagdollScenario(
                SimulationMode previousMode,
                GameObject world,
                GameObject character,
                GameObject groundObject,
                BoneDriveProfile boneProfile,
                RagdollTuningProfile ragdollProfile)
            {
                previousSimulationMode = previousMode;
                worldRoot = world;
                characterRoot = character;
                ground = groundObject;
                driveProfile = boneProfile;
                tuningProfile = ragdollProfile;
            }

            public PhysicsTickCoordinator Coordinator { get; private set; }
            public PhysicsForceQueue ForceQueue { get; private set; }
            public ActiveRagdollPoseDriver Driver { get; private set; }
            public AnimationPoseCapture PoseCapture { get; private set; }
            public PhysicsSafetyMonitor SafetyMonitor { get; private set; }
            public Rigidbody Pelvis { get; private set; }
            public Rigidbody Chest { get; private set; }
            public ConfigurableJoint SpineJoint { get; private set; }
            public Transform TargetChest { get; private set; }
            public bool IsGrounded { get; set; } = true;
            public Vector3 GroundNormal => Vector3.up;

            public float AnchorError
            {
                get
                {
                    var anchorWorld = SpineJoint.transform.TransformPoint(SpineJoint.anchor);
                    var connectedWorld = SpineJoint.connectedBody.transform.TransformPoint(SpineJoint.connectedAnchor);
                    return Vector3.Distance(anchorWorld, connectedWorld);
                }
            }

            public float AngularPoseError => Driver.Telemetry.MaxAngularError;
            public bool HasFiniteState =>
                PhysicsMath.IsFinite(Pelvis.position) &&
                PhysicsMath.IsFinite(Pelvis.rotation) &&
                PhysicsMath.IsFinite(Pelvis.linearVelocity) &&
                PhysicsMath.IsFinite(Pelvis.angularVelocity) &&
                PhysicsMath.IsFinite(Chest.position) &&
                PhysicsMath.IsFinite(Chest.rotation) &&
                PhysicsMath.IsFinite(Chest.linearVelocity) &&
                PhysicsMath.IsFinite(Chest.angularVelocity);

            public static RagdollScenario Create(float yawDegrees)
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;

                var world = new GameObject("PhysicsWorldRoot");
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var forceQueue = world.AddComponent<PhysicsForceQueue>();
                forceQueue.Initialize(coordinator, 32);

                var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ground.name = "Ground";
                ground.transform.position = new Vector3(0f, -0.05f, 0f);
                ground.transform.localScale = new Vector3(20f, 0.1f, 20f);

                var character = new GameObject("Character");
                character.SetActive(false);
                var targetRoot = new GameObject("TargetRig").transform;
                var physicsRoot = new GameObject("PhysicsRig").transform;
                targetRoot.SetParent(character.transform);
                physicsRoot.SetParent(character.transform);
                var yaw = Quaternion.AngleAxis(yawDegrees, Vector3.up);
                targetRoot.rotation = yaw;

                var targetPelvis = new GameObject("TargetPelvis").transform;
                targetPelvis.SetParent(targetRoot, false);
                targetPelvis.localPosition = new Vector3(0f, 0.55f, 0f);
                var targetChest = new GameObject("TargetChest").transform;
                targetChest.SetParent(targetPelvis, false);
                targetChest.localPosition = new Vector3(0f, 0.9f, 0f);

                var pelvis = CreateBody("Pelvis", physicsRoot, new Vector3(0f, 0.55f, 0f), yaw, 12f, 1f, 0.25f);
                var chest = CreateBody("Chest", physicsRoot, new Vector3(0f, 1.45f, 0f), yaw, 14f, 0.8f, 0.2f);
                var spineJoint = chest.gameObject.AddComponent<ConfigurableJoint>();
                spineJoint.connectedBody = pelvis;
                spineJoint.autoConfigureConnectedAnchor = false;
                spineJoint.anchor = new Vector3(0f, -0.45f, 0f);
                spineJoint.connectedAnchor = new Vector3(0f, 0.45f, 0f);
                spineJoint.axis = Vector3.right;
                spineJoint.secondaryAxis = Vector3.up;
                spineJoint.xMotion = ConfigurableJointMotion.Locked;
                spineJoint.yMotion = ConfigurableJointMotion.Locked;
                spineJoint.zMotion = ConfigurableJointMotion.Locked;
                spineJoint.angularXMotion = ConfigurableJointMotion.Limited;
                spineJoint.angularYMotion = ConfigurableJointMotion.Limited;
                spineJoint.angularZMotion = ConfigurableJointMotion.Limited;
                SetLimit(ref spineJoint, 35f);
                spineJoint.rotationDriveMode = RotationDriveMode.Slerp;
                spineJoint.enableCollision = false;
                spineJoint.projectionMode = JointProjectionMode.PositionAndRotation;
                spineJoint.projectionDistance = 0.05f;
                spineJoint.projectionAngle = 10f;

                var boneProfile = ScriptableObject.CreateInstance<BoneDriveProfile>();
                boneProfile.Configure(5f, 1f, 1500f);
                var ragdollProfile = ScriptableObject.CreateInstance<RagdollTuningProfile>();
                var entries = new[]
                {
                    CreateEntry(1, -1, targetPelvis, pelvis, null, boneProfile),
                    CreateEntry(2, 0, targetChest, chest, spineJoint, boneProfile),
                };

                var authoring = character.AddComponent<RagdollRigAuthoring>();
                authoring.Configure(targetRoot, physicsRoot, null, ragdollProfile, entries);
                var runtime = character.AddComponent<RagdollRigRuntime>();
                runtime.SetAuthoring(authoring);
                character.SetActive(true);
                Assert.That(runtime.IsInitialized, Is.True, runtime.InitializationError);

                var capture = character.AddComponent<AnimationPoseCapture>();
                capture.Configure(runtime);
                Assert.That(capture.Initialize(), Is.True);
                var teleport = character.AddComponent<RagdollTeleportService>();
                teleport.Configure(runtime, capture);
                var driver = character.AddComponent<ActiveRagdollPoseDriver>();
                driver.Configure(runtime, coordinator, forceQueue, teleport);
                driver.SetPoseSource(capture.PoseBuffer);
                driver.RequestMode(RagdollMode.Active);

                var scenario = new RagdollScenario(
                    previousMode,
                    world,
                    character,
                    ground,
                    boneProfile,
                    ragdollProfile)
                {
                    Coordinator = coordinator,
                    ForceQueue = forceQueue,
                    Driver = driver,
                    PoseCapture = capture,
                    Pelvis = pelvis,
                    Chest = chest,
                    SpineJoint = spineJoint,
                    TargetChest = targetChest,
                };

                var balance = character.AddComponent<RagdollBalanceController>();
                balance.Configure(pelvis, chest, ragdollProfile, scenario);

                var monitor = world.AddComponent<PhysicsSafetyMonitor>();
                monitor.Configure(new[] { pelvis, chest }, new[] { spineJoint }, null);
                scenario.SafetyMonitor = monitor;

                Assert.That(coordinator.RegistrationCount, Is.EqualTo(4));
                UnityEngine.Physics.SyncTransforms();
                return scenario;
            }

            public void Simulate(int ticks, int assertEveryTicks = 0)
            {
                for (var i = 0; i < ticks; i++)
                {
                    Coordinator.RunSingleTick(FixedStep);
                    UnityEngine.Physics.Simulate(FixedStep);
                    if (assertEveryTicks > 0 && (i + 1) % assertEveryTicks == 0)
                    {
                        Assert.That(HasFiniteState, Is.True, $"Non-finite state at simulated tick {i + 1}.");
                    }
                }
            }

            public void OffsetBodies(Vector3 offset)
            {
                Pelvis.position += offset;
                Chest.position += offset;
                Pelvis.linearVelocity = Vector3.zero;
                Pelvis.angularVelocity = Vector3.zero;
                Chest.linearVelocity = Vector3.zero;
                Chest.angularVelocity = Vector3.zero;
                UnityEngine.Physics.SyncTransforms();
            }

            public void ResetForDrop(float clearanceAboveGround, Quaternion rotation)
            {
                SetTargetChestLocalRotation(Quaternion.identity);
                Pelvis.position = Vector3.zero;
                Pelvis.rotation = rotation;
                Chest.position = rotation * (Vector3.up * 0.9f);
                Chest.rotation = rotation;
                UnityEngine.Physics.SyncTransforms();

                var pelvisCollider = Pelvis.GetComponent<Collider>();
                var chestCollider = Chest.GetComponent<Collider>();
                var minimumY = Mathf.Min(pelvisCollider.bounds.min.y, chestCollider.bounds.min.y);
                var verticalOffset = Vector3.up * (clearanceAboveGround - minimumY);
                Pelvis.position += verticalOffset;
                Chest.position += verticalOffset;
                Pelvis.linearVelocity = Vector3.zero;
                Pelvis.angularVelocity = Vector3.zero;
                Chest.linearVelocity = Vector3.zero;
                Chest.angularVelocity = Vector3.zero;
                UnityEngine.Physics.SyncTransforms();
            }

            public void SetTargetChestLocalRotation(Quaternion rotation)
            {
                TargetChest.localRotation = rotation.normalized;
                Assert.That(PoseCapture.CaptureNow(), Is.True);
            }

            public IDisposable CreateImpactBody(float mass)
            {
                var impactObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                impactObject.name = $"ImpactBody_{mass:F0}kg";
                impactObject.transform.position = new Vector3(-3f, 0.75f, 0f);
                impactObject.transform.localScale = Vector3.one * 0.5f;
                var body = impactObject.AddComponent<Rigidbody>();
                body.mass = mass;
                body.linearVelocity = new Vector3(8f, 0f, 0f);
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                body.maxDepenetrationVelocity = 4f;
                UnityEngine.Physics.SyncTransforms();
                return new GameObjectScope(impactObject);
            }

            public void CreateTemporaryPinch()
            {
                pinchLeft = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pinchLeft.name = "PinchLeft";
                pinchLeft.transform.position = new Vector3(-0.32f, 0.75f, 0f);
                pinchLeft.transform.localScale = new Vector3(0.1f, 1.5f, 2f);
                pinchRight = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pinchRight.name = "PinchRight";
                pinchRight.transform.position = new Vector3(0.32f, 0.75f, 0f);
                pinchRight.transform.localScale = new Vector3(0.1f, 1.5f, 2f);
                UnityEngine.Physics.SyncTransforms();
            }

            public void RemoveTemporaryPinch()
            {
                Object.DestroyImmediate(pinchLeft);
                Object.DestroyImmediate(pinchRight);
                pinchLeft = null;
                pinchRight = null;
                UnityEngine.Physics.SyncTransforms();
            }

            public void Dispose()
            {
                if (pinchLeft != null)
                {
                    Object.DestroyImmediate(pinchLeft);
                }

                if (pinchRight != null)
                {
                    Object.DestroyImmediate(pinchRight);
                }

                Object.DestroyImmediate(characterRoot);
                Object.DestroyImmediate(worldRoot);
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(driveProfile);
                Object.DestroyImmediate(tuningProfile);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
            }

            private static Rigidbody CreateBody(
                string name,
                Transform parent,
                Vector3 position,
                Quaternion rotation,
                float mass,
                float height,
                float radius)
            {
                var bodyObject = new GameObject(name);
                bodyObject.transform.SetParent(parent);
                bodyObject.transform.SetPositionAndRotation(position, rotation);
                var collider = bodyObject.AddComponent<CapsuleCollider>();
                collider.height = height;
                collider.radius = radius;
                var body = bodyObject.AddComponent<Rigidbody>();
                body.mass = mass;
                body.linearDamping = 0.2f;
                body.angularDamping = 2f;
                body.maxAngularVelocity = 25f;
                body.maxDepenetrationVelocity = 4f;
                body.solverIterations = 16;
                body.solverVelocityIterations = 8;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                return body;
            }

            private static RagdollBoneAuthoring CreateEntry(
                int id,
                int parent,
                Transform target,
                Rigidbody body,
                ConfigurableJoint joint,
                BoneDriveProfile profile)
            {
                var entry = new RagdollBoneAuthoring();
                entry.Configure(id, parent, target, body, joint, profile);
                return entry;
            }

            private static void SetLimit(ref ConfigurableJoint joint, float degrees)
            {
                var lowX = joint.lowAngularXLimit;
                lowX.limit = -degrees;
                lowX.bounciness = 0f;
                joint.lowAngularXLimit = lowX;
                var highX = joint.highAngularXLimit;
                highX.limit = degrees;
                highX.bounciness = 0f;
                joint.highAngularXLimit = highX;
                var y = joint.angularYLimit;
                y.limit = degrees;
                y.bounciness = 0f;
                joint.angularYLimit = y;
                var z = joint.angularZLimit;
                z.limit = degrees;
                z.bounciness = 0f;
                joint.angularZLimit = z;
            }

            private sealed class GameObjectScope : IDisposable
            {
                private GameObject value;

                public GameObjectScope(GameObject gameObject)
                {
                    value = gameObject;
                }

                public void Dispose()
                {
                    if (value == null)
                    {
                        return;
                    }

                    Object.DestroyImmediate(value);
                    value = null;
                    UnityEngine.Physics.SyncTransforms();
                }
            }
        }
    }
}
