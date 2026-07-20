using System;
using System.Collections;
using System.Collections.Generic;
using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.PlayMode
{
    public sealed class HosePlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int TestSeed = 20260720;

        [UnityTest]
        public IEnumerator FreeNozzle_ZeroPressureIsStill_AndFullPressureMovesAgainstJet()
        {
            using var scenario = HoseScenario.Create(maximumRecoilForce: 30f);
            var rig = scenario.Nozzles[0];
            var startPosition = rig.Body.position;
            var jetForward = rig.Outlet.forward;

            scenario.Tick(3, true);

            Assert.That(rig.Recoil.RecoilApplicationCount, Is.Zero);
            Assert.That(rig.Body.linearVelocity.sqrMagnitude, Is.LessThan(0.000001f));
            Assert.That(Vector3.Distance(rig.Body.position, startPosition), Is.LessThan(0.000001f));

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(30, true);

            var displacement = rig.Body.position - startPosition;
            Assert.That(Vector3.Dot(displacement, -jetForward), Is.GreaterThan(0.05f));
            Assert.That(rig.Recoil.RecoilApplicationCount, Is.EqualTo(30));
            Assert.That(
                Vector3.Dot(rig.Recoil.Telemetry.RecoilVector.normalized, rig.Outlet.forward),
                Is.LessThanOrEqualTo(-0.999f));
            Assert.That(rig.Recoil.Telemetry.RecoilVector.magnitude, Is.LessThanOrEqualTo(30f));
            Assert.That(rig.Recoil.Telemetry.HasFiniteState, Is.True);
            Assert.That(scenario.ForceQueue.DuplicateRecoilRejectCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OutletOffsetFromCenterOfMass_ProducesExpectedTorque()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 60f,
                outletOffset: new Vector3(0f, 0.35f, 0f));
            var rig = scenario.Nozzles[0];
            var applicationPoint = rig.Outlet.position;

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, true);

            Assert.That(rig.Body.angularVelocity.magnitude, Is.GreaterThan(0.01f));
            Assert.That(Vector3.Dot(rig.Body.angularVelocity, -Vector3.right), Is.GreaterThan(0.01f));
            Assert.That(
                Vector3.Distance(rig.Recoil.Telemetry.RecoilApplicationPoint, applicationPoint),
                Is.LessThan(0.000001f));
            Assert.That(
                Vector3.Dot(rig.Recoil.Telemetry.RecoilVector.normalized, Vector3.forward),
                Is.LessThanOrEqualTo(-0.999f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GenericGrip_TwoHandsAreMoreStable_AndReleaseAllowsRecoilDeparture()
        {
            float oneHandAngularP95;
            float oneHandRecoilMagnitude;
            using (var oneHandScenario = HoseScenario.Create(maximumRecoilForce: 40f))
            {
                var grip = oneHandScenario.EnableGripIntegration();
                var rig = oneHandScenario.Nozzles[0];
                grip.Left.Controller.SetIntent(new GripIntent(true, true, false, 1U));
                oneHandScenario.Tick(1, true);
                Assert.That(
                    grip.Left.Controller.State,
                    Is.EqualTo(GripState.LatchedPrimary),
                    grip.DescribeLatchFailure(grip.Left));

                rig.Pressure.SetTargetPressure(1f);
                var angularSamples = new float[180];
                for (var tick = 0; tick < angularSamples.Length; tick++)
                {
                    oneHandScenario.Tick(1, true);
                    angularSamples[tick] = Quaternion.Angle(Quaternion.identity, rig.Body.rotation);
                }

                oneHandAngularP95 = Percentile95(angularSamples);
                oneHandRecoilMagnitude = rig.Recoil.Telemetry.RecoilVector.magnitude;
                Assert.That(oneHandAngularP95, Is.GreaterThan(0.5f));
                Assert.That(grip.IgnoreRegistry.ActivePairCount, Is.EqualTo(1));
            }

            using (var twoHandScenario = HoseScenario.Create(maximumRecoilForce: 40f))
            {
                var grip = twoHandScenario.EnableGripIntegration();
                var rig = twoHandScenario.Nozzles[0];
                grip.Left.Controller.SetIntent(new GripIntent(true, true, false, 1U));
                grip.Right.Controller.SetIntent(new GripIntent(true, true, false, 1U));
                twoHandScenario.Tick(1, true);
                Assert.That(
                    grip.Left.Controller.State,
                    Is.EqualTo(GripState.LatchedPrimary),
                    grip.DescribeLatchFailure(grip.Left));
                Assert.That(
                    grip.Right.Controller.State,
                    Is.EqualTo(GripState.LatchedSecondary),
                    grip.DescribeLatchFailure(grip.Right));

                rig.Pressure.SetTargetPressure(1f);
                var angularSamples = new float[180];
                for (var tick = 0; tick < angularSamples.Length; tick++)
                {
                    twoHandScenario.Tick(1, true);
                    angularSamples[tick] = Quaternion.Angle(Quaternion.identity, rig.Body.rotation);
                }

                var twoHandAngularP95 = Percentile95(angularSamples);
                Assert.That(twoHandAngularP95, Is.LessThan(oneHandAngularP95 * 0.75f));
                Assert.That(
                    rig.Recoil.Telemetry.RecoilVector.magnitude,
                    Is.EqualTo(oneHandRecoilMagnitude).Within(0.0001f),
                    "Grip count must not scale authoritative recoil. " +
                    $"pressure={rig.Pressure.CurrentPressure01:F4}/" +
                    $"{rig.Pressure.TargetPressure01:F4} " +
                    $"recoilCount={rig.Recoil.RecoilApplicationCount} " +
                    $"rejected={rig.Recoil.RejectedForceCount} " +
                    $"accepted={twoHandScenario.ForceQueue.AcceptedRecoilRequestCount} " +
                    $"duplicate={twoHandScenario.ForceQueue.DuplicateRecoilRejectCount} " +
                    $"valid={rig.Nozzle.IsValidDynamic}/" +
                    $"{rig.Nozzle.LastValidationCode}");
                Assert.That(grip.IgnoreRegistry.ActivePairCount, Is.EqualTo(2));

                var releaseStart = rig.Body.position;
                var releaseForward = rig.Outlet.forward;
                grip.Left.Controller.SetIntent(new GripIntent(false, false, true, 2U));
                grip.Right.Controller.SetIntent(new GripIntent(false, false, true, 2U));
                twoHandScenario.Tick(1, true);
                Assert.That(grip.Left.Controller.IsLatched, Is.False);
                Assert.That(grip.Right.Controller.IsLatched, Is.False);
                Assert.That(grip.Left.Adapter.IsReleased, Is.True);
                Assert.That(grip.Right.Adapter.IsReleased, Is.True);
                Assert.That(grip.IgnoreRegistry.ActivePairCount, Is.Zero);

                twoHandScenario.Tick(30, true);
                var releaseDisplacement = rig.Body.position - releaseStart;
                Assert.That(Vector3.Dot(releaseDisplacement, -releaseForward), Is.GreaterThan(0.05f));
                Assert.That(twoHandScenario.ForceQueue.DuplicateRecoilRejectCount, Is.Zero);
                Debug.Log(
                    $"[HARNESS_STEP3] seed={TestSeed} oneHandAngularP95={oneHandAngularP95:F4} " +
                    $"twoHandAngularP95={twoHandAngularP95:F4} releaseDistance=" +
                    $"{releaseDisplacement.magnitude:F4}");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator PressureRamp_DeliversProportionalDoseToDynamicReceiver()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                dosePerSecond: 0.6f);
            var rig = scenario.Nozzles[0];
            var receiver = scenario.CreateReceiver(
                "DynamicReceiver",
                7001UL,
                new[] { 2f },
                new[] { 11 },
                true);
            var pressureSteps = new[] { 0.25f, 0.5f, 1f };

            scenario.Tick(1, false);
            Assert.That(receiver.Receiver.ReceiveCount, Is.Zero);
            for (var i = 0; i < pressureSteps.Length; i++)
            {
                rig.Pressure.SetTargetPressure(pressureSteps[i]);
                scenario.Tick(1, false);

                Assert.That(rig.Pressure.CurrentPressure01, Is.EqualTo(pressureSteps[i]).Within(0.000001f));
                Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(i + 1));
                Assert.That(
                    receiver.Receiver.LastContact.NormalizedDose,
                    Is.EqualTo(0.6f * pressureSteps[i] * FixedStep).Within(0.000001f));
                Assert.That(
                    receiver.Receiver.LastContact.Pressure01,
                    Is.EqualTo(pressureSteps[i]).Within(0.000001f));
                Assert.That(receiver.Receiver.LastContact.ReceiverId, Is.EqualTo(7001UL));
            }

            rig.Pressure.SetTargetPressure(0f);
            scenario.Tick(1, false);
            Assert.That(rig.Pressure.CurrentPressure01, Is.Zero);
            Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(pressureSteps.Length));
            Assert.That(rig.Recoil.RecoilApplicationCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HitAggregation_ReceiverLimitAndLifecycle_AreFailSafe()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                maximumReceiversPerTick: 1);
            var rig = scenario.Nozzles[0];
            var near = scenario.CreateReceiver(
                "NearCompoundReceiver",
                9002UL,
                new[] { 2f, 2.6f },
                new[] { 21, 22 },
                false);
            var far = scenario.CreateReceiver(
                "FarReceiver",
                9001UL,
                new[] { 4f },
                new[] { 31 },
                false);

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);

            Assert.That(near.Receiver.ReceiveCount, Is.EqualTo(1), "A compound receiver gets one dose per tick.");
            Assert.That(far.Receiver.ReceiveCount, Is.Zero, "The nearest receiver wins a one-receiver limit.");
            Assert.That(near.Receiver.LastContact.ReceiverSubId, Is.EqualTo(21));
            Assert.That(rig.Caster.LastReceiverCount, Is.EqualTo(1));

            near.Receiver.enabled = false;
            scenario.Tick(1, false);
            Assert.That(far.Receiver.ReceiveCount, Is.EqualTo(1));
            Assert.That(near.Binding.IsRegistered, Is.True);

            near.Receiver.enabled = true;
            scenario.Tick(1, false);
            Assert.That(near.Receiver.ReceiveCount, Is.EqualTo(2));
            Assert.That(far.Receiver.ReceiveCount, Is.EqualTo(1));

            near.Root.SetActive(false);
            UnityEngine.Physics.SyncTransforms();
            scenario.Tick(1, false);
            Assert.That(far.Receiver.ReceiveCount, Is.EqualTo(2));

            Object.DestroyImmediate(far.Root);
            UnityEngine.Physics.SyncTransforms();
            var dispatchCount = rig.Caster.DispatchCount;
            scenario.Tick(1, false);
            Assert.That(rig.Caster.DispatchCount, Is.EqualTo(dispatchCount));
            Assert.That(scenario.Registry.ReceiverCount, Is.Zero);
            Assert.That(scenario.Registry.ColliderCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GameplayDose_IsInvariantWhenVfxIsAddedAndRemoved()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                dosePerSecond: 0.75f);
            var rig = scenario.Nozzles[0];
            var receiver = scenario.CreateReceiver(
                "VfxInvariantReceiver",
                7101UL,
                new[] { 2f },
                new[] { 1 },
                false);

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);
            var doseWithoutPresenter = receiver.Receiver.LastContact.NormalizedDose;

            var line = rig.Root.AddComponent<LineRenderer>();
            line.enabled = false;
            var presenter = rig.Root.AddComponent<FluidJetVfxPresenter>();
            presenter.Configure(rig.Caster, line);
            scenario.Tick(1, false);
            var doseWithPresenter = receiver.Receiver.LastContact.NormalizedDose;
            Assert.That(presenter.PresentationCount, Is.EqualTo(1));
            Assert.That(line.enabled, Is.True);

            rig.Pressure.SetTargetPressure(0f);
            scenario.Tick(1, false);
            Assert.That(line.enabled, Is.False);
            Assert.That(presenter.PresentationCount, Is.EqualTo(2));
            Assert.That(presenter.LastSample.Pressure01, Is.Zero);

            Object.DestroyImmediate(presenter);
            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);
            var doseAfterPresenterRemoval = receiver.Receiver.LastContact.NormalizedDose;

            Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(3));
            Assert.That(doseWithPresenter, Is.EqualTo(doseWithoutPresenter).Within(0.000001f));
            Assert.That(doseAfterPresenterRemoval, Is.EqualTo(doseWithoutPresenter).Within(0.000001f));
            Assert.That(rig.Caster.DispatchCount, Is.EqualTo(3));
            yield return null;
        }

        [UnityTest]
        public IEnumerator EqualDistanceUsesStableIdAndDispatchDisableCanRecover()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                maximumReceiversPerTick: 1);
            var rig = scenario.Nozzles[0];
            var highId = scenario.CreateReceiver(
                "EqualDistanceHighId",
                8102UL,
                new[] { 2f },
                new[] { 1 },
                false);
            var lowId = scenario.CreateReceiver(
                "EqualDistanceLowId",
                8101UL,
                new[] { 2f },
                new[] { 1 },
                false);
            lowId.Receiver.DisableOnReceive = true;

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);
            Assert.That(lowId.Receiver.ReceiveCount, Is.EqualTo(1));
            Assert.That(highId.Receiver.ReceiveCount, Is.Zero);
            Assert.That(lowId.Receiver.enabled, Is.False);
            Assert.That(lowId.Binding.IsRegistered, Is.True);

            scenario.Tick(1, false);
            Assert.That(highId.Receiver.ReceiveCount, Is.EqualTo(1));

            lowId.Receiver.enabled = true;
            scenario.Tick(1, false);
            Assert.That(lowId.Receiver.ReceiveCount, Is.EqualTo(2));
            Assert.That(highId.Receiver.ReceiveCount, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator OptionalPhysicalImpulseUsesForceQueueForDynamicReceiver()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                physicalHitImpulse: 4f);
            var rig = scenario.Nozzles[0];
            var receiver = scenario.CreateReceiver(
                "ImpulseReceiver",
                8201UL,
                new[] { 2f },
                new[] { 1 },
                true);

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, true);

            Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(1));
            Assert.That(receiver.Receiver.LastContact.PhysicalImpulse01, Is.EqualTo(1f));
            Assert.That(receiver.Body, Is.Not.Null);
            Assert.That(receiver.Body.linearVelocity.z, Is.GreaterThan(0f));
            Assert.That(scenario.ForceQueue.PendingCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OptionalChainDisableDuringNonAuthorityRestoresOnSafeReenable()
        {
            var world = new GameObject("PlayModeChainAuthorityWorld");
            var chainRoot = new GameObject("PlayModeChain");
            var profile = ScriptableObject.CreateInstance<HoseProfile>();
            PhysicsTickCoordinator coordinator = null;
            try
            {
                coordinator = world.AddComponent<PhysicsTickCoordinator>();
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
                    8301);
                Assert.That(controller.IsInitialized, Is.True);
                Assert.That(coordinator.SetSimulationAuthority(false), Is.True);

                controller.enabled = false;
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.True);
                }

                controller.Configure(
                    profile,
                    Array.Empty<Rigidbody>(),
                    Array.Empty<ConfigurableJoint>(),
                    Array.Empty<Collider>(),
                    coordinator,
                    null,
                    8302);
                Assert.That(controller.SegmentCount, Is.EqualTo(4));

                Assert.That(coordinator.SetSimulationAuthority(true), Is.True);
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.True);
                }

                controller.enabled = true;
                Assert.That(controller.IsInitialized, Is.True);
                for (var i = 0; i < bodies.Length; i++)
                {
                    Assert.That(bodies[i].isKinematic, Is.False);
                }
            }
            finally
            {
                if (coordinator != null && !coordinator.HasSimulationAuthority)
                {
                    coordinator.SetSimulationAuthority(true);
                }

                Object.DestroyImmediate(chainRoot);
                Object.DestroyImmediate(world);
                Object.DestroyImmediate(profile);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator NonAuthority_RejectsCommandsAndDoesNotRecoilCastOrMutatePressure()
        {
            using var scenario = HoseScenario.Create(maximumRecoilForce: 25f);
            var rig = scenario.Nozzles[0];
            var receiver = scenario.CreateReceiver(
                "AuthorityReceiver",
                7201UL,
                new[] { 2f },
                new[] { 1 },
                false);
            var line = rig.Root.AddComponent<LineRenderer>();
            line.enabled = false;
            var presenter = rig.Root.AddComponent<FluidJetVfxPresenter>();
            presenter.Configure(rig.Caster, line);

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);
            Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(1));
            Assert.That(line.enabled, Is.True);
            rig.Recoil.enabled = false;
            rig.Body.linearVelocity = new Vector3(1f, 0.5f, -0.25f);
            rig.Body.angularVelocity = new Vector3(0.25f, -0.5f, 1f);
            var pendingRequest = new PhysicsForceRequest(
                rig.Nozzle.PhysicsBodyId,
                7202,
                scenario.Coordinator.SimulationTick,
                ForceMode.Force,
                PhysicsForceCategory.Recoil,
                Vector3.back,
                rig.Body.worldCenterOfMass,
                1f,
                2);
            Assert.That(scenario.ForceQueue.TryQueueForce(in pendingRequest), Is.True);
            Assert.That(scenario.ForceQueue.PendingCount, Is.EqualTo(1));
            Assert.That(scenario.Coordinator.SetSimulationAuthority(false), Is.True);
            Assert.That(rig.Pressure.CurrentPressure01, Is.Zero);
            Assert.That(rig.Pressure.TargetPressure01, Is.Zero);
            Assert.That(line.enabled, Is.False);
            Assert.That(presenter.LastSample.Pressure01, Is.Zero);
            Assert.That(rig.Body.isKinematic, Is.True);
            Assert.That(rig.Body.linearVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(rig.Body.angularVelocity, Is.EqualTo(Vector3.zero));
            Assert.That(scenario.ForceQueue.PendingCount, Is.Zero);

            var pressureMutationCount = rig.Pressure.MutationCount;
            var recoilCount = rig.Recoil.RecoilApplicationCount;
            var castCount = rig.Caster.CastCount;
            var dispatchCount = rig.Caster.DispatchCount;
            var acceptedForceCount = scenario.ForceQueue.AcceptedRecoilRequestCount;
            var bodyPosition = rig.Body.position;
            var bodyRotation = rig.Body.rotation;

            Assert.That(rig.Pressure.TrySetTargetPressure(1f), Is.False);
            scenario.Tick(10, true);

            Assert.That(rig.Pressure.MutationCount, Is.EqualTo(pressureMutationCount));
            Assert.That(rig.Recoil.RecoilApplicationCount, Is.EqualTo(recoilCount));
            Assert.That(rig.Caster.CastCount, Is.EqualTo(castCount));
            Assert.That(rig.Caster.DispatchCount, Is.EqualTo(dispatchCount));
            Assert.That(scenario.ForceQueue.AcceptedRecoilRequestCount, Is.EqualTo(acceptedForceCount));
            Assert.That(receiver.Receiver.ReceiveCount, Is.EqualTo(1));
            Assert.That(Vector3.Distance(rig.Body.position, bodyPosition), Is.LessThan(0.000001f));
            Assert.That(Quaternion.Angle(rig.Body.rotation, bodyRotation), Is.LessThan(0.0001f));
            Assert.That(scenario.ForceQueue.PendingCount, Is.Zero);
            var replacementObject = new GameObject("RejectedNonAuthorityNozzleBody");
            replacementObject.transform.SetParent(scenario.Root.transform, false);
            var replacementBody = replacementObject.AddComponent<Rigidbody>();
            rig.Nozzle.Configure(
                rig.Nozzle.StableId,
                replacementBody,
                rig.Outlet,
                rig.Pressure,
                null,
                null,
                scenario.ForceQueue,
                scenario.Coordinator,
                rig.Nozzle.PhysicsBodyId,
                rig.Nozzle.RecoilSourceId,
                52994);
            Assert.That(rig.Nozzle.NozzleBody, Is.SameAs(rig.Body));
            Assert.That(scenario.Coordinator.SetSimulationAuthority(true), Is.True);
            Assert.That(rig.Body.isKinematic, Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CastBufferOverflow_FailsClosedWithoutDoseDispatch()
        {
            using var scenario = HoseScenario.Create(
                maximumRecoilForce: 0f,
                castBufferCapacity: 1,
                maximumReceiversPerTick: 1);
            var rig = scenario.Nozzles[0];
            var receiver = scenario.CreateReceiver(
                "OverflowReceiver",
                7301UL,
                new[] { 2f },
                new[] { 1 },
                false);

            rig.Pressure.SetTargetPressure(1f);
            scenario.Tick(1, false);

            Assert.That(rig.Caster.OverflowCount, Is.EqualTo(1));
            Assert.That(rig.Caster.DispatchCount, Is.Zero);
            Assert.That(rig.Caster.LastReceiverCount, Is.Zero);
            Assert.That(receiver.Receiver.ReceiveCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FourNozzles_TenMinuteActualPhysicsSoak_RemainsFiniteAndAllocatesZeroInSteadyTick()
        {
            using var scenario = HoseScenario.Create(
                nozzleCount: 4,
                maximumRecoilForce: 20f,
                castBufferCapacity: 16,
                maximumReceiversPerTick: 8);
            scenario.SetAllTargetPressure(1f);

            const int soakTickCount = 36000;
            var allFinite = true;
            for (var tick = 0; tick < soakTickCount; tick++)
            {
                scenario.Tick(1, true);
                if ((tick + 1) % 600 != 0)
                {
                    continue;
                }

                for (var nozzleIndex = 0; nozzleIndex < scenario.Nozzles.Count; nozzleIndex++)
                {
                    var rig = scenario.Nozzles[nozzleIndex];
                    allFinite &= IsFinite(rig.Body.position);
                    allFinite &= IsFinite(rig.Body.rotation);
                    allFinite &= IsFinite(rig.Body.linearVelocity);
                    allFinite &= IsFinite(rig.Body.angularVelocity);
                    allFinite &= rig.Recoil.Telemetry.HasFiniteState;
                }
            }

            Assert.That(allFinite, Is.True);
            Assert.That(scenario.ForceQueue.PendingCount, Is.Zero);
            Assert.That(scenario.ForceQueue.DuplicateRecoilRejectCount, Is.Zero);
            Assert.That(
                scenario.ForceQueue.AcceptedRecoilRequestCount,
                Is.EqualTo(soakTickCount * scenario.Nozzles.Count));
            for (var nozzleIndex = 0; nozzleIndex < scenario.Nozzles.Count; nozzleIndex++)
            {
                var rig = scenario.Nozzles[nozzleIndex];
                Assert.That(rig.Pressure.CurrentPressure01, Is.EqualTo(1f).Within(0.000001f));
                Assert.That(rig.Recoil.RecoilApplicationCount, Is.EqualTo(soakTickCount));
                Assert.That(rig.Caster.OverflowCount, Is.Zero);
                Assert.That(rig.Caster.DispatchCount, Is.Zero);
            }

            GC.Collect();
            var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var tick = 0; tick < 2000; tick++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            var allocationAfter = GC.GetAllocatedBytesForCurrentThread();
            var allocatedBytes = allocationAfter - allocationBefore;
            Assert.That(allocatedBytes, Is.Zero, "Steady authoritative hose ticks must allocate 0 B.");
            Assert.That(scenario.ForceQueue.PendingCount, Is.Zero);
            Assert.That(scenario.ForceQueue.DuplicateRecoilRejectCount, Is.Zero);
            Debug.Log(
                $"[HARNESS_STEP3] seed={TestSeed} nozzles=4 actualPhysicsSoakTicks={soakTickCount} " +
                $"fixedTickManagedAllocationBytes={allocatedBytes} duplicateRecoil=0 nonFinite=0");
            yield return null;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z) && IsFinite(value.w);
        }

        private static float Percentile95(float[] samples)
        {
            Array.Sort(samples);
            var index = Mathf.Clamp(
                Mathf.CeilToInt(samples.Length * 0.95f) - 1,
                0,
                samples.Length - 1);
            return samples[index];
        }

        private sealed class HoseScenario : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;
            private readonly HoseProfile profile;
            private GripProfile gripProfile;
            private GripHarness gripHarness;

            private HoseScenario(
                SimulationMode previousMode,
                GameObject root,
                HoseProfile hoseProfile)
            {
                previousSimulationMode = previousMode;
                Root = root;
                profile = hoseProfile;
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public PhysicsForceQueue ForceQueue { get; private set; }
            public FluidReceiverRegistry Registry { get; private set; }
            public List<NozzleRig> Nozzles { get; } = new List<NozzleRig>(4);

            public static HoseScenario Create(
                int nozzleCount = 1,
                float maximumRecoilForce = 40f,
                float dosePerSecond = 0.5f,
                float physicalHitImpulse = 0f,
                int castBufferCapacity = 64,
                int maximumReceiversPerTick = 16,
                Vector3? outletOffset = null)
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var root = new GameObject("HosePlayModeScenario");
                root.SetActive(false);
                var profile = ScriptableObject.CreateInstance<HoseProfile>();
                profile.ConfigureForTests(
                    pressureRiseRate: 100f,
                    pressureFallRate: 100f,
                    inputTimeoutSeconds: 1000f,
                    maximumRecoilForce: maximumRecoilForce,
                    castRange: 6f,
                    castRadius: 0.04f,
                    castSubstepCount: 1,
                    castBufferCapacity: castBufferCapacity,
                    dosePerSecond: dosePerSecond,
                    physicalHitImpulse: physicalHitImpulse,
                    maximumReceiversPerTick: maximumReceiversPerTick,
                    wobbleAmplitudeDegrees: 0f,
                    wobbleFrequencyHz: 0f,
                    wobbleSeed: TestSeed);
                var scenario = new HoseScenario(previousMode, root, profile);
                try
                {
                    scenario.Build(Mathf.Clamp(nozzleCount, 1, 4), outletOffset ?? Vector3.zero);
                    root.SetActive(true);
                    UnityEngine.Physics.SyncTransforms();
                    for (var i = 0; i < scenario.Nozzles.Count; i++)
                    {
                        Assert.That(scenario.Nozzles[i].Nozzle.IsValidDynamic, Is.True);
                    }

                    return scenario;
                }
                catch
                {
                    scenario.Dispose();
                    throw;
                }
            }

            public ReceiverHandle CreateReceiver(
                string name,
                ulong stableId,
                float[] colliderDistances,
                int[] colliderSubIds,
                bool dynamic)
            {
                var receiverRoot = new GameObject(name);
                receiverRoot.transform.SetParent(Root.transform, false);
                Rigidbody receiverBody = null;
                var physicsBodyId = 0;
                if (dynamic)
                {
                    receiverBody = receiverRoot.AddComponent<Rigidbody>();
                    receiverBody.mass = 5f;
                    receiverBody.useGravity = false;
                    receiverBody.linearDamping = 1f;
                    receiverBody.angularDamping = 1f;
                    physicsBodyId = 60000 + Registry.ReceiverCount + 1;
                    Assert.That(
                        ForceQueue.RegisterBody(physicsBodyId, receiverBody),
                        Is.True);
                }

                var receiver = receiverRoot.AddComponent<DummyFluidReceiver>();
                receiver.Configure(stableId, physicsBodyId, ForceQueue);
                var colliders = new Collider[colliderDistances.Length];
                for (var i = 0; i < colliderDistances.Length; i++)
                {
                    var colliderObject = new GameObject($"Collider_{i + 1}");
                    colliderObject.transform.SetParent(receiverRoot.transform, false);
                    colliderObject.transform.localPosition = Vector3.forward * colliderDistances[i];
                    var collider = colliderObject.AddComponent<BoxCollider>();
                    collider.size = Vector3.one * 0.4f;
                    colliders[i] = collider;
                }

                var binding = receiverRoot.AddComponent<FluidReceiverBinding>();
                binding.Configure(receiver, colliders, colliderSubIds, Registry);
                UnityEngine.Physics.SyncTransforms();
                Assert.That(binding.IsRegistered, Is.True);
                return new ReceiverHandle(receiverRoot, receiverBody, receiver, binding);
            }

            public GripHarness EnableGripIntegration()
            {
                Assert.That(Nozzles.Count, Is.EqualTo(1));
                Assert.That(Root.activeSelf, Is.True);
                Root.SetActive(false);
                var rig = Nozzles[0];
                rig.Root.transform.localPosition = Vector3.up;
                rig.Root.transform.localRotation = Quaternion.identity;
                rig.Body.linearVelocity = Vector3.zero;
                rig.Body.angularVelocity = Vector3.zero;

                gripProfile = ScriptableObject.CreateInstance<GripProfile>();
                gripProfile.ConfigureForTests(
                    scanRadius: 0.2f,
                    maximumGripDistance: 0.45f,
                    primaryMaximumForce: 1200f,
                    primaryMaximumTorque: 120f,
                    secondaryLinearLimit: 0.03f,
                    secondarySpring: 3500f,
                    secondaryDamper: 180f,
                    secondaryMaximumForce: 600f,
                    loadFilterFrequencyHz: 1000f,
                    safeLoad: 0.95f,
                    hardOverload: 1f,
                    overloadConsecutiveTicks: 60,
                    staminaCapacity: 1000f,
                    staminaDrainRate: 0f,
                    staminaRecoveryRate: 0f,
                    cooldownSeconds: 0.05f);
                var targetRegistry = Root.AddComponent<GripTargetRegistry>();
                var ignoreRegistry = Root.AddComponent<CollisionIgnoreRegistry>();
                var dualCoordinator = Root.AddComponent<DualGripCoordinator>();
                dualCoordinator.Configure(Coordinator, null, 52990);

                var targetCollider = rig.Root.GetComponent<BoxCollider>();
                var policy = new GripPolicy(
                    true,
                    true,
                    false,
                    false,
                    false,
                    true,
                    100f,
                    10,
                    1f,
                    1f);
                var grippable = rig.Root.AddComponent<GrippableBody>();
                grippable.Configure(
                    rig.Nozzle.StableId,
                    rig.Body,
                    new Collider[] { targetCollider },
                    in policy,
                    targetConstraintGroupId: rig.Nozzle.StableId,
                    targetRegistry: targetRegistry);
                rig.Nozzle.Configure(
                    rig.Nozzle.StableId,
                    rig.Body,
                    rig.Outlet,
                    rig.Pressure,
                    grippable,
                    null,
                    ForceQueue,
                    Coordinator,
                    rig.Nozzle.PhysicsBodyId,
                    rig.Nozzle.RecoilSourceId,
                    52994);
                var grippableAdapter = rig.Root.AddComponent<HoseNozzleGrippableAdapter>();
                grippableAdapter.Configure(rig.Nozzle, grippable);
                Assert.That(grippableAdapter.ValidateConfiguration(out var errorCode), Is.True, errorCode);

                var left = CreateGripHand(
                    "LeftGripHand",
                    HandSide.Left,
                    new Vector3(-0.18f, 1f, 0f),
                    0.04f,
                    54001,
                    targetRegistry,
                    ignoreRegistry,
                    dualCoordinator);
                var right = CreateGripHand(
                    "RightGripHand",
                    HandSide.Right,
                    new Vector3(0.18f, 1f, 0f),
                    -0.04f,
                    54002,
                    targetRegistry,
                    ignoreRegistry,
                    dualCoordinator);
                Root.SetActive(true);
                UnityEngine.Physics.SyncTransforms();
                Assert.That(targetRegistry.TargetCount, Is.EqualTo(1));
                Assert.That(targetRegistry.ColliderCount, Is.EqualTo(1));
                var debugQuery = new GripQuery(
                    HandSide.Left,
                    left.Adapter.HandBody,
                    left.Adapter.HandAnchor.position,
                    left.Adapter.HandAnchor.forward,
                    gripProfile.MaximumGripDistance,
                    gripProfile.ScanLayerMask.value,
                    Coordinator.SimulationTick);
                Assert.That(
                    grippable.TryGetGripCandidate(in debugQuery, out _),
                    Is.True,
                    $"anchor={left.Adapter.HandAnchor.position} body={rig.Body.position} " +
                    $"bounds={targetCollider.bounds.center}/{targetCollider.bounds.extents} " +
                    $"mass={rig.Body.mass} kinematic={rig.Body.isKinematic} " +
                    $"active={grippable.isActiveAndEnabled} stable={grippable.StableId} " +
                    $"allowLeft={grippable.Policy.AllowLeftHand} maxMass={grippable.Policy.MaxMass}");
                gripHarness = new GripHarness(
                    left,
                    right,
                    ignoreRegistry,
                    targetRegistry,
                    dualCoordinator,
                    Coordinator);
                return gripHarness;
            }

            public void SetAllTargetPressure(float pressure01)
            {
                for (var i = 0; i < Nozzles.Count; i++)
                {
                    Nozzles[i].Pressure.SetTargetPressure(pressure01);
                }
            }

            public void Tick(int count, bool simulate)
            {
                for (var i = 0; i < count; i++)
                {
                    Coordinator.RunSingleTick(FixedStep);
                    if (simulate)
                    {
                        UnityEngine.Physics.Simulate(FixedStep);
                    }
                }
            }

            public void Dispose()
            {
                if (Root == null)
                {
                    return;
                }

                if (Coordinator != null && !Coordinator.HasSimulationAuthority)
                {
                    Coordinator.SetSimulationAuthority(true);
                }

                if (Coordinator != null && gripHarness != null &&
                    (gripHarness.Left.Controller.IsLatched ||
                     gripHarness.Right.Controller.IsLatched))
                {
                    gripHarness.Left.Controller.ForceRelease(GripReleaseReason.Disabled);
                    gripHarness.Right.Controller.ForceRelease(GripReleaseReason.Disabled);
                    Coordinator.RunSingleTick(FixedStep);
                }

                Object.DestroyImmediate(Root);
                if (gripProfile != null)
                {
                    Object.DestroyImmediate(gripProfile);
                }

                Object.DestroyImmediate(profile);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }

            private void Build(int nozzleCount, Vector3 outletOffset)
            {
                Coordinator = Root.AddComponent<PhysicsTickCoordinator>();
                Coordinator.SetSimulationAuthority(true);
                ForceQueue = Root.AddComponent<PhysicsForceQueue>();
                ForceQueue.Initialize(Coordinator, 128);
                Registry = Root.AddComponent<FluidReceiverRegistry>();

                for (var nozzleIndex = 0; nozzleIndex < nozzleCount; nozzleIndex++)
                {
                    Nozzles.Add(CreateNozzle(nozzleIndex, outletOffset));
                }
            }

            private NozzleRig CreateNozzle(int nozzleIndex, Vector3 outletOffset)
            {
                var nozzleRoot = new GameObject($"Nozzle_{nozzleIndex + 1}");
                nozzleRoot.transform.SetParent(Root.transform, false);
                nozzleRoot.transform.localPosition = Vector3.right * (nozzleIndex * 1.5f);
                var collider = nozzleRoot.AddComponent<BoxCollider>();
                collider.size = new Vector3(0.2f, 0.2f, 0.8f);
                var body = nozzleRoot.AddComponent<Rigidbody>();
                body.mass = 2f;
                body.useGravity = false;
                body.linearDamping = 0f;
                body.angularDamping = 0f;
                body.maxLinearVelocity = 10f;
                body.maxAngularVelocity = 50f;
                body.solverIterations = 16;
                body.solverVelocityIterations = 8;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

                var outlet = new GameObject("Outlet").transform;
                outlet.SetParent(nozzleRoot.transform, false);
                outlet.localPosition = outletOffset;
                outlet.localRotation = Quaternion.identity;

                var pressure = nozzleRoot.AddComponent<HosePressureController>();
                var nozzle = nozzleRoot.AddComponent<HoseNozzle>();
                var recoil = nozzleRoot.AddComponent<HoseNozzleRecoil>();
                var caster = nozzleRoot.AddComponent<FluidJetGameplayCaster>();
                var registrationBase = 53000 + nozzleIndex * 10;
                pressure.Configure(
                    profile,
                    Coordinator,
                    null,
                    HoseConnectionState.Connected,
                    registrationBase + 1);
                nozzle.Configure(
                    (ulong)(5001 + nozzleIndex),
                    body,
                    outlet,
                    pressure,
                    null,
                    null,
                    ForceQueue,
                    Coordinator,
                    5101 + nozzleIndex,
                    5201 + nozzleIndex,
                    registrationBase + 4);
                recoil.Configure(
                    nozzle,
                    profile,
                    Coordinator,
                    null,
                    registrationBase + 2);
                caster.Configure(
                    nozzle,
                    profile,
                    Registry,
                    Coordinator,
                    null,
                    FluidType.Water,
                    registrationBase + 3);
                return new NozzleRig(nozzleRoot, body, outlet, pressure, nozzle, recoil, caster);
            }

            private GripHandRig CreateGripHand(
                string name,
                HandSide side,
                Vector3 position,
                float anchorOffsetX,
                int registrationId,
                GripTargetRegistry targetRegistry,
                CollisionIgnoreRegistry ignoreRegistry,
                DualGripCoordinator dualCoordinator)
            {
                var handObject = new GameObject(name);
                handObject.transform.SetParent(Root.transform, false);
                handObject.transform.localPosition = position;
                var body = handObject.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.useGravity = false;
                body.linearDamping = 1f;
                body.angularDamping = 2f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var collider = handObject.AddComponent<SphereCollider>();
                collider.radius = 0.08f;
                var joint = handObject.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                var jointAuthoring = handObject.AddComponent<GripJointAuthoring>();
                jointAuthoring.Configure(joint);

                var anchor = new GameObject("GripAnchor").transform;
                anchor.SetParent(handObject.transform, false);
                anchor.localPosition = new Vector3(anchorOffsetX, 0f, 0f);
                var adapter = handObject.AddComponent<GripConstraintAdapter>();
                adapter.Configure(body, joint, anchor, Coordinator);
                var scanner = handObject.AddComponent<GripTargetScanner>();
                scanner.Configure(targetRegistry, gripProfile);
                var validator = handObject.AddComponent<GripAuthorityValidator>();
                validator.Configure(
                    targetRegistry,
                    gripProfile,
                    Coordinator,
                    new Rigidbody[] { body });
                var controller = handObject.AddComponent<HandGripController>();
                controller.Configure(
                    side,
                    body,
                    anchor,
                    new Collider[] { collider },
                    gripProfile,
                    scanner,
                    validator,
                    adapter,
                    targetRegistry,
                    ignoreRegistry,
                    dualCoordinator,
                    Coordinator,
                    null,
                    registrationId);
                return new GripHandRig(controller, adapter, scanner);
            }
        }

        private sealed class NozzleRig
        {
            public NozzleRig(
                GameObject root,
                Rigidbody body,
                Transform outlet,
                HosePressureController pressure,
                HoseNozzle nozzle,
                HoseNozzleRecoil recoil,
                FluidJetGameplayCaster caster)
            {
                Root = root;
                Body = body;
                Outlet = outlet;
                Pressure = pressure;
                Nozzle = nozzle;
                Recoil = recoil;
                Caster = caster;
            }

            public GameObject Root { get; }
            public Rigidbody Body { get; }
            public Transform Outlet { get; }
            public HosePressureController Pressure { get; }
            public HoseNozzle Nozzle { get; }
            public HoseNozzleRecoil Recoil { get; }
            public FluidJetGameplayCaster Caster { get; }
        }

        private sealed class ReceiverHandle
        {
            public ReceiverHandle(
                GameObject root,
                Rigidbody body,
                DummyFluidReceiver receiver,
                FluidReceiverBinding binding)
            {
                Root = root;
                Body = body;
                Receiver = receiver;
                Binding = binding;
            }

            public GameObject Root { get; }
            public Rigidbody Body { get; }
            public DummyFluidReceiver Receiver { get; }
            public FluidReceiverBinding Binding { get; }
        }

        private sealed class GripHarness
        {
            public GripHarness(
                GripHandRig left,
                GripHandRig right,
                CollisionIgnoreRegistry ignoreRegistry,
                GripTargetRegistry targetRegistry,
                DualGripCoordinator dualCoordinator,
                PhysicsTickCoordinator coordinator)
            {
                Left = left;
                Right = right;
                IgnoreRegistry = ignoreRegistry;
                TargetRegistry = targetRegistry;
                DualCoordinator = dualCoordinator;
                Coordinator = coordinator;
            }

            public GripHandRig Left { get; }
            public GripHandRig Right { get; }
            public CollisionIgnoreRegistry IgnoreRegistry { get; }
            public GripTargetRegistry TargetRegistry { get; }
            public DualGripCoordinator DualCoordinator { get; }
            public PhysicsTickCoordinator Coordinator { get; }

            public string DescribeLatchFailure(GripHandRig hand)
            {
                return $"reason={hand.Controller.LastReleaseReason} " +
                       $"scans={hand.Controller.ScanAttemptCount} " +
                       $"candidates={hand.Scanner.LastCandidateCount} " +
                       $"targets={TargetRegistry.TargetCount} " +
                       $"colliders={TargetRegistry.ColliderCount} " +
                       $"dualRegistered={DualCoordinator.IsControllerRegistered(hand.Controller)} " +
                       $"registrations={Coordinator.RegistrationCount}";
            }
        }

        private sealed class GripHandRig
        {
            public GripHandRig(
                HandGripController controller,
                GripConstraintAdapter adapter,
                GripTargetScanner scanner)
            {
                Controller = controller;
                Adapter = adapter;
                Scanner = scanner;
            }

            public HandGripController Controller { get; }
            public GripConstraintAdapter Adapter { get; }
            public GripTargetScanner Scanner { get; }
        }
    }

    public sealed class DummyFluidReceiver : MonoBehaviour,
        IFluidReceiver,
        IFluidForceReceiver
    {
        private IExternalForceReceiver forceReceiver;

        public ulong StableId { get; private set; }
        public int PhysicsBodyId { get; private set; }
        public int ReceiveCount { get; private set; }
        public float TotalDose { get; private set; }
        public FluidContact LastContact { get; private set; }
        public bool DisableOnReceive { get; set; }

        public void Configure(
            ulong stableId,
            int physicsBodyId = 0,
            IExternalForceReceiver externalForceReceiver = null)
        {
            StableId = stableId;
            PhysicsBodyId = physicsBodyId;
            forceReceiver = externalForceReceiver;
        }

        public bool TryQueueForce(in PhysicsForceRequest request)
        {
            return PhysicsBodyId != 0 &&
                   request.BodyId == PhysicsBodyId &&
                   forceReceiver != null &&
                   forceReceiver.TryQueueForce(in request);
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            LastContact = contact;
            ReceiveCount++;
            TotalDose += contact.NormalizedDose;
            if (DisableOnReceive)
            {
                DisableOnReceive = false;
                enabled = false;
            }
        }
    }
}
