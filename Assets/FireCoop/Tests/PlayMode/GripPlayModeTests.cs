using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FireCoop.Core.Interaction;
using FireCoop.Interaction;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.PlayMode
{
    public sealed class GripPlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int TestSeed = 20260720;

        [UnityTest]
        public IEnumerator IndependentLeftIntent_DeduplicatesAndReleasesWithinOneTick()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            var debugQuery = new GripQuery(
                HandSide.Left,
                scenario.LeftAdapter.HandBody,
                scenario.LeftAdapter.HandAnchor.position,
                scenario.LeftAdapter.HandAnchor.forward,
                0.45f,
                ~0,
                0U);
            Assert.That(
                scenario.PrimaryTarget.GetComponent<GrippableBody>()
                    .TryGetGripCandidate(in debugQuery, out _),
                Is.True,
                $"registryColliders={scenario.Registry.ColliderCount}");
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);

            Assert.That(
                scenario.Left.State,
                Is.EqualTo(GripState.LatchedPrimary),
                $"reason={scenario.Left.LastReleaseReason} scans={scenario.Left.ScanAttemptCount} " +
                $"candidates={scenario.LeftScanner.LastCandidateCount} " +
                $"targets={scenario.Registry.TargetCount} registrations={scenario.Coordinator.RegistrationCount}");
            Assert.That(scenario.Right.State, Is.EqualTo(GripState.Idle));
            Assert.That(scenario.Left.LatchCount, Is.EqualTo(1));
            Assert.That(scenario.Left.ScanAttemptCount, Is.EqualTo(1));

            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(10);
            Assert.That(scenario.Left.LatchCount, Is.EqualTo(1));
            Assert.That(scenario.Left.ScanAttemptCount, Is.EqualTo(1));

            scenario.Left.SetIntent(new GripIntent(true, false, false, 2U));
            scenario.Tick(5);
            Assert.That(scenario.Left.ScanAttemptCount, Is.EqualTo(1));

            scenario.Left.SetIntent(new GripIntent(false, false, true, 3U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SameTargetMasses_UseOnePrimaryAndPromoteSecondaryOnNextTick()
        {
            var masses = new[] { 5f, 20f, 50f };
            for (var massIndex = 0; massIndex < masses.Length; massIndex++)
            {
                using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, masses[massIndex]);
                scenario.PressBoth(1U);
                scenario.Tick(1);

                Assert.That(scenario.Left.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(scenario.Right.State, Is.EqualTo(GripState.LatchedSecondary));
                Assert.That(
                    scenario.Dual.CountHardPrimary(scenario.Left.ActiveConstraintGroupId),
                    Is.EqualTo(1));
                Assert.That(
                    scenario.RightJoint.xMotion,
                    Is.EqualTo(ConfigurableJointMotion.Limited));
                Assert.That(
                    scenario.RightJoint.angularXMotion,
                    Is.EqualTo(ConfigurableJointMotion.Free));

                var errors = new float[300];
                var hardPrimaryMax = scenario.Dual.CountHardPrimary(
                    scenario.Left.ActiveConstraintGroupId);
                var severeConsecutiveMax = 0;
                for (var tick = 0; tick < errors.Length; tick++)
                {
                    scenario.TickWithLoad(1, 3f);
                    errors[tick] = Mathf.Max(
                        scenario.LeftAdapter.AnchorError,
                        scenario.RightAdapter.AnchorError);
                    hardPrimaryMax = Mathf.Max(
                        hardPrimaryMax,
                        scenario.Dual.CountHardPrimary(scenario.Left.ActiveConstraintGroupId));
                    severeConsecutiveMax = Mathf.Max(
                        severeConsecutiveMax,
                        Mathf.Max(
                            scenario.Left.Telemetry.SevereErrorConsecutiveTicks,
                            scenario.Right.Telemetry.SevereErrorConsecutiveTicks));
                }

                var p95 = Percentile95(errors);
                Assert.That(p95, Is.LessThan(0.05f), $"mass={masses[massIndex]}kg");
                Assert.That(hardPrimaryMax, Is.LessThanOrEqualTo(1));
                Assert.That(severeConsecutiveMax, Is.LessThanOrEqualTo(3));

                scenario.Left.SetIntent(new GripIntent(false, false, true, 2U));
                scenario.Tick(1);
                Assert.That(scenario.Right.State, Is.EqualTo(GripState.LatchedSecondary));
                Assert.That(scenario.Dual.HasPendingPromotion, Is.True);
                var roleMutationCount = scenario.RightAdapter.RoleMutationCount;
                scenario.Tick(1);
                Assert.That(scenario.Right.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(
                    scenario.RightAdapter.RoleMutationCount,
                    Is.EqualTo(roleMutationCount + 1));
                Assert.That(
                    scenario.Dual.CountHardPrimary(scenario.Right.ActiveConstraintGroupId),
                    Is.EqualTo(1));

                if (Mathf.Approximately(masses[massIndex], 20f))
                {
                    Debug.Log(
                        $"[HARNESS_STEP2] seed={TestSeed} mass=20kg " +
                        $"dualGripAnchorP95={p95:F6} hardPrimaryMax={hardPrimaryMax} " +
                        $"severeConsecutiveMax={severeConsecutiveMax}");
                }
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator StaticIndependentAndConnectedTargets_ApplyClosedLoopPolicy()
        {
            using (var staticScenario = GripScenario.Create(TargetLayout.TwoStatic, 0f))
            {
                staticScenario.PressBoth(1U);
                staticScenario.Tick(1);
                Assert.That(staticScenario.Left.ActiveTargetId, Is.Not.EqualTo(staticScenario.Right.ActiveTargetId));
                Assert.That(staticScenario.Left.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(staticScenario.Right.State, Is.EqualTo(GripState.LatchedSecondary));
                Assert.That(
                    staticScenario.Left.ActiveConstraintGroupId,
                    Is.EqualTo(DualGripCoordinator.StaticWorldConstraintGroupId));
                Assert.That(
                    staticScenario.Right.ActiveConstraintGroupId,
                    Is.EqualTo(DualGripCoordinator.StaticWorldConstraintGroupId));
            }

            using (var independentScenario = GripScenario.Create(TargetLayout.TwoDynamic, 20f))
            {
                independentScenario.PressBoth(1U);
                independentScenario.Tick(1);
                Assert.That(independentScenario.Left.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(independentScenario.Right.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(
                    independentScenario.Left.ActiveConstraintGroupId,
                    Is.Not.EqualTo(independentScenario.Right.ActiveConstraintGroupId));
            }

            using (var connectedScenario = GripScenario.Create(TargetLayout.TwoConnectedDynamic, 20f))
            {
                connectedScenario.PressBoth(1U);
                connectedScenario.Tick(1);
                Assert.That(connectedScenario.Left.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(connectedScenario.Right.State, Is.EqualTo(GripState.LatchedSecondary));
                Assert.That(
                    connectedScenario.Right.ActiveConstraintGroupId,
                    Is.EqualTo(connectedScenario.Left.ActiveConstraintGroupId));

                connectedScenario.Left.SetIntent(new GripIntent(false, false, true, 2U));
                connectedScenario.Tick(1);
                Assert.That(connectedScenario.Dual.HasPendingPromotion, Is.True);
                connectedScenario.Tick(1);
                Assert.That(
                    connectedScenario.Right.State,
                    Is.EqualTo(GripState.LatchedPrimary));
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator TargetDisable_ReleasesWithoutDanglingJointOrIgnoreLeak()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.PressBoth(1U);
            scenario.Tick(1);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.EqualTo(2));

            scenario.PrimaryTarget.SetActive(false);
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Right.IsLatched, Is.False);
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.RightJoint.connectedBody, Is.Null);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.TotalReferenceCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HeldColliderDisable_ReleasesWithoutDanglingRegistryState()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);

            scenario.PrimaryTarget.GetComponent<BoxCollider>().enabled = false;
            scenario.Tick(1);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Left.LastReleaseReason, Is.EqualTo(GripReleaseReason.TargetInvalid));
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GripEventSubscriberFailure_DoesNotInterruptStateTransaction()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            var eventCount = 0;
            var target = scenario.PrimaryTarget.GetComponent<GrippableBody>();
            target.GripEventReceived += _ => throw new InvalidOperationException("subscriber failure");
            target.GripEventReceived += _ => eventCount++;

            LogAssert.Expect(LogType.Exception, new Regex("subscriber failure"));
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(eventCount, Is.EqualTo(1));

            LogAssert.Expect(LogType.Exception, new Regex("subscriber failure"));
            scenario.Left.SetIntent(new GripIntent(false, false, true, 2U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(eventCount, Is.EqualTo(2));
            yield return null;
        }

        [UnityTest]
        public IEnumerator MissingDualRegistration_FailsClosedWithoutCreatingPrimary()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Dual.Unregister(scenario.Left);
            LogAssert.Expect(
                LogType.Error,
                new Regex("GRIP_DUAL_COORDINATOR_REQUIRED"));

            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Left.State, Is.EqualTo(GripState.Idle));
            Assert.That(scenario.Left.LastReleaseReason, Is.EqualTo(GripReleaseReason.PolicyRejected));
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.Dual.CountHardPrimary(2001UL), Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RegistryReplacement_RebindsActiveTarget()
        {
            var firstRegistryObject = new GameObject("FirstGripRegistry");
            var secondRegistryObject = new GameObject("SecondGripRegistry");
            secondRegistryObject.SetActive(false);
            var targetObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var firstRegistry = firstRegistryObject.AddComponent<GripTargetRegistry>();
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = targetObject.GetComponent<BoxCollider>();
                var policy = GripPolicy.Default;
                var grippable = targetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    803UL,
                    targetBody,
                    new Collider[] { targetCollider },
                    in policy,
                    targetConstraintGroupId: 803UL,
                    targetRegistry: firstRegistry);
                yield return null;
                Assert.That(firstRegistry.TargetCount, Is.EqualTo(1));

                firstRegistryObject.SetActive(false);
                var secondRegistry = secondRegistryObject.AddComponent<GripTargetRegistry>();
                secondRegistryObject.SetActive(true);
                yield return null;

                Assert.That(GripTargetRegistry.Instance, Is.EqualTo(secondRegistry));
                Assert.That(secondRegistry.TargetCount, Is.EqualTo(1));
                Assert.That(secondRegistry.TryResolve(803UL, out var rebound), Is.True);
                Assert.That(rebound, Is.EqualTo(grippable));
            }
            finally
            {
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(secondRegistryObject);
                Object.DestroyImmediate(firstRegistryObject);
            }
        }

        [UnityTest]
        public IEnumerator DualCoordinatorDisable_CleansAndRebindsControllersOnEnable()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);

            scenario.Dual.enabled = false;
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);

            scenario.Dual.enabled = true;
            scenario.Left.SetIntent(new GripIntent(false, false, true, 2U));
            scenario.Tick(4);
            Assert.That(scenario.Left.State, Is.EqualTo(GripState.Idle));
            scenario.Left.SetIntent(new GripIntent(true, true, false, 3U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AuthorityHandoff_CleansBeforeFalseAndFalseTicksMutateNothing()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);

            Assert.That(scenario.Coordinator.SetSimulationAuthority(false), Is.True);
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Left.LastReleaseReason, Is.EqualTo(GripReleaseReason.AuthorityLost));
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);

            var mutationCount = scenario.LeftAdapter.MutationCount;
            scenario.Left.SetIntent(new GripIntent(true, true, false, 2U));
            for (var tick = 0; tick < 10; tick++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            Assert.That(scenario.LeftAdapter.MutationCount, Is.EqualTo(mutationCount));
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AuthorityHandoff_QuiescesIdleHandUntilAuthorityReturns()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);

            scenario.Right.SetIntent(new GripIntent(true, true, false, 1U));
            var unrelatedTickable = new CountingTickableProbe();
            Assert.That(
                scenario.Coordinator.Register(unrelatedTickable, 2999),
                Is.True);
            var rightMutationCount = scenario.RightAdapter.MutationCount;
            Assert.That(scenario.Coordinator.SetSimulationAuthority(false), Is.True);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Left.LastReleaseReason, Is.EqualTo(GripReleaseReason.AuthorityLost));
            Assert.That(scenario.Right.IsLatched, Is.False);
            Assert.That(scenario.Right.LatchCount, Is.Zero);
            Assert.That(scenario.RightAdapter.MutationCount, Is.EqualTo(rightMutationCount));
            Assert.That(unrelatedTickable.TickCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);

            Assert.That(scenario.Coordinator.SetSimulationAuthority(true), Is.True);
            scenario.Tick(1);
            Assert.That(scenario.Right.IsLatched, Is.True);
            Assert.That(scenario.Right.LatchCount, Is.EqualTo(1));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DedicatedJointMarkerRemoval_StillReleasesCapturedOwnedJoint()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);

            var replacementJoint = scenario.Left.gameObject.AddComponent<ConfigurableJoint>();
            scenario.LeftAdapter.Configure(
                scenario.LeftAdapter.HandBody,
                replacementJoint,
                scenario.LeftAdapter.HandAnchor,
                scenario.Coordinator);
            Assert.That(scenario.LeftAdapter.Joint, Is.EqualTo(scenario.LeftJoint));
            Object.DestroyImmediate(replacementJoint);
            Object.DestroyImmediate(
                scenario.LeftAdapter.GetComponent<GripJointAuthoring>());
            Assert.That(scenario.LeftAdapter.HasDedicatedJointConfiguration, Is.False);
            scenario.Left.SetIntent(new GripIntent(false, false, true, 2U));
            scenario.Tick(1);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.LeftJoint.xMotion, Is.EqualTo(ConfigurableJointMotion.Free));
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator IndividualHandDestroy_CleansExclusiveLeaseAndIgnoreSynchronously()
        {
            using var scenario = GripScenario.Create(TargetLayout.ExclusiveDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(scenario.Registry.ExclusiveLeaseCount, Is.EqualTo(1));
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.EqualTo(1));

            Object.DestroyImmediate(scenario.Left.gameObject);

            Assert.That(scenario.Registry.ExclusiveLeaseCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.TotalReferenceCount, Is.Zero);
            scenario.Right.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Right.IsLatched, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NonLatchedResidualConstraint_HandoffAndDisableRecoverOwnedJoint()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            var query = new GripQuery(
                HandSide.Left,
                scenario.LeftAdapter.HandBody,
                scenario.LeftAdapter.HandAnchor.position,
                scenario.LeftAdapter.HandAnchor.forward,
                0.45f,
                ~0,
                scenario.Coordinator.SimulationTick);
            Assert.That(
                scenario.PrimaryTarget.GetComponent<GrippableBody>()
                    .TryGetGripCandidate(in query, out var candidate),
                Is.True);
            var context = new FireCoop.Core.Physics.PhysicsTickContext(
                scenario.Coordinator.SimulationTick,
                FixedStep,
                true);
            Assert.That(
                scenario.LeftAdapter.TryLatch(
                    in candidate,
                    GripState.LatchedPrimary,
                    scenario.Profile,
                    in context),
                Is.True);
            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Left.IsAuthorityStateClean, Is.False);

            Assert.That(scenario.Coordinator.SetSimulationAuthority(false), Is.True);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.Left.IsAuthorityStateClean, Is.True);

            Assert.That(scenario.Coordinator.SetSimulationAuthority(true), Is.True);
            scenario.Tick(1);
            context = new FireCoop.Core.Physics.PhysicsTickContext(
                scenario.Coordinator.SimulationTick,
                FixedStep,
                true);
            Assert.That(
                scenario.LeftAdapter.TryLatch(
                    in candidate,
                    GripState.LatchedPrimary,
                    scenario.Profile,
                    in context),
                Is.True);
            Assert.That(scenario.Left.IsAuthorityStateClean, Is.False);

            scenario.Left.enabled = false;

            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.Left.IsAuthorityStateClean, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CharacterRootDisable_CleansBothHandsAndCollisionIgnoreSynchronously()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.PressBoth(1U);
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(scenario.Right.IsLatched, Is.True);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.EqualTo(2));

            scenario.Root.SetActive(false);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.Right.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.RightAdapter.IsReleased, Is.True);
            Assert.That(scenario.LeftJoint.connectedBody, Is.Null);
            Assert.That(scenario.RightJoint.connectedBody, Is.Null);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.TotalReferenceCount, Is.Zero);
            Assert.That(scenario.Registry.ExclusiveLeaseCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CharacterRootDisable_ReleasesExclusiveLeaseSynchronously()
        {
            using var scenario = GripScenario.Create(TargetLayout.ExclusiveDynamic, 20f);
            scenario.Left.SetIntent(new GripIntent(true, true, false, 1U));
            scenario.Tick(1);
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(scenario.Registry.ExclusiveLeaseCount, Is.EqualTo(1));

            scenario.Root.SetActive(false);

            Assert.That(scenario.Left.IsLatched, Is.False);
            Assert.That(scenario.LeftAdapter.IsReleased, Is.True);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            Assert.That(scenario.Registry.ExclusiveLeaseCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator OneHundredGrabReleaseCycles_DoNotLeakComponentsOrRegistryEntries()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            var jointCount = scenario.Root.GetComponentsInChildren<ConfigurableJoint>(true).Length;
            var controllerCount = scenario.Root.GetComponentsInChildren<HandGripController>(true).Length;
            uint sequence = 1U;

            for (var cycle = 0; cycle < 100; cycle++)
            {
                scenario.Left.SetIntent(new GripIntent(true, true, false, sequence++));
                scenario.Tick(1);
                Assert.That(scenario.Left.IsLatched, Is.True, $"latch cycle={cycle}");
                scenario.Left.SetIntent(new GripIntent(false, false, true, sequence++));
                scenario.Tick(1);
                scenario.Tick(4);
                Assert.That(scenario.Left.IsLatched, Is.False, $"release cycle={cycle}");
                Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero, $"cycle={cycle}");
            }

            Assert.That(
                scenario.Root.GetComponentsInChildren<ConfigurableJoint>(true).Length,
                Is.EqualTo(jointCount));
            Assert.That(
                scenario.Root.GetComponentsInChildren<HandGripController>(true).Length,
                Is.EqualTo(controllerCount));
            Assert.That(scenario.Registry.TargetCount, Is.EqualTo(1));
            Assert.That(scenario.IgnoreRegistry.TotalReferenceCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator TenMinuteVirtualSoak_HasZeroSteadyAllocationAndNoStateLeak()
        {
            using var scenario = GripScenario.Create(TargetLayout.SharedDynamic, 20f);
            scenario.PressBoth(1U);
            scenario.Tick(120);
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(scenario.Right.IsLatched, Is.True);
            var sharedGroupId = scenario.Left.ActiveConstraintGroupId;
            Assert.That(sharedGroupId, Is.Not.Zero);

            GC.Collect();
            var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var tick = 0; tick < 2000; tick++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            var allocationAfter = GC.GetAllocatedBytesForCurrentThread();
            var allocatedBytes = allocationAfter - allocationBefore;
            Assert.That(allocatedBytes, Is.Zero, "Held steady-state fixed ticks must allocate 0 B.");
            Assert.That(scenario.Left.IsLatched, Is.True);
            Assert.That(scenario.Right.IsLatched, Is.True);

            uint leftSequence = 2U;
            uint rightSequence = 2U;
            var allTelemetryFinite = true;
            var hardPrimaryMax = 0;
            for (var tick = 0; tick < 36000; tick++)
            {
                if (tick > 0 && tick % 120 == 0)
                {
                    scenario.Left.SetIntent(new GripIntent(false, false, true, leftSequence++));
                    scenario.Right.SetIntent(new GripIntent(false, false, true, rightSequence++));
                }
                else if (tick % 120 == 6)
                {
                    scenario.Left.SetIntent(new GripIntent(true, true, false, leftSequence++));
                    scenario.Right.SetIntent(new GripIntent(true, true, false, rightSequence++));
                }

                scenario.Tick(1);
                allTelemetryFinite &= scenario.Left.Telemetry.HasFiniteState;
                allTelemetryFinite &= scenario.Right.Telemetry.HasFiniteState;
                hardPrimaryMax = Mathf.Max(
                    hardPrimaryMax,
                    scenario.Dual.CountHardPrimary(sharedGroupId));
            }

            Assert.That(allTelemetryFinite, Is.True);
            Assert.That(hardPrimaryMax, Is.LessThanOrEqualTo(1));
            scenario.Left.ForceRelease(GripReleaseReason.Disabled);
            scenario.Right.ForceRelease(GripReleaseReason.Disabled);
            scenario.Coordinator.RunSingleTick(FixedStep);
            Assert.That(scenario.IgnoreRegistry.ActivePairCount, Is.Zero);
            Assert.That(scenario.IgnoreRegistry.TotalReferenceCount, Is.Zero);
            Assert.That(scenario.Registry.TargetCount, Is.EqualTo(1));
            Debug.Log(
                $"[HARNESS_STEP2] seed={TestSeed} fixedTickManagedAllocationBytes={allocatedBytes} " +
                $"virtualSoakTicks=36000 hardPrimaryMax={hardPrimaryMax} ignoreLeak=0");
            yield return null;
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

        private sealed class CountingTickableProbe : FireCoop.Core.Physics.IPhysicsTickable
        {
            public int TickOrder => 0;
            public int TickCount { get; private set; }

            public void PhysicsTick(in FireCoop.Core.Physics.PhysicsTickContext context)
            {
                TickCount++;
            }
        }

        private enum TargetLayout : byte
        {
            SharedDynamic,
            TwoStatic,
            TwoDynamic,
            TwoConnectedDynamic,
            ExclusiveDynamic,
        }

        private sealed class GripScenario : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;
            private readonly GripProfile profile;
            private readonly List<Rigidbody> loadTargets = new List<Rigidbody>(2);
            private uint disposeSequence = 900000U;

            private GripScenario(SimulationMode previousMode, GameObject root, GripProfile gripProfile)
            {
                previousSimulationMode = previousMode;
                Root = root;
                profile = gripProfile;
            }

            public GameObject Root { get; private set; }
            public GameObject PrimaryTarget { get; private set; }
            public GripProfile Profile => profile;
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public GripTargetRegistry Registry { get; private set; }
            public CollisionIgnoreRegistry IgnoreRegistry { get; private set; }
            public DualGripCoordinator Dual { get; private set; }
            public HandGripController Left { get; private set; }
            public HandGripController Right { get; private set; }
            public GripConstraintAdapter LeftAdapter { get; private set; }
            public GripConstraintAdapter RightAdapter { get; private set; }
            public GripTargetScanner LeftScanner { get; private set; }
            public ConfigurableJoint LeftJoint { get; private set; }
            public ConfigurableJoint RightJoint { get; private set; }

            public static GripScenario Create(TargetLayout layout, float mass)
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var root = new GameObject("GripScenario");
                root.SetActive(false);
                var profile = ScriptableObject.CreateInstance<GripProfile>();
                profile.ConfigureForTests(
                    scanRadius: 0.15f,
                    maximumGripDistance: 0.45f,
                    cooldownSeconds: 0.05f,
                    loadFilterFrequencyHz: 1000f);
                var scenario = new GripScenario(previousMode, root, profile);
                try
                {
                    scenario.Build(layout, mass);
                    root.SetActive(true);
                    UnityEngine.Physics.SyncTransforms();
                    return scenario;
                }
                catch
                {
                    scenario.Dispose();
                    throw;
                }
            }

            public void PressBoth(uint sequence)
            {
                Left.SetIntent(new GripIntent(true, true, false, sequence));
                Right.SetIntent(new GripIntent(true, true, false, sequence));
            }

            public void Tick(int count, bool simulate = true)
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

            public void TickWithLoad(int count, float downwardAcceleration)
            {
                for (var tick = 0; tick < count; tick++)
                {
                    for (var i = 0; i < loadTargets.Count; i++)
                    {
                        var targetBody = loadTargets[i];
                        if (targetBody != null)
                        {
                            targetBody.AddForce(
                                Vector3.down * targetBody.mass * downwardAcceleration,
                                ForceMode.Force);
                        }
                    }

                    Tick(1);
                }
            }

            public void Dispose()
            {
                if (Root == null)
                {
                    return;
                }

                if (Coordinator != null)
                {
                    Coordinator.SetSimulationAuthority(true);
                    if (Left != null && Left.IsLatched)
                    {
                        Left.SetIntent(new GripIntent(false, false, true, disposeSequence++));
                    }

                    if (Right != null && Right.IsLatched)
                    {
                        Right.SetIntent(new GripIntent(false, false, true, disposeSequence++));
                    }

                    Coordinator.RunSingleTick(FixedStep);
                }

                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(profile);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }

            private void Build(TargetLayout layout, float mass)
            {
                Coordinator = Root.AddComponent<PhysicsTickCoordinator>();
                Coordinator.SetSimulationAuthority(true);
                var diagnostics = Root.AddComponent<PhysicsDiagnosticsHub>();
                Registry = Root.AddComponent<GripTargetRegistry>();
                Registry.ConfigureDiagnostics(diagnostics);
                IgnoreRegistry = Root.AddComponent<CollisionIgnoreRegistry>();
                Dual = Root.AddComponent<DualGripCoordinator>();
                Dual.Configure(Coordinator, diagnostics, 2490);

                CreateHand(
                    "LeftHand",
                    HandSide.Left,
                    new Vector3(-0.24f, 1f, 0f),
                    0.04f,
                    2501,
                    diagnostics,
                    out var leftController,
                    out var leftAdapter,
                    out var leftJoint);
                Left = leftController;
                LeftAdapter = leftAdapter;
                LeftJoint = leftJoint;
                LeftScanner = leftController.GetComponent<GripTargetScanner>();
                CreateHand(
                    "RightHand",
                    HandSide.Right,
                    new Vector3(0.24f, 1f, 0f),
                    -0.04f,
                    2502,
                    diagnostics,
                    out var rightController,
                    out var rightAdapter,
                    out var rightJoint);
                Right = rightController;
                RightAdapter = rightAdapter;
                RightJoint = rightJoint;

                switch (layout)
                {
                    case TargetLayout.SharedDynamic:
                        PrimaryTarget = CreateTarget(
                            "SharedTarget",
                            2001UL,
                            Vector3.up,
                            new Vector3(0.4f, 0.2f, 0.2f),
                            true,
                            mass);
                        break;
                    case TargetLayout.ExclusiveDynamic:
                        PrimaryTarget = CreateTarget(
                            "ExclusiveTarget",
                            2002UL,
                            Vector3.up,
                            new Vector3(0.4f, 0.2f, 0.2f),
                            true,
                            mass,
                            true);
                        break;
                    case TargetLayout.TwoStatic:
                        PrimaryTarget = CreateTarget(
                            "LeftStaticTarget",
                            3001UL,
                            new Vector3(-0.2f, 1f, 0f),
                            Vector3.one * 0.1f,
                            false,
                            0f);
                        CreateTarget(
                            "RightStaticTarget",
                            3002UL,
                            new Vector3(0.2f, 1f, 0f),
                            Vector3.one * 0.1f,
                            false,
                            0f);
                        break;
                    case TargetLayout.TwoDynamic:
                    case TargetLayout.TwoConnectedDynamic:
                        PrimaryTarget = CreateTarget(
                            "LeftDynamicTarget",
                            4001UL,
                            new Vector3(-0.2f, 1f, 0f),
                            Vector3.one * 0.1f,
                            true,
                            mass);
                        var rightTarget = CreateTarget(
                            "RightDynamicTarget",
                            4002UL,
                            new Vector3(0.2f, 1f, 0f),
                            Vector3.one * 0.1f,
                            true,
                            mass);
                        if (layout == TargetLayout.TwoConnectedDynamic)
                        {
                            var connection = rightTarget.AddComponent<FixedJoint>();
                            connection.connectedBody = PrimaryTarget.GetComponent<Rigidbody>();
                            connection.enableCollision = false;
                        }

                        break;
                }
            }

            private void CreateHand(
                string name,
                HandSide side,
                Vector3 localPosition,
                float anchorOffsetX,
                int registrationId,
                PhysicsDiagnosticsHub diagnostics,
                out HandGripController controller,
                out GripConstraintAdapter adapter,
                out ConfigurableJoint joint)
            {
                var handObject = new GameObject(name);
                handObject.transform.SetParent(Root.transform, false);
                handObject.transform.localPosition = localPosition;
                var body = handObject.AddComponent<Rigidbody>();
                body.mass = 1f;
                body.useGravity = false;
                body.linearDamping = 1f;
                body.angularDamping = 2f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var collider = handObject.AddComponent<SphereCollider>();
                collider.radius = 0.08f;
                joint = handObject.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                var jointAuthoring = handObject.AddComponent<GripJointAuthoring>();
                jointAuthoring.Configure(joint);

                var anchor = new GameObject("GripAnchor").transform;
                anchor.SetParent(handObject.transform, false);
                anchor.localPosition = new Vector3(anchorOffsetX, 0f, 0f);
                adapter = handObject.AddComponent<GripConstraintAdapter>();
                adapter.Configure(body, joint, anchor, Coordinator);
                var scanner = handObject.AddComponent<GripTargetScanner>();
                scanner.Configure(Registry, profile, diagnostics);
                var validator = handObject.AddComponent<GripAuthorityValidator>();
                validator.Configure(Registry, profile, Coordinator, new Rigidbody[] { body });
                controller = handObject.AddComponent<HandGripController>();
                controller.Configure(
                    side,
                    body,
                    anchor,
                    new Collider[] { collider },
                    profile,
                    scanner,
                    validator,
                    adapter,
                    Registry,
                    IgnoreRegistry,
                    Dual,
                    Coordinator,
                    diagnostics,
                    registrationId);
            }

            private GameObject CreateTarget(
                string name,
                ulong stableId,
                Vector3 localPosition,
                Vector3 localScale,
                bool dynamic,
                float mass,
                bool exclusive = false)
            {
                var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
                target.name = name;
                target.transform.SetParent(Root.transform, false);
                target.transform.localPosition = localPosition;
                target.transform.localScale = localScale;
                var collider = target.GetComponent<BoxCollider>();
                Rigidbody body = null;
                if (dynamic)
                {
                    body = target.AddComponent<Rigidbody>();
                    body.mass = Mathf.Max(0.01f, mass);
                    body.useGravity = false;
                    body.linearDamping = 1f;
                    body.angularDamping = 2f;
                    loadTargets.Add(body);
                }

                var policy = new GripPolicy(
                    true,
                    true,
                    true,
                    false,
                    exclusive,
                    true,
                    100f,
                    10,
                    1f,
                    1f);
                var grippable = target.AddComponent<GrippableBody>();
                grippable.Configure(
                    stableId,
                    body,
                    new Collider[] { collider },
                    in policy,
                    targetConstraintGroupId: stableId,
                    targetRegistry: Registry);
                return target;
            }
        }
    }
}
