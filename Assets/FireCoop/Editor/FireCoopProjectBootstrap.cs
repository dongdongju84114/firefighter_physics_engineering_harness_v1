using System;
using System.Linq;
using FireCoop.Core.Interaction;
using FireCoop.Interaction;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using UnityEditor;
using UnityEngine;

namespace FireCoop.Editor
{
    public static class FireCoopProjectBootstrap
    {
        private const string SettingsFolder = "Assets/FireCoop/Settings";
        private const string PrefabsFolder = "Assets/FireCoop/Prefabs";
        private const string CoreProfilePath = SettingsFolder + "/DefaultCoreDrive.asset";
        private const string LimbProfilePath = SettingsFolder + "/DefaultLimbDrive.asset";
        private const string TuningProfilePath = SettingsFolder + "/DefaultRagdollTuning.asset";
        private const string CharacterPrefabPath = PrefabsFolder + "/FirefighterActiveRagdoll.prefab";
        private const string WorldPrefabPath = PrefabsFolder + "/FireCoopPhysicsWorld.prefab";
        private const string GripProfilePath = SettingsFolder + "/DefaultGripProfile.asset";
        private const string GripHarnessPrefabPath = PrefabsFolder + "/DualHandGripHarness.prefab";

        [MenuItem("FireCoop/Bootstrap/Create Step 1 Assets")]
        public static void CreateStep1Assets()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(PrefabsFolder);

            var coreProfile = LoadOrCreateProfile(CoreProfilePath, 5.5f, 1f, 1500f);
            LoadOrCreateProfile(LimbProfilePath, 4.25f, 1f, 900f);
            var tuningProfile = LoadOrCreateAsset<RagdollTuningProfile>(TuningProfilePath);
            EditorUtility.SetDirty(tuningProfile);

            CreateWorldPrefab();
            CreateCharacterPrefab(coreProfile, tuningProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[HARNESS_STEP1] Created profiles and prefabs: {TuningProfilePath}, " +
                $"{CoreProfilePath}, {LimbProfilePath}, {WorldPrefabPath}, {CharacterPrefabPath}");
        }

        [MenuItem("FireCoop/Bootstrap/Create Step 2 Assets")]
        public static void CreateStep2Assets()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(PrefabsFolder);

