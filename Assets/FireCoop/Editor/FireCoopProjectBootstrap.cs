using System;
using System.Linq;
using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using FireCoop.Surface;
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
        private const string HoseProfilePath = SettingsFolder + "/DefaultHoseProfile.asset";
        private const string HoseHarnessPrefabPath = PrefabsFolder + "/HoseNozzleHarness.prefab";
        private const string SurfaceMaterialsFolder =
            "Assets/FireCoop/Surface/Materials";
        private const string SurfaceMaterialSetPath =
            SettingsFolder + "/DefaultSurfaceMaterialSet.asset";
        private const string SurfaceProfilePath =
            SettingsFolder + "/DefaultSurfaceProfile.asset";
        private const string SurfaceHarnessPrefabPath =
            PrefabsFolder + "/WetSurfaceHarness.prefab";
        private const string NetworkProfilePath =
            SettingsFolder + "/DefaultNetworkPhysicsProfile.asset";
        private const string NetworkHarnessPrefabPath =
            PrefabsFolder + "/NetworkPhysicsHarness.prefab";
        private const string DrySurfaceMaterialPath =
            SurfaceMaterialsFolder + "/SurfaceDry.physicMaterial";
        private const string DampSurfaceMaterialPath =
            SurfaceMaterialsFolder + "/SurfaceDamp.physicMaterial";
        private const string WetSurfaceMaterialPath =
            SurfaceMaterialsFolder + "/SurfaceWet.physicMaterial";
        private const string SaturatedSurfaceMaterialPath =
            SurfaceMaterialsFolder + "/SurfaceSaturated.physicMaterial";
        private const string AgentSurfaceMaterialPath =
            SurfaceMaterialsFolder + "/SurfaceAgent.physicMaterial";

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

        [MenuItem("FireCoop/Bootstrap/Create Step 3 Assets")]
        public static void CreateStep3Assets()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(PrefabsFolder);

            var gripProfile = LoadOrCreateAsset<GripProfile>(GripProfilePath);
            var hoseProfile = LoadOrCreateAsset<HoseProfile>(HoseProfilePath);
            EditorUtility.SetDirty(gripProfile);
            EditorUtility.SetDirty(hoseProfile);
            CreateHoseHarnessPrefab(gripProfile, hoseProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[HARNESS_STEP3] Created profile and prefab: " +
                $"{HoseProfilePath}, {HoseHarnessPrefabPath}");
        }

        [MenuItem("FireCoop/Bootstrap/Create Step 4 Assets")]
        public static void CreateStep4Assets()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(PrefabsFolder);
            EnsureFolder(SurfaceMaterialsFolder);

            var dryMaterial = LoadOrCreatePhysicsMaterial(
                DrySurfaceMaterialPath,
                "SurfaceDry",
                0.65f,
                0.50f);
            var dampMaterial = LoadOrCreatePhysicsMaterial(
                DampSurfaceMaterialPath,
                "SurfaceDamp",
                0.25f,
                0.18f);
            var wetMaterial = LoadOrCreatePhysicsMaterial(
                WetSurfaceMaterialPath,
                "SurfaceWet",
                0.06f,
                0.04f);
            var saturatedMaterial = LoadOrCreatePhysicsMaterial(
                SaturatedSurfaceMaterialPath,
                "SurfaceSaturated",
                0.04f,
                0.025f);
            var agentMaterial = LoadOrCreatePhysicsMaterial(
                AgentSurfaceMaterialPath,
                "SurfaceAgent",
                0.10f,
                0.06f);

            var materialSet = LoadOrCreateAsset<SurfaceMaterialSet>(
                SurfaceMaterialSetPath);
            materialSet.Configure(
                dryMaterial,
                dampMaterial,
                wetMaterial,
                saturatedMaterial,
                agentMaterial);
            EditorUtility.SetDirty(materialSet);

            var surfaceProfile = LoadOrCreateAsset<SurfaceProfile>(
                SurfaceProfilePath);
            surfaceProfile.Configure(
                materialSet,
                waterAbsorption: 1f,
                foamAbsorption: 0.75f,
                agentAbsorption: 0.6f,
                unknownAbsorption: 0f,
                maxDosePerTick: 0.25f,
                evaporationRate: 0.01f,
                drainRate: 0.015f,
                tickDivisor: 3,
                replicationThreshold: 0.02f,
                tileWarningThreshold: 2f,
                startingWetness: 0f,
                restoreMaterialOnDisable: true,
                enableContactModification: false,
                version: 1);
            EditorUtility.SetDirty(surfaceProfile);

            var hoseProfile = LoadOrCreateAsset<HoseProfile>(HoseProfilePath);
            CreateWetSurfaceHarnessPrefab(surfaceProfile, hoseProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                "[HARNESS_STEP4] Created materials, profile, and prefab: " +
                $"{SurfaceMaterialSetPath}, {SurfaceProfilePath}, " +
                $"{SurfaceHarnessPrefabPath}");
        }

        [MenuItem("FireCoop/Bootstrap/Create Step 5 Assets")]
        public static void CreateStep5Assets()
        {
            EnsureFolder(SettingsFolder);
            EnsureFolder(PrefabsFolder);

            var networkProfile = LoadOrCreateAsset<NetworkPhysicsProfile>(
                NetworkProfilePath);
            networkProfile.ConfigureForTests();
            EditorUtility.SetDirty(networkProfile);
            CreateNetworkHarnessPrefab(networkProfile);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                "[HARNESS_STEP5] Created profile and prefab: " +
                $"{NetworkProfilePath}, {NetworkHarnessPrefabPath}");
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

        private static PhysicsMaterial LoadOrCreatePhysicsMaterial(
            string path,
            string materialName,
            float staticFriction,
            float dynamicFriction)
        {
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial(materialName);
                AssetDatabase.CreateAsset(material, path);
            }

            material.name = materialName;
            material.staticFriction = staticFriction;
            material.dynamicFriction = dynamicFriction;
            material.bounciness = 0f;
            material.frictionCombine = PhysicsMaterialCombine.Multiply;
            material.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(material);
            return material;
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

        private static void CreateHoseHarnessPrefab(
            GripProfile gripProfile,
            HoseProfile hoseProfile)
        {
            var root = new GameObject("HoseNozzleHarness");
            root.SetActive(false);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var forceQueue = root.AddComponent<PhysicsForceQueue>();
                forceQueue.Initialize(coordinator, 128);
                var diagnostics = root.AddComponent<PhysicsDiagnosticsHub>();
                var gripRegistry = root.AddComponent<GripTargetRegistry>();
                gripRegistry.ConfigureDiagnostics(diagnostics);
                var ignoreRegistry = root.AddComponent<CollisionIgnoreRegistry>();
                var dualCoordinator = root.AddComponent<DualGripCoordinator>();
                dualCoordinator.Configure(coordinator, diagnostics, 3490);
                var receiverRegistry = root.AddComponent<FluidReceiverRegistry>();
                receiverRegistry.ConfigureDiagnostics(diagnostics);

                CreateHarnessHand(
                    "LeftHand",
                    HandSide.Left,
                    new Vector3(-0.25f, 1f, 0f),
                    3501,
                    root.transform,
                    gripProfile,
                    coordinator,
                    diagnostics,
                    gripRegistry,
                    ignoreRegistry,
                    dualCoordinator);
                CreateHarnessHand(
                    "RightHand",
                    HandSide.Right,
                    new Vector3(0.25f, 1f, 0f),
                    3502,
                    root.transform,
                    gripProfile,
                    coordinator,
                    diagnostics,
                    gripRegistry,
                    ignoreRegistry,
                    dualCoordinator);

                var nozzleObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
                nozzleObject.name = "DynamicNozzle";
                nozzleObject.transform.SetParent(root.transform, false);
                nozzleObject.transform.localPosition = new Vector3(0f, 1f, 0f);
                nozzleObject.transform.localScale = new Vector3(0.35f, 0.22f, 0.8f);
                var nozzleBody = nozzleObject.AddComponent<Rigidbody>();
                nozzleBody.mass = 2f;
                nozzleBody.useGravity = false;
                nozzleBody.linearDamping = 0.5f;
                nozzleBody.angularDamping = 1.5f;
                nozzleBody.maxAngularVelocity = 30f;
                nozzleBody.solverIterations = 16;
                nozzleBody.solverVelocityIterations = 8;
                nozzleBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var nozzleCollider = nozzleObject.GetComponent<BoxCollider>();
                var outlet = CreateChild("Outlet", nozzleObject.transform);
                outlet.localPosition = new Vector3(0f, 0.12f, 0.5f);

                var leftGripPoint = CreateChild("LeftGripPoint", nozzleObject.transform);
                leftGripPoint.localPosition = new Vector3(-0.2f, 0f, -0.08f);
                var leftPoint = new GripPoint();
                leftPoint.Configure(leftGripPoint, nozzleCollider, 1, 0, Vector3.up);
                var rightGripPoint = CreateChild("RightGripPoint", nozzleObject.transform);
                rightGripPoint.localPosition = new Vector3(0.2f, 0f, -0.08f);
                var rightPoint = new GripPoint();
                rightPoint.Configure(rightGripPoint, nozzleCollider, 2, 0, Vector3.up);

                var gripPolicy = new GripPolicy(
                    true,
                    true,
                    true,
                    false,
                    false,
                    true,
                    20f,
                    20,
                    1f,
                    1f);
                var grippable = nozzleObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    3001UL,
                    nozzleBody,
                    new Collider[] { nozzleCollider },
                    in gripPolicy,
                    new[] { leftPoint, rightPoint },
                    3001UL,
                    gripRegistry);

                var pressure = nozzleObject.AddComponent<HosePressureController>();
                pressure.Configure(
                    hoseProfile,
                    coordinator,
                    diagnostics,
                    HoseConnectionState.Connected,
                    3510);
                var nozzle = nozzleObject.AddComponent<HoseNozzle>();
                nozzle.Configure(
                    3001UL,
                    nozzleBody,
                    outlet,
                    pressure,
                    grippable,
                    diagnostics,
                    forceQueue,
                    coordinator,
                    3001,
                    13001,
                    3515);
                var recoil = nozzleObject.AddComponent<HoseNozzleRecoil>();
                recoil.Configure(nozzle, hoseProfile, coordinator, diagnostics, 3511);
                var caster = nozzleObject.AddComponent<FluidJetGameplayCaster>();
                caster.Configure(
                    nozzle,
                    hoseProfile,
                    receiverRegistry,
                    coordinator,
                    diagnostics,
                    FluidType.Water,
                    3512);
                var gripAdapter = nozzleObject.AddComponent<HoseNozzleGrippableAdapter>();
                gripAdapter.Configure(nozzle, grippable);
                var line = nozzleObject.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.startWidth = 0.03f;
                line.endWidth = 0.01f;
                line.enabled = false;
                var vfx = nozzleObject.AddComponent<FluidJetVfxPresenter>();
                vfx.Configure(caster, line);

                var optionalChain = CreateOptionalHoseChain(
                    root.transform,
                    nozzleBody,
                    hoseProfile,
                    coordinator,
                    diagnostics);
                var safety = nozzleObject.AddComponent<HoseSafetyMonitor>();
                safety.Configure(
                    pressure,
                    nozzle,
                    recoil,
                    optionalChain,
                    forceQueue,
                    coordinator,
                    diagnostics,
                    3514);

                CreateFluidReceiverProbe(root.transform, receiverRegistry);

                root.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, HoseHarnessPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreateWetSurfaceHarnessPrefab(
            SurfaceProfile surfaceProfile,
            HoseProfile hoseProfile)
        {
            var root = new GameObject("WetSurfaceHarness");
            root.SetActive(false);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var forceQueue = root.AddComponent<PhysicsForceQueue>();
                forceQueue.Initialize(coordinator, 128);
                var diagnostics = root.AddComponent<PhysicsDiagnosticsHub>();
                var receiverRegistry = root.AddComponent<FluidReceiverRegistry>();
                receiverRegistry.ConfigureDiagnostics(diagnostics);
                var surfaceScheduler = root.AddComponent<SurfaceUpdateScheduler>();
                surfaceScheduler.Configure(coordinator, diagnostics, 4510);

                CreateWetSurfaceHarnessNozzle(
                    root.transform,
                    hoseProfile,
                    receiverRegistry,
                    coordinator,
                    forceQueue,
                    diagnostics);
                var surfaces = CreateWetSurfaceTileGrid(
                    root.transform,
                    surfaceProfile,
                    surfaceScheduler,
                    receiverRegistry,
                    diagnostics);
                var surfaceSafety = root.AddComponent<SurfaceSafetyMonitor>();
                surfaceSafety.Configure(
                    surfaces,
                    coordinator,
                    diagnostics,
                    4511,
                    60,
                    4,
                    2);
                CreateSurfaceSlideLanes(root.transform, surfaceProfile.MaterialSet);

                var validation = SurfaceFrictionValidator.ValidateSurfaces(surfaces);
                var errors = validation.Issues
                    .Where(issue => issue.Severity == SurfaceValidationSeverity.Error)
                    .Select(issue => $"{issue.Code}: {issue.Message}")
                    .ToArray();
                if (errors.Length > 0)
                {
                    throw new InvalidOperationException(
                        "Generated Step 4 prefab did not validate:\n" +
                        string.Join("\n", errors));
                }

                root.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, SurfaceHarnessPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreateNetworkHarnessPrefab(NetworkPhysicsProfile networkProfile)
        {
            var root = new GameObject("NetworkPhysicsHarness");
            root.SetActive(false);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                coordinator.SetSimulationAuthority(true);
                var diagnostics = root.AddComponent<PhysicsDiagnosticsHub>();
                var serverAuthority = root.AddComponent<ServerPhysicsAuthority>();
                var bootstrap = root.AddComponent<NetworkPhysicsHarnessBootstrap>();
                bootstrap.Configure(
                    networkProfile,
                    coordinator,
                    serverAuthority,
                    diagnostics,
                    20260720UL,
                    4,
                    true,
                    5500);

                var serverIdentity = root.AddComponent<NetworkStableId>();
                if (!serverIdentity.ConfigureForTests(5000UL, 1U))
                {
                    throw new InvalidOperationException(
                        "Step 5 server stable ID configuration failed.");
                }

                for (var i = 0; i < 4; i++)
                {
                    var proxy = new GameObject($"LogicalClientProxy_{i + 1}");
                    proxy.transform.SetParent(root.transform, false);
                    proxy.transform.localPosition = new Vector3(i * 1.5f, 1f, 0f);
                    var body = proxy.AddComponent<Rigidbody>();
                    body.useGravity = false;
                    body.isKinematic = true;
                    body.interpolation = RigidbodyInterpolation.None;
                    proxy.AddComponent<CapsuleCollider>();
                    var identity = proxy.AddComponent<NetworkStableId>();
                    if (!identity.ConfigureForTests((ulong)(5101 + i), 1U))
                    {
                        throw new InvalidOperationException(
                            $"Step 5 client {i + 1} stable ID configuration failed.");
                    }
                }

                root.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, NetworkHarnessPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreateWetSurfaceHarnessNozzle(
            Transform parent,
            HoseProfile hoseProfile,
            FluidReceiverRegistry receiverRegistry,
            PhysicsTickCoordinator coordinator,
            PhysicsForceQueue forceQueue,
            PhysicsDiagnosticsHub diagnostics)
        {
            var nozzleObject = new GameObject("FreeWetLabNozzle");
            nozzleObject.transform.SetParent(parent, false);
            nozzleObject.transform.localPosition = new Vector3(0f, 1.25f, 0f);
            var collider = nozzleObject.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.25f, 0.2f, 0.8f);
            var body = nozzleObject.AddComponent<Rigidbody>();
            body.mass = 2f;
            body.useGravity = false;
            body.linearDamping = 0.5f;
            body.angularDamping = 1.5f;
            body.maxAngularVelocity = 30f;
            body.solverIterations = 16;
            body.solverVelocityIterations = 8;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var outlet = CreateChild("Outlet", nozzleObject.transform);
            outlet.localPosition = new Vector3(0f, 0f, 0.5f);
            outlet.localRotation = Quaternion.Euler(18f, 0f, 0f);
            var pressure = nozzleObject.AddComponent<HosePressureController>();
            pressure.Configure(
                hoseProfile,
                coordinator,
                diagnostics,
                HoseConnectionState.Connected,
                4520);
            var nozzle = nozzleObject.AddComponent<HoseNozzle>();
            nozzle.Configure(
                4501UL,
                body,
                outlet,
                pressure,
                null,
                diagnostics,
                forceQueue,
                coordinator,
                14501,
                24501,
                4521);
            var recoil = nozzleObject.AddComponent<HoseNozzleRecoil>();
            recoil.Configure(nozzle, hoseProfile, coordinator, diagnostics, 4522);
            var caster = nozzleObject.AddComponent<FluidJetGameplayCaster>();
            caster.Configure(
                nozzle,
                hoseProfile,
                receiverRegistry,
                coordinator,
                diagnostics,
                FluidType.Water,
                4523);
            var line = nozzleObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.startWidth = 0.03f;
            line.endWidth = 0.01f;
            line.enabled = false;
            var vfx = nozzleObject.AddComponent<FluidJetVfxPresenter>();
            vfx.Configure(caster, line);
            var safety = nozzleObject.AddComponent<HoseSafetyMonitor>();
            safety.Configure(
                pressure,
                nozzle,
                recoil,
                null,
                forceQueue,
                coordinator,
                diagnostics,
                4524);
        }

        private static WettableSurface[] CreateWetSurfaceTileGrid(
            Transform parent,
            SurfaceProfile profile,
            SurfaceUpdateScheduler scheduler,
            FluidReceiverRegistry receiverRegistry,
            PhysicsDiagnosticsHub diagnostics)
        {
            const int columns = 4;
            const int rows = 2;
            const float tileSize = 1f;
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "SeamlessWetFloorVisual";
            visual.transform.SetParent(parent, false);
            visual.transform.localPosition = new Vector3(0f, -0.05f, 4f);
            visual.transform.localScale = new Vector3(
                columns * tileSize,
                0.1f,
                rows * tileSize);
            UnityEngine.Object.DestroyImmediate(visual.GetComponent<Collider>());

            var tileRoot = CreateChild("WettableColliderTiles_1m", parent);
            var surfaces = new WettableSurface[columns * rows];
            for (var row = 0; row < rows; row++)
            {
                for (var column = 0; column < columns; column++)
                {
                    var index = row * columns + column;
                    var tile = new GameObject($"WetTile_{index + 1:000}");
                    tile.transform.SetParent(tileRoot, false);
                    tile.transform.localPosition = new Vector3(
                        (column - (columns - 1) * 0.5f) * tileSize,
                        -0.05f,
                        4f + (row - (rows - 1) * 0.5f) * tileSize);
                    var tileCollider = tile.AddComponent<BoxCollider>();
                    tileCollider.size = new Vector3(tileSize, 0.1f, tileSize);
                    tileCollider.sharedMaterial = profile.MaterialSet.DryMaterial;
                    var surface = tile.AddComponent<WettableSurface>();
                    surface.Configure(
                        4601UL + (ulong)index,
                        tileCollider,
                        profile,
                        scheduler,
                        diagnostics);
                    var binding = tile.AddComponent<FluidReceiverBinding>();
                    binding.Configure(
                        surface,
                        new Collider[] { tileCollider },
                        new[] { index + 1 },
                        receiverRegistry);
                    surfaces[index] = surface;
                }
            }

            return surfaces;
        }

        private static void CreateSurfaceSlideLanes(
            Transform parent,
            SurfaceMaterialSet materialSet)
        {
            var laneRoot = CreateChild("DryDampWetSlideRamps", parent);
            CreateSurfaceSlideLane(
                laneRoot,
                "DrySlideRamp",
                -3f,
                materialSet.DryMaterial,
                materialSet.AgentMaterial);
            CreateSurfaceSlideLane(
                laneRoot,
                "DampSlideRamp",
                0f,
                materialSet.DampMaterial,
                materialSet.AgentMaterial);
            CreateSurfaceSlideLane(
                laneRoot,
                "WetSlideRamp",
                3f,
                materialSet.WetMaterial,
                materialSet.AgentMaterial);
        }

        private static void CreateSurfaceSlideLane(
            Transform parent,
            string name,
            float x,
            PhysicsMaterial surfaceMaterial,
            PhysicsMaterial contactMaterial)
        {
            var ramp = new GameObject(name);
            ramp.transform.SetParent(parent, false);
            ramp.transform.localPosition = new Vector3(x, 0.35f, 8f);
            ramp.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
            var rampCollider = ramp.AddComponent<BoxCollider>();
            rampCollider.size = new Vector3(2f, 0.2f, 6f);
            rampCollider.sharedMaterial = surfaceMaterial;

            var prop = new GameObject(name + "_Prop");
            prop.transform.SetParent(parent, false);
            prop.transform.localPosition = new Vector3(x, 1f, 6f);
            var propCollider = prop.AddComponent<BoxCollider>();
            propCollider.size = Vector3.one * 0.5f;
            propCollider.sharedMaterial = contactMaterial;
            var body = prop.AddComponent<Rigidbody>();
            body.mass = 1f;
            body.useGravity = true;
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            body.isKinematic = false;
            body.constraints = RigidbodyConstraints.FreezeRotation;
        }

        private static HoseChainController CreateOptionalHoseChain(
            Transform parent,
            Rigidbody nozzleBody,
            HoseProfile profile,
            PhysicsTickCoordinator coordinator,
            PhysicsDiagnosticsHub diagnostics)
        {
            var chainRoot = CreateChild("OptionalHoseChain_DisabledByDefault", parent);
            chainRoot.gameObject.SetActive(false);
            var count = profile.HoseSegmentCount;
            var bodies = new Rigidbody[count];
            var colliders = new Collider[count];
            var joints = new ConfigurableJoint[count - 1];
            ConfigurableJoint attachmentJoint = null;
            for (var i = 0; i < count; i++)
            {
                var segmentObject = new GameObject($"Segment_{i + 1:00}");
                segmentObject.transform.SetParent(chainRoot, false);
                segmentObject.transform.localPosition = new Vector3(
                    0f,
                    1f,
                    -0.7f - 0.6f * i);
                var collider = segmentObject.AddComponent<CapsuleCollider>();
                collider.direction = 2;
                collider.radius = 0.08f;
                collider.height = 0.6f;
                var body = segmentObject.AddComponent<Rigidbody>();
                body.mass = profile.HoseSegmentMass;
                body.linearDamping = 0.2f;
                body.angularDamping = 1f;
                body.solverIterations = profile.HoseSegmentSolverIterations;
                body.solverVelocityIterations = profile.HoseSegmentSolverVelocityIterations;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                bodies[i] = body;
                colliders[i] = collider;

                var joint = segmentObject.AddComponent<ConfigurableJoint>();
                joint.connectedBody = i == 0 ? nozzleBody : bodies[i - 1];
                joint.autoConfigureConnectedAnchor = false;
                joint.anchor = new Vector3(0f, 0f, 0.3f);
                var worldAnchor = joint.transform.TransformPoint(joint.anchor);
                joint.connectedAnchor = joint.connectedBody.transform.InverseTransformPoint(
                    worldAnchor);
                joint.xMotion = ConfigurableJointMotion.Locked;
                joint.yMotion = ConfigurableJointMotion.Locked;
                joint.zMotion = ConfigurableJointMotion.Locked;
                joint.angularXMotion = ConfigurableJointMotion.Limited;
                joint.angularYMotion = ConfigurableJointMotion.Limited;
                joint.angularZMotion = ConfigurableJointMotion.Limited;
                SetAngularLimits(joint, profile.HoseSegmentAngularLimitDegrees);
                joint.rotationDriveMode = RotationDriveMode.Slerp;
                var drive = joint.slerpDrive;
                drive.positionSpring = profile.HoseSegmentSpring;
                drive.positionDamper = profile.HoseSegmentDamper;
                drive.maximumForce = profile.HoseSegmentMaximumForce;
                joint.slerpDrive = drive;
                joint.enableCollision = false;
                joint.projectionMode = JointProjectionMode.PositionAndRotation;
                joint.projectionDistance = 0.05f;
                joint.projectionAngle = 10f;
                if (i > 0)
                {
                    joints[i - 1] = joint;
                }
                else
                {
                    attachmentJoint = joint;
                }
            }

            var controller = chainRoot.gameObject.AddComponent<HoseChainController>();
            controller.Configure(
                profile,
                bodies,
                joints,
                colliders,
                coordinator,
                diagnostics,
                3513,
                attachmentJoint);
            var line = chainRoot.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.startWidth = 0.1f;
            line.endWidth = 0.1f;
            line.enabled = false;
            var presenter = chainRoot.gameObject.AddComponent<HoseChainSplinePresenter>();
            presenter.Configure(controller, line, 4);
            chainRoot.gameObject.SetActive(profile.HoseChainEnabled);
            return controller;
        }

        private static void CreateFluidReceiverProbe(
            Transform parent,
            FluidReceiverRegistry registry)
        {
            var receiverObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            receiverObject.name = "FluidReceiverProbe";
            receiverObject.transform.SetParent(parent, false);
            receiverObject.transform.localPosition = new Vector3(0f, 1f, 6f);
            receiverObject.transform.localScale = new Vector3(3f, 3f, 0.2f);
            var receiverCollider = receiverObject.GetComponent<BoxCollider>();
            var receiver = receiverObject.AddComponent<FluidReceiverProbe>();
            receiver.Configure(4001UL);
            var binding = receiverObject.AddComponent<FluidReceiverBinding>();
            binding.Configure(
                receiver,
                new Collider[] { receiverCollider },
                new[] { 1 },
                registry);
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
