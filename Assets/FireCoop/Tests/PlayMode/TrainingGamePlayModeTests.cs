using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FireCoop.Game;
using FireCoop.Hose;
using FireCoop.Physics;
using FireCoop.Surface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FireCoop.Tests.PlayMode
{
    public sealed class TrainingGamePlayModeTests
    {
        private const string GameScenePath =
            "Assets/FireCoop/Scenes/FireCoopTrainingGame.unity";
        private const int ReadyFrameBudget = 300;

        private Scene gameScene;
        private float originalFixedDeltaTime;
        private float originalTimeScale;
        private bool originalRunInBackground;
        private bool originalFog;
        private Color originalFogColor;
        private FogMode originalFogMode;
        private float originalFogDensity;
        private UnityEngine.Rendering.AmbientMode originalAmbientMode;
        private Color originalAmbientLight;
        private float originalAmbientIntensity;
        private CursorLockMode originalCursorLockMode;
        private bool originalCursorVisible;
        private bool capturedGlobalSettings;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (gameScene.IsValid() && gameScene.isLoaded)
            {
                var unload = SceneManager.UnloadSceneAsync(gameScene);
                if (unload != null)
                {
                    while (!unload.isDone)
                    {
                        yield return null;
                    }
                }
            }

            gameScene = default;
            yield return null;
            Assert.That(PhysicsTickCoordinator.Instance, Is.Null);
            Assert.That(PhysicsForceQueue.Instance, Is.Null);
            Assert.That(FluidReceiverRegistry.Instance, Is.Null);
            Assert.That(SurfaceUpdateScheduler.Instance, Is.Null);
            if (capturedGlobalSettings)
            {
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalFixedDeltaTime));
                Assert.That(Time.timeScale, Is.EqualTo(originalTimeScale));
                Assert.That(
                    Application.runInBackground,
                    Is.EqualTo(originalRunInBackground));
                Assert.That(RenderSettings.fog, Is.EqualTo(originalFog));
                Assert.That(RenderSettings.fogColor, Is.EqualTo(originalFogColor));
                Assert.That(RenderSettings.fogMode, Is.EqualTo(originalFogMode));
                Assert.That(RenderSettings.fogDensity, Is.EqualTo(originalFogDensity));
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(originalAmbientMode));
                Assert.That(RenderSettings.ambientLight, Is.EqualTo(originalAmbientLight));
                Assert.That(
                    RenderSettings.ambientIntensity,
                    Is.EqualTo(originalAmbientIntensity));
                Assert.That(Cursor.lockState, Is.EqualTo(originalCursorLockMode));
                Assert.That(Cursor.visible, Is.EqualTo(originalCursorVisible));
            }
        }

        [Test]
        public void FirefighterCustomization_SerializesAndSanitizesVersionedData()
        {
            var appearance = FirefighterCustomizationCatalog.GetPreset(5);
            appearance.bodyStyleIndex = 999;
            appearance.skinToneIndex = -20;
            appearance.customized = true;

            var json = FirefighterCustomizationStore.Serialize(appearance);
            Assert.That(
                FirefighterCustomizationStore.TryDeserialize(
                    json,
                    out var restored),
                Is.True);
            Assert.That(
                restored.bodyStyleIndex,
                Is.EqualTo(FirefighterCustomizationCatalog.BodyStyleCount - 1));
            Assert.That(restored.skinToneIndex, Is.Zero);
            Assert.That(restored.customized, Is.True);
            Assert.That(
                FirefighterCustomizationStore.TryDeserialize(
                    "{\"version\":999}",
                    out var incompatible),
                Is.False);
            Assert.That(
                incompatible.Signature,
                Is.EqualTo(
                    FirefighterCustomizationCatalog.DefaultAppearance.Signature));
            Assert.That(
                FirefighterCustomizationStore.TryDeserialize(
                    "{\"version\":1}",
                    out var incomplete),
                Is.False);
            Assert.That(
                incomplete.Signature,
                Is.EqualTo(
                    FirefighterCustomizationCatalog.DefaultAppearance.Signature));
            Assert.That(
                FirefighterCustomizationStore.TryDeserialize(
                    "not valid json",
                    out var corrupted),
                Is.False);
            Assert.That(
                corrupted.Signature,
                Is.EqualTo(
                    FirefighterCustomizationCatalog.DefaultAppearance.Signature));

            var isolatedKey =
                $"FireCoop.Tests.CharacterCustomization.{Guid.NewGuid():N}";
            try
            {
                FirefighterCustomizationStore.Save(restored, isolatedKey);
                var loaded = FirefighterCustomizationStore.Load(isolatedKey);
                Assert.That(loaded.Signature, Is.EqualTo(restored.Signature));
                Assert.That(loaded.customized, Is.True);
            }
            finally
            {
                FirefighterCustomizationStore.Delete(isolatedKey);
            }
        }

        [UnityTest]
        public IEnumerator InvalidConfiguration_RestoresGlobalStateImmediately()
        {
            CaptureGlobalSettings();
            LogAssert.Expect(
                LogType.Error,
                "[FIRECOOP_GAME] TRAINING_GAME_CONFIGURATION_INVALID");
            var invalidObject = new GameObject("Invalid Training Game");
            var invalidRunner = invalidObject.AddComponent<FireCoopTrainingGame>();

            Assert.That(invalidRunner.enabled, Is.False);
            Assert.That(invalidRunner.IsReady, Is.False);
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalFixedDeltaTime));
            Assert.That(Time.timeScale, Is.EqualTo(originalTimeScale));
            Assert.That(
                Application.runInBackground,
                Is.EqualTo(originalRunInBackground));
            Assert.That(RenderSettings.fog, Is.EqualTo(originalFog));
            Assert.That(Cursor.lockState, Is.EqualTo(originalCursorLockMode));
            Assert.That(Cursor.visible, Is.EqualTo(originalCursorVisible));

            UnityEngine.Object.Destroy(invalidObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ApartmentCivilianInteractionCandidates_AreReachable()
        {
            CaptureGlobalSettings();
            var load = SceneManager.LoadSceneAsync(GameScenePath, LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            gameScene = SceneManager.GetSceneByPath(GameScenePath);
            var runner = gameScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                .Single();
            var frameCount = 0;
            while (!runner.IsReady && runner.enabled && frameCount++ < ReadyFrameBudget)
            {
                yield return null;
            }

            Assert.That(runner.IsReady, Is.True, runner.LastError);
            for (var civilianIndex = 0;
                 civilianIndex < runner.RescueCivilians.Length;
                 civilianIndex++)
            {
                var civilian = runner.RescueCivilians[civilianIndex];
                runner.MovePlayerForTests(
                    runner.CivilianApproachPositionsForTests[civilianIndex]);
                for (var settleFrame = 0; settleFrame < 4; settleFrame++)
                {
                    runner.AimAtForTests(civilian.InteractionPoint);
                    yield return null;
                }

                Assert.That(runner.TryInteractForTests(), Is.False);
                var interactionOrigin = runner.PlayerPositionForTests +
                                        Vector3.up * 1.15f;
                var toCivilian = civilian.InteractionPoint - interactionOrigin;
                var interactionFacing = Vector3.Dot(
                    runner.VisualNozzleForwardForTests,
                    toCivilian.normalized);
                var hasBlocker = UnityEngine.Physics.Raycast(
                    interactionOrigin,
                    toCivilian.normalized,
                    out var blocker,
                    Mathf.Max(0f, toCivilian.magnitude - 0.12f),
                    ~0,
                    QueryTriggerInteraction.Ignore);
                Assert.That(
                    runner.InteractionCivilianForTests,
                    Is.SameAs(civilian),
                    $"Civilian {civilianIndex + 1} is not visible from its doorway approach. " +
                    $"propCandidate={runner.InteractionPropForTests?.DisplayName ?? "none"} " +
                    $"player={runner.PlayerPositionForTests} target={civilian.InteractionPoint} " +
                    $"facing={interactionFacing:F3} " +
                    $"blocker={(hasBlocker ? blocker.collider.name : "none")}");
            }

            runner.enabled = false;
        }

        [UnityTest]
        public IEnumerator CivilianEvacuationRoutes_FitPlayerCapsuleThroughDoorsAndAvoidObstacles()
        {
            CaptureGlobalSettings();
            var load = SceneManager.LoadSceneAsync(GameScenePath, LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            gameScene = SceneManager.GetSceneByPath(GameScenePath);
            var runner = gameScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                .Single();
            var frameCount = 0;
            while (!runner.IsReady && runner.enabled && frameCount++ < ReadyFrameBudget)
            {
                yield return null;
            }

            Assert.That(runner.IsReady, Is.True, runner.LastError);
            for (var settleFrame = 0; settleFrame < 12; settleFrame++)
            {
                yield return new WaitForFixedUpdate();
            }

            UnityEngine.Physics.SyncTransforms();
            var playerController = runner
                .GetComponentsInChildren<CharacterController>(true)
                .Single();
            Assert.That(playerController.radius, Is.EqualTo(0.34f).Within(0.001f));
            Assert.That(playerController.height, Is.EqualTo(2.45f).Within(0.001f));
            Assert.That(playerController.center.y, Is.EqualTo(1.20f).Within(0.001f));
            Assert.That(playerController.skinWidth, Is.EqualTo(0.045f).Within(0.001f));

            var sceneColliders = gameScene
                .GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Collider>(true))
                .Where(collider => collider.enabled)
                .ToArray();
            Assert.That(
                sceneColliders.Any(collider => collider.attachedRigidbody == null),
                Is.True,
                "The route query must include apartment walls and door frames.");
            Assert.That(
                runner.HouseholdProps
                    .SelectMany(prop => prop.GetComponentsInChildren<Collider>(true))
                    .Any(collider =>
                        collider.enabled &&
                        collider.attachedRigidbody != null &&
                        !collider.attachedRigidbody.isKinematic),
                Is.True,
                "The route query must include settled dynamic household props.");

            var clearanceFailures = new List<string>();
            for (var civilianIndex = 0;
                 civilianIndex < runner.RescueCivilians.Length;
                 civilianIndex++)
            {
                clearanceFailures.AddRange(FindEvacuationRouteClearanceFailures(
                    runner,
                    playerController,
                    civilianIndex,
                    runner.CivilianApproachPositionsForTests[civilianIndex]));
            }

            Assert.That(
                clearanceFailures,
                Is.Empty,
                "Every evacuation segment must fit the padded player capsule through " +
                "real door openings while avoiding static walls and dynamic furniture. " +
                string.Join(" | ", clearanceFailures));

            runner.enabled = false;
        }

        [UnityTest]
        public IEnumerator PlayerFireContactDamage_RespectsExtinguishedStateGatesAndReset()
        {
            CaptureGlobalSettings();
            var load = SceneManager.LoadSceneAsync(GameScenePath, LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            gameScene = SceneManager.GetSceneByPath(GameScenePath);
            var runner = gameScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                .Single();
            var frameCount = 0;
            while (!runner.IsReady && runner.enabled && frameCount++ < ReadyFrameBudget)
            {
                yield return null;
            }

            Assert.That(runner.IsReady, Is.True, runner.LastError);
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));
            Assert.That(runner.PlayerHealth01, Is.EqualTo(1f));
            Assert.That(runner.PlayerIsDowned, Is.False);

            var fire = runner.FireTargets[0];
            var hazard = fire.GetComponent<SphereCollider>();
            Assert.That(hazard, Is.Not.Null);
            var playerController = runner
                .GetComponentsInChildren<CharacterController>(true)
                .Single();
            var hazardScale = hazard.transform.lossyScale;
            var hazardRadius = hazard.radius * Mathf.Max(
                Mathf.Abs(hazardScale.x),
                Mathf.Abs(hazardScale.y),
                Mathf.Abs(hazardScale.z));
            var playerScale = playerController.transform.lossyScale;
            var playerRadius = playerController.radius * Mathf.Max(
                Mathf.Abs(playerScale.x),
                Mathf.Abs(playerScale.z));
            var physicalContactDistance = hazardRadius +
                                          playerRadius +
                                          playerController.skinWidth;
            var outsidePosition = fire.transform.position +
                                  Vector3.back * (physicalContactDistance + 0.05f);
            outsidePosition.y = 0.05f;
            runner.MovePlayerForTests(outsidePosition);
            yield return null;

            Assert.That(runner.ActiveFireContactCountForTests, Is.Zero);
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));

            var contactPosition = fire.transform.position +
                                  Vector3.back * (physicalContactDistance + 0.01f);
            contactPosition.y = 0.05f;
            runner.MovePlayerForTests(contactPosition);
            var healthBeforeProductionFrame = runner.PlayerHealth;
            yield return null;

            Assert.That(runner.ActiveFireContactCountForTests, Is.EqualTo(1));
            Assert.That(runner.PlayerHealth, Is.LessThan(healthBeforeProductionFrame));

            runner.ResetMission();
            runner.MovePlayerForTests(contactPosition);
            runner.UpdatePlayerHealthForTests(0.5f);

            Assert.That(runner.ActiveFireContactCountForTests, Is.EqualTo(1));
            Assert.That(runner.ActiveFireExposureForTests, Is.EqualTo(1f));
            Assert.That(
                runner.PlayerHealth,
                Is.EqualTo(runner.PlayerMaxHealth - 9f).Within(0.001f));
            Assert.That(runner.FireDamagePulse01ForTests, Is.EqualTo(1f));

            var gatedHealth = runner.PlayerHealth;
            runner.OpenCustomizationForTests();
            Assert.That(runner.CustomizationOpenForTests, Is.True);
            runner.UpdatePlayerHealthForTests(1f);
            Assert.That(runner.PlayerHealth, Is.EqualTo(gatedHealth));
            runner.CancelCustomizationForTests();

            Assert.That(runner.SetSimulationAuthorityForTests(false), Is.True);
            Assert.That(runner.HasSimulationAuthorityForTests, Is.False);
            runner.UpdatePlayerHealthForTests(1f);
            Assert.That(runner.PlayerHealth, Is.EqualTo(gatedHealth));
            Assert.That(runner.SetSimulationAuthorityForTests(true), Is.True);

            runner.SetPausedForTests(true);
            Assert.That(runner.PausedForTests, Is.True);
            runner.UpdatePlayerHealthForTests(1f);
            Assert.That(runner.PlayerHealth, Is.EqualTo(gatedHealth));
            runner.SetPausedForTests(false);

            runner.ResetMission();
            fire.ResetTarget(0f);
            runner.MovePlayerForTests(contactPosition);
            runner.UpdatePlayerHealthForTests(1f);

            Assert.That(fire.IsExtinguished, Is.True);
            Assert.That(runner.ActiveFireContactCountForTests, Is.Zero);
            Assert.That(runner.ActiveFireExposureForTests, Is.Zero);
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));

            runner.ResetMission();
            runner.MovePlayerForTests(contactPosition);
            runner.UpdatePlayerHealthForTests(10f);

            Assert.That(runner.PlayerHealth, Is.Zero);
            Assert.That(runner.PlayerIsDowned, Is.True);
            Assert.That(runner.JumpForTests(), Is.False);
            var downedPosition = runner.PlayerPositionForTests;
            runner.ApplyCharacterMovementForTests(
                new Vector3(4f, 0f, 4f),
                1f,
                true);
            var settledDownedPosition = runner.PlayerPositionForTests;
            Assert.That(
                settledDownedPosition.x,
                Is.EqualTo(downedPosition.x).Within(0.001f));
            Assert.That(
                settledDownedPosition.z,
                Is.EqualTo(downedPosition.z).Within(0.001f));
            Assert.That(settledDownedPosition.y, Is.LessThanOrEqualTo(downedPosition.y));
            runner.OpenCustomizationForTests();
            Assert.That(runner.CustomizationOpenForTests, Is.False);
            Assert.That(runner.TryInteractForTests(), Is.False);
            runner.SetSprayOverrideForTests(true);
            yield return null;
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));

            runner.SetPausedForTests(true);
            runner.ResetMission();
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));
            Assert.That(runner.PlayerHealth01, Is.EqualTo(1f));
            Assert.That(runner.PlayerIsDowned, Is.False);
            Assert.That(runner.ActiveFireContactCountForTests, Is.Zero);
            Assert.That(runner.ActiveFireExposureForTests, Is.Zero);
            Assert.That(runner.PausedForTests, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(originalTimeScale));

            runner.enabled = false;
        }

        [UnityTest]
        public IEnumerator FirstPersonCamera_KeepsAimRigVisibleAndUsesFullBodyLockerPreview()
        {
            CaptureGlobalSettings();
            var load = SceneManager.LoadSceneAsync(GameScenePath, LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            gameScene = SceneManager.GetSceneByPath(GameScenePath);
            var runner = gameScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                .Single();
            var frameCount = 0;
            while (!runner.IsReady && runner.enabled && frameCount++ < ReadyFrameBudget)
            {
                yield return null;
            }

            Assert.That(runner.IsReady, Is.True, runner.LastError);
            yield return null;

            var gameplayCameraOffset =
                runner.CameraPositionForTests - runner.PlayerPositionForTests;
            Assert.That(runner.PlayerFirstPersonModeForTests, Is.True);
            Assert.That(runner.CameraFieldOfViewForTests, Is.EqualTo(72f).Within(0.01f));
            Assert.That(
                Vector3.ProjectOnPlane(gameplayCameraOffset, Vector3.up).magnitude,
                Is.LessThan(0.16f),
                "The gameplay camera must remain inside the player capsule.");
            Assert.That(gameplayCameraOffset.y, Is.InRange(1.95f, 2.16f));
            Assert.That(
                runner.PlayerFirstPersonOccluderRendererCountForTests,
                Is.GreaterThan(0));
            Assert.That(
                runner.PlayerEnabledFirstPersonOccluderRendererCountForTests,
                Is.Zero,
                "The local torso and head must not occlude the first-person camera.");
            Assert.That(runner.PlayerAimRigRendererCountForTests, Is.GreaterThan(0));
            Assert.That(
                runner.PlayerEnabledAimRigRendererCountForTests,
                Is.EqualTo(runner.PlayerAimRigRendererCountForTests),
                "Hands and nozzle must remain visible in first person.");
            Assert.That(runner.SupplyHoseVisibleForTests, Is.True);
            Assert.That(
                runner.PeerFirstPersonModesForTests,
                Is.All.False,
                "Loopback peers must remain full-body characters.");
            Assert.That(
                runner.PeerEnabledFirstPersonOccluderRendererCountsForTests,
                Is.EqualTo(runner.PeerFirstPersonOccluderRendererCountsForTests));

            runner.SetLookAnglesForTests(37f, 18f);
            yield return new WaitForSecondsRealtime(0.10f);
            var expectedAimForward =
                Quaternion.Euler(-18f, 37f, 0f) * Vector3.forward;
            Assert.That(
                Vector3.Angle(runner.VisualNozzleForwardForTests, expectedAimForward),
                Is.LessThan(0.5f),
                "Mouse yaw and pitch must drive the nozzle aim.");
            var cameraAimTarget = runner.CameraAimTargetForTests;
            var cameraTargetDirection =
                (cameraAimTarget - runner.CameraPositionForTests).normalized;
            Assert.That(
                Vector3.Angle(runner.CameraForwardForTests, cameraTargetDirection),
                Is.LessThan(0.1f),
                "The first-person view must look at the nozzle's real hit point.");
            var aimViewportPoint =
                runner.WorldToCameraViewportForTests(cameraAimTarget);
            Assert.That(aimViewportPoint.z, Is.GreaterThan(0f));
            Assert.That(aimViewportPoint.x, Is.EqualTo(0.5f).Within(0.005f));
            Assert.That(aimViewportPoint.y, Is.EqualTo(0.5f).Within(0.005f));

            runner.OpenCustomizationForTests();
            yield return new WaitForSecondsRealtime(0.75f);
            var previewCameraOffset =
                runner.CameraPositionForTests - runner.PlayerPositionForTests;
            Assert.That(runner.CustomizationOpenForTests, Is.True);
            Assert.That(runner.PlayerFirstPersonModeForTests, Is.False);
            Assert.That(runner.CameraFieldOfViewForTests, Is.EqualTo(60f).Within(0.01f));
            Assert.That(
                runner.PlayerEnabledFirstPersonOccluderRendererCountForTests,
                Is.EqualTo(runner.PlayerFirstPersonOccluderRendererCountForTests),
                "The locker must restore the full body for customization.");
            Assert.That(
                Vector3.ProjectOnPlane(previewCameraOffset, Vector3.up).magnitude,
                Is.GreaterThan(3f),
                "The locker must use the existing full-body third-person preview.");

            runner.CancelCustomizationForTests();
            yield return new WaitForSecondsRealtime(0.10f);
            var restoredCameraOffset =
                runner.CameraPositionForTests - runner.PlayerPositionForTests;
            Assert.That(runner.PlayerFirstPersonModeForTests, Is.True);
            Assert.That(runner.CameraFieldOfViewForTests, Is.EqualTo(72f).Within(0.01f));
            Assert.That(
                runner.PlayerEnabledFirstPersonOccluderRendererCountForTests,
                Is.Zero);
            Assert.That(
                Vector3.ProjectOnPlane(restoredCameraOffset, Vector3.up).magnitude,
                Is.LessThan(0.16f));

            runner.enabled = false;
        }

        [UnityTest]
        public IEnumerator TrainingGame_UsesAuthoritativeWaterForFireAndWetGrid()
        {
            CaptureGlobalSettings();

            var load = SceneManager.LoadSceneAsync(GameScenePath, LoadSceneMode.Additive);
            Assert.That(load, Is.Not.Null);
            while (!load.isDone)
            {
                yield return null;
            }

            gameScene = SceneManager.GetSceneByPath(GameScenePath);
            Assert.That(gameScene.IsValid(), Is.True);
            Assert.That(gameScene.isLoaded, Is.True);
            var runner = gameScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                .Single();

            var frameCount = 0;
            while (!runner.IsReady && runner.enabled && frameCount++ < ReadyFrameBudget)
            {
                yield return null;
            }

            Assert.That(runner.IsReady, Is.True, runner.LastError);
            Assert.That(runner.ActiveCoordinatorCount, Is.EqualTo(1));
            Assert.That(runner.FireCount, Is.EqualTo(FireCoopTrainingGame.FireTargetCount));
            Assert.That(
                runner.WetTileCount,
                Is.EqualTo(FireCoopTrainingGame.ExpectedWetTileCount));
            Assert.That(
                runner.NetworkConnectedPeerCount,
                Is.EqualTo(FireCoopTrainingGame.ExpectedLoopbackPeerCount));
            Assert.That(
                runner.CivilianCount,
                Is.EqualTo(FireCoopTrainingGame.RescueCivilianCount));
            Assert.That(
                runner.InteractivePropCount,
                Is.EqualTo(FireCoopTrainingGame.ExpectedInteractivePropCount));
            Assert.That(runner.GeneratedMapPartCount, Is.GreaterThan(300));
            Assert.That(runner.GeneratedFirefighterPartCount, Is.GreaterThan(28));
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));
            Assert.That(runner.PlayerIsDowned, Is.False);
            Assert.That(
                runner.PeerAppearanceSignaturesForTests.Distinct().Count(),
                Is.EqualTo(FireCoopTrainingGame.ExpectedLoopbackPeerCount - 1),
                "Loopback peers must use visibly distinct fixed presets.");
            var peerAppearanceSignatures =
                runner.PeerAppearanceSignaturesForTests;
            var boundaries = gameScene
                .GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(item => item.name.StartsWith("Yard Boundary"))
                .ToArray();
            Assert.That(boundaries, Has.Length.EqualTo(4));
            Assert.That(
                boundaries.All(item =>
                    item.TryGetComponent<Collider>(out var boundaryCollider) &&
                    boundaryCollider.enabled),
                Is.True);
            var districtGround = gameScene
                .GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Single(item => item.name == "Training District Asphalt")
                .GetComponent<BoxCollider>();
            Assert.That(districtGround, Is.Not.Null);
            Assert.That(districtGround.bounds.size.x, Is.GreaterThanOrEqualTo(143.9f));
            Assert.That(districtGround.bounds.size.z, Is.GreaterThanOrEqualTo(83.9f));
            Assert.That(
                gameScene
                    .GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Any(item => item.name == "Expanded District Amenities"),
                Is.True);
            var apartmentRoots = gameScene
                .GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(item =>
                    item.name == "Korean Corridor Apartment A" ||
                    item.name == "Korean Tower Apartment B")
                .ToArray();
            Assert.That(apartmentRoots, Has.Length.EqualTo(2));
            Assert.That(
                runner.FireApproachPositionsForTests,
                Has.Length.EqualTo(FireCoopTrainingGame.FireTargetCount));
            Assert.That(
                runner.CivilianApproachPositionsForTests,
                Has.Length.EqualTo(FireCoopTrainingGame.RescueCivilianCount));
            for (var civilianIndex = 0;
                 civilianIndex < FireCoopTrainingGame.RescueCivilianCount;
                 civilianIndex++)
            {
                Assert.That(
                    runner.GetCivilianEvacuationRouteForTests(civilianIndex),
                    Is.Not.Empty,
                    $"Civilian {civilianIndex + 1} must have a mapped evacuation route.");
            }

            Assert.That(
                runner.RescueZoneRadiusForTests,
                Is.GreaterThan(3f));

            for (var settlePropFrame = 0; settlePropFrame < 12; settlePropFrame++)
            {
                yield return new WaitForFixedUpdate();
            }

            foreach (var prop in runner.HouseholdProps)
            {
                var lowestPoint = prop
                    .GetComponentsInChildren<Collider>()
                    .Min(collider => collider.bounds.min.y);
                Assert.That(
                    lowestPoint,
                    Is.InRange(
                        prop.SpawnSupportHeight - 0.12f,
                        prop.SpawnSupportHeight + 0.06f),
                    $"{prop.DisplayName} must settle on its intended support surface.");
            }

            var initialPropPenetrations = FindStaticPropPenetrations(
                runner.HouseholdProps);
            Assert.That(
                initialPropPenetrations,
                Is.Empty,
                "Household props must not spawn inside walls or fire colliders. " +
                string.Join(" | ", initialPropPenetrations));

            var originalAppearanceSignature =
                runner.PlayerAppearanceSignatureForTests;
            runner.SetLookAnglesForTests(22f, 5f);
            runner.SetMovementFacingForTests(Vector2.left);
            yield return null;
            var customizationBodyForward =
                runner.PlayerBodyForwardForTests;
            var originalNozzlePosition =
                runner.VisualNozzleOutletPositionForTests;
            var originalNozzleForward = runner.VisualNozzleForwardForTests;
            var originalTorsoScale = runner.PlayerTorsoScaleForTests;
            var originalHoseAttachment =
                runner.PlayerHoseAttachmentPositionForTests;
            var dispatchesBeforeCustomization = runner.FluidDispatchCount;
            var previewAppearance =
                FirefighterCustomizationCatalog.GetPreset(5);
            previewAppearance.bodyStyleIndex =
                (runner.PlayerAppearanceForTests.bodyStyleIndex + 1) %
                FirefighterCustomizationCatalog.BodyStyleCount;
            previewAppearance.scbaEnabled = false;
            previewAppearance.visorEnabled = false;
            previewAppearance.radioEnabled = true;
            previewAppearance.customized = true;

            runner.OpenCustomizationForTests();
            runner.ApplyCustomizationForTests(previewAppearance);
            runner.SetSprayOverrideForTests(true);
            for (var customizationFrame = 0;
                 customizationFrame < 12;
                 customizationFrame++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            Assert.That(runner.CustomizationOpenForTests, Is.True);
            Assert.That(runner.PlayerFirstPersonModeForTests, Is.False);
            Assert.That(
                runner.PlayerEnabledFirstPersonOccluderRendererCountForTests,
                Is.EqualTo(runner.PlayerFirstPersonOccluderRendererCountForTests));
            Assert.That(
                runner.PlayerAppearanceSignatureForTests,
                Is.EqualTo(previewAppearance.Signature));
            Assert.That(runner.PlayerScbaVisibleForTests, Is.False);
            Assert.That(runner.PlayerVisorVisibleForTests, Is.False);
            Assert.That(runner.PlayerRadioVisibleForTests, Is.True);
            Assert.That(
                runner.PlayerTorsoScaleForTests,
                Is.Not.EqualTo(originalTorsoScale),
                "Changing body build must visibly alter body-part proportions.");
            Assert.That(
                Vector4.Distance(
                    runner.PlayerCoatColorForTests,
                    FirefighterCustomizationCatalog.GetCoatColor(
                        previewAppearance.coatColorIndex)),
                Is.LessThan(0.001f));
            Assert.That(
                Vector4.Distance(
                    runner.PlayerHelmetEmissionColorForTests,
                    FirefighterCustomizationCatalog.GetHelmetColor(
                        previewAppearance.helmetColorIndex) * 0.22f),
                Is.LessThan(0.001f),
                "Helmet emission must follow the selected helmet color.");
            Assert.That(
                Vector3.Distance(
                    runner.VisualNozzleOutletPositionForTests,
                    originalNozzlePosition),
                Is.LessThan(0.001f),
                "Body customization must not move the physics nozzle outlet.");
            Assert.That(
                Vector3.Dot(
                    runner.VisualNozzleForwardForTests,
                    originalNozzleForward),
                Is.GreaterThan(0.999f));
            Assert.That(
                Vector3.Distance(
                    runner.PlayerHoseAttachmentPositionForTests,
                    originalHoseAttachment),
                Is.LessThan(0.001f),
                "Hiding SCBA visuals must keep the hose attachment alive.");
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));
            Assert.That(runner.PlayerIsDowned, Is.False);
            Assert.That(
                runner.FluidDispatchCount,
                Is.EqualTo(dispatchesBeforeCustomization),
                "The customization UI must suppress water dispatch.");
            yield return new WaitForSecondsRealtime(0.45f);
            var previewCameraOffset = Vector3.ProjectOnPlane(
                runner.CameraPositionForTests - runner.PlayerPositionForTests,
                Vector3.up).normalized;
            Assert.That(
                Vector3.Dot(previewCameraOffset, customizationBodyForward),
                Is.GreaterThan(0.80f),
                "The locker front view must follow the body's movement-facing direction.");
            runner.ToggleCustomizationViewForTests();
            yield return new WaitForSecondsRealtime(0.65f);
            var backPreviewCameraOffset = Vector3.ProjectOnPlane(
                runner.CameraPositionForTests - runner.PlayerPositionForTests,
                Vector3.up).normalized;
            Assert.That(runner.CustomizationBackViewForTests, Is.True);
            Assert.That(
                Vector3.Dot(backPreviewCameraOffset, customizationBodyForward),
                Is.LessThan(-0.80f),
                "The locker back view must orbit behind the actual body direction.");

            runner.SetSprayOverrideForTests(null);
            runner.SetMouseHeldOverrideForTests(true);
            runner.CancelCustomizationForTests();
            for (var heldAfterCloseFrame = 0;
                 heldAfterCloseFrame < 8;
                 heldAfterCloseFrame++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            Assert.That(runner.CustomizationOpenForTests, Is.False);
            Assert.That(runner.PlayerFirstPersonModeForTests, Is.True);
            Assert.That(
                runner.PlayerEnabledFirstPersonOccluderRendererCountForTests,
                Is.Zero);
            Assert.That(runner.SprayReleaseGateActiveForTests, Is.True);
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));
            Assert.That(
                runner.FluidDispatchCount,
                Is.EqualTo(dispatchesBeforeCustomization),
                "Holding the GUI close click must not start spraying.");
            Assert.That(
                runner.PlayerAppearanceSignatureForTests,
                Is.EqualTo(originalAppearanceSignature),
                "Cancel must restore the appearance from before the locker opened.");

            runner.SetMouseHeldOverrideForTests(false);
            yield return null;
            Assert.That(runner.SprayReleaseGateActiveForTests, Is.False);
            runner.SetMouseHeldOverrideForTests(true);
            for (var freshClickFrame = 0;
                 freshClickFrame < 24 && runner.CurrentPressure01 <= 0.05f;
                 freshClickFrame++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            Assert.That(
                runner.CurrentPressure01,
                Is.GreaterThan(0.05f),
                "A fresh click after release must be allowed to spray.");
            runner.SetMouseHeldOverrideForTests(false);
            for (var pressureReleaseFrame = 0;
                 pressureReleaseFrame < 90 && runner.CurrentPressure01 > 0.001f;
                 pressureReleaseFrame++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetMouseHeldOverrideForTests(null);
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.001f));

            runner.OpenCustomizationForTests();
            runner.ApplyCustomizationForTests(previewAppearance);
            runner.ApplyCustomizationSessionForTests();
            yield return null;
            Assert.That(
                runner.PlayerAppearanceSignatureForTests,
                Is.EqualTo(previewAppearance.Signature));
            CollectionAssert.AreEqual(
                peerAppearanceSignatures,
                runner.PeerAppearanceSignaturesForTests,
                "P1 customization must not leak into loopback peer visuals.");
            Assert.That(
                runner.NetworkConnectedPeerCount,
                Is.EqualTo(FireCoopTrainingGame.ExpectedLoopbackPeerCount));
            var appliedAppearanceSignature =
                runner.PlayerAppearanceSignatureForTests;

            runner.SetLookAnglesForTests(35f, 6f);
            yield return new WaitForSecondsRealtime(0.2f);
            var expectedNozzleForward = Quaternion.Euler(-6f, 35f, 0f) *
                                        Vector3.forward;
            runner.SetMovementFacingForTests(Vector2.down);
            yield return null;
            var expectedBackward = Quaternion.Euler(0f, 35f, 0f) * Vector3.back;
            Assert.That(
                Vector3.Dot(runner.PlayerBodyForwardForTests, expectedBackward),
                Is.GreaterThan(0.98f),
                "The firefighter body must face camera-relative backward movement.");
            Assert.That(
                Vector3.Dot(runner.VisualNozzleForwardForTests, expectedNozzleForward),
                Is.GreaterThan(0.98f),
                "Body facing must not pull the nozzle away from the camera aim.");

            runner.SetMovementFacingForTests(Vector2.right);
            yield return null;
            var expectedRight = Quaternion.Euler(0f, 35f, 0f) * Vector3.right;
            Assert.That(
                Vector3.Dot(runner.PlayerBodyForwardForTests, expectedRight),
                Is.GreaterThan(0.98f),
                "The firefighter body must face camera-relative strafe movement.");
            Assert.That(
                Vector3.Dot(runner.VisualNozzleForwardForTests, expectedNozzleForward),
                Is.GreaterThan(0.98f));

            runner.SetLookAnglesForTests(0f, 8f);
            yield return new WaitForSecondsRealtime(0.15f);
            var jumpStart = runner.PlayerPositionForTests;
            var dispatchesBeforeJump = runner.FluidDispatchCount;
            Assert.That(runner.IsPlayerGroundedForTests, Is.True);
            Assert.That(runner.JumpForTests(), Is.True);
            var jumpPeakY = jumpStart.y;
            for (var jumpStep = 0; jumpStep < 90; jumpStep++)
            {
                runner.StepCharacterForTests(1f / 60f);
                jumpPeakY = Mathf.Max(jumpPeakY, runner.PlayerPositionForTests.y);
                if (jumpStep == 12)
                {
                    Assert.That(runner.JumpForTests(), Is.False, "Air jumps must be rejected.");
                }
            }

            Assert.That(
                jumpPeakY,
                Is.GreaterThan(jumpStart.y + 0.55f),
                "Jump must visibly raise the CharacterController.");
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));
            Assert.That(runner.FluidDispatchCount, Is.EqualTo(dispatchesBeforeJump));
            Assert.That(
                runner.PlayerPositionForTests.y,
                Is.EqualTo(jumpStart.y).Within(0.12f),
                "The firefighter must land back on the yard floor.");

            runner.SetLookAnglesForTests(0f, -20f);
            yield return new WaitForSecondsRealtime(0.5f);

            var lowCameraForward = runner.CameraForwardForTests;
            runner.ApplyMouseLookForTests(31f, 36f);
            yield return new WaitForSecondsRealtime(0.5f);

            var highCameraForward = runner.CameraForwardForTests;
            Assert.That(
                Vector3.Angle(lowCameraForward, highCameraForward),
                Is.GreaterThan(25f),
                "Camera yaw and pitch must follow the configured look angles.");
            Assert.That(
                highCameraForward.y,
                Is.GreaterThan(lowCameraForward.y + 0.25f),
                "Moving the aim upward must tilt the camera upward.");

            var fire = runner.FireTargets[0];
            var firePoint = fire.transform.position + Vector3.up * 0.72f;
            runner.MovePlayerForTests(
                new Vector3(fire.transform.position.x, 0.05f, fire.transform.position.z - 5f));
            runner.AimAtForTests(firePoint);
            runner.SetSprayOverrideForTests(false);
            for (var i = 0; i < 24; i++)
            {
                runner.AimAtForTests(firePoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.5f);
            var fireViewportPoint = runner.WorldToCameraViewportForTests(firePoint);
            Assert.That(fireViewportPoint.z, Is.GreaterThan(0f));
            Assert.That(fireViewportPoint.x, Is.EqualTo(0.5f).Within(0.06f));
            Assert.That(fireViewportPoint.y, Is.EqualTo(0.5f).Within(0.06f));

            var occlusionWall = CreateOcclusionWall(
                runner.PhysicsNozzleOutletPosition,
                firePoint);

            var blockedHeat = fire.Heat01;
            var blockedRejects = fire.OccludedContactRejectCount;
            runner.SetSprayOverrideForTests(true);
            for (var i = 0; i < 90; i++)
            {
                runner.AimAtForTests(firePoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetSprayOverrideForTests(false);
            Assert.That(
                fire.Heat01,
                Is.EqualTo(blockedHeat).Within(0.0001f),
                "A non-receiver wall must prevent fire suppression.");
            Assert.That(
                fire.OccludedContactRejectCount,
                Is.GreaterThan(blockedRejects),
                "The fire receiver must reject caster contacts hidden by a wall.");
            Assert.That(fire.SuppressionAppliedCount, Is.Zero);
            Assert.That(runner.FireHitFeedbackActiveForTests, Is.False);
            UnityEngine.Object.Destroy(occlusionWall);
            yield return null;

            runner.SetSprayOverrideForTests(true);
            for (var feedbackFrame = 0;
                 feedbackFrame < 120 && fire.SuppressionAppliedCount == 0;
                 feedbackFrame++)
            {
                runner.AimAtForTests(firePoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetSprayOverrideForTests(false);
            Assert.That(fire.SuppressionAppliedCount, Is.GreaterThan(0));
            Assert.That(fire.SuppressionBurstCount, Is.GreaterThan(0));
            Assert.That(fire.LastSuppressionDelta01, Is.GreaterThan(0f));
            Assert.That(runner.FireHitFeedbackActiveForTests, Is.True);
            StringAssert.Contains("WATER ON TARGET", runner.FireFeedbackTextForTests);
            Assert.That(fire.Heat01, Is.LessThan(blockedHeat));

            var firstCivilian = runner.RescueCivilians[0];
            Assert.That(firstCivilian.State, Is.EqualTo(RescueCivilianState.Trapped));
            runner.MovePlayerForTests(runner.CivilianApproachPositionsForTests[0]);
            runner.AimAtForTests(firstCivilian.InteractionPoint);
            yield return null;
            Assert.That(
                runner.TryInteractForTests(),
                Is.False,
                "A civilian must remain trapped while their linked room fire is active.");
            Assert.That(firstCivilian.State, Is.EqualTo(RescueCivilianState.Trapped));
            StringAssert.Contains("TOO HOT", runner.InteractionPromptForTests);

            var waterProp = runner.HouseholdProps.Single(prop =>
                prop.DisplayName == "DINING CHAIR 101");
            var waterPropStart = waterProp.transform.position;
            var waterPropTargetCollider = waterProp
                .GetComponentsInChildren<Collider>()
                .Single(collider => collider.name == "Back");
            var waterPropPoint = waterPropTargetCollider.bounds.center;
            var dispatchesBeforeWaterProp = runner.FluidDispatchCount;
            runner.MovePlayerForTests(
                new Vector3(waterPropPoint.x, 0.05f, waterPropPoint.z - 3.2f));
            runner.AimAtForTests(waterPropPoint);
            runner.SetSprayOverrideForTests(true);
            for (var propSprayFrame = 0;
                 propSprayFrame < 180 &&
                 Vector3.Distance(waterProp.transform.position, waterPropStart) <= 0.04f;
                 propSprayFrame++)
            {
                runner.AimAtForTests(waterPropTargetCollider.bounds.center);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetSprayOverrideForTests(false);
            var nozzleToProp = waterPropTargetCollider.bounds.center -
                               runner.PhysicsNozzleOutletPosition;
            var hasWaterRayHit = UnityEngine.Physics.Raycast(
                runner.PhysicsNozzleOutletPosition,
                nozzleToProp.normalized,
                out var waterRayHit,
                nozzleToProp.magnitude + 0.2f,
                ~0,
                QueryTriggerInteraction.Ignore);
            Assert.That(
                waterProp.WaterHitCount,
                Is.GreaterThan(0),
                "Water never reached DINING CHAIR 101. " +
                $"rayHit={(hasWaterRayHit ? DescribeRouteCollider(waterRayHit.collider) : "none")} " +
                $"outlet={runner.PhysicsNozzleOutletPosition} " +
                $"target={waterPropTargetCollider.bounds.center} " +
                $"aimError={Vector3.Angle(runner.PhysicsNozzleOutletForward, nozzleToProp):F2} " +
                $"dispatchDelta={runner.FluidDispatchCount - dispatchesBeforeWaterProp}");
            Assert.That(
                waterProp.AcceptedWaterImpulseCount,
                Is.GreaterThan(0),
                "Authoritative water must queue force for an unobstructed household prop.");
            for (var propSettleFrame = 0; propSettleFrame < 20; propSettleFrame++)
            {
                yield return new WaitForFixedUpdate();
            }

            Assert.That(
                Vector3.Distance(waterProp.transform.position, waterPropStart),
                Is.GreaterThan(0.025f),
                "The water jet must visibly move a lightweight chair.");
            waterProp.ResetProp();
            yield return new WaitForFixedUpdate();

            for (var fireIndex = 0;
                 fireIndex < runner.FireTargets.Length;
                 fireIndex++)
            {
                fire = runner.FireTargets[fireIndex];
                firePoint = fire.transform.position + Vector3.up * 0.72f;
                runner.MovePlayerForTests(
                    runner.FireApproachPositionsForTests[fireIndex]);
                runner.AimAtForTests(firePoint);
                runner.SetSprayOverrideForTests(false);
                for (var settleFrame = 0; settleFrame < 24; settleFrame++)
                {
                    runner.AimAtForTests(firePoint);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }

                var initialHeat = fire.Heat01;
                runner.SetSprayOverrideForTests(true);
                for (var sprayFrame = 0;
                     sprayFrame < 600 && !fire.IsExtinguished;
                     sprayFrame++)
                {
                    runner.AimAtForTests(firePoint);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }

                runner.SetSprayOverrideForTests(false);
                var fireRayOrigin = runner.PhysicsNozzleOutletPosition +
                                    runner.PhysicsNozzleOutletForward * 0.025f;
                var fireRay = firePoint - fireRayOrigin;
                var fireRayHits = UnityEngine.Physics.RaycastAll(
                        fireRayOrigin,
                        fireRay.normalized,
                        fireRay.magnitude + 0.08f,
                        ~0,
                        QueryTriggerInteraction.Ignore)
                    .OrderBy(hit => hit.distance)
                    .Select(hit => DescribeRouteCollider(hit.collider))
                    .ToArray();
                Assert.That(
                    fire.Heat01,
                    Is.LessThan(initialHeat),
                    $"Fire {fireIndex + 1} did not receive authoritative water. " +
                    $"heat={fire.Heat01:F3} contacts={fire.ContactCount} " +
                    $"occlusionRejects={fire.OccludedContactRejectCount} " +
                    $"pressure={runner.CurrentPressure01:F3} " +
                    $"outlet={runner.PhysicsNozzleOutletPosition} " +
                    $"forward={runner.PhysicsNozzleOutletForward} target={firePoint} " +
                    $"rayHits={string.Join(" -> ", fireRayHits)}");
                Assert.That(
                    fire.IsExtinguished,
                    Is.True,
                    $"fire={fireIndex + 1} heat={fire.Heat01:F3} " +
                    $"contacts={fire.ContactCount} " +
                    $"occlusionRejects={fire.OccludedContactRejectCount} " +
                    $"pressure={runner.CurrentPressure01:F3} " +
                    $"dispatches={runner.FluidDispatchCount} " +
                    $"outlet={runner.PhysicsNozzleOutletPosition} " +
                    $"forward={runner.PhysicsNozzleOutletForward} target={firePoint}");
                Assert.That(fire.ContactCount, Is.GreaterThan(0));
                Assert.That(fire.SuppressionAppliedCount, Is.GreaterThan(0));
                Assert.That(fire.SuppressionBurstCount, Is.GreaterThan(0));
                Assert.That(fire.Suppression01, Is.EqualTo(1f).Within(0.0001f));
                StringAssert.Contains("FIRE OUT", fire.WorldFeedbackText);
                StringAssert.Contains(fire.DisplayName, runner.FireFeedbackTextForTests);
            }

            Assert.That(
                runner.ExtinguishedFireCount,
                Is.EqualTo(FireCoopTrainingGame.FireTargetCount));
            var healthAfterRealSuppression = runner.PlayerHealth;
            runner.MovePlayerForTests(fire.transform.position);
            runner.UpdatePlayerHealthForTests(1f);
            Assert.That(runner.ActiveFireContactCountForTests, Is.Zero);
            Assert.That(runner.PlayerHealth, Is.EqualTo(healthAfterRealSuppression));
            yield return null;
            Assert.That(
                runner.MissionComplete,
                Is.False,
                "Extinguishing every fire must not finish the mission before civilians are safe.");

            runner.MovePlayerForTests(new Vector3(-33f, 0.05f, 15.7f));
            runner.SetLookAnglesForTests(180f, 8f);
            yield return new WaitForSecondsRealtime(0.6f);
            var indoorCameraOffset =
                runner.CameraPositionForTests - runner.PlayerPositionForTests;
            Assert.That(
                Vector3.ProjectOnPlane(indoorCameraOffset, Vector3.up).magnitude,
                Is.LessThan(0.16f),
                "The indoor first-person camera must stay inside the player capsule.");
            Assert.That(indoorCameraOffset.y, Is.InRange(1.95f, 2.16f));
            var indoorPlayerController = runner
                .GetComponentsInChildren<CharacterController>(true)
                .Single();
            var indoorCameraBlockers = UnityEngine.Physics.OverlapSphere(
                    runner.CameraPositionForTests,
                    0.20f,
                    ~0,
                    QueryTriggerInteraction.Ignore)
                .Where(collider =>
                    collider != indoorPlayerController &&
                    !collider.transform.IsChildOf(
                        indoorPlayerController.transform))
                .Select(collider => collider.name)
                .ToArray();
            Assert.That(
                indoorCameraBlockers,
                Is.Empty,
                "The first-person eye position must not clip apartment geometry.");

            var heavyPropIndex = Array.FindIndex(
                runner.HouseholdProps,
                prop => prop.DisplayName == "SOFA 102");
            var heavyProp = runner.HouseholdProps[heavyPropIndex];
            var heavyBounds = heavyProp
                .GetComponentsInChildren<Collider>()
                .Select(collider => collider.bounds)
                .Aggregate((combined, bounds) =>
                {
                    combined.Encapsulate(bounds);
                    return combined;
                });
            Assert.That(heavyProp.IsHeavy, Is.True);
            Assert.That(
                Mathf.Max(heavyBounds.size.x, heavyBounds.size.z),
                Is.GreaterThan(2f),
                "Heavy furniture must be large enough to block an apartment doorway.");
            runner.AimAtForTests(heavyProp.InteractionPoint);
            Assert.That(
                runner.TryInteractForTests(),
                Is.False,
                "A heavy prop must not be selectable from across the room.");
            runner.MovePlayerForTests(new Vector3(-33.0f, 0.05f, 6.6f));
            runner.AimAtForTests(heavyProp.InteractionPoint);
            yield return null;
            Assert.That(
                runner.TryInteractForTests(),
                Is.True,
                "A nearby visible heavy prop must be selectable through the real E path.");
            yield return new WaitForFixedUpdate();
            Assert.That(runner.HeldPropForTests, Is.SameAs(heavyProp));
            runner.SetLookAnglesForTests(0f, 8f);
            runner.SetMovementFacingForTests(Vector2.left);
            runner.SetLookAnglesForTests(135f, 8f);
            yield return new WaitForFixedUpdate();
            yield return null;
            var carriedPropDirection = Vector3.ProjectOnPlane(
                heavyProp.Body.position - runner.PlayerPositionForTests,
                Vector3.up).normalized;
            var firstPersonFacing = Vector3.ProjectOnPlane(
                runner.VisualNozzleForwardForTests,
                Vector3.up).normalized;
            Assert.That(
                Vector3.Dot(carriedPropDirection, firstPersonFacing),
                Is.GreaterThan(0.95f),
                "A carried prop must follow a pure first-person view turn.");
            runner.SetLookAnglesForTests(0f, 8f);
            runner.SetMovementFacingForTests(Vector2.up);
            runner.MovePlayerForTests(new Vector3(-33.0f, 0.05f, 2.45f));
            yield return new WaitForFixedUpdate();
            Assert.That(runner.ReleaseHeldPropForTests(true), Is.True);
            Assert.That(heavyProp.IsCarried, Is.False);
            Assert.That(heavyProp.ThrowCount, Is.Zero, "Heavy furniture is placed, not thrown.");
            yield return new WaitForFixedUpdate();
            Assert.That(
                UnityEngine.Physics.Raycast(
                    new Vector3(-33.0f, 0.75f, 2.20f),
                    Vector3.forward,
                    out var doorwayBlockHit,
                    3.5f,
                    ~0,
                    QueryTriggerInteraction.Ignore),
                Is.True);
            Assert.That(
                doorwayBlockHit.collider.transform.IsChildOf(heavyProp.transform),
                Is.True,
                "Placed heavy furniture must physically block the apartment doorway.");

            var throwablePropIndex = Array.FindIndex(
                runner.HouseholdProps,
                prop => prop.DisplayName == "TEA KETTLE");
            var throwableProp = runner.HouseholdProps[throwablePropIndex];
            Assert.That(throwableProp.CanThrow, Is.True);
            var kettlePickedUp = false;
            var kettleOffsets = new[]
            {
                new Vector3(1.55f, 0f, 0f),
                new Vector3(0f, 0f, -1.55f),
                new Vector3(0f, 0f, 1.55f),
                new Vector3(-1.55f, 0f, 0f),
            };
            for (var offsetIndex = 0;
                 offsetIndex < kettleOffsets.Length && !kettlePickedUp;
                 offsetIndex++)
            {
                var interactionPoint = throwableProp.InteractionPoint;
                var approach = interactionPoint + kettleOffsets[offsetIndex];
                approach.y = 0.05f;
                runner.MovePlayerForTests(approach);
                runner.AimAtForTests(throwableProp.InteractionPoint);
                yield return null;
                if (!runner.TryInteractForTests())
                {
                    continue;
                }

                kettlePickedUp = runner.HeldPropForTests == throwableProp;
                if (!kettlePickedUp)
                {
                    runner.ReleaseHeldPropForTests(false);
                }
            }

            Assert.That(
                kettlePickedUp,
                Is.True,
                "A nearby visible kettle must be selectable through the real E path.");
            yield return new WaitForFixedUpdate();
            Assert.That(runner.ReleaseHeldPropForTests(true), Is.True);
            Assert.That(throwableProp.ThrowCount, Is.EqualTo(1));
            Assert.That(throwableProp.Body.linearVelocity.magnitude, Is.GreaterThan(4f));

            for (var civilianIndex = 0;
                 civilianIndex < runner.RescueCivilians.Length;
                 civilianIndex++)
            {
                var civilian = runner.RescueCivilians[civilianIndex];
                Assert.That(civilian.State, Is.EqualTo(RescueCivilianState.Trapped));
                runner.MovePlayerForTests(
                    runner.CivilianApproachPositionsForTests[civilianIndex]);
                for (var aimSettleFrame = 0; aimSettleFrame < 4; aimSettleFrame++)
                {
                    runner.AimAtForTests(civilian.InteractionPoint);
                    yield return null;
                }

                Assert.That(
                    runner.TryInteractForTests(),
                    Is.True,
                    $"Civilian {civilianIndex + 1} could not begin escort after fire control. " +
                    $"prompt={runner.InteractionPromptForTests} " +
                    $"civilianCandidate={runner.InteractionCivilianForTests?.DisplayName ?? "none"} " +
                    $"propCandidate={runner.InteractionPropForTests?.DisplayName ?? "none"} " +
                    $"player={runner.PlayerPositionForTests} target={civilian.InteractionPoint}");
                Assert.That(civilian.IsFollowing, Is.True);
                Assert.That(runner.EscortingCivilianForTests, Is.SameAs(civilian));
                yield return EscortCivilianToSafety(
                    runner,
                    civilian,
                    civilianIndex);
                Assert.That(civilian.IsRescued, Is.True);
                Assert.That(runner.EscortingCivilianForTests, Is.Null);
            }

            Assert.That(
                runner.RescuedCivilianCount,
                Is.EqualTo(FireCoopTrainingGame.RescueCivilianCount));

            var wetSurface = runner.WetSurfaces[4];
            var wetPoint = wetSurface.TargetCollider.bounds.center;
            runner.MovePlayerForTests(new Vector3(wetPoint.x, 0.05f, wetPoint.z - 3.2f));
            runner.AimAtForTests(wetPoint);
            runner.SetSprayOverrideForTests(false);
            for (var settleFrame = 0; settleFrame < 24; settleFrame++)
            {
                runner.AimAtForTests(wetPoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            var initialWetness = wetSurface.Wetness01;
            var wetFilter = wetSurface.GetComponent<OcclusionFilteredFluidReceiver>();
            Assert.That(wetFilter, Is.Not.Null);
            var wetRejects = wetFilter.OccludedContactRejectCount;
            occlusionWall = CreateOcclusionWall(
                runner.PhysicsNozzleOutletPosition,
                wetPoint);
            runner.SetSprayOverrideForTests(true);
            for (var blockedFrame = 0; blockedFrame < 90; blockedFrame++)
            {
                runner.AimAtForTests(wetPoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetSprayOverrideForTests(false);
            Assert.That(
                wetSurface.Wetness01,
                Is.LessThanOrEqualTo(initialWetness + 0.0001f),
                "A wall must prevent new wetness while natural decay continues.");
            Assert.That(
                wetFilter.OccludedContactRejectCount,
                Is.GreaterThan(wetRejects));
            UnityEngine.Object.Destroy(occlusionWall);
            yield return null;

            initialWetness = wetSurface.Wetness01;
            runner.SetSprayOverrideForTests(true);
            for (var i = 0; i < 150 && wetSurface.Wetness01 <= initialWetness; i++)
            {
                runner.AimAtForTests(wetPoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            runner.SetSprayOverrideForTests(false);
            Assert.That(wetSurface.Wetness01, Is.GreaterThan(initialWetness));
            Assert.That(runner.CurrentPressure01, Is.GreaterThan(0f));

            yield return null;
            Assert.That(runner.MissionComplete, Is.True);
            Assert.That(
                runner.ExtinguishedFireCount,
                Is.EqualTo(FireCoopTrainingGame.FireTargetCount));

            runner.ResetMission();
            for (var resetFrame = 0; resetFrame < 30; resetFrame++)
            {
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            Assert.That(runner.MissionComplete, Is.False);
            Assert.That(runner.ExtinguishedFireCount, Is.Zero);
            Assert.That(runner.RescuedCivilianCount, Is.Zero);
            Assert.That(
                runner.RescueCivilians.All(civilian =>
                    civilian.State == RescueCivilianState.Trapped &&
                    Vector3.Distance(
                        civilian.transform.position,
                        civilian.SpawnPosition) <= 0.02f),
                Is.True,
                "Reset must return every civilian to their trapped spawn.");
            Assert.That(runner.HeldPropForTests, Is.Null);
            var invalidResetProps = runner.HouseholdProps
                .Where(prop =>
                    prop.IsCarried ||
                    prop.WaterHitCount != 0 ||
                    prop.ThrowCount != 0 ||
                    Vector3.Distance(prop.transform.position, prop.SpawnPosition) > 0.12f ||
                    Quaternion.Angle(prop.transform.rotation, prop.SpawnRotation) > 4f)
                .Select(prop =>
                    $"{prop.DisplayName}: carried={prop.IsCarried} " +
                    $"water={prop.WaterHitCount} throws={prop.ThrowCount} " +
                    $"distance={Vector3.Distance(prop.transform.position, prop.SpawnPosition):F3} " +
                    $"angle={Quaternion.Angle(prop.transform.rotation, prop.SpawnRotation):F2}")
                .ToArray();
            Assert.That(
                invalidResetProps,
                Is.Empty,
                "Reset must restore all movable household props. " +
                string.Join(" | ", invalidResetProps));
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));
            Assert.That(runner.PlayerHealth, Is.EqualTo(runner.PlayerMaxHealth));
            Assert.That(runner.PlayerIsDowned, Is.False);
            Assert.That(
                runner.WetSurfaces.All(surface => surface.Wetness01 <= 0.0001f),
                Is.True,
                "Reset must restore the authoritative wet grid to a dry state.");
            Assert.That(runner.FireFeedbackTextForTests, Is.Empty);
            Assert.That(
                runner.PlayerAppearanceSignatureForTests,
                Is.EqualTo(appliedAppearanceSignature),
                "Mission reset must preserve the chosen character appearance.");
            Assert.That(
                runner.FireTargets.All(target =>
                    target.SuppressionAppliedCount == 0 &&
                    target.SuppressionBurstCount == 0 &&
                    string.IsNullOrEmpty(target.WorldFeedbackText)),
                Is.True,
                "Reset must clear all suppression feedback state.");

            runner.enabled = false;
            yield return null;
            Assert.That(PhysicsTickCoordinator.Instance, Is.Null);
            Assert.That(PhysicsForceQueue.Instance, Is.Null);
            Assert.That(FluidReceiverRegistry.Instance, Is.Null);
            Assert.That(SurfaceUpdateScheduler.Instance, Is.Null);
            Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalFixedDeltaTime));
            Assert.That(RenderSettings.fog, Is.EqualTo(originalFog));
        }

        private static IEnumerator EscortCivilianToSafety(
            FireCoopTrainingGame runner,
            RescueCivilian civilian,
            int civilianIndex)
        {
            var route = runner.GetCivilianEvacuationRouteForTests(civilianIndex);
            var routeStart = runner.PlayerPositionForTests;
            var playerController = runner
                .GetComponentsInChildren<CharacterController>(true)
                .Single();
            UnityEngine.Physics.SyncTransforms();
            var clearanceFailures = FindEvacuationRouteClearanceFailures(
                runner,
                playerController,
                civilianIndex,
                routeStart);
            Assert.That(
                clearanceFailures,
                Is.Empty,
                $"{civilian.DisplayName} route cannot be physically escorted. " +
                string.Join(" | ", clearanceFailures));
            for (var routeIndex = 0; routeIndex < route.Length; routeIndex++)
            {
                var routeEnd = route[routeIndex];
                var stepCount = Mathf.Max(
                    1,
                    Mathf.CeilToInt(Vector3.Distance(routeStart, routeEnd) / 0.75f));
                for (var routeStep = 1; routeStep <= stepCount; routeStep++)
                {
                    runner.MovePlayerForTests(Vector3.Lerp(
                        routeStart,
                        routeEnd,
                        routeStep / (float)stepCount));
                    runner.UpdateRescueForTests(0.21f);
                    yield return null;
                }

                routeStart = routeEnd;
            }

            var rescueBudget = 180;
            while (!civilian.IsRescued && rescueBudget-- > 0)
            {
                runner.UpdateRescueForTests(0.21f);
                yield return null;
            }
        }

        private static string[] FindEvacuationRouteClearanceFailures(
            FireCoopTrainingGame runner,
            CharacterController playerController,
            int civilianIndex,
            Vector3 routeStart)
        {
            var failures = new List<string>();
            var route = runner.GetCivilianEvacuationRouteForTests(civilianIndex);
            AddRouteWaypointClearanceFailure(
                failures,
                playerController,
                civilianIndex,
                0,
                "approach",
                routeStart);

            for (var routeIndex = 0; routeIndex < route.Length; routeIndex++)
            {
                var routeEnd = route[routeIndex];
                AddRouteSegmentClearanceFailure(
                    failures,
                    playerController,
                    civilianIndex,
                    routeIndex + 1,
                    routeStart,
                    routeEnd);
                AddRouteWaypointClearanceFailure(
                    failures,
                    playerController,
                    civilianIndex,
                    routeIndex + 1,
                    "waypoint",
                    routeEnd);
                routeStart = routeEnd;
            }

            return failures.Distinct().ToArray();
        }

        private static void AddRouteSegmentClearanceFailure(
            ICollection<string> failures,
            CharacterController playerController,
            int civilianIndex,
            int segmentIndex,
            Vector3 routeStart,
            Vector3 routeEnd)
        {
            var travel = routeEnd - routeStart;
            var distance = travel.magnitude;
            if (distance <= 0.001f)
            {
                return;
            }

            GetPaddedPlayerCapsule(
                playerController,
                routeStart,
                out var bottom,
                out var top,
                out var radius,
                out var capsuleBottomY);
            var hit = UnityEngine.Physics.CapsuleCastAll(
                    bottom,
                    top,
                    radius,
                    travel / distance,
                    distance,
                    ~0,
                    QueryTriggerInteraction.Ignore)
                .Where(candidate =>
                    !IsIgnoredRouteCollider(
                        candidate.collider,
                        playerController,
                        capsuleBottomY))
                .OrderBy(candidate => candidate.distance)
                .FirstOrDefault();
            if (hit.collider == null)
            {
                return;
            }

            failures.Add(
                $"civilian={civilianIndex + 1} segment={segmentIndex} " +
                $"from={routeStart} to={routeEnd} " +
                $"blockedBy={DescribeRouteCollider(hit.collider)} " +
                $"hitDistance={hit.distance:F3}m");
        }

        private static void AddRouteWaypointClearanceFailure(
            ICollection<string> failures,
            CharacterController playerController,
            int civilianIndex,
            int waypointIndex,
            string waypointKind,
            Vector3 position)
        {
            GetPaddedPlayerCapsule(
                playerController,
                position,
                out var bottom,
                out var top,
                out var radius,
                out var capsuleBottomY);
            var blocker = UnityEngine.Physics.OverlapCapsule(
                    bottom,
                    top,
                    radius,
                    ~0,
                    QueryTriggerInteraction.Ignore)
                .Where(collider =>
                    !IsIgnoredRouteCollider(
                        collider,
                        playerController,
                        capsuleBottomY))
                .OrderBy(collider => collider.name)
                .FirstOrDefault();
            if (blocker == null)
            {
                return;
            }

            failures.Add(
                $"civilian={civilianIndex + 1} {waypointKind}={waypointIndex} " +
                $"position={position} overlaps={DescribeRouteCollider(blocker)}");
        }

        private static void GetPaddedPlayerCapsule(
            CharacterController playerController,
            Vector3 rootPosition,
            out Vector3 bottom,
            out Vector3 top,
            out float radius,
            out float capsuleBottomY)
        {
            var scale = playerController.transform.lossyScale;
            var horizontalScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            var verticalScale = Mathf.Abs(scale.y);
            var skin = playerController.skinWidth;
            radius = playerController.radius * horizontalScale + skin;
            var height = Mathf.Max(
                playerController.height * verticalScale,
                radius * 2f);
            var axisHalfLength = Mathf.Max(0f, height * 0.5f - radius);
            var up = playerController.transform.up;
            var scaledCenter = Vector3.Scale(
                playerController.center,
                new Vector3(
                    Mathf.Abs(scale.x),
                    verticalScale,
                    Mathf.Abs(scale.z)));
            var center = rootPosition +
                         playerController.transform.rotation * scaledCenter +
                         up * (skin + 0.005f);
            bottom = center - up * axisHalfLength;
            top = center + up * axisHalfLength;
            capsuleBottomY = Mathf.Min(bottom.y, top.y) - radius;
        }

        private static bool IsIgnoredRouteCollider(
            Collider collider,
            CharacterController playerController,
            float capsuleBottomY)
        {
            if (collider == null ||
                collider == playerController ||
                collider.transform.IsChildOf(playerController.transform))
            {
                return true;
            }

            const float SupportSurfaceTolerance = 0.01f;
            return collider.bounds.max.y <=
                   capsuleBottomY + SupportSurfaceTolerance;
        }

        private static string DescribeRouteCollider(Collider collider)
        {
            var body = collider.attachedRigidbody;
            var mobility = body != null && !body.isKinematic
                ? "dynamic"
                : "static";
            var path = collider.name;
            var ancestor = collider.transform.parent;
            while (ancestor != null)
            {
                path = ancestor.name + "/" + path;
                ancestor = ancestor.parent;
            }

            return $"{mobility}:{path}";
        }

        private static string[] FindStaticPropPenetrations(
            InteractiveHouseholdProp[] props)
        {
            var failures = new System.Collections.Generic.List<string>();
            foreach (var prop in props)
            {
                foreach (var propCollider in prop.GetComponentsInChildren<Collider>())
                {
                    var overlaps = UnityEngine.Physics.OverlapBox(
                        propCollider.bounds.center,
                        propCollider.bounds.extents,
                        Quaternion.identity,
                        ~0,
                        QueryTriggerInteraction.Ignore);
                    foreach (var other in overlaps)
                    {
                        if (other == null ||
                            other == propCollider ||
                            other.transform.IsChildOf(prop.transform) ||
                            other.attachedRigidbody != null)
                        {
                            continue;
                        }

                        if (!UnityEngine.Physics.ComputePenetration(
                                propCollider,
                                propCollider.transform.position,
                                propCollider.transform.rotation,
                                other,
                                other.transform.position,
                                other.transform.rotation,
                                out _,
                                out var penetration) ||
                            penetration <= 0.015f)
                        {
                            continue;
                        }

                        failures.Add(
                            $"{prop.DisplayName}/{propCollider.name} -> " +
                            $"{other.name} ({penetration:F3}m)");
                    }
                }
            }

            return failures.Distinct().ToArray();
        }

        private GameObject CreateOcclusionWall(Vector3 outletPosition, Vector3 targetPoint)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Authoritative Water Occlusion Wall";
            var outletToTarget = targetPoint - outletPosition;
            wall.transform.position = Vector3.Lerp(outletPosition, targetPoint, 0.5f);
            wall.transform.rotation = Quaternion.LookRotation(
                outletToTarget.normalized,
                Vector3.up);
            wall.transform.localScale = new Vector3(3.5f, 3.5f, 0.35f);
            SceneManager.MoveGameObjectToScene(wall, gameScene);
            UnityEngine.Physics.SyncTransforms();
            return wall;
        }

        private void CaptureGlobalSettings()
        {
            originalFixedDeltaTime = Time.fixedDeltaTime;
            originalTimeScale = Time.timeScale;
            originalRunInBackground = Application.runInBackground;
            originalFog = RenderSettings.fog;
            originalFogColor = RenderSettings.fogColor;
            originalFogMode = RenderSettings.fogMode;
            originalFogDensity = RenderSettings.fogDensity;
            originalAmbientMode = RenderSettings.ambientMode;
            originalAmbientLight = RenderSettings.ambientLight;
            originalAmbientIntensity = RenderSettings.ambientIntensity;
            originalCursorLockMode = Cursor.lockState;
            originalCursorVisible = Cursor.visible;
            capturedGlobalSettings = true;
        }
    }
}
