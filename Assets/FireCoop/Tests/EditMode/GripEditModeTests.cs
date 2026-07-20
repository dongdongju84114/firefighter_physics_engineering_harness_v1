using System;
using System.Text.RegularExpressions;
using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using FireCoop.Interaction;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.EditMode
{
    public sealed class GripEditModeTests
    {
        [Test]
        public void CandidateSelection_IsDeterministicAndCollapsesDuplicateTargets()
        {
            var expected = Candidate(40UL, 5, 0.2f, 0.9f, 1);
            var inputs = new[]
            {
                Candidate(10UL, 4, 0.1f, 1f, 1),
                Candidate(20UL, 5, 0.3f, 1f, 1),
                Candidate(30UL, 5, 0.2f, 0.8f, 1),
                expected,
                Candidate(40UL, 5, 0.4f, 1f, 2),
            };
            var permutations = new[]
            {
                new[] { 0, 1, 2, 3, 4 },
                new[] { 4, 3, 2, 1, 0 },
                new[] { 2, 0, 4, 1, 3 },
                new[] { 1, 4, 3, 0, 2 },
            };

            for (var permutationIndex = 0; permutationIndex < permutations.Length; permutationIndex++)
            {
                var shuffled = new GripCandidate[inputs.Length];
                for (var i = 0; i < inputs.Length; i++)
                {
                    shuffled[i] = inputs[permutations[permutationIndex][i]];
                }

                Assert.That(
                    GripTargetScanner.TrySelectBestCandidate(
                        shuffled,
                        shuffled.Length,
                        out var selected),
                    Is.True);
                Assert.That(selected.StableTargetId, Is.EqualTo(expected.StableTargetId));
                Assert.That(selected.SubtargetId, Is.EqualTo(expected.SubtargetId));

                var collapsed = new GripCandidate[inputs.Length];
                var count = GripTargetScanner.CollapseAndSortCandidates(
                    shuffled,
                    shuffled.Length,
                    collapsed);
                Assert.That(count, Is.EqualTo(4));
                Assert.That(collapsed[0].StableTargetId, Is.EqualTo(expected.StableTargetId));
                Assert.That(collapsed[0].SubtargetId, Is.EqualTo(expected.SubtargetId));
            }
        }

        [Test]
        public void Scanner_BufferOverflowReportsAndFailsClosed()
        {
            var world = new GameObject("OverflowWorld");
            var scannerObject = new GameObject("OverflowScanner");
            var firstTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var secondTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                profile.ConfigureForTests(
                    scanRadius: 0.3f,
                    maximumGripDistance: 0.45f,
                    scanBufferSize: 1);
                var registry = world.AddComponent<GripTargetRegistry>();
                ConfigureTarget(firstTarget, registry, 801UL, new Vector3(-0.1f, 0f, 0f));
                ConfigureTarget(secondTarget, registry, 802UL, new Vector3(0.1f, 0f, 0f));
                var scanner = scannerObject.AddComponent<GripTargetScanner>();
                scanner.Configure(registry, profile);
                UnityEngine.Physics.SyncTransforms();
                var query = new GripQuery(
                    HandSide.Left,
                    null,
                    Vector3.zero,
                    Vector3.right,
                    0.45f,
                    ~0,
                    1U);

                LogAssert.Expect(
                    LogType.Warning,
                    new Regex("GRIP_SCAN_BUFFER_OVERFLOW"));
                Assert.That(scanner.TryScan(in query, out _), Is.False);
                Assert.That(scanner.LastScanOverflowed, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(secondTarget);
                Object.DestroyImmediate(firstTarget);
                Object.DestroyImmediate(scannerObject);
                Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void StrengthModel_DrainsRecoversAndRequiresFourOverloadTicks()
        {
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                profile.ConfigureForTests(loadFilterFrequencyHz: 1000f, cooldownSeconds: 0.25f);
                var model = new GripStrengthModel(profile);

                var result = model.Tick(
                    profile,
                    true,
                    new Vector3(800f, 0f, 0f),
                    Vector3.zero,
                    0f,
                    1000f,
                    100f,
                    1f);
                Assert.That(result, Is.EqualTo(GripReleaseReason.None));
                Assert.That(model.Stamina, Is.EqualTo(75f).Within(0.001f));

                result = model.Tick(
                    profile,
                    false,
                    Vector3.zero,
                    Vector3.zero,
                    0f,
                    1000f,
                    100f,
                    1f);
                Assert.That(result, Is.EqualTo(GripReleaseReason.None));
                Assert.That(model.Stamina, Is.EqualTo(95f).Within(0.001f));

                model.Reset(profile);
                for (var tick = 1; tick <= 4; tick++)
                {
                    result = model.Tick(
                        profile,
                        true,
                        new Vector3(1000f, 0f, 0f),
                        Vector3.zero,
                        0f,
                        1000f,
                        100f,
                        1f / 60f);
                    Assert.That(
                        result,
                        Is.EqualTo(tick == 4
                            ? GripReleaseReason.Overload
                            : GripReleaseReason.None));
                }

                Assert.That(model.CanLatch, Is.False);
                model.Tick(
                    profile,
                    false,
                    Vector3.zero,
                    Vector3.zero,
                    0f,
                    1000f,
                    100f,
                    0.25f);
                Assert.That(model.CanLatch, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void CollisionIgnoreRegistry_ReferenceCountsAndReturnsToBaseline()
        {
            var root = new GameObject("CollisionRegistryTest");
            var firstObject = new GameObject("FirstCollider");
            var secondObject = new GameObject("SecondCollider");
            try
            {
                var registry = root.AddComponent<CollisionIgnoreRegistry>();
                var first = firstObject.AddComponent<BoxCollider>();
                var second = secondObject.AddComponent<BoxCollider>();

                Assert.That(registry.Acquire(first, second), Is.True);
                Assert.That(registry.Acquire(second, first), Is.True);
                Assert.That(registry.ActivePairCount, Is.EqualTo(1));
                Assert.That(registry.TotalReferenceCount, Is.EqualTo(2));
                Assert.That(UnityEngine.Physics.GetIgnoreCollision(first, second), Is.True);
                Assert.That(registry.Release(first, second), Is.True);
                Assert.That(registry.GetReferenceCount(first, second), Is.EqualTo(1));
                Assert.That(registry.Release(second, first), Is.True);
                Assert.That(registry.ActivePairCount, Is.Zero);
                Assert.That(registry.TotalReferenceCount, Is.Zero);
                Assert.That(UnityEngine.Physics.GetIgnoreCollision(first, second), Is.False);

                for (var i = 0; i < 1000; i++)
                {
                    Assert.That(registry.Acquire(first, second), Is.True);
                    Assert.That(registry.Release(first, second), Is.True);
                }

                Assert.That(registry.ActivePairCount, Is.Zero);
                Assert.That(registry.TotalReferenceCount, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(secondObject);
                Object.DestroyImmediate(firstObject);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ConstraintAdapter_PrimarySecondaryAndReleaseUseFiniteProfiles()
        {
            var world = new GameObject("ConstraintWorld");
            var handObject = new GameObject("Hand");
            var targetObject = new GameObject("Target");
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var handBody = handObject.AddComponent<Rigidbody>();
                var joint = handObject.AddComponent<ConfigurableJoint>();
                var jointAuthoring = handObject.AddComponent<GripJointAuthoring>();
                jointAuthoring.Configure(joint);
                var adapter = handObject.AddComponent<GripConstraintAdapter>();
                adapter.Configure(handBody, joint, handObject.transform, coordinator);
                var targetBody = targetObject.AddComponent<Rigidbody>();
                var targetCollider = targetObject.AddComponent<BoxCollider>();
                var candidate = new GripCandidate(
                    101UL,
                    targetBody,
                    targetCollider,
                    targetCollider.GetInstanceID(),
                    0,
                    targetObject.transform.position,
                    Vector3.up,
                    Vector3.zero,
                    0,
                    0f,
                    1f,
                    1f,
                    1f,
                    101UL);

                coordinator.RunSingleTick(1f / 60f);
                var context = new PhysicsTickContext(
                    coordinator.SimulationTick,
                    1f / 60f,
                    true);
                Assert.That(
                    adapter.TryLatch(
                        in candidate,
                        GripState.LatchedPrimary,
                        profile,
                        in context),
                    Is.True);
                Assert.That(joint.xMotion, Is.EqualTo(ConfigurableJointMotion.Locked));
                Assert.That(joint.angularXMotion, Is.EqualTo(ConfigurableJointMotion.Free));
                Assert.That(float.IsInfinity(joint.breakForce), Is.False);

                var sameTickMutationCount = adapter.MutationCount;
                Assert.That(adapter.Release(in context), Is.False);
                Assert.That(adapter.MutationCount, Is.EqualTo(sameTickMutationCount));
                coordinator.RunSingleTick(1f / 60f);
                context = new PhysicsTickContext(
                    coordinator.SimulationTick,
                    1f / 60f,
                    true);
                Assert.That(adapter.Release(in context), Is.True);
                Assert.That(adapter.IsReleased, Is.True);
                coordinator.RunSingleTick(1f / 60f);
                context = new PhysicsTickContext(
                    coordinator.SimulationTick,
                    1f / 60f,
                    true);
                Assert.That(
                    adapter.TryLatch(
                        in candidate,
                        GripState.LatchedSecondary,
                        profile,
                        in context),
                    Is.True);
                Assert.That(joint.xMotion, Is.EqualTo(ConfigurableJointMotion.Limited));
                Assert.That(joint.linearLimit.limit, Is.EqualTo(0.05f).Within(0.0001f));
                Assert.That(joint.xDrive.maximumForce, Is.EqualTo(600f).Within(0.001f));
                Assert.That(joint.angularYMotion, Is.EqualTo(ConfigurableJointMotion.Free));

                var mutationCount = adapter.MutationCount;
                coordinator.SetSimulationAuthority(false);
                var nonAuthorityContext = new PhysicsTickContext(
                    coordinator.SimulationTick,
                    1f / 60f,
                    false);
                Assert.That(adapter.Release(in nonAuthorityContext), Is.False);
                Assert.That(adapter.MutationCount, Is.EqualTo(mutationCount));
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(handObject);
                Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void ConstraintAdapter_RejectsJointOwnedByAnotherRigidbody()
        {
            var world = new GameObject("ConstraintOwnershipWorld");
            var handObject = new GameObject("ConfiguredHand");
            var foreignObject = new GameObject("ForeignJointOwner");
            var targetObject = new GameObject("ConstraintTarget");
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var handBody = handObject.AddComponent<Rigidbody>();
                foreignObject.AddComponent<Rigidbody>();
                var foreignJoint = foreignObject.AddComponent<ConfigurableJoint>();
                foreignJoint.xMotion = ConfigurableJointMotion.Locked;
                var adapter = handObject.AddComponent<GripConstraintAdapter>();
                adapter.Configure(handBody, foreignJoint, handObject.transform, coordinator);
                var targetBody = targetObject.AddComponent<Rigidbody>();
                var targetCollider = targetObject.AddComponent<BoxCollider>();
                var candidate = new GripCandidate(
                    102UL,
                    targetBody,
                    targetCollider,
                    targetCollider.GetInstanceID(),
                    0,
                    targetObject.transform.position,
                    Vector3.up,
                    Vector3.zero,
                    0,
                    0f,
                    1f,
                    1f,
                    1f,
                    102UL);

                coordinator.RunSingleTick(1f / 60f);
                var context = new PhysicsTickContext(
                    coordinator.SimulationTick,
                    1f / 60f,
                    true);
                Assert.That(adapter.HasDedicatedJointConfiguration, Is.False);
                Assert.That(
                    adapter.TryLatch(
                        in candidate,
                        GripState.LatchedPrimary,
                        profile,
                        in context),
                    Is.False);
                Assert.That(foreignJoint.xMotion, Is.EqualTo(ConfigurableJointMotion.Locked));
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(foreignObject);
                Object.DestroyImmediate(handObject);
                Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void AuthoredGripPoint_RejectsZeroSubtargetFallback()
        {
            var targetObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var anchorObject = new GameObject("AuthoredGripAnchor");
            try
            {
                anchorObject.transform.SetParent(targetObject.transform, false);
                anchorObject.transform.localPosition = Vector3.zero;
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = targetObject.GetComponent<BoxCollider>();
                var point = new GripPoint();
                point.Configure(anchorObject.transform, targetCollider, 7);
                var policy = GripPolicy.Default;
                var grippable = targetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    103UL,
                    targetBody,
                    new Collider[] { targetCollider },
                    in policy,
                    new[] { point },
                    103UL);
                var query = new GripQuery(
                    HandSide.Left,
                    null,
                    new Vector3(0.2f, 0f, 0f),
                    Vector3.left,
                    0.45f,
                    ~0,
                    1U);

                Assert.That(grippable.TryGetGripCandidate(in query, out var candidate), Is.True);
                Assert.That(candidate.SubtargetId, Is.EqualTo(7));
                Assert.That(
                    grippable.TryResolveCandidate(
                        in query,
                        candidate.ColliderId,
                        0,
                        out _),
                    Is.False);
            }
            finally
            {
                Object.DestroyImmediate(targetObject);
            }
        }

        [Test]
        public void Validator_RebuildsAuthoritativeCandidateAndRejectsLayerMismatch()
        {
            var world = new GameObject("ValidationWorld");
            var targetObject = new GameObject("ValidationTarget");
            var validatorObject = new GameObject("Validator");
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var registry = world.AddComponent<GripTargetRegistry>();
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = targetObject.AddComponent<BoxCollider>();
                targetObject.transform.position = new Vector3(0.2f, 0f, 0f);
                var policy = GripPolicy.Default;
                var grippable = targetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    9001UL,
                    targetBody,
                    new Collider[] { targetCollider },
                    in policy,
                    targetConstraintGroupId: 9001UL,
                    targetRegistry: registry);
                var validator = validatorObject.AddComponent<GripAuthorityValidator>();
                validator.Configure(registry, profile, coordinator);
                UnityEngine.Physics.SyncTransforms();

                var query = new GripQuery(
                    HandSide.Left,
                    null,
                    Vector3.zero,
                    Vector3.right,
                    0.45f,
                    ~0,
                    1U);
                Assert.That(grippable.TryGetGripCandidate(in query, out var realCandidate), Is.True);
                var forgedHint = new GripCandidate(
                    realCandidate.StableTargetId,
                    realCandidate.ConnectedBody,
                    realCandidate.Collider,
                    realCandidate.ColliderId,
                    realCandidate.SubtargetId,
                    new Vector3(100f, 100f, 100f),
                    Vector3.down,
                    new Vector3(100f, 100f, 100f),
                    999,
                    0f,
                    1f,
                    99f,
                    99f,
                    realCandidate.ConstraintGroupId);
                Assert.That(
                    validator.TryValidate(
                        in query,
                        in forgedHint,
                        out var validated,
                        out var reason),
                    Is.True);
                Assert.That(reason, Is.EqualTo(GripReleaseReason.None));
                Assert.That(validated.WorldPoint.x, Is.LessThan(1f));
                Assert.That(validated.ForceMultiplier, Is.EqualTo(1f));

                var rejectedQuery = new GripQuery(
                    HandSide.Left,
                    null,
                    Vector3.zero,
                    Vector3.right,
                    0.45f,
                    0,
                    1U);
                Assert.That(
                    validator.TryValidate(
                        in rejectedQuery,
                        in forgedHint,
                        out _,
                        out reason),
                    Is.False);
                Assert.That(reason, Is.EqualTo(GripReleaseReason.LayerRejected));
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(validatorObject);
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void Validator_LineOfSightUsesObstacleMaskIndependentFromScanMask()
        {
            const int targetLayer = 8;
            var world = new GameObject("LineOfSightWorld");
            var targetObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var obstacleObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var validatorObject = new GameObject("LineOfSightValidator");
            var profile = ScriptableObject.CreateInstance<GripProfile>();
            try
            {
                profile.ConfigureForTests(
                    scanLayerMask: 1 << targetLayer,
                    lineOfSightLayerMask: ~0);
                var coordinator = world.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var registry = world.AddComponent<GripTargetRegistry>();

                targetObject.layer = targetLayer;
                targetObject.transform.position = new Vector3(0.3f, 0f, 0f);
                targetObject.transform.localScale = Vector3.one * 0.08f;
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = targetObject.GetComponent<BoxCollider>();
                var policy = GripPolicy.Default;
                var grippable = targetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    9101UL,
                    targetBody,
                    new Collider[] { targetCollider },
                    in policy,
                    targetConstraintGroupId: 9101UL,
                    targetRegistry: registry);

                obstacleObject.layer = 0;
                obstacleObject.transform.position = new Vector3(0.15f, 0f, 0f);
                obstacleObject.transform.localScale = new Vector3(0.04f, 0.2f, 0.2f);
                var validator = validatorObject.AddComponent<GripAuthorityValidator>();
                validator.Configure(registry, profile, coordinator);
                UnityEngine.Physics.SyncTransforms();

                var query = new GripQuery(
                    HandSide.Left,
                    null,
                    Vector3.zero,
                    Vector3.right,
                    0.45f,
                    1 << targetLayer,
                    1U);
                Assert.That(grippable.TryGetGripCandidate(in query, out var candidate), Is.True);
                Assert.That(
                    validator.TryValidate(
                        in query,
                        in candidate,
                        out _,
                        out var reason),
                    Is.False);
                Assert.That(reason, Is.EqualTo(GripReleaseReason.LineOfSightBlocked));
            }
            finally
            {
                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(validatorObject);
                Object.DestroyImmediate(obstacleObject);
                Object.DestroyImmediate(targetObject);
                Object.DestroyImmediate(world);
            }
        }

        [Test]
        public void GeneratedStep2Assets_HaveExpectedProfileAndPreAuthoredJoints()
        {
            var profile = AssetDatabase.LoadAssetAtPath<GripProfile>(
                "Assets/FireCoop/Settings/DefaultGripProfile.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/FireCoop/Prefabs/DualHandGripHarness.prefab");

            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.ScanRadius, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(profile.PrimaryMaximumForce, Is.EqualTo(1200f));
            Assert.That(profile.SecondaryLinearLimit, Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<HandGripController>(true).Length, Is.EqualTo(2));
            Assert.That(prefab.GetComponentsInChildren<GripConstraintAdapter>(true).Length, Is.EqualTo(2));
            Assert.That(prefab.GetComponentsInChildren<GripJointAuthoring>(true).Length, Is.EqualTo(2));
            Assert.That(prefab.GetComponentsInChildren<ConfigurableJoint>(true).Length, Is.EqualTo(2));
            Assert.That(prefab.GetComponentsInChildren<GrippableBody>(true).Length, Is.EqualTo(1));
            Assert.That(
                prefab.GetComponentInChildren<GrippableBody>(true).Colliders.Count,
                Is.EqualTo(1));
        }

        [Test]
        public void StaticTargets_ResolveToOneSharedConstraintGroup()
        {
            var first = Candidate(1UL, 1, 0f, 1f, 0);
            var second = Candidate(2UL, 1, 0f, 1f, 0);
            Assert.That(first.IsStaticWorld, Is.True);
            Assert.That(second.IsStaticWorld, Is.True);
            Assert.That(
                DualGripCoordinator.ResolveGroupId(in first),
                Is.EqualTo(DualGripCoordinator.ResolveGroupId(in second)));
        }

        private static void ConfigureTarget(
            GameObject targetObject,
            GripTargetRegistry registry,
            ulong stableId,
            Vector3 position)
        {
            targetObject.transform.position = position;
            targetObject.transform.localScale = Vector3.one * 0.05f;
            var targetBody = targetObject.AddComponent<Rigidbody>();
            targetBody.useGravity = false;
            var targetCollider = targetObject.GetComponent<BoxCollider>();
            var policy = GripPolicy.Default;
            var grippable = targetObject.AddComponent<GrippableBody>();
            grippable.Configure(
                stableId,
                targetBody,
                new Collider[] { targetCollider },
                in policy,
                targetConstraintGroupId: stableId,
                targetRegistry: registry);
        }

        private static GripCandidate Candidate(
            ulong stableId,
            int priority,
            float distance,
            float alignment,
            int subtargetId)
        {
            return new GripCandidate(
                stableId,
                null,
                null,
                (int)stableId,
                subtargetId,
                Vector3.zero,
                Vector3.up,
                Vector3.zero,
                priority,
                distance,
                alignment,
                1f,
                1f,
                stableId);
        }
    }
}
