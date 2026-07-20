using System;
using System.Collections;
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
            Assert.That(runner.GeneratedMapPartCount, Is.GreaterThan(80));
            Assert.That(runner.GeneratedFirefighterPartCount, Is.GreaterThan(28));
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

            for (var fireIndex = 0;
                 fireIndex < runner.FireTargets.Length;
                 fireIndex++)
            {
                fire = runner.FireTargets[fireIndex];
                firePoint = fire.transform.position + Vector3.up * 0.72f;
                runner.MovePlayerForTests(
                    new Vector3(
                        fire.transform.position.x,
                        0.05f,
                        fire.transform.position.z - 5.2f));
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
                Assert.That(
                    fire.Heat01,
                    Is.LessThan(initialHeat),
                    $"Fire {fireIndex + 1} did not receive authoritative water.");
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
            Assert.That(runner.CurrentPressure01, Is.Zero.Within(0.0001f));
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