            var gripProfile = LoadOrCreateAsset<GripProfile>(GripProfilePath);
            EditorUtility.SetDirty(gripProfile);
            CreateGripHarnessPrefab(gripProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[HARNESS_STEP2] Created profile and prefab: " +
                $"{GripProfilePath}, {GripHarnessPrefabPath}");
        }

        private static BoneDriveProfile LoadOrCreateProfile(
            string path,
            float frequency,
            float damping,
            float maximumTorque)
        {
            var profile = LoadOrCreateAsset<BoneDriveProfile>(path);
            profile.Configure(frequency, damping, maximumTorque);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static T LoadOrCreateAsset<T>(string path)
            where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void CreateWorldPrefab()
        {
            var world = new GameObject("FireCoopPhysicsWorld");
            try
            {
                world.AddComponent<PhysicsTickCoordinator>();
                world.AddComponent<PhysicsForceQueue>();
                world.AddComponent<PhysicsDiagnosticsHub>();
                PrefabUtility.SaveAsPrefabAsset(world, WorldPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(world);
            }
        }

        private static void CreateCharacterPrefab(
            BoneDriveProfile coreProfile,
            RagdollTuningProfile tuningProfile)
        {
            var character = new GameObject("FirefighterActiveRagdoll");
            character.SetActive(false);
            try
            {
                var targetRoot = CreateChild("TargetRig", character.transform);
                var physicsRoot = CreateChild("PhysicsRig", character.transform);
                var targetPelvis = CreateChild("TargetPelvis", targetRoot);
                targetPelvis.localPosition = new Vector3(0f, 0.55f, 0f);
                var targetChest = CreateChild("TargetChest", targetPelvis);
                targetChest.localPosition = new Vector3(0f, 0.9f, 0f);

                var pelvis = CreateBody(
                    "Pelvis",
                    physicsRoot,
                    new Vector3(0f, 0.55f, 0f),
                    12f,
                    1f,
                    0.25f,
                    tuningProfile);
                var chest = CreateBody(
                    "Chest",
                    physicsRoot,
                    new Vector3(0f, 1.45f, 0f),
                    14f,
                    0.8f,
                    0.2f,
                    tuningProfile);
                var spineJoint = ConfigureSpineJoint(chest, pelvis);

                var entries = new[]
                {
                    CreateEntry(1, -1, targetPelvis, pelvis, null, coreProfile),
                    CreateEntry(2, 0, targetChest, chest, spineJoint, coreProfile),
                };
                var authoring = character.AddComponent<RagdollRigAuthoring>();
                authoring.Configure(targetRoot, physicsRoot, null, tuningProfile, entries);
                var runtime = character.AddComponent<RagdollRigRuntime>();
                runtime.SetAuthoring(authoring);
                var poseCapture = character.AddComponent<AnimationPoseCapture>();
                poseCapture.Configure(runtime);
                var teleport = character.AddComponent<RagdollTeleportService>();
                teleport.Configure(runtime, poseCapture);
                var driver = character.AddComponent<ActiveRagdollPoseDriver>();
                driver.Configure(runtime, null, null, teleport);

                var groundContact = pelvis.gameObject.AddComponent<RagdollGroundContactSensor>();
                var balance = character.AddComponent<RagdollBalanceController>();
                balance.Configure(pelvis, chest, tuningProfile, groundContact);
                var locomotion = character.AddComponent<RagdollLocomotionController>();
                locomotion.Configure(pelvis, tuningProfile, groundContact);
                var safetyMonitor = character.AddComponent<PhysicsSafetyMonitor>();
                safetyMonitor.Configure(new[] { pelvis, chest }, new[] { spineJoint }, null);
                var selfCollision = character.AddComponent<RagdollSelfCollisionController>();
                selfCollision.Configure(new[]
                {
                    pelvis.GetComponent<Collider>(),
                    chest.GetComponent<Collider>(),
                });

                var report = RagdollRigValidator.Validate(authoring);
                var errors = report.Issues
                    .Where(issue => issue.Severity == RagdollValidationSeverity.Error)
                    .Select(issue => $"{issue.Code}: {issue.Message}")
                    .ToArray();
                if (errors.Length > 0)
                {
                    throw new InvalidOperationException(
                        "Generated Step 1 prefab did not validate:\n" + string.Join("\n", errors));
                }

                character.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(character, CharacterPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(character);
            }
        }

        private static void CreateGripHarnessPrefab(GripProfile profile)
        {
            var root = new GameObject("DualHandGripHarness");
            root.SetActive(false);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var forceQueue = root.AddComponent<PhysicsForceQueue>();
                forceQueue.Initialize(coordinator, 32);
                var diagnostics = root.AddComponent<PhysicsDiagnosticsHub>();
                var registry = root.AddComponent<GripTargetRegistry>();
                registry.ConfigureDiagnostics(diagnostics);
                var ignoreRegistry = root.AddComponent<CollisionIgnoreRegistry>();
                var dualCoordinator = root.AddComponent<DualGripCoordinator>();
                dualCoordinator.Configure(coordinator, diagnostics, 2490);

                CreateHarnessHand(
                    "LeftHand",
                    HandSide.Left,
                    new Vector3(-0.24f, 1f, 0f),
                    2501,
                    root.transform,
                    profile,
                    coordinator,
                    diagnostics,
                    registry,
                    ignoreRegistry,
                    dualCoordinator);
                CreateHarnessHand(
                    "RightHand",
                    HandSide.Right,
                    new Vector3(0.24f, 1f, 0f),
                    2502,
                    root.transform,
                    profile,
                    coordinator,
                    diagnostics,
                    registry,
                    ignoreRegistry,
                    dualCoordinator);

                var targetObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                targetObject.name = "TwentyKilogramGripTarget";
                targetObject.transform.SetParent(root.transform, false);
                targetObject.transform.localPosition = new Vector3(0f, 1f, 0f);
                targetObject.transform.localScale = new Vector3(0.4f, 0.2f, 0.2f);
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.mass = 20f;
                targetBody.useGravity = false;
                targetBody.linearDamping = 1f;
                targetBody.angularDamping = 2f;
                var targetCollider = targetObject.GetComponent<BoxCollider>();
                var policy = new GripPolicy(
                    true,
                    true,
                    true,
                    false,
                    false,
                    true,
                    50f,
                    10,
                    1f,
                    1f);
                var grippable = targetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    2001UL,
                    targetBody,
                    new Collider[] { targetCollider },
                    in policy,
                    targetConstraintGroupId: 2001UL,
                    targetRegistry: registry);

                root.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, GripHarnessPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreateHarnessHand(
            string name,
            HandSide side,
            Vector3 localPosition,
            int registrationId,
            Transform parent,
            GripProfile profile,
            PhysicsTickCoordinator coordinator,
            PhysicsDiagnosticsHub diagnostics,
            GripTargetRegistry registry,
            CollisionIgnoreRegistry ignoreRegistry,
            DualGripCoordinator dualCoordinator)
        {
            var handObject = new GameObject(name);
            handObject.transform.SetParent(parent, false);
            handObject.transform.localPosition = localPosition;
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

            var anchor = CreateChild("GripAnchor", handObject.transform);
            var adapter = handObject.AddComponent<GripConstraintAdapter>();
            adapter.Configure(body, joint, anchor, coordinator);
            var scanner = handObject.AddComponent<GripTargetScanner>();
            scanner.Configure(registry, profile, diagnostics);
            var validator = handObject.AddComponent<GripAuthorityValidator>();
            validator.Configure(
                registry,
                profile,
                coordinator,
                new Rigidbody[] { body });
            var controller = handObject.AddComponent<HandGripController>();
            controller.Configure(
                side,
                body,
                anchor,
                new Collider[] { collider },
                profile,
                scanner,
                validator,
                adapter,
                registry,
                ignoreRegistry,
                dualCoordinator,
                coordinator,
                diagnostics,
                registrationId);
        }

        private static Transform CreateChild(string name, Transform parent)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static Rigidbody CreateBody(
            string name,
            Transform parent,
            Vector3 localPosition,
            float mass,
            float height,
            float radius,
            RagdollTuningProfile tuningProfile)
        {
            var bodyObject = new GameObject(name);
            bodyObject.transform.SetParent(parent, false);
            bodyObject.transform.localPosition = localPosition;
            var collider = bodyObject.AddComponent<CapsuleCollider>();
            collider.height = height;
            collider.radius = radius;
            var body = bodyObject.AddComponent<Rigidbody>();
            body.mass = mass;
            body.linearDamping = 0.2f;
            body.angularDamping = 2f;
            body.maxAngularVelocity = tuningProfile.MaximumAngularVelocity;
            body.maxDepenetrationVelocity = tuningProfile.MaximumDepenetrationVelocity;
            body.solverIterations = tuningProfile.SolverIterations;
            body.solverVelocityIterations = tuningProfile.SolverVelocityIterations;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            return body;
        }

        private static ConfigurableJoint ConfigureSpineJoint(Rigidbody chest, Rigidbody pelvis)
        {
            var joint = chest.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = pelvis;
            joint.autoConfigureConnectedAnchor = false;
            joint.anchor = new Vector3(0f, -0.45f, 0f);
            joint.connectedAnchor = new Vector3(0f, 0.45f, 0f);
            joint.axis = Vector3.right;
            joint.secondaryAxis = Vector3.up;
            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;
            SetAngularLimits(joint, 35f);
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.enableCollision = false;
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.05f;
            joint.projectionAngle = 10f;
            return joint;
        }

        private static RagdollBoneAuthoring CreateEntry(
            int boneId,
            int parentIndex,
            Transform target,
            Rigidbody body,
            ConfigurableJoint joint,
            BoneDriveProfile profile)
        {
            var entry = new RagdollBoneAuthoring();
            entry.Configure(boneId, parentIndex, target, body, joint, profile);
            return entry;
        }

        private static void SetAngularLimits(ConfigurableJoint joint, float degrees)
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

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            var slash = path.LastIndexOf('/');
            var parent = path.Substring(0, slash);
            var folderName = path.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }
    }
}
