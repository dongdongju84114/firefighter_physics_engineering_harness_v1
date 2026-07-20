using System.Linq;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.EditMode
{
    public sealed class HoseEditModeTests
    {
        private const float TickDeltaTime = 1f / 60f;

        [Test]
        public void Pressure_RiseAndFallUseTheirConfiguredRates()
        {
            using (var rig = new PressureRig(0.5f, 2f, 0f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.True);

                rig.Coordinator.RunSingleTick(0.4f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0.2f).Within(0.0001f));
                rig.Coordinator.RunSingleTick(0.4f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0.4f).Within(0.0001f));

                Assert.That(rig.Controller.TrySetTargetPressure(0f), Is.True);
                rig.Coordinator.RunSingleTick(0.1f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0.2f).Within(0.0001f));
                rig.Coordinator.RunSingleTick(0.1f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0f).Within(0.0001f));
            }
        }

        [TestCase(0.25f)]
        [TestCase(0.5f)]
        [TestCase(0.75f)]
        public void Pressure_PartialTargetsSettleExactly(float targetPressure)
        {
            using (var rig = new PressureRig(10f, 10f, 0f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(targetPressure), Is.True);

                rig.Coordinator.RunSingleTick(0.1f);

                Assert.That(rig.Controller.TargetPressure01, Is.EqualTo(targetPressure));
                Assert.That(
                    rig.Controller.CurrentPressure01,
                    Is.EqualTo(targetPressure).Within(0.0001f));
            }
        }

        [Test]
        public void Pressure_TimeoutZerosTargetAndUsesFallRate()
        {
            using (var rig = new PressureRig(4f, 2f, 0.5f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.True);
                rig.Coordinator.RunSingleTick(0.25f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(1f));

                rig.Coordinator.RunSingleTick(0.24f);
                Assert.That(rig.Controller.TimedOut, Is.False);
                rig.Coordinator.RunSingleTick(0.02f);

                Assert.That(rig.Controller.TimedOut, Is.True);
                Assert.That(rig.Controller.TargetPressure01, Is.Zero);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0.96f).Within(0.0001f));

                rig.Coordinator.RunSingleTick(0.48f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0f).Within(0.0001f));
            }
        }

        [Test]
        public void Pressure_DisconnectZerosTargetAndDecaysCurrentPressure()
        {
            using (var rig = new PressureRig(10f, 1f, 0f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.True);
                rig.Coordinator.RunSingleTick(0.1f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(1f));

                rig.Controller.SetConnectionState(HoseConnectionState.Disconnected);

                Assert.That(rig.Controller.TargetPressure01, Is.Zero);
                rig.Coordinator.RunSingleTick(0.25f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0.75f).Within(0.0001f));
                rig.Coordinator.RunSingleTick(0.75f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(0f).Within(0.0001f));
            }
        }

        [Test]
        public void Pressure_ClampsFiniteCommandsAndRejectsNonFiniteCommands()
        {
            using (var rig = new PressureRig(1f, 1f, 0f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(-1f), Is.True);
                Assert.That(rig.Controller.TargetPressure01, Is.Zero);
                Assert.That(rig.Controller.TrySetTargetPressure(2f), Is.True);
                Assert.That(rig.Controller.TargetPressure01, Is.EqualTo(1f));

                Assert.That(rig.Controller.TrySetTargetPressure(float.NaN), Is.False);
                Assert.That(rig.Controller.TrySetTargetPressure(float.PositiveInfinity), Is.False);
                Assert.That(rig.Controller.TrySetTargetPressure(float.NegativeInfinity), Is.False);

                Assert.That(rig.Controller.TargetPressure01, Is.EqualTo(1f));
                Assert.That(rig.Controller.RejectedCommandCount, Is.EqualTo(3));
            }
        }

        [Test]
        public void Pressure_AuthorityLossPerformsOneCleanupAndBlocksFurtherMutation()
        {
            using (var rig = new PressureRig(10f, 1f, 0f))
            {
                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.True);
                rig.Coordinator.RunSingleTick(0.1f);
                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(1f));

                Assert.That(rig.Coordinator.SetSimulationAuthority(false), Is.True);
                Assert.That(rig.Controller.IsAuthorityStateClean, Is.True);
                Assert.That(rig.Controller.CurrentPressure01, Is.Zero);
                Assert.That(rig.Controller.TargetPressure01, Is.Zero);
                var mutationCountAfterCleanup = rig.Controller.MutationCount;

                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.False);
                rig.Coordinator.RunSingleTick(0.5f);

                Assert.That(rig.Controller.MutationCount, Is.EqualTo(mutationCountAfterCleanup));
                Assert.That(rig.Controller.CurrentPressure01, Is.Zero);
            }
        }

        [Test]
        public void Pressure_EventIsThrottledAndDoesNotRepeatAtSteadyState()
        {
            using (var rig = new PressureRig(1f, 1f, 0f))
            {
                var callbackCount = 0;
                rig.Controller.PressureChanged += _ => callbackCount++;
                Assert.That(rig.Controller.TrySetTargetPressure(1f), Is.True);

                rig.Coordinator.RunSingleTick(0.02f);
                rig.Coordinator.RunSingleTick(0.02f);
                rig.Coordinator.RunSingleTick(0.02f);

                Assert.That(callbackCount, Is.EqualTo(1));
                Assert.That(rig.Controller.PressureEventCount, Is.LessThan(3));

                for (var i = 0; i < 47; i++)
                {
                    rig.Coordinator.RunSingleTick(0.02f);
                }

                Assert.That(rig.Controller.CurrentPressure01, Is.EqualTo(1f).Within(0.0001f));
                var settledEventCount = rig.Controller.PressureEventCount;
                for (var i = 0; i < 10; i++)
                {
                    rig.Coordinator.RunSingleTick(0.02f);
                }

                Assert.That(rig.Controller.PressureEventCount, Is.EqualTo(settledEventCount));
                Assert.That(callbackCount, Is.EqualTo(settledEventCount));
            }
        }

        [Test]
        public void Profile_RecoilCurveAndInvalidConfigurationAreBounded()
        {
            var profile = ScriptableObject.CreateInstance<HoseProfile>();
            try
            {
                profile.ConfigureForTests(
                    pressureRiseRate: float.NaN,
                    pressureFallRate: float.NegativeInfinity,
                    maximumRecoilForce: -10f,
                    pressureToRecoilCurve: AnimationCurve.Linear(0f, 0f, 1f, 1f),
                    castRange: 0f,
                    castRadius: 100f,
                    castSubstepCount: 99,
                    castBufferCapacity: 2,
                    maximumReceiversPerTick: 99,
                    wobbleAmplitudeDegrees: 99f,
                    wobbleFrequencyHz: 99f,
                    hoseChainEnabled: true,
                    hoseSegmentCount: 99,
                    hoseSegmentMass: 0f,
                    hoseSegmentSolverIterations: 1,
                    hoseSegmentSolverVelocityIterations: 1);

                Assert.That(profile.EvaluateRecoil01(0f), Is.EqualTo(0f).Within(0.0001f));
                Assert.That(profile.EvaluateRecoil01(0.5f), Is.EqualTo(0.5f).Within(0.0001f));
                Assert.That(profile.EvaluateRecoil01(1f), Is.EqualTo(1f).Within(0.0001f));
                Assert.That(profile.EvaluateRecoil01(float.NaN), Is.Zero);
                Assert.That(
                    profile.PressureRiseRate,
                    Is.EqualTo(HoseProfile.DefaultPressureRiseRate));
                Assert.That(
                    profile.PressureFallRate,
                    Is.EqualTo(HoseProfile.DefaultPressureFallRate));
                Assert.That(
                    profile.MaximumRecoilForce,
                    Is.EqualTo(HoseProfile.DefaultMaximumRecoilForce));
                Assert.That(profile.CastRadius, Is.LessThanOrEqualTo(profile.CastRange));
                Assert.That(profile.CastSubstepCount, Is.EqualTo(HoseProfile.MaximumCastSubstepCount));
                Assert.That(profile.MaximumReceiversPerTick, Is.EqualTo(profile.CastBufferCapacity));
                Assert.That(
                    profile.WobbleAmplitudeDegrees,
                    Is.EqualTo(DeterministicHoseWobble.MaximumAmplitudeDegrees));
                Assert.That(
                    profile.WobbleFrequencyHz,
                    Is.EqualTo(DeterministicHoseWobble.MaximumFrequencyHz));
                Assert.That(
                    profile.HoseSegmentCount,
                    Is.EqualTo(HoseProfile.MaximumHoseSegmentCount));
                Assert.That(
                    profile.HoseSegmentMass,
                    Is.EqualTo(HoseProfile.DefaultHoseSegmentMass));
                Assert.That(
                    profile.HoseSegmentSolverIterations,
                    Is.EqualTo(HoseProfile.DefaultHoseSegmentSolverIterations));
                Assert.That(
                    profile.HoseSegmentSolverVelocityIterations,
                    Is.EqualTo(HoseProfile.DefaultHoseSegmentSolverVelocityIterations));
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void Wobble_IsRepeatableSeededContinuousAndAmplitudeBounded()
        {
            const uint tick = 120U;
            const ulong nozzleId = 9001UL;
            const int seed = 777;
            const float amplitude = 2f;
            const float frequency = 1.5f;

            var first = DeterministicHoseWobble.SampleAngularOffsetDegrees(
                tick,
                nozzleId,
                seed,
                TickDeltaTime,
                frequency,
                amplitude);
            var repeated = DeterministicHoseWobble.SampleAngularOffsetDegrees(
                tick,
                nozzleId,
                seed,
                TickDeltaTime,
                frequency,
                amplitude);
            var otherSeed = DeterministicHoseWobble.SampleAngularOffsetDegrees(
                tick,
                nozzleId,
                seed + 1,
                TickDeltaTime,
                frequency,
                amplitude);
            var direction = DeterministicHoseWobble.ApplyToDirection(
                Vector3.forward,
                Vector3.up,
                tick,
                nozzleId,
                seed,
                TickDeltaTime,
                frequency,
                amplitude);
            var nextDirection = DeterministicHoseWobble.ApplyToDirection(
                Vector3.forward,
                Vector3.up,
                tick + 1U,
                nozzleId,
                seed,
                TickDeltaTime,
                frequency,
                amplitude);

            Assert.That(repeated.x, Is.EqualTo(first.x));
            Assert.That(repeated.y, Is.EqualTo(first.y));
            Assert.That((otherSeed - first).sqrMagnitude, Is.GreaterThan(0.000001f));
            Assert.That(first.magnitude, Is.LessThanOrEqualTo(amplitude + 0.0001f));
            Assert.That(
                Vector3.Angle(Vector3.forward, direction),
                Is.LessThanOrEqualTo(amplitude + 0.05f));
            Assert.That(Vector3.Angle(direction, nextDirection), Is.LessThan(0.5f));
            Assert.That(direction.magnitude, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void Wobble_DoesNotAdvanceUnityRandomState()
        {
            var originalState = Random.state;
            try
            {
                Random.InitState(741);
                var expectedFirst = Random.value;
                var expectedSecond = Random.value;

                Random.InitState(741);
                var actualFirst = Random.value;
                DeterministicHoseWobble.SampleAngularOffsetDegrees(
                    25U,
                    73UL,
                    11,
                    TickDeltaTime,
                    2f,
                    3f);
                var actualSecond = Random.value;

                Assert.That(actualFirst, Is.EqualTo(expectedFirst));
                Assert.That(actualSecond, Is.EqualTo(expectedSecond));
            }
            finally
            {
                Random.state = originalState;
            }
        }

        [Test]
        public void Recoil_UsesOppositeOutletDirectionCurveCapAndApplicationPoint()
        {
            var world = new GameObject("HoseRecoilWorld");
            var queueObject = new GameObject("HoseForceQueue");
            var nozzleObject = new GameObject("HoseNozzle");
            var outletObject = new GameObject("Outlet");
            var profile = ScriptableObject.CreateInstance<HoseProfile>();
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                var queue = queueObject.AddComponent<PhysicsForceQueue>();
                queue.Initialize(coordinator, 8);
                var body = nozzleObject.AddComponent<Rigidbody>();
                body.useGravity = false;
                outletObject.transform.SetParent(nozzleObject.transform, false);
                outletObject.transform.localPosition = new Vector3(0.2f, 0.1f, 0.3f);
                outletObject.transform.forward = Vector3.right;
                profile.ConfigureForTests(
                    maximumRecoilForce: 120f,
                    pressureToRecoilCurve: AnimationCurve.Linear(0f, 0f, 1f, 1f),
                    wobbleAmplitudeDegrees: 0f,
                    wobbleFrequencyHz: 0f);
                var pressure = new FixedPressureSource(0.5f);
                var nozzle = nozzleObject.AddComponent<HoseNozzle>();
                nozzle.Configure(
                    5001UL,
                    body,
                    outletObject.transform,
                    pressure,
                    null,
                    null,
                    queue,
                    coordinator,
                    5001,
                    6001,
                    7002);
                var recoil = nozzleObject.AddComponent<HoseNozzleRecoil>();
                recoil.Configure(nozzle, profile, coordinator, null, 7001);

                coordinator.RunSingleTick(TickDeltaTime);

                var telemetry = recoil.Telemetry;
                Assert.That(recoil.RecoilApplicationCount, Is.EqualTo(1));
                Assert.That(queue.AcceptedRecoilRequestCount, Is.EqualTo(1));
                Assert.That(telemetry.RecoilVector.magnitude, Is.EqualTo(60f).Within(0.001f));
                Assert.That(
                    Vector3.Dot(
                        telemetry.RecoilVector.normalized,
                        outletObject.transform.forward),
                    Is.LessThanOrEqualTo(-0.999f));
                Assert.That(
                    telemetry.RecoilApplicationPoint,
                    Is.EqualTo(outletObject.transform.position));
                Assert.That(telemetry.HasFiniteState, Is.True);

                pressure.SetTargetPressure(0f);
                coordinator.RunSingleTick(TickDeltaTime);
                Assert.That(recoil.Telemetry.RecoilVector, Is.EqualTo(Vector3.zero));
                Assert.That(recoil.RecoilApplicationCount, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(nozzleObject);
                Object.DestroyImmediate(queueObject);
                Object.DestroyImmediate(world);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ForceQueue_RejectsSameRecoilSourceAcrossDifferentBodies()
        {
            var queueObject = new GameObject("CrossBodyRecoilQueue");
            var firstBodyObject = new GameObject("NozzleBody");
            var secondBodyObject = new GameObject("CharacterBody");
            try
            {
                var authority = new MutableAuthority
                {
                    HasSimulationAuthority = true,
                    SimulationTick = 10U,
                };
                var queue = queueObject.AddComponent<PhysicsForceQueue>();
                queue.Initialize(authority, 8);
                var firstBody = firstBodyObject.AddComponent<Rigidbody>();
                var secondBody = secondBodyObject.AddComponent<Rigidbody>();
                Assert.That(queue.RegisterBody(100, firstBody), Is.True);
                Assert.That(queue.RegisterBody(101, secondBody), Is.True);
                var nozzleRequest = CreateRecoilRequest(100, 77, authority.SimulationTick);
                var characterRequest = CreateRecoilRequest(101, 77, authority.SimulationTick);

                Assert.That(queue.TryQueueForce(in nozzleRequest), Is.True);
                Assert.That(queue.TryQueueForce(in characterRequest), Is.False);

                Assert.That(queue.PendingCount, Is.EqualTo(1));
                Assert.That(queue.AcceptedRecoilRequestCount, Is.EqualTo(1));
                Assert.That(queue.DuplicateRecoilRejectCount, Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(queueObject);
                Object.DestroyImmediate(secondBodyObject);
                Object.DestroyImmediate(firstBodyObject);
            }
        }

        [Test]
        public void TickCoordinator_SelfUnregisterDuringTickDoesNotSkipNextTickable()
        {
            var world = new GameObject("DeferredUnregisterWorld");
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                var selfUnregistering = new SelfUnregisteringTickable(coordinator, 100);
                var following = new CountingTickable(200);
                Assert.That(coordinator.Register(selfUnregistering, 1), Is.True);
                Assert.That(coordinator.Register(following, 2), Is.True);

                coordinator.RunSingleTick(TickDeltaTime);

                Assert.That(selfUnregistering.TickCount, Is.EqualTo(1));
                Assert.That(following.TickCount, Is.EqualTo(1));
                Assert.That(coordinator.RegistrationCount, Is.EqualTo(1));

                coordinator.RunSingleTick(TickDeltaTime);
                Assert.That(selfUnregistering.TickCount, Is.EqualTo(1));
                Assert.That(following.TickCount, Is.EqualTo(2));
            }
            finally
            {
                Object.DestroyImmediate(world);
            }
        }

        [TestCase(4, 4, true)]
        [TestCase(6, 6, true)]
        [TestCase(8, 8, true)]
        [TestCase(3, 3, false)]
        [TestCase(9, 8, false)]
        [TestCase(6, 8, false)]
        public void Chain_SegmentCountMustBeWithinRangeAndMatchProfile(
            int segmentCount,
            int profileCount,
            bool expected)
        {
            Assert.That(
                HoseChainController.IsValidSegmentCount(segmentCount, profileCount),
                Is.EqualTo(expected));
        }

        [Test]
        public void Chain_AuthorityLossMakesSegmentsKinematicUntilAuthorityReturns()
        {
            var world = new GameObject("HoseChainAuthorityWorld");
            var chainRoot = new GameObject("HoseChain");
            var profile = ScriptableObject.CreateInstance<HoseProfile>();
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                profile.ConfigureForTests(
                    hoseChainEnabled: true,
                    hoseSegmentCount: 4);
                var bodies = new Rigidbody[4];
                var colliders = new Collider[4];
                var joints = new ConfigurableJoint[3];
                for (var i = 0; i < bodies.Length; i++)
                {
                    var segment = new GameObject($"Segment_{i}");
                    segment.transform.SetParent(chainRoot.transform, false);
                    segment.transform.localPosition = Vector3.forward * i;
                    bodies[i] = segment.AddComponent<Rigidbody>();
                    colliders[i] = segment.AddComponent<CapsuleCollider>();
                    if (i == 0)
                    {
                        continue;
                    }

                    var joint = segment.AddComponent<ConfigurableJoint>();
                    joint.connectedBody = bodies[i - 1];
                    joints[i - 1] = joint;
                }

                var controller = chainRoot.AddComponent<HoseChainController>();
                controller.Configure(
                    profile,
                    bodies,
                    joints,
                    colliders,
                    coordinator,
                    null,
                    8201);
                var line = chainRoot.AddComponent<LineRenderer>();
                var presenter = chainRoot.AddComponent<HoseChainSplinePresenter>();
                presenter.Configure(controller, line, 4);
                Assert.That(controller.IsInitialized, Is.True);
                Assert.That(controller.RequiresAuthorityLossTick, Is.True);
                var states = new HoseSegmentState[HoseProfile.MaximumHoseSegmentCount];
                Assert.That(controller.TryCopySegmentStates(states, out var stateCount), Is.True);
                Assert.That(stateCount, Is.EqualTo(4));
                Assert.That(states.Take(stateCount).All(state => state.HasFiniteState), Is.True);
                var positionsBeforeRender = bodies.Select(body => body.position).ToArray();
                Assert.That(presenter.RenderNow(), Is.True);
                Assert.That(line.positionCount, Is.EqualTo(13));
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].position, Is.EqualTo(positionsBeforeRender[i]));
                }

                Assert.That(coordinator.SetSimulationAuthority(false), Is.True);
                Assert.That(controller.IsAuthorityStateClean, Is.True);
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.True);
                }

                coordinator.RunSingleTick(TickDeltaTime);
                Assert.That(coordinator.SetSimulationAuthority(true), Is.True);
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.False);
                }

                Object.DestroyImmediate(joints[0]);
                coordinator.RunSingleTick(TickDeltaTime);
                Assert.That(controller.IsInitialized, Is.False);
                Assert.That(presenter.RenderNow(), Is.False);
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.True);
                }
            }
            finally
            {
                Object.DestroyImmediate(chainRoot);
                Object.DestroyImmediate(world);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void GeneratedStep3Assets_HaveStandaloneNozzleReceiverAndOptionalChainConnections()
        {
            const string profilePath =
                "Assets/FireCoop/Settings/DefaultHoseProfile.asset";
            const string prefabPath =
                "Assets/FireCoop/Prefabs/HoseNozzleHarness.prefab";
            var profile = AssetDatabase.LoadAssetAtPath<HoseProfile>(profilePath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.PressureRiseRate, Is.EqualTo(1.5f));
            Assert.That(profile.PressureFallRate, Is.EqualTo(2.5f));
            Assert.That(profile.InputTimeoutSeconds, Is.EqualTo(0.5f));
            Assert.That(profile.MaximumRecoilForce, Is.EqualTo(220f));
            Assert.That(profile.CastRange, Is.EqualTo(12f));
            Assert.That(profile.CastSubstepCount, Is.EqualTo(3));
            Assert.That(profile.MaximumReceiversPerTick, Is.EqualTo(16));
            Assert.That(profile.HoseChainEnabled, Is.False);
            Assert.That(profile.HoseSegmentCount, Is.EqualTo(6));

            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.activeSelf, Is.True);
            Assert.That(
                prefab.GetComponentsInChildren<Transform>(true).Sum(
                    child => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(
                        child.gameObject)),
                Is.Zero);
            Assert.That(
                prefab.GetComponentsInChildren<PhysicsTickCoordinator>(true).Length,
                Is.EqualTo(1));
            Assert.That(
                prefab.GetComponentsInChildren<PhysicsForceQueue>(true).Length,
                Is.EqualTo(1));
            Assert.That(
                prefab.GetComponentsInChildren<GripTargetRegistry>(true).Length,
                Is.EqualTo(1));
            Assert.That(
                prefab.GetComponentsInChildren<FluidReceiverRegistry>(true).Length,
                Is.EqualTo(1));
            Assert.That(
                prefab.GetComponentsInChildren<HandGripController>(true).Length,
                Is.EqualTo(2));
            var serializedRegistrationIds = prefab
                .GetComponentsInChildren<MonoBehaviour>(true)
                .Where(component => component is IPhysicsTickable)
                .Select(component => new SerializedObject(component).FindProperty(
                    "stableRegistrationId"))
                .Where(property => property != null)
                .Select(property => property.intValue)
                .ToArray();
            Assert.That(serializedRegistrationIds, Has.None.Zero);
            Assert.That(
                serializedRegistrationIds.Distinct().Count(),
                Is.EqualTo(serializedRegistrationIds.Length));

            var nozzle = prefab.GetComponentInChildren<HoseNozzle>(true);
            var pressure = prefab.GetComponentInChildren<HosePressureController>(true);
            var gripAdapter = prefab.GetComponentInChildren<HoseNozzleGrippableAdapter>(true);
            Assert.That(nozzle, Is.Not.Null);
            Assert.That(pressure, Is.Not.Null);
            Assert.That(gripAdapter, Is.Not.Null);
            Assert.That(nozzle.StableId, Is.EqualTo(3001UL));
            Assert.That(nozzle.PhysicsBodyId, Is.EqualTo(3001));
            Assert.That(nozzle.RecoilSourceId, Is.EqualTo(13001));
            Assert.That(nozzle.NozzleBody, Is.Not.Null);
            Assert.That(nozzle.NozzleBody.isKinematic, Is.False);
            Assert.That(nozzle.Outlet, Is.Not.Null);
            Assert.That(nozzle.Outlet.name, Is.EqualTo("Outlet"));
            Assert.That(pressure.Profile, Is.SameAs(profile));
            Assert.That(pressure.ConnectionState, Is.EqualTo(HoseConnectionState.Connected));
            Assert.That(gripAdapter.ValidateConfiguration(out var adapterError), Is.True,
                adapterError);

            var receiver = prefab.GetComponentInChildren<FluidReceiverProbe>(true);
            var receiverBinding = prefab.GetComponentInChildren<FluidReceiverBinding>(true);
            Assert.That(receiver, Is.Not.Null);
            Assert.That(receiver.StableId, Is.EqualTo(4001UL));
            Assert.That(receiverBinding, Is.Not.Null);
            Assert.That(receiverBinding.ReceiverSource, Is.SameAs(receiver));
            Assert.That(receiverBinding.Colliders.Length, Is.EqualTo(1));
            Assert.That(receiverBinding.ColliderSubIds, Is.EqualTo(new[] { 1 }));

            var chainTransform = prefab.transform.Find(
                "OptionalHoseChain_DisabledByDefault");
            Assert.That(chainTransform, Is.Not.Null);
            Assert.That(chainTransform.gameObject.activeSelf, Is.False);
            var chain = chainTransform.GetComponent<HoseChainController>();
            var chainPresenter = chainTransform.GetComponent<HoseChainSplinePresenter>();
            Assert.That(chain, Is.Not.Null);
            Assert.That(chainPresenter, Is.Not.Null);
            Assert.That(chainPresenter.StateSource, Is.SameAs(chain));
            Assert.That(chainPresenter.LineRenderer, Is.Not.Null);
            Assert.That(chain.SegmentCount, Is.EqualTo(profile.HoseSegmentCount));
            Assert.That(chain.JointCount, Is.EqualTo(profile.HoseSegmentCount - 1));
            Assert.That(
                chainTransform.GetComponentsInChildren<Rigidbody>(true).Length,
                Is.EqualTo(profile.HoseSegmentCount));
            var attachmentJoints = chainTransform
                .GetComponentsInChildren<ConfigurableJoint>(true)
                .Where(joint => joint.connectedBody == nozzle.NozzleBody)
                .ToArray();
            Assert.That(attachmentJoints.Length, Is.EqualTo(1));
            Assert.That(chain.AttachmentJoint, Is.SameAs(attachmentJoints[0]));
            Assert.That(
                Vector3.Distance(
                    attachmentJoints[0].transform.TransformPoint(attachmentJoints[0].anchor),
                    nozzle.NozzleBody.transform.TransformPoint(
                        attachmentJoints[0].connectedAnchor)),
                Is.LessThan(0.0001f));
            Assert.That(chain.ValidateConfiguration(out var chainError), Is.False);
            Assert.That(chainError, Is.EqualTo("HOSE_CHAIN_DISABLED"));

            var instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            Assert.That(instance, Is.Not.Null);
            try
            {
                var runtimeNozzle = instance.GetComponentInChildren<HoseNozzle>(true);
                Assert.That(runtimeNozzle, Is.Not.Null);
                Assert.That(runtimeNozzle.isActiveAndEnabled, Is.True);
                var serializedNozzle = new SerializedObject(runtimeNozzle);
                Assert.That(
                    serializedNozzle.FindProperty("pressureSourceComponent")
                        .objectReferenceValue,
                    Is.Not.Null);
                Assert.That(
                    serializedNozzle.FindProperty("forceQueue").objectReferenceValue,
                    Is.Not.Null);
                Assert.That(
                    serializedNozzle.FindProperty("tickCoordinator").objectReferenceValue,
                    Is.Not.Null);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static PhysicsForceRequest CreateRecoilRequest(
            int bodyId,
            int sourceId,
            uint tick)
        {
            return new PhysicsForceRequest(
                bodyId,
                sourceId,
                tick,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                Vector3.back * 10f,
                Vector3.zero,
                10f,
                1);
        }

        private sealed class PressureRig : System.IDisposable
        {
            private readonly GameObject world;
            private readonly GameObject controllerObject;
            private readonly HoseProfile profile;

            public PressureRig(float riseRate, float fallRate, float timeoutSeconds)
            {
                world = new GameObject("PressureTestWorld");
                controllerObject = new GameObject("PressureController");
                Coordinator = world.AddComponent<PhysicsTickCoordinator>();
                profile = ScriptableObject.CreateInstance<HoseProfile>();
                profile.ConfigureForTests(
                    pressureRiseRate: riseRate,
                    pressureFallRate: fallRate,
                    inputTimeoutSeconds: timeoutSeconds);
                Controller = controllerObject.AddComponent<HosePressureController>();
                Controller.Configure(
                    profile,
                    Coordinator,
                    null,
                    HoseConnectionState.Connected,
                    8101);
            }

            public PhysicsTickCoordinator Coordinator { get; }
            public HosePressureController Controller { get; }

            public void Dispose()
            {
                Object.DestroyImmediate(controllerObject);
                Object.DestroyImmediate(world);
                Object.DestroyImmediate(profile);
            }
        }

        private sealed class FixedPressureSource : IHosePressureSource
        {
            public FixedPressureSource(float pressure01)
            {
                CurrentPressure01 = pressure01;
                TargetPressure01 = pressure01;
            }

            public float CurrentPressure01 { get; private set; }
            public float TargetPressure01 { get; private set; }
            public HoseConnectionState ConnectionState => HoseConnectionState.Connected;

            public void SetTargetPressure(float pressure01)
            {
                TargetPressure01 = Mathf.Clamp01(pressure01);
                CurrentPressure01 = TargetPressure01;
            }
        }

        private sealed class MutableAuthority : IPhysicsAuthority
        {
            public bool HasSimulationAuthority { get; set; }
            public uint SimulationTick { get; set; }
        }

        private sealed class SelfUnregisteringTickable : IPhysicsTickable
        {
            private readonly PhysicsTickCoordinator coordinator;

            public SelfUnregisteringTickable(PhysicsTickCoordinator coordinator, int tickOrder)
            {
                this.coordinator = coordinator;
                TickOrder = tickOrder;
            }

            public int TickOrder { get; }
            public int TickCount { get; private set; }

            public void PhysicsTick(in PhysicsTickContext context)
            {
                TickCount++;
                coordinator.Unregister(this);
            }
        }

        private sealed class CountingTickable : IPhysicsTickable
        {
            public CountingTickable(int tickOrder)
            {
                TickOrder = tickOrder;
            }

            public int TickOrder { get; }
            public int TickCount { get; private set; }

            public void PhysicsTick(in PhysicsTickContext context)
            {
                TickCount++;
            }
        }
    }
}
