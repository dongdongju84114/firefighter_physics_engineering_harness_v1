using System.Linq;
using FireCoop.Editor;
using FireCoop.Ragdoll;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FireCoop.Tests.EditMode
{
    public sealed class RagdollValidationTests
    {
        private GameObject characterRoot;
        private Transform targetRoot;
        private Transform physicsRoot;
        private BoneDriveProfile driveProfile;
        private RagdollTuningProfile tuningProfile;

        [SetUp]
        public void SetUp()
        {
            characterRoot = new GameObject("Character");
            targetRoot = new GameObject("TargetRig").transform;
            physicsRoot = new GameObject("PhysicsRig").transform;
            targetRoot.SetParent(characterRoot.transform);
            physicsRoot.SetParent(characterRoot.transform);
            driveProfile = ScriptableObject.CreateInstance<BoneDriveProfile>();
            tuningProfile = ScriptableObject.CreateInstance<RagdollTuningProfile>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(characterRoot);
            Object.DestroyImmediate(driveProfile);
            Object.DestroyImmediate(tuningProfile);
        }

        [Test]
        public void NullTarget_IsRejected()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            var entry = CreateEntry(1, -1, null, rootBody, null);

            Assert.That(RagdollRigRuntime.ValidateEntries(new[] { entry }, out _), Is.False);
        }

        [Test]
        public void DuplicateBody_IsRejected()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            var rootTarget = CreateTarget("RootTarget");
            var childTarget = CreateTarget("ChildTarget");
            var jointObject = new GameObject("DuplicateBodyJoint");
            jointObject.transform.SetParent(physicsRoot);
            jointObject.AddComponent<Rigidbody>();
            var childJoint = jointObject.AddComponent<ConfigurableJoint>();
            childJoint.connectedBody = rootBody;
            var entries = new[]
            {
                CreateEntry(1, -1, rootTarget, rootBody, null),
                CreateEntry(2, 0, childTarget, rootBody, childJoint),
            };

            Assert.That(RagdollRigRuntime.ValidateEntries(entries, out _), Is.False);
        }

        [Test]
        public void ParentCycle_IsRejected()
        {
            var firstBody = CreateBody("First", physicsRoot, 10f);
            var secondBody = CreateBody("Second", physicsRoot, 10f);
            var firstJoint = firstBody.gameObject.AddComponent<ConfigurableJoint>();
            var secondJoint = secondBody.gameObject.AddComponent<ConfigurableJoint>();
            firstJoint.connectedBody = secondBody;
            secondJoint.connectedBody = firstBody;
            var entries = new[]
            {
                CreateEntry(1, 1, CreateTarget("FirstTarget"), firstBody, firstJoint),
                CreateEntry(2, 0, CreateTarget("SecondTarget"), secondBody, secondJoint),
            };

            Assert.That(RagdollRigRuntime.ValidateEntries(entries, out _), Is.False);
        }

        [Test]
        public void ValidatorReportsMassRatioAndTinyLimit()
        {
            var rootBody = CreateBody("Root", physicsRoot, 1f);
            var childBody = CreateBody("Child", physicsRoot, 9f);
            childBody.transform.position = Vector3.up;
            var joint = childBody.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = rootBody;
            joint.anchor = new Vector3(0f, -0.5f, 0f);
            joint.connectedAnchor = new Vector3(0f, 0.5f, 0f);
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            var limit = joint.angularYLimit;
            limit.limit = 2f;
            joint.angularYLimit = limit;

            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
                CreateEntry(2, 0, CreateTarget("ChildTarget"), childBody, joint),
            };
            var authoring = characterRoot.AddComponent<RagdollRigAuthoring>();
            authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);

            var report = RagdollRigValidator.Validate(authoring);
            var codes = report.Issues.Select(issue => issue.Code).ToArray();

            Assert.That(codes, Does.Contain("MASS_RATIO_ERROR"));
            Assert.That(codes, Does.Contain("TINY_Y_LIMIT"));
        }

        [Test]
        public void NullChildJoint_IsRejected()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            var childBody = CreateBody("Child", physicsRoot, 10f);
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
                CreateEntry(2, 0, CreateTarget("ChildTarget"), childBody, null),
            };

            Assert.That(RagdollRigRuntime.ValidateEntries(entries, out _), Is.False);
        }

        [Test]
        public void DuplicateJoint_IsRejected()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            var firstBody = CreateBody("FirstChild", physicsRoot, 10f);
            var secondBody = CreateBody("SecondChild", physicsRoot, 10f);
            var sharedJoint = firstBody.gameObject.AddComponent<ConfigurableJoint>();
            sharedJoint.connectedBody = rootBody;
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
                CreateEntry(2, 0, CreateTarget("FirstTarget"), firstBody, sharedJoint),
                CreateEntry(3, 0, CreateTarget("SecondTarget"), secondBody, sharedJoint),
            };

            Assert.That(RagdollRigRuntime.ValidateEntries(entries, out _), Is.False);
        }

        [Test]
        public void ValidatorReportsNonUnitScale()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            rootBody.transform.localScale = new Vector3(1f, 1.2f, 1f);
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
            };
            var authoring = characterRoot.AddComponent<RagdollRigAuthoring>();
            authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);

            var codes = RagdollRigValidator.Validate(authoring).Issues.Select(issue => issue.Code);

            Assert.That(codes, Does.Contain("NON_UNIT_SCALE"));
        }

        [Test]
        public void ValidatorReportsConcaveDynamicMesh()
        {
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            rootBody.gameObject.AddComponent<MeshCollider>().convex = false;
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
            };
            var authoring = characterRoot.AddComponent<RagdollRigAuthoring>();
            authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);

            var codes = RagdollRigValidator.Validate(authoring).Issues.Select(issue => issue.Code);

            Assert.That(codes, Does.Contain("CONCAVE_DYNAMIC_MESH"));
        }

        [Test]
        public void ValidatorReportsTargetRigCollider()
        {
            targetRoot.gameObject.AddComponent<BoxCollider>();
            var rootBody = CreateBody("Root", physicsRoot, 10f);
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
            };
            var authoring = characterRoot.AddComponent<RagdollRigAuthoring>();
            authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);

            var codes = RagdollRigValidator.Validate(authoring).Issues.Select(issue => issue.Code);

            Assert.That(codes, Does.Contain("TARGET_RIG_PHYSICS_COMPONENT"));
        }

        [Test]
        public void ValidatorReportsMassRatioWarning()
        {
            var rootBody = CreateBody("Root", physicsRoot, 2f);
            var childBody = CreateBody("Child", physicsRoot, 10f);
            childBody.transform.position = Vector3.up;
            var joint = childBody.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = rootBody;
            joint.anchor = new Vector3(0f, -0.5f, 0f);
            joint.connectedAnchor = new Vector3(0f, 0.5f, 0f);
            var entries = new[]
            {
                CreateEntry(1, -1, CreateTarget("RootTarget"), rootBody, null),
                CreateEntry(2, 0, CreateTarget("ChildTarget"), childBody, joint),
            };
            var authoring = characterRoot.AddComponent<RagdollRigAuthoring>();
            authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);

            var report = RagdollRigValidator.Validate(authoring);
            var codes = report.Issues.Select(issue => issue.Code).ToArray();

            Assert.That(codes, Does.Contain("MASS_RATIO_WARNING"));
            Assert.That(codes, Does.Not.Contain("MASS_RATIO_ERROR"));
        }

        [Test]
        public void GeneratedStep1PrefabsAndProfiles_AreLinkedAndValid()
        {
            var worldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/FireCoop/Prefabs/FireCoopPhysicsWorld.prefab");
            var characterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/FireCoop/Prefabs/FirefighterActiveRagdoll.prefab");
            var tuning = AssetDatabase.LoadAssetAtPath<RagdollTuningProfile>(
                "Assets/FireCoop/Settings/DefaultRagdollTuning.asset");
            var coreDrive = AssetDatabase.LoadAssetAtPath<BoneDriveProfile>(
                "Assets/FireCoop/Settings/DefaultCoreDrive.asset");
            var limbDrive = AssetDatabase.LoadAssetAtPath<BoneDriveProfile>(
                "Assets/FireCoop/Settings/DefaultLimbDrive.asset");

            Assert.That(worldPrefab, Is.Not.Null);
            Assert.That(characterPrefab, Is.Not.Null);
            Assert.That(tuning, Is.Not.Null);
            Assert.That(coreDrive, Is.Not.Null);
            Assert.That(limbDrive, Is.Not.Null);
            Assert.That(tuning.ProfileVersion, Is.EqualTo("step1-v1"));
            Assert.That(coreDrive.NaturalFrequencyHz, Is.InRange(5f, 6.5f));
            Assert.That(limbDrive.NaturalFrequencyHz, Is.InRange(3.5f, 5f));
            Assert.That(worldPrefab.GetComponent<FireCoop.Physics.PhysicsTickCoordinator>(), Is.Not.Null);
            Assert.That(worldPrefab.GetComponent<FireCoop.Physics.PhysicsForceQueue>(), Is.Not.Null);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(characterPrefab);
            try
            {
                var authoring = instance.GetComponent<RagdollRigAuthoring>();
                Assert.That(authoring, Is.Not.Null);
                Assert.That(authoring.TuningProfile, Is.SameAs(tuning));
                Assert.That(authoring.Bones, Has.Length.EqualTo(2));
                Assert.That(authoring.Bones.All(bone => bone.DriveProfile == coreDrive), Is.True);
                Assert.That(instance.GetComponent<ActiveRagdollPoseDriver>(), Is.Not.Null);
                Assert.That(instance.GetComponent<RagdollBalanceController>(), Is.Not.Null);
                Assert.That(instance.GetComponent<RagdollLocomotionController>(), Is.Not.Null);
                Assert.That(instance.GetComponent<RagdollSelfCollisionController>(), Is.Not.Null);
                Assert.That(instance.GetComponent<FireCoop.Physics.PhysicsSafetyMonitor>(), Is.Not.Null);
                Assert.That(RagdollRigValidator.Validate(authoring).HasErrors, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private Rigidbody CreateBody(string name, Transform parent, float mass)
        {
            var bodyObject = new GameObject(name);
            bodyObject.transform.SetParent(parent);
            bodyObject.AddComponent<CapsuleCollider>();
            var body = bodyObject.AddComponent<Rigidbody>();
            body.mass = mass;
            return body;
        }

        private Transform CreateTarget(string name)
        {
            var target = new GameObject(name).transform;
            target.SetParent(targetRoot);
            return target;
        }

        private RagdollBoneAuthoring CreateEntry(
            int id,
            int parent,
            Transform target,
            Rigidbody body,
            ConfigurableJoint joint)
        {
            var entry = new RagdollBoneAuthoring();
            entry.Configure(id, parent, target, body, joint, driveProfile);
            return entry;
        }
    }
}
