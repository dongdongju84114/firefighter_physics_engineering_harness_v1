using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FireCoop.Core.Networking;
using FireCoop.Hose;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Steam;
using FireCoop.Surface;
using UnityEngine;

namespace FireCoop.Game
{
    [DefaultExecutionOrder(-7000)]
    [DisallowMultipleComponent]
    public sealed class FireCoopTrainingGame : MonoBehaviour
    {
        public const int FireTargetCount = 6;
        public const int RescueCivilianCount = 4;
        public const int ExpectedInteractivePropCount = 30;
        public const int ExpectedWetTileCount = 8;
        public const int ExpectedLoopbackPeerCount = 4;

        private const ulong NetworkSessionEpoch = 20260720UL;
        private const int NetworkAuthorityRegistrationId = 8550;
        private const float WalkSpeed = 3.8f;
        private const float SprintSpeed = 6.2f;
        private const float Gravity = -18f;
        private const float JumpHeight = 1.35f;
        private const float BodyTurnSharpness = 12f;
        private const float MaximumNozzleRange = 12f;
        private const float MouseYawSensitivity = 2.1f;
        private const float MousePitchSensitivity = 1.65f;
        private const float FirstPersonEyeHeight = 2.07f;
        private const float FirstPersonForwardOffset = 0.08f;
        private const float FirstPersonFieldOfView = 72f;
        private const float CustomizationFieldOfView = 60f;
        private const float CameraPivotHeight = 1.45f;
        private const float CameraPositionSharpness = 10f;
        private const float CameraRotationSharpness = 12f;
        private const float CameraCollisionRadius = 0.24f;
        private const float CameraCollisionPadding = 0.16f;
        private const int CameraCollisionRefinementSteps = 8;
        private const float InteractionRange = 2.85f;
        private const float InteractionFacingThreshold = 0.36f;
        private const float HeavyCarrySpeedMultiplier = 0.54f;
        private const float MediumCarrySpeedMultiplier = 0.78f;
        private const float SmallPropThrowSpeed = 8.5f;
        private const float MediumPropThrowSpeed = 6.2f;
        private const float FireContactPadding = 0.02f;

        private static readonly string[] SquadLabels =
        {
            "P1  ENGINE-04     LOCAL HOST",
            "P2  RESCUE-02     LOOPBACK SIM",
            "P3  RESCUE-03     LOOPBACK SIM",
            "P4  RESCUE-04     LOOPBACK SIM",
        };

        private static readonly Color[] SquadColors =
        {
            new Color(1f, 0.68f, 0.10f),
            new Color(0.08f, 0.78f, 1f),
            new Color(0.14f, 0.90f, 0.48f),
            new Color(0.70f, 0.40f, 1f),
        };

        private static FireCoopTrainingGame instance;

        private enum CustomizationOption
        {
            Preset,
            Body,
            Skin,
            Coat,
            Trousers,
            Helmet,
            Reflective,
        }

        [SerializeField]
        private Camera gameCamera;

        [SerializeField]
        private GameObject wetSurfaceHarnessPrefab;

        [SerializeField]
        private NetworkPhysicsProfile networkProfile;

        [SerializeField]
        private bool lockCursorOnStart = true;

        private readonly List<WetSurfaceVisual> wetSurfaceVisuals =
            new List<WetSurfaceVisual>(ExpectedWetTileCount);
        private readonly List<PeerVisual> peerVisuals =
            new List<PeerVisual>(ExpectedLoopbackPeerCount - 1);
        private readonly List<Texture2D> runtimeTextures = new List<Texture2D>(8);
        private readonly RaycastHit[] cameraCollisionHits = new RaycastHit[64];
        private readonly Collider[] cameraOverlapColliders = new Collider[64];

        private FireCoopGamePalette palette;
        private TrainingYardLayout layout;
        private GameObject systemsRoot;
        private PhysicsTickCoordinator coordinator;
        private PhysicsForceQueue forceQueue;
        private PhysicsDiagnosticsHub diagnostics;
        private FluidReceiverRegistry receiverRegistry;
        private HosePressureController pressureController;
        private HoseNozzle physicsNozzle;
        private HoseSafetyMonitor hoseSafetyMonitor;
        private FluidJetGameplayCaster gameplayCaster;
        private WettableSurface[] wetSurfaces = Array.Empty<WettableSurface>();
        private FireTarget[] fireTargets = Array.Empty<FireTarget>();
        private SphereCollider[] fireHazardColliders = Array.Empty<SphereCollider>();
        private RescueCivilian[] rescueCivilians = Array.Empty<RescueCivilian>();
        private InteractiveHouseholdProp[] householdProps =
            Array.Empty<InteractiveHouseholdProp>();
        private FireTarget activeSuppressionTarget;
        private FireTarget fireOutFeedbackTarget;
        private CharacterController characterController;
        private FirefighterHealth playerHealth;
        private ProceduralFirefighterView playerView;
        private Rigidbody nozzleAnchorBody;
        private ConfigurableJoint nozzleJoint;
        private LineRenderer supplyHoseLine;
        private LineRenderer waterJetLine;
        private LineRenderer waterMistLine;
        private MaterialPropertyBlock wetPropertyBlock;
        private InteractiveHouseholdProp heldProp;
        private RescueCivilian escortingCivilian;
        private RescueCivilian interactionCivilian;
        private InteractiveHouseholdProp interactionProp;
        private string interactionPrompt = string.Empty;
        private string interactionToast = string.Empty;

        private ServerPhysicsAuthority serverAuthority;
        private NetworkPhysicsHarnessBootstrap networkBootstrap;
        private LoopbackTransportHub networkHub;
        private LoopbackTransportAdapter hostTransport;
        private LoopbackTransportAdapter[] clientTransports =
            Array.Empty<LoopbackTransportAdapter>();

        private bool automatedSmoke;
        private bool paused;
        private bool missionComplete;
        private bool cursorCaptured;
        private bool ownsGlobalSettings;
        private bool buildStarted;
        private bool runtimeCleanedUp;
        private bool suppressSprayThisFrame;
        private bool suppressSprayUntilMouseReleased;
        private bool customizationOpen;
        private bool customizationBackView;
        private bool cursorCapturedBeforeCustomization;
        private bool? sprayOverride;
        private bool? mouseHeldOverride;
        private FirefighterAppearance currentAppearance;
        private FirefighterAppearance customizationSnapshot;
        private float verticalVelocity;
        private float yaw;
        private float bodyYaw;
        private float pitch = 8f;
        private float moveAmount;
        private float missionElapsed;
        private float introTimer;
        private float suppressionFeedbackTimer;
        private float fireOutFeedbackTimer;
        private float customizationSavedTimer;
        private float interactionToastTimer;
        private float activeFireExposure;
        private int activeFireContactCount;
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

        private GUIStyle titleStyle;
        private GUIStyle sectionStyle;
        private GUIStyle bodyStyle;
        private GUIStyle smallStyle;
        private GUIStyle fireNameStyle;
        private GUIStyle centerStyle;
        private GUIStyle missionCompleteStyle;
        private GUIStyle downedStyle;
        private GUIStyle customizationButtonStyle;
        private GUIStyle customizationActiveButtonStyle;
        private Texture2D whiteTexture;

        public bool IsConfigured =>
            gameCamera != null &&
            wetSurfaceHarnessPrefab != null &&
            networkProfile != null;
        public bool IsReady { get; private set; }
        public string LastError { get; private set; } = string.Empty;
        public int GeneratedMapPartCount => layout.GeneratedPartCount;
        public int GeneratedFirefighterPartCount =>
            playerView != null ? playerView.GeneratedPartCount : 0;
        public int ActiveCoordinatorCount => FindObjectsByType<PhysicsTickCoordinator>(
            FindObjectsInactive.Exclude,
            FindObjectsSortMode.None).Count(item => item != null && item.enabled);
        public int NetworkConnectedPeerCount => networkHub?.ConnectedPeerCount ?? 0;
        public int WetTileCount => wetSurfaces?.Length ?? 0;
        public int FireCount => fireTargets?.Length ?? 0;
        public int ExtinguishedFireCount => fireTargets?.Count(target =>
            target != null && target.IsExtinguished) ?? 0;
        public int CivilianCount => rescueCivilians?.Length ?? 0;
        public int RescuedCivilianCount => rescueCivilians?.Count(civilian =>
            civilian != null && civilian.IsRescued) ?? 0;
        public int InteractivePropCount => householdProps?.Length ?? 0;
        public float AverageWetness01 => wetSurfaces == null || wetSurfaces.Length == 0
            ? 0f
            : wetSurfaces.Average(surface => surface != null ? surface.Wetness01 : 0f);
        public float CurrentPressure01 =>
            pressureController != null ? pressureController.CurrentPressure01 : 0f;
        public float PlayerHealth => playerHealth != null
            ? playerHealth.CurrentHealth
            : 0f;
        public float PlayerMaxHealth => playerHealth != null
            ? playerHealth.MaxHealth
            : FirefighterHealth.MaximumHealth;
        public float PlayerHealth01 => playerHealth != null
            ? playerHealth.NormalizedHealth01
            : 0f;
        public bool PlayerIsDowned => playerHealth != null && playerHealth.IsDowned;
        public float FireDamagePulse01ForTests => playerHealth != null
            ? playerHealth.DamagePulse01
            : 0f;
        public int ActiveFireContactCountForTests => activeFireContactCount;
        public float ActiveFireExposureForTests => activeFireExposure;
        public bool MissionComplete => missionComplete;
        public FireTarget[] FireTargets => fireTargets;
        public RescueCivilian[] RescueCivilians => rescueCivilians;
        public InteractiveHouseholdProp[] HouseholdProps => householdProps;
        public WettableSurface[] WetSurfaces => wetSurfaces;
        public Vector3 PhysicsNozzleOutletPosition =>
            physicsNozzle?.Outlet != null ? physicsNozzle.Outlet.position : Vector3.zero;
        public Vector3 PhysicsNozzleOutletForward =>
            physicsNozzle?.Outlet != null ? physicsNozzle.Outlet.forward : Vector3.forward;
        public int FluidDispatchCount =>
            gameplayCaster != null ? gameplayCaster.DispatchCount : 0;
        public Vector3 PlayerPositionForTests => characterController != null
            ? characterController.transform.position
            : Vector3.zero;
        public bool IsPlayerGroundedForTests => IsPlayerGroundedForJump();
        public Vector3 PlayerBodyForwardForTests => playerView != null
            ? playerView.BodyForward
            : Vector3.forward;
        public Vector3 VisualNozzleForwardForTests => playerView?.NozzleOutlet != null
            ? playerView.NozzleOutlet.forward
            : Vector3.forward;
        public Vector3 VisualNozzleOutletPositionForTests =>
            playerView?.NozzleOutlet != null
                ? playerView.NozzleOutlet.position
                : Vector3.zero;
        public bool FireHitFeedbackActiveForTests =>
            suppressionFeedbackTimer > 0f && activeSuppressionTarget != null;
        public string FireFeedbackTextForTests => GetFireFeedbackText();
        public Vector3 CameraForwardForTests =>
            gameCamera != null ? gameCamera.transform.forward : Vector3.forward;
        public Vector3 CameraPositionForTests =>
            gameCamera != null ? gameCamera.transform.position : Vector3.zero;
        public Vector3 CameraAimTargetForTests => GetCameraAimTarget();
        public float CameraFieldOfViewForTests =>
            gameCamera != null ? gameCamera.fieldOfView : 0f;
        public bool PlayerFirstPersonModeForTests =>
            playerView != null && playerView.IsLocalFirstPersonMode;
        public int PlayerFirstPersonOccluderRendererCountForTests =>
            playerView != null ? playerView.FirstPersonOccluderRendererCount : 0;
        public int PlayerEnabledFirstPersonOccluderRendererCountForTests =>
            playerView != null
                ? playerView.EnabledFirstPersonOccluderRendererCount
                : 0;
        public int PlayerAimRigRendererCountForTests =>
            playerView != null ? playerView.AimRigRendererCount : 0;
        public int PlayerEnabledAimRigRendererCountForTests =>
            playerView != null ? playerView.EnabledAimRigRendererCount : 0;
        public bool SupplyHoseVisibleForTests =>
            supplyHoseLine != null && supplyHoseLine.enabled;
        public FirefighterAppearance PlayerAppearanceForTests => currentAppearance;
        public string PlayerAppearanceSignatureForTests => currentAppearance.Signature;
        public bool CustomizationOpenForTests => customizationOpen;
        public bool PausedForTests => paused;
        public bool HasSimulationAuthorityForTests =>
            coordinator != null && coordinator.HasSimulationAuthority;
        public bool CustomizationBackViewForTests => customizationBackView;
        public bool SprayReleaseGateActiveForTests =>
            suppressSprayUntilMouseReleased;
        public bool PlayerVisorVisibleForTests =>
            playerView != null && playerView.IsVisorVisible;
        public bool PlayerScbaVisibleForTests =>
            playerView != null && playerView.IsScbaVisible;
        public bool PlayerHelmetLampVisibleForTests =>
            playerView != null && playerView.IsHelmetLampVisible;
        public bool PlayerRadioVisibleForTests =>
            playerView != null && playerView.IsRadioVisible;
        public Color PlayerCoatColorForTests => playerView != null
            ? playerView.AppliedCoatColor
            : Color.clear;
        public Color PlayerHelmetEmissionColorForTests => playerView != null
            ? playerView.AppliedHelmetEmissionColor
            : Color.clear;
        public Vector3 PlayerTorsoScaleForTests => playerView != null
            ? playerView.AppliedTorsoScale
            : Vector3.one;
        public Vector3 PlayerHoseAttachmentPositionForTests =>
            playerView?.HoseAttachment != null
                ? playerView.HoseAttachment.position
                : Vector3.zero;
        public Vector3[] FireApproachPositionsForTests =>
            layout.FireApproachPositions ?? Array.Empty<Vector3>();
        public Vector3[] CivilianApproachPositionsForTests =>
            layout.CivilianApproachPositions ?? Array.Empty<Vector3>();
        public Vector3 RescueZonePositionForTests => layout.RescueZonePosition;
        public float RescueZoneRadiusForTests => layout.RescueZoneRadius;
        public string InteractionPromptForTests => interactionToastTimer > 0f
            ? interactionToast
            : interactionPrompt;
        public InteractiveHouseholdProp HeldPropForTests => heldProp;
        public RescueCivilian EscortingCivilianForTests => escortingCivilian;
        public RescueCivilian InteractionCivilianForTests => interactionCivilian;
        public InteractiveHouseholdProp InteractionPropForTests => interactionProp;
        public string[] PeerAppearanceSignaturesForTests => peerVisuals
            .Where(peer => peer?.View != null)
            .Select(peer => peer.View.CurrentAppearance.Signature)
            .ToArray();
        public bool[] PeerFirstPersonModesForTests => peerVisuals
            .Where(peer => peer?.View != null)
            .Select(peer => peer.View.IsLocalFirstPersonMode)
            .ToArray();
        public int[] PeerEnabledFirstPersonOccluderRendererCountsForTests =>
            peerVisuals
                .Where(peer => peer?.View != null)
                .Select(peer => peer.View.EnabledFirstPersonOccluderRendererCount)
                .ToArray();
        public int[] PeerFirstPersonOccluderRendererCountsForTests => peerVisuals
            .Where(peer => peer?.View != null)
            .Select(peer => peer.View.FirstPersonOccluderRendererCount)
            .ToArray();

        private sealed class WetSurfaceVisual
        {
            public WettableSurface Surface;
            public Renderer Renderer;
        }

        private sealed class PeerVisual
        {
            public ulong PeerId;
            public Transform Root;
            public ProceduralFirefighterView View;
            public Vector3 Center;
            public float Phase;
            public float Radius;
        }

        public void ConfigureForEditor(
            Camera sceneCamera,
            GameObject physicsHarnessPrefab,
            NetworkPhysicsProfile profile)
        {
            gameCamera = sceneCamera;
            wetSurfaceHarnessPrefab = physicsHarnessPrefab;
            networkProfile = profile;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                LastError = "TRAINING_GAME_INSTANCE_ALREADY_ACTIVE";
                Debug.LogError($"[FIRECOOP_GAME] {LastError}", this);
                enabled = false;
                return;
            }

            instance = this;
            automatedSmoke = Array.IndexOf(
                Environment.GetCommandLineArgs(),
                "-fireCoopGameSmoke") >= 0;
            CaptureGlobalSettings();
            ApplyGameEnvironment();

            if (!IsConfigured)
            {
                LastError = "TRAINING_GAME_CONFIGURATION_INVALID";
                Debug.LogError($"[FIRECOOP_GAME] {LastError}", this);
                CleanupRuntime(false);
                enabled = false;
            }
        }

        private void Start()
        {
            if (!enabled)
            {
                return;
            }

            if (!BuildGame())
            {
                CleanupRuntime(true);
                enabled = false;
                return;
            }

            introTimer = 6f;
            IsReady = ValidateRuntime();
            if (!IsReady)
            {
                CleanupRuntime(true);
                enabled = false;
                return;
            }

            Debug.Log(
                $"[FIRECOOP_GAME_READY] fires={FireCount} wetTiles={WetTileCount} " +
                $"peers={NetworkConnectedPeerCount} mapParts={GeneratedMapPartCount} " +
                $"firefighterParts={GeneratedFirefighterPartCount} " +
                $"civilians={CivilianCount} props={InteractivePropCount} " +
                $"health={PlayerHealth:F0}");
            StartCoroutine(EnableHoseSafetyAfterInitialPoseSettles());

            if (automatedSmoke)
            {
                StartCoroutine(RunAutomatedSmoke());
            }
        }

        private void Update()
        {
            if (!IsReady)
            {
                return;
            }

            suppressSprayThisFrame = false;
            var mouseHeld = mouseHeldOverride ?? Input.GetMouseButton(0);
            if (suppressSprayUntilMouseReleased)
            {
                suppressSprayUntilMouseReleased = mouseHeld;
                suppressSprayThisFrame = suppressSprayUntilMouseReleased;
            }

            suppressionFeedbackTimer = Mathf.Max(
                0f,
                suppressionFeedbackTimer - Time.unscaledDeltaTime);
            fireOutFeedbackTimer = Mathf.Max(
                0f,
                fireOutFeedbackTimer - Time.unscaledDeltaTime);
            customizationSavedTimer = Mathf.Max(
                0f,
                customizationSavedTimer - Time.unscaledDeltaTime);
            interactionToastTimer = Mathf.Max(
                0f,
                interactionToastTimer - Time.unscaledDeltaTime);

            if (!missionComplete && !paused && !customizationOpen && !PlayerIsDowned)
            {
                missionElapsed += Time.deltaTime;
            }

            introTimer = Mathf.Max(0f, introTimer - Time.unscaledDeltaTime);
            if (!automatedSmoke)
            {
                HandlePauseAndCursorInput();
                if (!paused && !customizationOpen)
                {
                    if (PlayerIsDowned)
                    {
                        moveAmount = 0f;
                        MoveCharacter(Vector3.zero, Time.deltaTime, false);
                    }
                    else
                    {
                        HandlePlayerInput();
                    }
                }
            }

            UpdatePlayerFireDamage(Time.deltaTime);
            UpdatePressureInput();
            if (!paused && !customizationOpen)
            {
                UpdateRescueCivilians();
            }

            UpdateInteractionTarget();
            RecoverLostProps();
            UpdatePlayerPresentation();
            UpdatePeerVisuals();
            UpdateWaterPresentation();
            UpdateHosePresentation();
            UpdateWetSurfaceVisuals();
            UpdateMissionState();
        }

        private void FixedUpdate()
        {
            if (!IsReady || nozzleAnchorBody == null || playerView?.NozzleOutlet == null)
            {
                return;
            }

            GetDesiredPhysicsNozzleBodyPose(out var bodyPosition, out var bodyRotation);
            nozzleAnchorBody.MovePosition(bodyPosition);
            nozzleAnchorBody.MoveRotation(bodyRotation);
            var nozzleBody = physicsNozzle.NozzleBody;
            if (nozzleBody != null && !nozzleBody.isKinematic)
            {
                nozzleBody.MoveRotation(bodyRotation);
                nozzleBody.angularVelocity = Vector3.zero;
            }

            UpdateCarriedPropPose();
        }

        private void LateUpdate()
        {
            if (!IsReady || gameCamera == null || characterController == null)
            {
                return;
            }

            var player = characterController.transform;
            if (!customizationOpen)
            {
                UpdateFirstPersonCamera(player);
                return;
            }

            UpdateCustomizationCamera(player);
        }

        private void UpdateFirstPersonCamera(Transform player)
        {
            playerView?.SetLocalFirstPersonMode(true);
            gameCamera.fieldOfView = FirstPersonFieldOfView;
            var yawRotation = Quaternion.Euler(0f, yaw, 0f);
            var forward = yawRotation * Vector3.forward;
            var eyePivot = player.position + Vector3.up * FirstPersonEyeHeight;
            var desiredPosition = eyePivot + forward * FirstPersonForwardOffset;
            gameCamera.transform.position = ResolveCameraCollision(
                eyePivot,
                desiredPosition);
            var target = GetCameraAimTarget();
            var direction = target - gameCamera.transform.position;
            if (direction.sqrMagnitude > 0.001f)
            {
                gameCamera.transform.rotation = Quaternion.LookRotation(
                    direction.normalized,
                    Vector3.up);
            }
        }

        private void UpdateCustomizationCamera(Transform player)
        {
            playerView?.SetLocalFirstPersonMode(false);
            gameCamera.fieldOfView = CustomizationFieldOfView;
            var yawRotation = Quaternion.Euler(0f, yaw, 0f);
            var forward = yawRotation * Vector3.forward;
            var pivot = player.position + Vector3.up * CameraPivotHeight;
            var previewForward = playerView != null
                ? Vector3.ProjectOnPlane(playerView.BodyForward, Vector3.up).normalized
                : forward;
            if (previewForward.sqrMagnitude <= 0.001f)
            {
                previewForward = forward;
            }

            var previewRight = Vector3.Cross(Vector3.up, previewForward).normalized;
            var rawDesiredPosition = pivot +
                                     (customizationBackView
                                         ? -previewForward
                                         : previewForward) *
                                     4.35f -
                                     previewRight * 1.05f +
                                     Vector3.up * 0.48f;
            var desiredPosition = ResolveCameraCollision(
                pivot,
                rawDesiredPosition);
            var currentDistance = Vector3.Distance(
                pivot,
                gameCamera.transform.position);
            var desiredDistance = Vector3.Distance(pivot, desiredPosition);
            var cameraCandidate = desiredDistance + 0.05f < currentDistance
                ? desiredPosition
                : Vector3.Lerp(
                    gameCamera.transform.position,
                    desiredPosition,
                    1f - Mathf.Exp(-CameraPositionSharpness * Time.unscaledDeltaTime));
            gameCamera.transform.position = ResolveCameraCollision(
                pivot,
                cameraCandidate);
            var target = player.position + Vector3.up * 1.32f;
            var direction = target - gameCamera.transform.position;
            if (direction.sqrMagnitude > 0.001f)
            {
                gameCamera.transform.rotation = Quaternion.Slerp(
                    gameCamera.transform.rotation,
                    Quaternion.LookRotation(direction.normalized, Vector3.up),
                    1f - Mathf.Exp(-CameraRotationSharpness * Time.unscaledDeltaTime));
            }
        }

        private Vector3 GetCameraAimTarget()
        {
            if (playerView?.NozzleOutlet != null)
            {
                var origin = playerView.NozzleOutlet.position;
                var direction = playerView.NozzleOutlet.forward;
                if (UnityEngine.Physics.Raycast(
                        origin,
                        direction,
                        out var hit,
                        MaximumNozzleRange,
                        ~0,
                        QueryTriggerInteraction.Ignore))
                {
                    return hit.point;
                }

                return origin + direction * MaximumNozzleRange;
            }

            var aimRotation = Quaternion.Euler(-pitch, yaw, 0f);
            return characterController.transform.position +
                   Vector3.up * CameraPivotHeight +
                   aimRotation * Vector3.forward * MaximumNozzleRange;
        }

        private Vector3 ResolveCameraCollision(
            Vector3 pivot,
            Vector3 desiredPosition)
        {
            var offset = desiredPosition - pivot;
            var distance = offset.magnitude;
            if (distance <= 0.001f)
            {
                return desiredPosition;
            }

            if (!IsCameraPositionClear(pivot))
            {
                return pivot;
            }

            var direction = offset / distance;
            var hitCount = UnityEngine.Physics.SphereCastNonAlloc(
                pivot,
                CameraCollisionRadius,
                direction,
                cameraCollisionHits,
                distance,
                ~0,
                QueryTriggerInteraction.Ignore);
            var nearest = distance;
            for (var i = 0; i < hitCount; i++)
            {
                var hit = cameraCollisionHits[i];
                var collider = hit.collider;
                if (IsIgnoredCameraCollider(collider))
                {
                    continue;
                }

                nearest = Mathf.Min(nearest, hit.distance);
            }

            var resolvedDistance = nearest < distance
                ? Mathf.Clamp(nearest - CameraCollisionPadding, 0f, distance)
                : distance;
            var candidate = pivot + direction * resolvedDistance;
            if (IsCameraPositionClear(candidate))
            {
                return candidate;
            }

            var clearDistance = 0f;
            var blockedDistance = resolvedDistance;
            for (var step = 0; step < CameraCollisionRefinementSteps; step++)
            {
                var probeDistance = (clearDistance + blockedDistance) * 0.5f;
                var probe = pivot + direction * probeDistance;
                if (IsCameraPositionClear(probe))
                {
                    clearDistance = probeDistance;
                }
                else
                {
                    blockedDistance = probeDistance;
                }
            }

            return pivot + direction * clearDistance;
        }

        private bool IsCameraPositionClear(Vector3 position)
        {
            var overlapCount = UnityEngine.Physics.OverlapSphereNonAlloc(
                position,
                CameraCollisionRadius,
                cameraOverlapColliders,
                ~0,
                QueryTriggerInteraction.Ignore);
            for (var i = 0; i < overlapCount; i++)
            {
                if (!IsIgnoredCameraCollider(cameraOverlapColliders[i]))
                {
                    return false;
                }
            }

            return overlapCount < cameraOverlapColliders.Length;
        }

        private bool IsIgnoredCameraCollider(Collider collider)
        {
            return collider == null ||
                   collider == characterController ||
                   (characterController != null &&
                    collider.transform.IsChildOf(characterController.transform)) ||
                   (heldProp != null &&
                    collider.transform.IsChildOf(heldProp.transform));
        }

        private void OnDestroy()
        {
            CleanupRuntime(true);
            if (instance == this)
            {
                instance = null;
            }
        }

        private void OnDisable()
        {
            if (instance == this)
            {
                CleanupRuntime(true);
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus && cursorCaptured && !automatedSmoke)
            {
                cursorCaptured = false;
                ApplyCursorState();
            }
        }

        public void SetSprayOverrideForTests(bool? held)
        {
            sprayOverride = held;
        }

        public void SetMouseHeldOverrideForTests(bool? held)
        {
            mouseHeldOverride = held;
        }

        public void SetPausedForTests(bool value)
        {
            paused = value;
            Time.timeScale = paused ? 0f : originalTimeScale;
        }

        public bool SetSimulationAuthorityForTests(bool value)
        {
            return coordinator != null && coordinator.SetSimulationAuthority(value);
        }

        public void OpenCustomizationForTests()
        {
            OpenCustomization();
        }

        public void ApplyCustomizationForTests(FirefighterAppearance appearance)
        {
            ApplyPlayerAppearance(appearance);
        }

        public void ToggleCustomizationViewForTests()
        {
            if (customizationOpen)
            {
                customizationBackView = !customizationBackView;
            }
        }

        public void ApplyCustomizationSessionForTests()
        {
            CloseCustomization(false, false);
        }

        public void CancelCustomizationForTests()
        {
            CloseCustomization(true, false);
        }

        public void AimAtForTests(Vector3 worldPoint)
        {
            if (playerView?.NozzleOutlet == null)
            {
                return;
            }

            var direction = worldPoint - playerView.NozzleOutlet.position;
            if (direction.sqrMagnitude <= 0.001f)
            {
                return;
            }

            direction.Normalize();
            yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            pitch = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;
            ApplyAimTransform();
        }

        public void SetLookAnglesForTests(float yawDegrees, float pitchDegrees)
        {
            yaw = yawDegrees;
            pitch = Mathf.Clamp(pitchDegrees, -24f, 46f);
            ApplyAimTransform();
        }

        public void ApplyMouseLookForTests(float mouseX, float mouseY)
        {
            ApplyMouseLook(mouseX, mouseY);
            pitch = Mathf.Clamp(pitch, -24f, 46f);
            ApplyAimTransform();
        }

        public void SetMovementFacingForTests(Vector2 input)
        {
            input = Vector2.ClampMagnitude(input, 1f);
            var yawRotation = Quaternion.Euler(0f, yaw, 0f);
            var movement = yawRotation * new Vector3(input.x, 0f, input.y);
            UpdateBodyFacing(movement, true);
            moveAmount = input.magnitude;
            UpdatePlayerPresentation();
        }

        public bool JumpForTests()
        {
            return TryStartJump();
        }

        public void StepCharacterForTests(float deltaTime)
        {
            var stepDeltaTime = Mathf.Max(0f, deltaTime);
            if (PlayerIsDowned)
            {
                moveAmount = 0f;
                MoveCharacter(Vector3.zero, stepDeltaTime, false);
                return;
            }

            MoveCharacter(Vector3.zero, stepDeltaTime, false);
        }

        public void ApplyCharacterMovementForTests(
            Vector3 planarVelocity,
            float deltaTime,
            bool jumpRequested)
        {
            MoveCharacter(
                planarVelocity,
                Mathf.Max(0f, deltaTime),
                jumpRequested);
        }

        public void UpdatePlayerHealthForTests(float deltaTime)
        {
            UpdatePlayerFireDamage(Mathf.Max(0f, deltaTime));
        }

        public bool TryInteractForTests()
        {
            UpdateInteractionTarget();
            return HandleInteractionInput();
        }

        public bool ReleaseHeldPropForTests(bool throwProp)
        {
            return ReleaseHeldProp(throwProp);
        }

        public void UpdateRescueForTests(float deltaTime)
        {
            UpdateRescueCivilians(Mathf.Max(0f, deltaTime));
            UpdateMissionState();
        }

        public Vector3[] GetCivilianEvacuationRouteForTests(int civilianIndex)
        {
            if (layout.CivilianEvacuationRoutes == null ||
                civilianIndex < 0 ||
                civilianIndex >= layout.CivilianEvacuationRoutes.Length)
            {
                return Array.Empty<Vector3>();
            }

            return layout.CivilianEvacuationRoutes[civilianIndex] ??
                   Array.Empty<Vector3>();
        }

        public Vector3 WorldToCameraViewportForTests(Vector3 worldPosition)
        {
            return gameCamera != null
                ? gameCamera.WorldToViewportPoint(worldPosition)
                : Vector3.zero;
        }

        public void MovePlayerForTests(Vector3 worldPosition)
        {
            if (characterController == null)
            {
                return;
            }

            if (hoseSafetyMonitor != null && hoseSafetyMonitor.enabled)
            {
                hoseSafetyMonitor.enabled = false;
                StartCoroutine(EnableHoseSafetyAfterInitialPoseSettles());
            }

            characterController.enabled = false;
            characterController.transform.position = worldPosition;
            characterController.enabled = true;
            verticalVelocity = 0f;

            if (playerView?.NozzleOutlet == null ||
                physicsNozzle?.NozzleBody == null ||
                nozzleAnchorBody == null)
            {
                return;
            }

            GetDesiredPhysicsNozzleBodyPose(
                out var nozzlePosition,
                out var nozzleRotation);
            nozzleAnchorBody.position = nozzlePosition;
            nozzleAnchorBody.rotation = nozzleRotation;
            var nozzleBody = physicsNozzle.NozzleBody;
            nozzleBody.position = nozzlePosition;
            nozzleBody.rotation = nozzleRotation;
            if (!nozzleBody.isKinematic)
            {
                nozzleBody.linearVelocity = Vector3.zero;
                nozzleBody.angularVelocity = Vector3.zero;
            }

            UnityEngine.Physics.SyncTransforms();
        }

        public void ResetMission()
        {
            if (pressureController == null ||
                !pressureController.TryResetPressure())
            {
                Fail("TRAINING_GAME_PRESSURE_RESET_FAILED");
                return;
            }

            if (!ResetWetGrid())
            {
                Fail("TRAINING_GAME_WET_GRID_RESET_FAILED");
                return;
            }

            for (var i = 0; i < fireTargets.Length; i++)
            {
                fireTargets[i]?.ResetTarget();
            }

            playerHealth?.ResetHealth();
            activeFireContactCount = 0;
            activeFireExposure = 0f;

            if (heldProp != null)
            {
                heldProp.Release(Vector3.zero);
                heldProp = null;
            }

            for (var i = 0; i < householdProps.Length; i++)
            {
                householdProps[i]?.ResetProp();
            }

            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                rescueCivilians[i]?.ResetCivilian();
            }

            escortingCivilian = null;
            interactionCivilian = null;
            interactionProp = null;
            interactionPrompt = string.Empty;
            interactionToast = string.Empty;
            interactionToastTimer = 0f;

            MovePlayerForTests(layout.PlayerSpawn);
            yaw = 0f;
            bodyYaw = 0f;
            pitch = 8f;
            missionElapsed = 0f;
            missionComplete = false;
            paused = false;
            Time.timeScale = originalTimeScale;
            introTimer = 4f;
            sprayOverride = null;
            mouseHeldOverride = null;
            activeSuppressionTarget = null;
            fireOutFeedbackTarget = null;
            suppressionFeedbackTimer = 0f;
            fireOutFeedbackTimer = 0f;
        }

        private bool ResetWetGrid()
        {
            for (var i = 0; i < wetSurfaces.Length; i++)
            {
                var surface = wetSurfaces[i];
                if (surface == null ||
                    !surface.Configure(
                        surface.StableId,
                        surface.TargetCollider,
                        surface.Profile,
                        surface.Scheduler,
                        diagnostics))
                {
                    return false;
                }
            }

            return true;
        }

        private bool BuildGame()
        {
            buildStarted = true;
            palette = new FireCoopGamePalette();
            wetPropertyBlock = new MaterialPropertyBlock();
            layout = TrainingYardMapBuilder.Build(transform, palette);
            if (!ValidateLayout() ||
                !BuildPhysicsSystems() ||
                !BuildPlayer() ||
                !BuildWetGridVisuals() ||
                !BuildFireTargets() ||
                !BuildHouseholdProps() ||
                !BuildRescueCivilians() ||
                !SetupLoopbackNetwork())
            {
                return false;
            }

            BuildPeerVisuals();
            BuildHoseAndWaterVisuals();
            return true;
        }

        private bool ValidateLayout()
        {
            var valid = layout.FirePositions != null &&
                        layout.FireApproachPositions != null &&
                        layout.FireNames != null &&
                        layout.FirePositions.Length == FireTargetCount &&
                        layout.FireApproachPositions.Length == FireTargetCount &&
                        layout.FireNames.Length == FireTargetCount &&
                        layout.CivilianPositions != null &&
                        layout.CivilianApproachPositions != null &&
                        layout.CivilianEvacuationRoutes != null &&
                        layout.CivilianNames != null &&
                        layout.CivilianRequiredFireIndices != null &&
                        layout.CivilianPositions.Length == RescueCivilianCount &&
                        layout.CivilianApproachPositions.Length == RescueCivilianCount &&
                        layout.CivilianEvacuationRoutes.Length == RescueCivilianCount &&
                        layout.CivilianNames.Length == RescueCivilianCount &&
                        layout.CivilianRequiredFireIndices.Length == RescueCivilianCount &&
                        layout.CivilianRequiredFireIndices.All(index =>
                            index >= 0 && index < FireTargetCount) &&
                        layout.CivilianEvacuationRoutes.All(route =>
                            route != null && route.Length > 0) &&
                        layout.RescueZoneRadius > 0f;
            return valid || Fail("TRAINING_GAME_LAYOUT_INVALID");
        }

        private void CleanupRuntime(bool destroyGeneratedChildren)
        {
            if (runtimeCleanedUp)
            {
                return;
            }

            runtimeCleanedUp = true;
            StopAllCoroutines();
            IsReady = false;
            sprayOverride = false;
            mouseHeldOverride = false;
            pressureController?.TryResetPressure();
            ShutdownNetwork();

            if (destroyGeneratedChildren && buildStarted)
            {
                for (var childIndex = transform.childCount - 1;
                     childIndex >= 0;
                     childIndex--)
                {
                    var child = transform.GetChild(childIndex);
                    if (child != null)
                    {
                        Destroy(child.gameObject);
                    }
                }
            }

            if (palette != null)
            {
                palette.DestroyAll();
                palette = null;
            }

            for (var i = 0; i < runtimeTextures.Count; i++)
            {
                if (runtimeTextures[i] != null)
                {
                    Destroy(runtimeTextures[i]);
                }
            }

            runtimeTextures.Clear();
            wetSurfaceVisuals.Clear();
            peerVisuals.Clear();
            wetSurfaces = Array.Empty<WettableSurface>();
            fireTargets = Array.Empty<FireTarget>();
            fireHazardColliders = Array.Empty<SphereCollider>();
            rescueCivilians = Array.Empty<RescueCivilian>();
            householdProps = Array.Empty<InteractiveHouseholdProp>();
            activeSuppressionTarget = null;
            fireOutFeedbackTarget = null;
            heldProp = null;
            escortingCivilian = null;
            interactionCivilian = null;
            interactionProp = null;
            playerHealth = null;
            activeFireContactCount = 0;
            activeFireExposure = 0f;
            forceQueue = null;
            RestoreGlobalSettings();
            if (instance == this)
            {
                instance = null;
            }
        }

        private bool BuildPhysicsSystems()
        {
            systemsRoot = Instantiate(wetSurfaceHarnessPrefab, transform);
            systemsRoot.name = "Wet Surface Physics World (Game)";
            systemsRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            coordinator = systemsRoot.GetComponent<PhysicsTickCoordinator>();
            forceQueue = systemsRoot.GetComponent<PhysicsForceQueue>();
            diagnostics = systemsRoot.GetComponent<PhysicsDiagnosticsHub>();
            receiverRegistry = systemsRoot.GetComponent<FluidReceiverRegistry>();
            pressureController = systemsRoot.GetComponentInChildren<HosePressureController>();
            physicsNozzle = systemsRoot.GetComponentInChildren<HoseNozzle>();
            hoseSafetyMonitor = systemsRoot.GetComponentInChildren<HoseSafetyMonitor>();
            gameplayCaster = systemsRoot.GetComponentInChildren<FluidJetGameplayCaster>();
            wetSurfaces = systemsRoot
                .GetComponentsInChildren<WettableSurface>()
                .OrderBy(surface => surface.StableId)
                .ToArray();

            if (coordinator == null ||
                forceQueue == null ||
                diagnostics == null ||
                receiverRegistry == null ||
                pressureController == null ||
                physicsNozzle == null ||
                hoseSafetyMonitor == null ||
                gameplayCaster == null ||
                wetSurfaces.Length != ExpectedWetTileCount)
            {
                return Fail("TRAINING_GAME_PHYSICS_HARNESS_INVALID");
            }

            coordinator.SetSimulationAuthority(true);
            hoseSafetyMonitor.enabled = false;
            var renderers = systemsRoot.GetComponentsInChildren<Renderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                renderers[i].enabled = false;
            }

            SetNamedChildActive(systemsRoot.transform, "DryDampWetSlideRamps", false);
            var nozzleCollider = physicsNozzle.NozzleBody != null
                ? physicsNozzle.NozzleBody.GetComponent<Collider>()
                : null;
            if (nozzleCollider != null)
            {
                nozzleCollider.enabled = false;
            }

            return InstallWetSurfaceOcclusionFilters();
        }

        private bool InstallWetSurfaceOcclusionFilters()
        {
            for (var i = 0; i < wetSurfaces.Length; i++)
            {
                var surface = wetSurfaces[i];
                var binding = surface != null
                    ? surface.GetComponent<FluidReceiverBinding>()
                    : null;
                if (surface == null ||
                    surface.TargetCollider == null ||
                    binding == null)
                {
                    return Fail($"TRAINING_GAME_WET_OCCLUSION_BINDING_INVALID_{i + 1}");
                }

                var receiverColliders = binding.Colliders;
                var receiverSubIds = binding.ColliderSubIds;
                var filter = surface.gameObject.AddComponent<OcclusionFilteredFluidReceiver>();
                filter.Configure(
                    surface,
                    surface.TargetCollider,
                    physicsNozzle.Outlet);
                binding.Configure(
                    filter,
                    receiverColliders,
                    receiverSubIds,
                    receiverRegistry);
                if (!binding.IsRegistered)
                {
                    return Fail($"TRAINING_GAME_WET_OCCLUSION_BINDING_FAILED_{i + 1}");
                }
            }

            return true;
        }

        private IEnumerator EnableHoseSafetyAfterInitialPoseSettles()
        {
            for (var i = 0; i < 12; i++)
            {
                yield return new WaitForFixedUpdate();
            }

            var nozzleBody = physicsNozzle != null ? physicsNozzle.NozzleBody : null;
            if (nozzleBody != null && !nozzleBody.isKinematic)
            {
                nozzleBody.linearVelocity = Vector3.zero;
                nozzleBody.angularVelocity = Vector3.zero;
            }

            if (hoseSafetyMonitor != null)
            {
                hoseSafetyMonitor.enabled = true;
            }
        }

        private bool BuildPlayer()
        {
            var playerObject = new GameObject("Player Character");
            playerObject.transform.SetParent(transform, false);
            playerObject.transform.position = layout.PlayerSpawn;
            characterController = playerObject.AddComponent<CharacterController>();
            characterController.height = 2.45f;
            characterController.radius = 0.34f;
            characterController.center = new Vector3(0f, 1.20f, 0f);
            characterController.stepOffset = 0.32f;
            characterController.slopeLimit = 48f;
            characterController.skinWidth = 0.045f;
            playerHealth = playerObject.AddComponent<FirefighterHealth>();
            playerHealth.ResetHealth();

            currentAppearance = automatedSmoke || Application.isBatchMode
                ? FirefighterCustomizationCatalog.DefaultAppearance
                : FirefighterCustomizationStore.Load();
            playerView = playerObject.AddComponent<ProceduralFirefighterView>();
            playerView.Build(
                palette,
                palette.SafetyYellow,
                "P1  ENGINE-04",
                true,
                currentAppearance);
            ApplyAimTransform();

            var anchorObject = new GameObject("Physics Nozzle Hand Anchor");
            anchorObject.transform.SetParent(transform, false);
            GetDesiredPhysicsNozzleBodyPose(
                out var initialBodyPosition,
                out var initialBodyRotation);
            anchorObject.transform.SetPositionAndRotation(
                initialBodyPosition,
                initialBodyRotation);
            nozzleAnchorBody = anchorObject.AddComponent<Rigidbody>();
            nozzleAnchorBody.isKinematic = true;
            nozzleAnchorBody.useGravity = false;
            nozzleAnchorBody.interpolation = RigidbodyInterpolation.Interpolate;
            nozzleAnchorBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var nozzleBody = physicsNozzle.NozzleBody;
            if (nozzleBody == null)
            {
                return Fail("TRAINING_GAME_NOZZLE_BODY_MISSING");
            }

            nozzleBody.position = initialBodyPosition;
            nozzleBody.rotation = initialBodyRotation;
            nozzleBody.useGravity = false;
            nozzleBody.linearDamping = 2.5f;
            nozzleBody.angularDamping = 4f;
            nozzleBody.maxLinearVelocity = 25f;
            nozzleBody.maxAngularVelocity = 30f;
            nozzleBody.interpolation = RigidbodyInterpolation.Interpolate;
            nozzleBody.linearVelocity = Vector3.zero;
            nozzleBody.angularVelocity = Vector3.zero;
            nozzleJoint = nozzleBody.gameObject.AddComponent<ConfigurableJoint>();
            nozzleJoint.connectedBody = nozzleAnchorBody;
            nozzleJoint.autoConfigureConnectedAnchor = false;
            nozzleJoint.anchor = Vector3.zero;
            nozzleJoint.connectedAnchor = Vector3.zero;
            nozzleJoint.xMotion = ConfigurableJointMotion.Locked;
            nozzleJoint.yMotion = ConfigurableJointMotion.Locked;
            nozzleJoint.zMotion = ConfigurableJointMotion.Locked;
            nozzleJoint.angularXMotion = ConfigurableJointMotion.Free;
            nozzleJoint.angularYMotion = ConfigurableJointMotion.Free;
            nozzleJoint.angularZMotion = ConfigurableJointMotion.Free;
            nozzleJoint.projectionMode = JointProjectionMode.PositionAndRotation;
            nozzleJoint.projectionDistance = 0.03f;
            nozzleJoint.projectionAngle = 2f;
            nozzleJoint.enableCollision = false;
            nozzleBody.Sleep();
            return true;
        }

        private void GetDesiredPhysicsNozzleBodyPose(
            out Vector3 bodyPosition,
            out Quaternion bodyRotation)
        {
            var desiredOutlet = playerView.NozzleOutlet;
            var physicsOutlet = physicsNozzle.Outlet;
            bodyRotation = desiredOutlet.rotation *
                           Quaternion.Inverse(physicsOutlet.localRotation);
            var scaledLocalOutlet = Vector3.Scale(
                physicsOutlet.localPosition,
                physicsNozzle.NozzleBody.transform.lossyScale);
            bodyPosition = desiredOutlet.position - bodyRotation * scaledLocalOutlet;
        }

        private bool BuildWetGridVisuals()
        {
            wetSurfaceVisuals.Clear();
            for (var i = 0; i < wetSurfaces.Length; i++)
            {
                var surface = wetSurfaces[i];
                if (surface == null || surface.TargetCollider == null)
                {
                    return Fail("TRAINING_GAME_WET_TILE_INVALID");
                }

                var visual = ProceduralSceneUtility.CreatePrimitive(
                    surface.transform,
                    $"Wet Grid Visual {i + 1:00}",
                    PrimitiveType.Cube,
                    new Vector3(0f, 0.045f, 0f),
                    new Vector3(0.94f, 0.055f, 0.94f),
                    palette.Concrete);
                wetSurfaceVisuals.Add(new WetSurfaceVisual
                {
                    Surface = surface,
                    Renderer = visual.GetComponent<Renderer>(),
                });
            }

            return wetSurfaceVisuals.Count == ExpectedWetTileCount;
        }

        private bool BuildFireTargets()
        {
            fireTargets = new FireTarget[FireTargetCount];
            fireHazardColliders = new SphereCollider[FireTargetCount];
            for (var i = 0; i < fireTargets.Length; i++)
            {
                var fireObject = new GameObject($"Fire Receiver {i + 1:00}");
                fireObject.transform.SetParent(transform, false);
                fireObject.transform.position = layout.FirePositions[i];
                var collider = fireObject.AddComponent<SphereCollider>();
                collider.center = new Vector3(0f, 0.72f, 0f);
                collider.radius = 0.78f;
                collider.isTrigger = false;

                var target = fireObject.AddComponent<FireTarget>();
                target.Configure(
                    unchecked((ulong)(8101 + i)),
                    layout.FireNames[i],
                    palette,
                    collider,
                    physicsNozzle.Outlet);
                target.SuppressionApplied += HandleFireSuppressionApplied;
                target.Extinguished += HandleFireExtinguished;
                var binding = fireObject.AddComponent<FluidReceiverBinding>();
                binding.Configure(
                    target,
                    new Collider[] { collider },
                    new[] { 1 },
                    receiverRegistry);
                if (!binding.IsRegistered)
                {
                    return Fail($"TRAINING_GAME_FIRE_BINDING_FAILED_{i + 1}");
                }

                fireTargets[i] = target;
                fireHazardColliders[i] = collider;
            }

            return true;
        }

        private bool BuildHouseholdProps()
        {
            householdProps = GetComponentsInChildren<InteractiveHouseholdProp>(true)
                .Where(prop => prop != null)
                .OrderBy(prop => prop.StableId)
                .ToArray();
            if (householdProps.Length != ExpectedInteractivePropCount ||
                forceQueue == null ||
                receiverRegistry == null ||
                physicsNozzle?.Outlet == null)
            {
                return Fail("TRAINING_GAME_HOUSEHOLD_PROP_COUNT_INVALID");
            }

            for (var i = 0; i < householdProps.Length; i++)
            {
                var prop = householdProps[i];
                if (!prop.Activate(
                        receiverRegistry,
                        forceQueue,
                        physicsNozzle.Outlet))
                {
                    return Fail($"TRAINING_GAME_HOUSEHOLD_PROP_BINDING_FAILED_{i + 1}");
                }
            }

            return true;
        }

        private bool BuildRescueCivilians()
        {
            rescueCivilians = new RescueCivilian[RescueCivilianCount];
            var root = new GameObject("Apartment Rescue Civilians").transform;
            root.SetParent(transform, false);
            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                var civilianObject = new GameObject($"Rescue Civilian {i + 1:00}");
                civilianObject.transform.SetParent(root, false);
                var civilian = civilianObject.AddComponent<RescueCivilian>();
                civilian.Configure(
                    i + 1,
                    layout.CivilianNames[i],
                    layout.CivilianPositions[i],
                    layout.CivilianRequiredFireIndices[i],
                    palette);
                civilian.StateChanged += HandleCivilianStateChanged;
                rescueCivilians[i] = civilian;
            }

            return rescueCivilians.All(civilian => civilian != null);
        }

        private bool SetupLoopbackNetwork()
        {
            var runtimeObject = new GameObject("Local Loopback Network Runtime");
            runtimeObject.transform.SetParent(transform, false);
            serverAuthority = runtimeObject.AddComponent<ServerPhysicsAuthority>();
            networkBootstrap = runtimeObject.AddComponent<NetworkPhysicsHarnessBootstrap>();
            networkBootstrap.Configure(
                networkProfile,
                coordinator,
                serverAuthority,
                diagnostics,
                NetworkSessionEpoch,
                ExpectedLoopbackPeerCount,
                true,
                NetworkAuthorityRegistrationId,
                false);

            networkHub = new LoopbackTransportHub(5, 128, 8192);
            hostTransport = new LoopbackTransportAdapter(networkHub, 1UL);
            if (!hostTransport.TryStartServer(
                    NetworkSessionEpoch,
                    ExpectedLoopbackPeerCount) ||
                !networkBootstrap.TryBindRuntimeTransport(hostTransport, 1UL))
            {
                return Fail("TRAINING_GAME_LOOPBACK_HOST_FAILED");
            }

            clientTransports = new LoopbackTransportAdapter[ExpectedLoopbackPeerCount - 1];
            for (var i = 0; i < clientTransports.Length; i++)
            {
                var client = new LoopbackTransportAdapter(networkHub, 1UL);
                clientTransports[i] = client;
                if (!client.TryStartClient(NetworkSessionEpoch, unchecked((ulong)(i + 2))))
                {
                    return Fail($"TRAINING_GAME_LOOPBACK_CLIENT_FAILED_{i + 2}");
                }
            }

            return networkBootstrap.TryInitialize() ||
                   Fail(networkBootstrap.InitializationError);
        }

        private void BuildPeerVisuals()
        {
            var accents = new[]
            {
                palette.NetworkCyan,
                palette.NetworkGreen,
                palette.NetworkPurple,
            };
            var centers = new[]
            {
                new Vector3(-5.0f, 0.05f, 5.5f),
                new Vector3(5.5f, 0.05f, 5.0f),
                new Vector3(5.5f, 0.05f, -2.2f),
            };
            for (var i = 0; i < ExpectedLoopbackPeerCount - 1; i++)
            {
                var peerId = unchecked((ulong)(i + 2));
                var peerObject = new GameObject($"Loopback Peer {peerId}");
                peerObject.transform.SetParent(transform, false);
                peerObject.transform.position = centers[i];
                var view = peerObject.AddComponent<ProceduralFirefighterView>();
                view.Build(
                    palette,
                    accents[i],
                    $"P{peerId}  RESCUE-{i + 2:00}  •  {24 + i * 11}ms",
                    false,
                    FirefighterCustomizationCatalog.GetPreset(i + 1));
                peerVisuals.Add(new PeerVisual
                {
                    PeerId = peerId,
                    Root = peerObject.transform,
                    View = view,
                    Center = centers[i],
                    Phase = i * 2.1f,
                    Radius = 1.2f + i * 0.35f,
                });
            }
        }

        private void BuildHoseAndWaterVisuals()
        {
            supplyHoseLine = CreateLineRenderer(
                "Supply Hose",
                palette.SafetyYellow,
                0.14f,
                0.10f,
                30);
            waterMistLine = CreateLineRenderer(
                "Water Mist",
                palette.Water,
                0.22f,
                0.035f,
                20);
            waterJetLine = CreateLineRenderer(
                "Water Jet Core",
                palette.Water,
                0.075f,
                0.018f,
                20);
            waterMistLine.numCornerVertices = 5;
            waterMistLine.numCapVertices = 5;
            waterJetLine.numCornerVertices = 6;
            waterJetLine.numCapVertices = 6;
            waterMistLine.enabled = false;
            waterJetLine.enabled = false;
        }

        private LineRenderer CreateLineRenderer(
            string name,
            Material material,
            float startWidth,
            float endWidth,
            int positions)
        {
            var lineObject = new GameObject(name);
            lineObject.transform.SetParent(transform, false);
            var line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = positions;
            line.sharedMaterial = material;
            line.startWidth = startWidth;
            line.endWidth = endWidth;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private bool ValidateRuntime()
        {
            if (ActiveCoordinatorCount != 1 || coordinator == null || !coordinator.enabled)
            {
                return Fail("TRAINING_GAME_COORDINATOR_COUNT_INVALID");
            }

            if (FireCount != FireTargetCount ||
                WetTileCount != ExpectedWetTileCount ||
                CivilianCount != RescueCivilianCount ||
                InteractivePropCount != ExpectedInteractivePropCount ||
                playerHealth == null ||
                fireHazardColliders.Length != FireTargetCount)
            {
                return Fail("TRAINING_GAME_OBJECT_COUNT_INVALID");
            }

            if (NetworkConnectedPeerCount != ExpectedLoopbackPeerCount ||
                networkBootstrap == null ||
                !networkBootstrap.IsInitialized)
            {
                return Fail("TRAINING_GAME_NETWORK_NOT_READY");
            }

            if (!physicsNozzle.IsValidDynamic)
            {
                return Fail(
                    "TRAINING_GAME_NOZZLE_INVALID_" + physicsNozzle.LastValidationCode);
            }

            return true;
        }

        private void HandlePauseAndCursorInput()
        {
            if (customizationOpen)
            {
                if (Input.GetKeyDown(KeyCode.V))
                {
                    customizationBackView = !customizationBackView;
                    return;
                }

                if (Input.GetKeyDown(KeyCode.C) || Input.GetKeyDown(KeyCode.Escape))
                {
                    CloseCustomization(true, false);
                }

                return;
            }

            if (Input.GetKeyDown(KeyCode.C) && !PlayerIsDowned)
            {
                OpenCustomization();
                return;
            }

            if (Input.GetKeyDown(KeyCode.P))
            {
                paused = !paused;
                Time.timeScale = paused ? 0f : originalTimeScale;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                cursorCaptured = !cursorCaptured;
                ApplyCursorState();
            }
            else if (!cursorCaptured && Input.GetMouseButtonDown(0))
            {
                cursorCaptured = true;
                suppressSprayThisFrame = true;
                ApplyCursorState();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                ResetMission();
            }
        }

        private void OpenCustomization()
        {
            if (!IsReady || customizationOpen || PlayerIsDowned)
            {
                return;
            }

            customizationSnapshot = currentAppearance;
            cursorCapturedBeforeCustomization = cursorCaptured;
            customizationOpen = true;
            customizationBackView = false;
            cursorCaptured = false;
            moveAmount = 0f;
            SetPressureTarget(0f);
            ApplyCursorState();
        }

        private void CloseCustomization(bool restoreSnapshot, bool save)
        {
            if (!customizationOpen)
            {
                return;
            }

            if (restoreSnapshot)
            {
                ApplyPlayerAppearance(customizationSnapshot);
            }
            else if (save)
            {
                FirefighterCustomizationStore.Save(currentAppearance);
                customizationSavedTimer = 2.4f;
            }

            customizationOpen = false;
            cursorCaptured = cursorCapturedBeforeCustomization;
            suppressSprayUntilMouseReleased = true;
            SetPressureTarget(0f);
            ApplyCursorState();
        }

        private void ApplyPlayerAppearance(FirefighterAppearance appearance)
        {
            currentAppearance = FirefighterCustomizationCatalog.Sanitize(appearance);
            playerView?.ApplyAppearance(currentAppearance);
        }

        private void SetCustomizationOption(
            CustomizationOption option,
            int value)
        {
            if (option == CustomizationOption.Preset)
            {
                ApplyPlayerAppearance(
                    FirefighterCustomizationCatalog.GetPreset(value));
                return;
            }

            var appearance = currentAppearance;
            appearance.customized = true;
            switch (option)
            {
                case CustomizationOption.Body:
                    appearance.bodyStyleIndex = value;
                    break;
                case CustomizationOption.Skin:
                    appearance.skinToneIndex = value;
                    break;
                case CustomizationOption.Coat:
                    appearance.coatColorIndex = value;
                    break;
                case CustomizationOption.Trousers:
                    appearance.trouserColorIndex = value;
                    break;
                case CustomizationOption.Helmet:
                    appearance.helmetColorIndex = value;
                    break;
                case CustomizationOption.Reflective:
                    appearance.reflectiveColorIndex = value;
                    break;
            }

            ApplyPlayerAppearance(appearance);
        }

        private void HandlePlayerInput()
        {
            if (cursorCaptured)
            {
                ApplyMouseLook(
                    Input.GetAxisRaw("Mouse X"),
                    Input.GetAxisRaw("Mouse Y"));
            }

            yaw += ((Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) -
                    (Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f)) *
                   72f * Time.deltaTime;
            pitch += ((Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) -
                      (Input.GetKey(KeyCode.DownArrow) ? 1f : 0f)) *
                     48f * Time.deltaTime;
            pitch = Mathf.Clamp(pitch, -24f, 46f);
            ApplyAimTransform();

            if (Input.GetKeyDown(KeyCode.E))
            {
                UpdateInteractionTarget();
                HandleInteractionInput();
            }

            if (Input.GetMouseButtonDown(1) && heldProp != null)
            {
                ReleaseHeldProp(heldProp.CanThrow);
            }

            var horizontal = (Input.GetKey(KeyCode.D) ? 1f : 0f) -
                             (Input.GetKey(KeyCode.A) ? 1f : 0f);
            var vertical = (Input.GetKey(KeyCode.W) ? 1f : 0f) -
                           (Input.GetKey(KeyCode.S) ? 1f : 0f);
            var input = Vector2.ClampMagnitude(new Vector2(horizontal, vertical), 1f);
            var yawRotation = Quaternion.Euler(0f, yaw, 0f);
            var movement = yawRotation * new Vector3(input.x, 0f, input.y);
            moveAmount = input.magnitude;
            var speed = Input.GetKey(KeyCode.LeftShift) ? SprintSpeed : WalkSpeed;
            if (heldProp != null)
            {
                speed *= heldProp.IsHeavy
                    ? HeavyCarrySpeedMultiplier
                    : MediumCarrySpeedMultiplier;
            }

            UpdateBodyFacing(movement, false);
            MoveCharacter(
                movement * speed,
                Time.deltaTime,
                Input.GetKeyDown(KeyCode.Space) &&
                (heldProp == null || !heldProp.IsHeavy));
            if (characterController.transform.position.y < -4f)
            {
                MovePlayerForTests(layout.PlayerSpawn);
                yaw = 0f;
                bodyYaw = 0f;
                pitch = 8f;
                ApplyAimTransform();
            }
        }

        private void UpdateInteractionTarget()
        {
            interactionCivilian = null;
            interactionProp = null;
            interactionPrompt = string.Empty;
            if (!IsReady || paused || customizationOpen || missionComplete ||
                PlayerIsDowned ||
                characterController == null || playerView?.NozzleOutlet == null)
            {
                return;
            }

            if (heldProp != null)
            {
                interactionPrompt = heldProp.CanThrow
                    ? $"E  DROP   •   RMB  THROW   •   {heldProp.DisplayName}"
                    : $"E / RMB  PLACE   •   HEAVY LOAD   •   {heldProp.DisplayName}";
                return;
            }

            if (escortingCivilian != null && escortingCivilian.IsFollowing)
            {
                interactionPrompt =
                    $"ESCORT {escortingCivilian.DisplayName} TO THE GREEN SAFE ZONE";
                return;
            }

            var origin = characterController.transform.position + Vector3.up * 1.15f;
            var aimForward = playerView.NozzleOutlet.forward.normalized;
            var bestScore = float.PositiveInfinity;
            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                var civilian = rescueCivilians[i];
                if (civilian == null ||
                    civilian.State != RescueCivilianState.Trapped ||
                    !TryScoreInteraction(
                        origin,
                        aimForward,
                        civilian.InteractionPoint,
                        null,
                        out var score) ||
                    score >= bestScore)
                {
                    continue;
                }

                bestScore = score - 0.15f;
                interactionCivilian = civilian;
                interactionProp = null;
            }

            for (var i = 0; i < householdProps.Length; i++)
            {
                var prop = householdProps[i];
                if (prop == null ||
                    prop.IsCarried ||
                    !TryScoreInteraction(
                        origin,
                        aimForward,
                        prop.InteractionPoint,
                        prop.transform,
                        out var score) ||
                    score >= bestScore)
                {
                    continue;
                }

                bestScore = score;
                interactionCivilian = null;
                interactionProp = prop;
            }

            if (interactionCivilian != null)
            {
                var requiredFire = GetRequiredFire(interactionCivilian);
                interactionPrompt = requiredFire != null && !requiredFire.IsExtinguished
                    ? $"ROOM TOO HOT   •   EXTINGUISH {requiredFire.DisplayName} FIRST"
                    : $"E  ASSIST {interactionCivilian.DisplayName}   •   ESCORT TO SAFE ZONE";
            }
            else if (interactionProp != null)
            {
                interactionPrompt = interactionProp.IsHeavy
                    ? $"E  LIFT {interactionProp.DisplayName}   •   CAN BLOCK DOORWAYS"
                    : $"E  PICK UP {interactionProp.DisplayName}   •   WATER CAN PUSH IT";
            }
        }

        private bool TryScoreInteraction(
            Vector3 origin,
            Vector3 aimForward,
            Vector3 target,
            Transform targetRoot,
            out float score)
        {
            score = float.PositiveInfinity;
            var direction = target - origin;
            var distance = direction.magnitude;
            if (distance <= 0.05f || distance > InteractionRange)
            {
                return false;
            }

            var facing = Vector3.Dot(aimForward, direction / distance);
            if (facing < InteractionFacingThreshold ||
                !HasInteractionLineOfSight(origin, target, targetRoot))
            {
                return false;
            }

            score = distance + (1f - facing) * 0.85f;
            return true;
        }

        private static bool HasInteractionLineOfSight(
            Vector3 origin,
            Vector3 target,
            Transform targetRoot)
        {
            var direction = target - origin;
            var distance = direction.magnitude;
            var rayDistance = targetRoot == null
                ? Mathf.Max(0f, distance - 0.12f)
                : distance + 0.12f;
            if (rayDistance <= 0.001f ||
                !UnityEngine.Physics.Raycast(
                    origin,
                    direction / distance,
                    out var hit,
                    rayDistance,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return targetRoot != null &&
                   (hit.collider.transform == targetRoot ||
                    hit.collider.transform.IsChildOf(targetRoot));
        }

        private bool HandleInteractionInput()
        {
            if (!IsReady || paused || customizationOpen || missionComplete ||
                PlayerIsDowned ||
                coordinator == null || !coordinator.HasSimulationAuthority)
            {
                return false;
            }

            if (heldProp != null)
            {
                return ReleaseHeldProp(false);
            }

            if (interactionCivilian != null)
            {
                var requiredFire = GetRequiredFire(interactionCivilian);
                if (requiredFire != null && !requiredFire.IsExtinguished)
                {
                    ShowInteractionToast(
                        $"TOO HOT TO ENTER   •   EXTINGUISH {requiredFire.DisplayName}",
                        2.2f);
                    return false;
                }

                if (escortingCivilian != null && escortingCivilian.IsFollowing)
                {
                    ShowInteractionToast("FINISH THE CURRENT RESCUE FIRST", 1.8f);
                    return false;
                }

                if (!interactionCivilian.TryBeginEscort(
                        true,
                        characterController.transform.position))
                {
                    return false;
                }

                escortingCivilian = interactionCivilian;
                ShowInteractionToast(
                    $"{escortingCivilian.DisplayName} IS FOLLOWING   •   REACH SAFE ZONE",
                    2.5f);
                interactionCivilian = null;
                return true;
            }

            if (interactionProp == null || escortingCivilian != null)
            {
                return false;
            }

            if (!interactionProp.BeginCarry(characterController))
            {
                return false;
            }

            heldProp = interactionProp;
            interactionProp = null;
            ShowInteractionToast(
                heldProp.IsHeavy
                    ? $"LIFTING {heldProp.DisplayName}   •   MOVEMENT SLOWED"
                    : $"PICKED UP {heldProp.DisplayName}   •   RMB TO THROW",
                1.8f);
            return true;
        }

        private FireTarget GetRequiredFire(RescueCivilian civilian)
        {
            if (civilian == null ||
                civilian.RequiredFireIndex < 0 ||
                civilian.RequiredFireIndex >= fireTargets.Length)
            {
                return null;
            }

            return fireTargets[civilian.RequiredFireIndex];
        }

        private bool ReleaseHeldProp(bool throwProp)
        {
            if (heldProp == null)
            {
                return false;
            }

            var released = heldProp;
            var velocity = Vector3.zero;
            if (throwProp && released.CanThrow && playerView?.NozzleOutlet != null)
            {
                var speed = released.Size == HouseholdPropSize.Small
                    ? SmallPropThrowSpeed
                    : MediumPropThrowSpeed;
                velocity = playerView.NozzleOutlet.forward.normalized * speed +
                           Vector3.up * 1.15f;
            }

            heldProp = null;
            released.Release(velocity);
            ShowInteractionToast(
                velocity.sqrMagnitude > 0.01f
                    ? $"THREW {released.DisplayName}"
                    : $"PLACED {released.DisplayName}",
                1.35f);
            return true;
        }

        private void UpdateCarriedPropPose()
        {
            if (heldProp == null || characterController == null)
            {
                return;
            }

            var forward = Vector3.ProjectOnPlane(
                characterController.transform.forward,
                Vector3.up).normalized;
            if (forward.sqrMagnitude <= 0.001f)
            {
                forward = Vector3.forward;
            }

            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var distance = heldProp.IsHeavy ? 1.65f : 1.05f;
            var height = heldProp.IsHeavy
                ? 0.10f
                : heldProp.Size == HouseholdPropSize.Small
                    ? 1.08f
                    : 0.58f;
            var lateral = heldProp.IsHeavy ? 0f : -0.48f;
            var position = characterController.transform.position +
                           forward * distance +
                           right * lateral +
                           Vector3.up * height;
            var rotation = Quaternion.LookRotation(forward, Vector3.up);
            heldProp.MoveCarried(position, rotation);
        }

        private void UpdateRescueCivilians()
        {
            UpdateRescueCivilians(Time.deltaTime);
        }

        private void UpdateRescueCivilians(float deltaTime)
        {
            if (characterController == null)
            {
                return;
            }

            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                var civilian = rescueCivilians[i];
                if (civilian == null)
                {
                    continue;
                }

                if (civilian.IsFollowing &&
                    !PlayerIsDowned &&
                    coordinator != null &&
                    coordinator.HasSimulationAuthority)
                {
                    civilian.UpdateEscort(
                        characterController.transform.position,
                        characterController.transform.forward,
                        deltaTime);
                    civilian.TryCompleteRescue(
                        layout.RescueZonePosition,
                        layout.RescueZoneRadius);
                }

                civilian.UpdatePresentation(Time.time);
            }
        }

        private void HandleCivilianStateChanged(
            RescueCivilian civilian,
            RescueCivilianState state)
        {
            if (civilian == null)
            {
                return;
            }

            if (state == RescueCivilianState.Rescued)
            {
                if (escortingCivilian == civilian)
                {
                    escortingCivilian = null;
                }

                ShowInteractionToast(
                    $"CIVILIAN RESCUED   •   {civilian.DisplayName}   •   " +
                    $"{RescuedCivilianCount}/{RescueCivilianCount}",
                    2.8f);
                Debug.Log(
                    $"[FIRECOOP_GAME_CIVILIAN_RESCUED] civilian={civilian.DisplayName} " +
                    $"rescued={RescuedCivilianCount}/{RescueCivilianCount}");
            }
        }

        private void RecoverLostProps()
        {
            for (var i = 0; i < householdProps.Length; i++)
            {
                var prop = householdProps[i];
                if (prop != null && prop.NeedsRecovery)
                {
                    prop.ResetProp();
                }
            }
        }

        private void ShowInteractionToast(string text, float seconds)
        {
            interactionToast = text ?? string.Empty;
            interactionToastTimer = Mathf.Max(0f, seconds);
        }

        private bool TryStartJump()
        {
            if (PlayerIsDowned || !IsPlayerGroundedForJump())
            {
                return false;
            }

            verticalVelocity = Mathf.Sqrt(JumpHeight * -2f * Gravity);
            return true;
        }

        private void MoveCharacter(
            Vector3 planarVelocity,
            float deltaTime,
            bool jumpRequested)
        {
            if (characterController == null || deltaTime <= 0f)
            {
                return;
            }

            if (PlayerIsDowned)
            {
                planarVelocity = Vector3.zero;
                jumpRequested = false;
            }

            if (IsPlayerGroundedForJump() && verticalVelocity < 0f)
            {
                verticalVelocity = -2f;
            }

            if (jumpRequested)
            {
                TryStartJump();
            }

            verticalVelocity += Gravity * deltaTime;
            characterController.Move(
                (planarVelocity + Vector3.up * verticalVelocity) * deltaTime);
        }

        private bool IsPlayerGroundedForJump()
        {
            if (characterController == null)
            {
                return false;
            }

            if (characterController.isGrounded)
            {
                return true;
            }

            var probeOrigin = characterController.transform.position +
                              Vector3.up * 0.18f;
            return UnityEngine.Physics.Raycast(
                probeOrigin,
                Vector3.down,
                0.30f,
                ~0,
                QueryTriggerInteraction.Ignore);
        }

        private void UpdateBodyFacing(Vector3 movement, bool snap)
        {
            movement.y = 0f;
            if (movement.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            var targetYaw = Mathf.Atan2(movement.x, movement.z) * Mathf.Rad2Deg;
            bodyYaw = snap
                ? targetYaw
                : Mathf.LerpAngle(
                    bodyYaw,
                    targetYaw,
                    1f - Mathf.Exp(-BodyTurnSharpness * Time.deltaTime));
        }

        private void ApplyMouseLook(float mouseX, float mouseY)
        {
            yaw += mouseX * MouseYawSensitivity;
            pitch += mouseY * MousePitchSensitivity;
        }

        private void ApplyAimTransform()
        {
            if (characterController != null)
            {
                characterController.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        private void UpdatePressureInput()
        {
            var mouseHeld = mouseHeldOverride ?? Input.GetMouseButton(0);
            var held = sprayOverride ??
                       (!automatedSmoke &&
                        !suppressSprayThisFrame &&
                        !suppressSprayUntilMouseReleased &&
                        mouseHeld);
            if (paused || customizationOpen || PlayerIsDowned)
            {
                held = false;
            }

            SetPressureTarget(held ? 1f : 0f);
        }

        private void UpdatePlayerFireDamage(float deltaTime)
        {
            if (playerHealth == null)
            {
                return;
            }

            activeFireContactCount = 0;
            activeFireExposure = 0f;
            var damageEnabled = IsReady &&
                                !paused &&
                                !customizationOpen &&
                                !missionComplete &&
                                !playerHealth.IsDowned &&
                                coordinator != null &&
                                coordinator.HasSimulationAuthority;
            if (damageEnabled &&
                TryGetPlayerWorldCapsule(
                    out var capsuleBottom,
                    out var capsuleTop,
                    out var capsuleRadius))
            {
                var hazardCount = Mathf.Min(
                    fireTargets.Length,
                    fireHazardColliders.Length);
                for (var i = 0; i < hazardCount; i++)
                {
                    var target = fireTargets[i];
                    var hazard = fireHazardColliders[i];
                    if (target == null ||
                        target.IsExtinguished ||
                        hazard == null ||
                        !hazard.enabled ||
                        !hazard.gameObject.activeInHierarchy ||
                        !DoesSphereTouchCapsule(
                            hazard,
                            capsuleBottom,
                            capsuleTop,
                            capsuleRadius))
                    {
                        continue;
                    }

                    activeFireContactCount++;
                    activeFireExposure += target.Heat01;
                }
            }

            var wasDowned = playerHealth.IsDowned;
            playerHealth.TickAccumulatedFireExposure(
                activeFireExposure,
                Mathf.Max(0f, deltaTime));
            if (!wasDowned && playerHealth.IsDowned)
            {
                HandlePlayerDowned();
            }
        }

        private bool TryGetPlayerWorldCapsule(
            out Vector3 bottom,
            out Vector3 top,
            out float radius)
        {
            bottom = Vector3.zero;
            top = Vector3.zero;
            radius = 0f;
            if (characterController == null || !characterController.enabled)
            {
                return false;
            }

            var playerTransform = characterController.transform;
            var scale = playerTransform.lossyScale;
            var horizontalScale = Mathf.Max(
                Mathf.Abs(scale.x),
                Mathf.Abs(scale.z));
            radius = characterController.radius * horizontalScale;
            var height = characterController.height * Mathf.Abs(scale.y);
            var center = playerTransform.TransformPoint(characterController.center);
            var innerHalfHeight = Mathf.Max(0f, height * 0.5f - radius);
            var vertical = playerTransform.up * innerHalfHeight;
            bottom = center - vertical;
            top = center + vertical;
            return radius > 0f;
        }

        private bool DoesSphereTouchCapsule(
            SphereCollider sphere,
            Vector3 capsuleBottom,
            Vector3 capsuleTop,
            float capsuleRadius)
        {
            var scale = sphere.transform.lossyScale;
            var sphereScale = Mathf.Max(
                Mathf.Abs(scale.x),
                Mathf.Abs(scale.y),
                Mathf.Abs(scale.z));
            var sphereRadius = sphere.radius * sphereScale;
            var contactRadius = capsuleRadius +
                                sphereRadius +
                                characterController.skinWidth +
                                FireContactPadding;
            var sphereCenter = sphere.transform.TransformPoint(sphere.center);
            return PointSegmentSqrDistance(
                       sphereCenter,
                       capsuleBottom,
                       capsuleTop) <=
                   contactRadius * contactRadius;
        }

        private static float PointSegmentSqrDistance(
            Vector3 point,
            Vector3 segmentStart,
            Vector3 segmentEnd)
        {
            var segment = segmentEnd - segmentStart;
            var lengthSquared = segment.sqrMagnitude;
            if (lengthSquared <= 0.000001f)
            {
                return (point - segmentStart).sqrMagnitude;
            }

            var t = Mathf.Clamp01(
                Vector3.Dot(point - segmentStart, segment) / lengthSquared);
            var closestPoint = segmentStart + segment * t;
            return (point - closestPoint).sqrMagnitude;
        }

        private void HandlePlayerDowned()
        {
            moveAmount = 0f;
            sprayOverride = false;
            suppressSprayUntilMouseReleased = true;
            pressureController?.TryResetPressure();
            if (heldProp != null)
            {
                var released = heldProp;
                heldProp = null;
                released.Release(Vector3.zero);
            }

            interactionCivilian = null;
            interactionProp = null;
            interactionPrompt = string.Empty;
            interactionToast = string.Empty;
            interactionToastTimer = 0f;
            Debug.Log(
                $"[FIRECOOP_GAME_PLAYER_DOWN] seconds={missionElapsed:F1} " +
                $"fireContacts={activeFireContactCount}");
        }

        private void SetPressureTarget(float pressure01)
        {
            if (pressureController == null)
            {
                return;
            }

            pressureController.TrySetTargetPressure(Mathf.Clamp01(pressure01));
        }

        private void UpdatePlayerPresentation()
        {
            if (playerView == null)
            {
                return;
            }

            playerView.SetPresentation(
                moveAmount,
                Mathf.DeltaAngle(yaw, bodyYaw),
                pitch,
                CurrentPressure01,
                CurrentPressure01 > 0.04f,
                Time.time);
        }

        private void UpdatePeerVisuals()
        {
            var time = Time.time;
            for (var i = 0; i < peerVisuals.Count; i++)
            {
                var peer = peerVisuals[i];
                var angle = time * (0.22f + i * 0.035f) + peer.Phase;
                var offset = new Vector3(
                    Mathf.Sin(angle) * peer.Radius,
                    0f,
                    Mathf.Cos(angle * 0.83f) * peer.Radius * 0.65f);
                var previous = peer.Root.position;
                var target = peer.Center + offset;
                peer.Root.position = Vector3.Lerp(
                    peer.Root.position,
                    target,
                    1f - Mathf.Exp(-1.8f * Time.deltaTime));
                var velocity = peer.Root.position - previous;
                if (velocity.sqrMagnitude > 0.00001f)
                {
                    peer.Root.rotation = Quaternion.Slerp(
                        peer.Root.rotation,
                        Quaternion.LookRotation(velocity.normalized, Vector3.up),
                        1f - Mathf.Exp(-8f * Time.deltaTime));
                }

                peer.View.SetPresentation(
                    0.42f,
                    0f,
                    4f + Mathf.Sin(time + i) * 3f,
                    0f,
                    false,
                    time + peer.Phase);
            }
        }

        private void UpdateWaterPresentation()
        {
            if (waterJetLine == null || waterMistLine == null || playerView?.NozzleOutlet == null)
            {
                return;
            }

            var pressure = CurrentPressure01;
            var active = pressure > 0.015f;
            waterJetLine.enabled = active;
            waterMistLine.enabled = active;
            if (!active)
            {
                return;
            }

            var outlet = playerView.NozzleOutlet;
            var origin = outlet.position;
            var direction = outlet.forward.normalized;
            var distance = MaximumNozzleRange * Mathf.Lerp(0.35f, 1f, pressure);
            if (UnityEngine.Physics.Raycast(
                    origin,
                    direction,
                    out var hit,
                    distance,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                distance = Mathf.Max(0.2f, hit.distance);
            }

            var count = waterJetLine.positionCount;
            for (var i = 0; i < count; i++)
            {
                var t = count > 1 ? (float)i / (count - 1) : 0f;
                var wobble = outlet.right *
                             Mathf.Sin(Time.time * 18f + t * 17f) *
                             0.018f * t * pressure;
                var drop = Vector3.down * (0.22f * t * t * (1.05f - pressure * 0.55f));
                var point = origin + direction * (distance * t) + wobble + drop;
                waterJetLine.SetPosition(i, point);
                waterMistLine.SetPosition(
                    i,
                    point + outlet.up * Mathf.Sin(Time.time * 13f + t * 9f) * 0.02f * t);
            }

            waterJetLine.startWidth = Mathf.Lerp(0.035f, 0.085f, pressure);
            waterMistLine.startWidth = Mathf.Lerp(0.08f, 0.24f, pressure);
        }

        private void UpdateHosePresentation()
        {
            if (supplyHoseLine == null ||
                layout.HydrantOutlet == null ||
                playerView?.HoseAttachment == null ||
                playerView.NozzleOutlet == null)
            {
                return;
            }

            var p0 = layout.HydrantOutlet.position;
            var p3 = playerView.NozzleOutlet.position - playerView.NozzleOutlet.forward * 0.30f;
            var direction = p3 - p0;
            var p1 = p0 + Vector3.up * 0.6f + direction * 0.30f;
            var p2 = playerView.HoseAttachment.position -
                     playerView.NozzleOutlet.forward * 0.65f +
                     Vector3.down * 0.35f;
            var count = supplyHoseLine.positionCount;
            for (var i = 0; i < count; i++)
            {
                var t = count > 1 ? (float)i / (count - 1) : 0f;
                var oneMinusT = 1f - t;
                var point = oneMinusT * oneMinusT * oneMinusT * p0 +
                            3f * oneMinusT * oneMinusT * t * p1 +
                            3f * oneMinusT * t * t * p2 +
                            t * t * t * p3;
                var sag = Mathf.Sin(Mathf.PI * t) *
                          Mathf.Clamp(direction.magnitude * 0.055f, 0.35f, 1.25f);
                point.y = Mathf.Max(0.10f, point.y - sag);
                supplyHoseLine.SetPosition(i, point);
            }
        }

        private void UpdateWetSurfaceVisuals()
        {
            for (var i = 0; i < wetSurfaceVisuals.Count; i++)
            {
                var visual = wetSurfaceVisuals[i];
                if (visual.Surface == null || visual.Renderer == null)
                {
                    continue;
                }

                var wetness = Mathf.Clamp01(visual.Surface.Wetness01);
                var dry = new Color(0.28f, 0.32f, 0.36f);
                var wet = new Color(0.025f, 0.42f, 0.62f);
                var saturated = new Color(0.05f, 0.73f, 0.96f);
                var color = wetness < 0.65f
                    ? Color.Lerp(dry, wet, wetness / 0.65f)
                    : Color.Lerp(wet, saturated, (wetness - 0.65f) / 0.35f);
                ProceduralSceneUtility.SetRendererColor(
                    visual.Renderer,
                    wetPropertyBlock,
                    color,
                    Mathf.Lerp(0.15f, 0.92f, wetness));
            }
        }

        private void UpdateMissionState()
        {
            if (missionComplete ||
                PlayerIsDowned ||
                ExtinguishedFireCount < FireTargetCount ||
                RescuedCivilianCount < RescueCivilianCount)
            {
                return;
            }

            missionComplete = true;
            sprayOverride = false;
            Debug.Log(
                $"[FIRECOOP_GAME_MISSION_COMPLETE] seconds={missionElapsed:F1} " +
                $"averageWetness={AverageWetness01:F3} peers={NetworkConnectedPeerCount} " +
                $"rescued={RescuedCivilianCount}");
        }

        private void HandleFireSuppressionApplied(FireTarget target, float appliedDelta01)
        {
            if (target == null || appliedDelta01 <= 0f)
            {
                return;
            }

            activeSuppressionTarget = target;
            suppressionFeedbackTimer = 0.28f;
        }

        private void HandleFireExtinguished(FireTarget target)
        {
            fireOutFeedbackTarget = target;
            fireOutFeedbackTimer = 2.4f;
            suppressionFeedbackTimer = 0f;
            Debug.Log(
                $"[FIRECOOP_GAME_FIRE_OUT] target={target.DisplayName} " +
                $"remaining={FireTargetCount - ExtinguishedFireCount}");
        }

        private string GetFireFeedbackText()
        {
            if (fireOutFeedbackTimer > 0f && fireOutFeedbackTarget != null)
            {
                return $"FIRE OUT  •  {fireOutFeedbackTarget.DisplayName}";
            }

            if (suppressionFeedbackTimer > 0f && activeSuppressionTarget != null)
            {
                return $"WATER ON TARGET  •  {activeSuppressionTarget.DisplayName}  •  " +
                       $"{activeSuppressionTarget.Suppression01 * 100f:0}% SUPPRESSED";
            }

            return string.Empty;
        }

        private IEnumerator RunAutomatedSmoke()
        {
            yield return null;
            for (var i = 0; i < fireTargets.Length; i++)
            {
                var target = fireTargets[i];
                var targetPoint = target.transform.position + Vector3.up * 0.72f;
                var approach = layout.FireApproachPositions[i];
                MovePlayerForTests(approach);
                AimAtForTests(targetPoint);
                sprayOverride = false;
                for (var settleFrame = 0; settleFrame < 24; settleFrame++)
                {
                    AimAtForTests(targetPoint);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }

                sprayOverride = true;

                var frameBudget = 600;
                while (!target.IsExtinguished && frameBudget-- > 0)
                {
                    AimAtForTests(targetPoint);
                    yield return new WaitForFixedUpdate();
                    yield return null;
                }

                sprayOverride = false;
                if (!target.IsExtinguished)
                {
                    Fail($"TRAINING_GAME_SMOKE_FIRE_TIMEOUT_{i + 1}");
                    Debug.LogError(
                        $"[FIRECOOP_GAME_SMOKE_FAIL] {LastError} " +
                        $"heat={target.Heat01:F3} contacts={target.ContactCount} " +
                        $"pressure={CurrentPressure01:F3} " +
                        $"nozzle={physicsNozzle.Outlet.position} target={targetPoint}");
                    Application.Quit(2);
                    yield break;
                }
            }

            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                var civilian = rescueCivilians[i];
                MovePlayerForTests(layout.CivilianApproachPositions[i]);
                for (var aimSettleFrame = 0; aimSettleFrame < 4; aimSettleFrame++)
                {
                    AimAtForTests(civilian.InteractionPoint);
                    yield return null;
                }

                if (!TryInteractForTests() || !civilian.IsFollowing)
                {
                    Fail($"TRAINING_GAME_SMOKE_CIVILIAN_ASSIST_FAILED_{i + 1}");
                    Debug.LogError($"[FIRECOOP_GAME_SMOKE_FAIL] {LastError}");
                    Application.Quit(4);
                    yield break;
                }

                var route = layout.CivilianEvacuationRoutes[i];
                var routeStart = characterController.transform.position;
                for (var routeIndex = 0; routeIndex < route.Length; routeIndex++)
                {
                    var routeEnd = route[routeIndex];
                    var stepCount = Mathf.Max(
                        1,
                        Mathf.CeilToInt(Vector3.Distance(routeStart, routeEnd) / 0.75f));
                    for (var routeStep = 1; routeStep <= stepCount; routeStep++)
                    {
                        MovePlayerForTests(Vector3.Lerp(
                            routeStart,
                            routeEnd,
                            routeStep / (float)stepCount));
                        UpdateRescueCivilians(0.21f);
                        yield return null;
                    }

                    routeStart = routeEnd;
                }

                var rescueBudget = 180;
                while (!civilian.IsRescued && rescueBudget-- > 0)
                {
                    UpdateRescueCivilians(0.21f);
                    yield return null;
                }

                if (!civilian.IsRescued)
                {
                    Fail($"TRAINING_GAME_SMOKE_CIVILIAN_RESCUE_FAILED_{i + 1}");
                    Debug.LogError($"[FIRECOOP_GAME_SMOKE_FAIL] {LastError}");
                    Application.Quit(5);
                    yield break;
                }

                yield return null;
            }

            var wetTarget = wetSurfaces[wetSurfaces.Length / 2];
            var wetPoint = wetTarget.TargetCollider.bounds.center;
            MovePlayerForTests(new Vector3(wetPoint.x, 0.05f, wetPoint.z - 3.3f));
            AimAtForTests(wetPoint);
            sprayOverride = true;
            var wetBudget = 240;
            while (wetTarget.Wetness01 < 0.16f && wetBudget-- > 0)
            {
                AimAtForTests(wetPoint);
                yield return new WaitForFixedUpdate();
                yield return null;
            }

            sprayOverride = false;
            yield return new WaitForFixedUpdate();
            if (!missionComplete ||
                PlayerIsDowned ||
                PlayerHealth <= 0f ||
                wetTarget.Wetness01 <= 0f ||
                NetworkConnectedPeerCount != ExpectedLoopbackPeerCount ||
                ActiveCoordinatorCount != 1)
            {
                Fail("TRAINING_GAME_SMOKE_FINAL_STATE_INVALID");
                Debug.LogError($"[FIRECOOP_GAME_SMOKE_FAIL] {LastError}");
                Application.Quit(3);
                yield break;
            }

            Debug.Log(
                $"[FIRECOOP_GAME_SMOKE_PASS] fires={ExtinguishedFireCount} " +
                $"civilians={RescuedCivilianCount} props={InteractivePropCount} " +
                $"wetness={wetTarget.Wetness01:F3} peers={NetworkConnectedPeerCount} " +
                $"coordinators={ActiveCoordinatorCount} health={PlayerHealth:F0}");
            Application.Quit(0);
        }

        private void ShutdownNetwork()
        {
            if (clientTransports != null)
            {
                for (var i = 0; i < clientTransports.Length; i++)
                {
                    var client = clientTransports[i];
                    if (client != null && client.IsRunning)
                    {
                        client.Shutdown(NetworkSessionEndReason.Requested);
                    }
                }
            }

            if (networkBootstrap?.RuntimeBridge != null)
            {
                networkBootstrap.PumpRuntime();
            }

            if (hostTransport != null && hostTransport.IsRunning)
            {
                hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
            }

            if (networkBootstrap?.RuntimeBridge != null)
            {
                networkBootstrap.PumpRuntime();
            }

            clientTransports = Array.Empty<LoopbackTransportAdapter>();
            hostTransport = null;
            networkHub = null;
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
            ownsGlobalSettings = true;
        }

        private void ApplyGameEnvironment()
        {
            Time.fixedDeltaTime = 1f / 60f;
            Application.runInBackground = true;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.055f, 0.075f, 0.105f);
            RenderSettings.fogDensity = 0.0085f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.23f, 0.29f, 0.38f);
            RenderSettings.ambientIntensity = 1.0f;
            cursorCaptured = lockCursorOnStart &&
                             !Application.isBatchMode &&
                             !automatedSmoke;
            ApplyCursorState();
        }

        private void ApplyCursorState()
        {
            Cursor.lockState = cursorCaptured
                ? CursorLockMode.Locked
                : CursorLockMode.None;
            Cursor.visible = !cursorCaptured;
        }

        private void RestoreGlobalSettings()
        {
            if (!ownsGlobalSettings)
            {
                return;
            }

            Time.fixedDeltaTime = originalFixedDeltaTime;
            Time.timeScale = originalTimeScale;
            Application.runInBackground = originalRunInBackground;
            RenderSettings.fog = originalFog;
            RenderSettings.fogColor = originalFogColor;
            RenderSettings.fogMode = originalFogMode;
            RenderSettings.fogDensity = originalFogDensity;
            RenderSettings.ambientMode = originalAmbientMode;
            RenderSettings.ambientLight = originalAmbientLight;
            RenderSettings.ambientIntensity = originalAmbientIntensity;
            Cursor.lockState = originalCursorLockMode;
            Cursor.visible = originalCursorVisible;
            ownsGlobalSettings = false;
        }

        private bool Fail(string error)
        {
            LastError = string.IsNullOrEmpty(error)
                ? "TRAINING_GAME_UNKNOWN_FAILURE"
                : error;
            Debug.LogError($"[FIRECOOP_GAME] {LastError}", this);
            return false;
        }

        private static void SetNamedChildActive(
            Transform root,
            string childName,
            bool active)
        {
            if (root == null)
            {
                return;
            }

            var children = root.GetComponentsInChildren<Transform>(true);
            for (var i = 0; i < children.Length; i++)
            {
                if (children[i].name == childName)
                {
                    children[i].gameObject.SetActive(active);
                    return;
                }
            }
        }

        private void OnGUI()
        {
            if (!IsReady)
            {
                return;
            }

            EnsureGuiStyles();
            var scale = Mathf.Min(Screen.width / 1600f, Screen.height / 900f);
            scale = Mathf.Max(0.62f, scale);
            var offsetX = (Screen.width - 1600f * scale) * 0.5f;
            var offsetY = (Screen.height - 900f * scale) * 0.5f;
            var previousMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(
                new Vector3(offsetX, offsetY, 0f),
                Quaternion.identity,
                new Vector3(scale, scale, 1f));

            DrawMissionPanel();
            if (!customizationOpen)
            {
                DrawSquadPanel();
            }

            DrawStatusBar();
            if (customizationOpen)
            {
                DrawCustomizationPanel();
            }
            else
            {
                DrawCrosshair();
                DrawFireDamageFeedback();
                DrawFireFeedback();
                DrawInteractionPrompt();
                if (introTimer > 0f)
                {
                    DrawIntroCard();
                }

                if (PlayerIsDowned)
                {
                    DrawDownedOverlay();
                }
                else if (paused)
                {
                    DrawCenteredOverlay("PAUSED", "Press P to resume");
                }
                else if (missionComplete)
                {
                    DrawMissionCompleteOverlay();
                }

                if (customizationSavedTimer > 0f)
                {
                    DrawCustomizationSavedToast();
                }
            }

            GUI.matrix = previousMatrix;
        }

        private void DrawMissionPanel()
        {
            var panel = new Rect(28f, 28f, 530f, 414f);
            DrawPanel(panel, new Color(0.015f, 0.025f, 0.045f, 0.91f));
            GUI.Label(new Rect(50f, 44f, 480f, 34f), "FIRECOOP // APARTMENT RESCUE", titleStyle);
            GUI.Label(new Rect(50f, 78f, 480f, 26f),
                $"MISSION 05   •   {FormatTime(missionElapsed)}   •   AUTHORITY 60 Hz",
                smallStyle);
            GUI.Label(new Rect(50f, 110f, 480f, 24f),
                $"EXTINGUISH ALL FIRE SOURCES   {ExtinguishedFireCount}/{FireTargetCount}",
                sectionStyle);

            for (var i = 0; i < fireTargets.Length; i++)
            {
                var fire = fireTargets[i];
                var y = 143f + i * 31f;
                GUI.Label(new Rect(52f, y, 250f, 23f),
                    fire.IsExtinguished ? $"✓  {fire.DisplayName}" : $"●  {fire.DisplayName}",
                    fireNameStyle);
                DrawProgressBar(
                    new Rect(310f, y + 5f, 150f, 12f),
                    fire.Suppression01,
                    fire.IsExtinguished
                        ? new Color(0.10f, 0.86f, 0.52f)
                        : new Color(0.12f, 0.76f, 1f));
                GUI.Label(
                    new Rect(470f, y - 1f, 58f, 23f),
                    $"{fire.Suppression01 * 100f:0}%",
                    smallStyle);
            }

            GUI.Label(new Rect(50f, 334f, 480f, 24f),
                $"RESCUE CIVILIANS TO SAFE ZONE   {RescuedCivilianCount}/{RescueCivilianCount}",
                sectionStyle);
            for (var i = 0; i < rescueCivilians.Length; i++)
            {
                var civilian = rescueCivilians[i];
                var column = i % 2;
                var row = i / 2;
                var state = civilian.State switch
                {
                    RescueCivilianState.Trapped => "TRAPPED",
                    RescueCivilianState.Following => "ESCORT",
                    _ => "SAFE",
                };
                GUI.Label(
                    new Rect(52f + column * 238f, 365f + row * 24f, 230f, 23f),
                    $"{(civilian.IsRescued ? "✓" : "●")}  {civilian.DisplayName.Replace("CIVILIAN ", string.Empty)}  {state}",
                    fireNameStyle);
            }
        }

        private void DrawSquadPanel()
        {
            var panel = new Rect(1230f, 28f, 342f, 250f);
            DrawPanel(panel, new Color(0.015f, 0.025f, 0.045f, 0.91f));
            GUI.Label(new Rect(1252f, 44f, 300f, 30f), "LOCAL LOOPBACK SQUAD", titleStyle);
            GUI.Label(new Rect(1252f, 76f, 300f, 24f),
                $"CONNECTED  {NetworkConnectedPeerCount}/{ExpectedLoopbackPeerCount}  •  SERVER AUTH",
                smallStyle);
            for (var i = 0; i < SquadLabels.Length; i++)
            {
                GUI.color = SquadColors[i];
                GUI.DrawTexture(new Rect(1254f, 114f + i * 29f, 9f, 9f), whiteTexture);
                GUI.color = Color.white;
                GUI.Label(
                    new Rect(1272f, 106f + i * 29f, 270f, 25f),
                    SquadLabels[i],
                    bodyStyle);
            }
        }

        private void DrawStatusBar()
        {
            var panel = new Rect(28f, 802f, 1544f, 70f);
            DrawPanel(panel, new Color(0.015f, 0.025f, 0.045f, 0.92f));
            GUI.Label(new Rect(52f, 816f, 160f, 24f), "FIREFIGHTER HP", smallStyle);
            DrawProgressBar(
                new Rect(52f, 844f, 200f, 12f),
                PlayerHealth01,
                GetHealthBarColor());
            GUI.Label(new Rect(266f, 834f, 92f, 28f),
                $"{PlayerHealth:0}/{PlayerMaxHealth:0}", sectionStyle);

            GUI.Label(new Rect(374f, 816f, 180f, 24f), "NOZZLE PRESSURE", smallStyle);
            DrawProgressBar(
                new Rect(374f, 844f, 200f, 12f),
                CurrentPressure01,
                new Color(0.12f, 0.76f, 1f));
            GUI.Label(new Rect(588f, 834f, 82f, 28f),
                $"{CurrentPressure01 * 100f:0}%", sectionStyle);

            GUI.Label(new Rect(686f, 816f, 150f, 24f), "WET GRID", smallStyle);
            DrawProgressBar(
                new Rect(686f, 844f, 174f, 12f),
                AverageWetness01,
                new Color(0.04f, 0.65f, 0.92f));
            GUI.Label(new Rect(874f, 834f, 142f, 28f),
                $"{AverageWetness01 * 100f:0}%  /  {WetTileCount} TILES", sectionStyle);

            GUI.Label(new Rect(1030f, 815f, 510f, 26f),
                "WASD MOVE   SHIFT SPRINT   SPACE JUMP   MOUSE AIM   LMB SPRAY",
                smallStyle);
            GUI.Label(new Rect(1030f, 841f, 510f, 26f),
                "E ASSIST / PICK UP   RMB THROW / PLACE   C GEAR   R RESET   P PAUSE",
                smallStyle);
        }

        private Color GetHealthBarColor()
        {
            if (PlayerHealth01 > 0.55f)
            {
                return new Color(0.12f, 0.88f, 0.48f);
            }

            return PlayerHealth01 > 0.25f
                ? new Color(1f, 0.67f, 0.08f)
                : new Color(1f, 0.18f, 0.08f);
        }

        private void DrawCustomizationPanel()
        {
            var panel = new Rect(986f, 28f, 586f, 748f);
            DrawPanel(panel, new Color(0.012f, 0.025f, 0.045f, 0.97f));
            GUI.Label(
                new Rect(1012f, 46f, 356f, 34f),
                "GEAR LOCKER // CHARACTER",
                titleStyle);
            if (GUI.Button(
                    new Rect(1382f, 44f, 162f, 36f),
                    customizationBackView ? "V  •  VIEW: BACK" : "V  •  VIEW: FRONT",
                    customizationButtonStyle))
            {
                customizationBackView = !customizationBackView;
            }

            GUI.Label(
                new Rect(1012f, 78f, 532f, 42f),
                "LIVE PREVIEW  •  COSMETIC ONLY  •  PHYSICS UNCHANGED",
                smallStyle);

            var appearance = currentAppearance;
            var presetName = FirefighterCustomizationCatalog.GetPresetName(
                appearance.presetIndex);
            if (appearance.customized)
            {
                presetName += "  /  CUSTOM";
            }

            DrawCustomizationOptionRow(
                126f,
                "ROLE PRESET",
                presetName,
                null,
                CustomizationOption.Preset,
                appearance.presetIndex,
                FirefighterCustomizationCatalog.PresetCount);
            DrawCustomizationOptionRow(
                184f,
                "BODY BUILD",
                FirefighterCustomizationCatalog.GetBodyStyleName(
                    appearance.bodyStyleIndex),
                null,
                CustomizationOption.Body,
                appearance.bodyStyleIndex,
                FirefighterCustomizationCatalog.BodyStyleCount);
            DrawCustomizationOptionRow(
                242f,
                "SKIN TONE",
                FirefighterCustomizationCatalog.GetSkinToneName(
                    appearance.skinToneIndex),
                FirefighterCustomizationCatalog.GetSkinToneColor(
                    appearance.skinToneIndex),
                CustomizationOption.Skin,
                appearance.skinToneIndex,
                FirefighterCustomizationCatalog.SkinToneCount);
            DrawCustomizationOptionRow(
                300f,
                "TURNOUT COAT",
                FirefighterCustomizationCatalog.GetCoatColorName(
                    appearance.coatColorIndex),
                FirefighterCustomizationCatalog.GetCoatColor(
                    appearance.coatColorIndex),
                CustomizationOption.Coat,
                appearance.coatColorIndex,
                FirefighterCustomizationCatalog.CoatColorCount);
            DrawCustomizationOptionRow(
                358f,
                "TROUSERS",
                FirefighterCustomizationCatalog.GetTrouserColorName(
                    appearance.trouserColorIndex),
                FirefighterCustomizationCatalog.GetTrouserColor(
                    appearance.trouserColorIndex),
                CustomizationOption.Trousers,
                appearance.trouserColorIndex,
                FirefighterCustomizationCatalog.TrouserColorCount);
            DrawCustomizationOptionRow(
                416f,
                "HELMET",
                FirefighterCustomizationCatalog.GetHelmetColorName(
                    appearance.helmetColorIndex),
                FirefighterCustomizationCatalog.GetHelmetColor(
                    appearance.helmetColorIndex),
                CustomizationOption.Helmet,
                appearance.helmetColorIndex,
                FirefighterCustomizationCatalog.HelmetColorCount);
            DrawCustomizationOptionRow(
                474f,
                "REFLECTIVE",
                FirefighterCustomizationCatalog.GetReflectiveColorName(
                    appearance.reflectiveColorIndex),
                FirefighterCustomizationCatalog.GetReflectiveColor(
                    appearance.reflectiveColorIndex),
                CustomizationOption.Reflective,
                appearance.reflectiveColorIndex,
                FirefighterCustomizationCatalog.ReflectiveColorCount);

            GUI.Label(new Rect(1012f, 535f, 532f, 26f), "EQUIPMENT LOADOUT", sectionStyle);
            if (DrawCustomizationToggle(
                    new Rect(1012f, 568f, 254f, 42f),
                    "FACE VISOR",
                    appearance.visorEnabled))
            {
                appearance.visorEnabled = !appearance.visorEnabled;
                ApplyCustomizedAppearance(appearance);
            }

            if (DrawCustomizationToggle(
                    new Rect(1282f, 568f, 262f, 42f),
                    "SCBA TANK",
                    appearance.scbaEnabled))
            {
                appearance.scbaEnabled = !appearance.scbaEnabled;
                ApplyCustomizedAppearance(appearance);
            }

            if (DrawCustomizationToggle(
                    new Rect(1012f, 620f, 254f, 42f),
                    "HELMET LAMP",
                    appearance.helmetLampEnabled))
            {
                appearance.helmetLampEnabled = !appearance.helmetLampEnabled;
                ApplyCustomizedAppearance(appearance);
            }

            if (DrawCustomizationToggle(
                    new Rect(1282f, 620f, 262f, 42f),
                    "CHEST RADIO",
                    appearance.radioEnabled))
            {
                appearance.radioEnabled = !appearance.radioEnabled;
                ApplyCustomizedAppearance(appearance);
            }

            GUI.Label(
                    new Rect(1012f, 674f, 532f, 26f),
                "V VIEW  •  C / ESC CANCEL  •  SAVE PERSISTS",
                smallStyle);
            if (GUI.Button(
                    new Rect(1012f, 714f, 118f, 42f),
                    "DEFAULT",
                    customizationButtonStyle))
            {
                ApplyPlayerAppearance(
                    FirefighterCustomizationCatalog.DefaultAppearance);
            }

            if (GUI.Button(
                    new Rect(1140f, 714f, 126f, 42f),
                    "APPLY",
                    customizationButtonStyle))
            {
                CloseCustomization(false, false);
            }

            if (GUI.Button(
                    new Rect(1276f, 714f, 140f, 42f),
                    "SAVE & CLOSE",
                    customizationActiveButtonStyle))
            {
                CloseCustomization(false, true);
            }

            if (GUI.Button(
                    new Rect(1426f, 714f, 118f, 42f),
                    "CANCEL",
                    customizationButtonStyle))
            {
                CloseCustomization(true, false);
            }
        }

        private void DrawCustomizationOptionRow(
            float y,
            string label,
            string value,
            Color? swatch,
            CustomizationOption option,
            int currentIndex,
            int optionCount)
        {
            GUI.Label(new Rect(1012f, y + 9f, 124f, 28f), label, smallStyle);
            if (GUI.Button(
                    new Rect(1142f, y, 42f, 42f),
                    "‹",
                    customizationButtonStyle))
            {
                SetCustomizationOption(
                    option,
                    FirefighterCustomizationCatalog.Wrap(
                        currentIndex - 1,
                        optionCount));
            }

            var valueRect = new Rect(1194f, y, 298f, 42f);
            if (GUI.Button(
                    valueRect,
                    swatch.HasValue ? $"      {value}" : value,
                    customizationActiveButtonStyle))
            {
                SetCustomizationOption(
                    option,
                    FirefighterCustomizationCatalog.Wrap(
                        currentIndex + 1,
                        optionCount));
            }

            if (swatch.HasValue)
            {
                DrawColorSwatch(
                    new Rect(valueRect.x + 14f, valueRect.y + 10f, 22f, 22f),
                    swatch.Value);
            }

            if (GUI.Button(
                    new Rect(1502f, y, 42f, 42f),
                    "›",
                    customizationButtonStyle))
            {
                SetCustomizationOption(
                    option,
                    FirefighterCustomizationCatalog.Wrap(
                        currentIndex + 1,
                        optionCount));
            }
        }

        private bool DrawCustomizationToggle(Rect rect, string label, bool enabled)
        {
            return GUI.Button(
                rect,
                $"{label}   {(enabled ? "ON" : "OFF")}",
                enabled ? customizationActiveButtonStyle : customizationButtonStyle);
        }

        private void DrawColorSwatch(Rect rect, Color color)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.30f);
            GUI.DrawTexture(
                new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f),
                whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(rect, whiteTexture);
            GUI.color = Color.white;
        }

        private void ApplyCustomizedAppearance(FirefighterAppearance appearance)
        {
            appearance.customized = true;
            ApplyPlayerAppearance(appearance);
        }

        private void DrawCustomizationSavedToast()
        {
            DrawPanel(
                new Rect(620f, 80f, 360f, 60f),
                new Color(0.01f, 0.04f, 0.055f, 0.94f));
            GUI.color = new Color(0.20f, 0.96f, 0.58f);
            GUI.Label(
                new Rect(640f, 94f, 320f, 32f),
                "CHARACTER LOADOUT SAVED",
                centerStyle);
            GUI.color = Color.white;
        }

        private void DrawCrosshair()
        {
            var centerX = 800f;
            var centerY = 450f;
            var fireOutActive = fireOutFeedbackTimer > 0f &&
                                fireOutFeedbackTarget != null;
            var suppressionActive = suppressionFeedbackTimer > 0f &&
                                    activeSuppressionTarget != null;
            GUI.color = fireOutActive
                ? new Color(0.20f, 0.96f, 0.58f, 1f)
                : suppressionActive || CurrentPressure01 > 0.05f
                    ? new Color(0.25f, 0.88f, 1f, 0.95f)
                    : new Color(1f, 1f, 1f, 0.80f);
            GUI.DrawTexture(new Rect(centerX - 1f, centerY - 11f, 2f, 8f), whiteTexture);
            GUI.DrawTexture(new Rect(centerX - 1f, centerY + 3f, 2f, 8f), whiteTexture);
            GUI.DrawTexture(new Rect(centerX - 11f, centerY - 1f, 8f, 2f), whiteTexture);
            GUI.DrawTexture(new Rect(centerX + 3f, centerY - 1f, 8f, 2f), whiteTexture);
            if (fireOutActive || suppressionActive)
            {
                GUI.DrawTexture(new Rect(centerX - 20f, centerY - 18f, 9f, 2f), whiteTexture);
                GUI.DrawTexture(new Rect(centerX + 11f, centerY - 18f, 9f, 2f), whiteTexture);
                GUI.DrawTexture(new Rect(centerX - 20f, centerY + 16f, 9f, 2f), whiteTexture);
                GUI.DrawTexture(new Rect(centerX + 11f, centerY + 16f, 9f, 2f), whiteTexture);
            }

            GUI.color = Color.white;
        }

        private void DrawFireDamageFeedback()
        {
            if (playerHealth == null || playerHealth.DamagePulse01 <= 0f)
            {
                return;
            }

            var pulse = playerHealth.DamagePulse01;
            var borderThickness = Mathf.Lerp(10f, 30f, pulse);
            GUI.color = new Color(1f, 0.04f, 0.01f, 0.12f + pulse * 0.30f);
            GUI.DrawTexture(new Rect(0f, 0f, 1600f, borderThickness), whiteTexture);
            GUI.DrawTexture(
                new Rect(0f, 900f - borderThickness, 1600f, borderThickness),
                whiteTexture);
            GUI.DrawTexture(new Rect(0f, 0f, borderThickness, 900f), whiteTexture);
            GUI.DrawTexture(
                new Rect(1600f - borderThickness, 0f, borderThickness, 900f),
                whiteTexture);
            GUI.color = Color.white;

            if (activeFireContactCount <= 0 || PlayerIsDowned)
            {
                return;
            }

            DrawPanel(
                new Rect(620f, 382f, 360f, 48f),
                new Color(0.16f, 0.012f, 0.006f, 0.94f));
            GUI.color = new Color(1f, 0.30f, 0.08f);
            GUI.Label(
                new Rect(636f, 391f, 328f, 30f),
                $"FIRE CONTACT  •  -{activeFireExposure * playerHealth.DamagePerSecond:0} HP/s",
                centerStyle);
            GUI.color = Color.white;
        }

        private void DrawFireFeedback()
        {
            var text = GetFireFeedbackText();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            var isFireOut = fireOutFeedbackTimer > 0f &&
                            fireOutFeedbackTarget != null;
            var target = isFireOut
                ? fireOutFeedbackTarget
                : activeSuppressionTarget;
            var color = isFireOut
                ? new Color(0.20f, 0.96f, 0.58f)
                : new Color(0.20f, 0.84f, 1f);
            DrawPanel(
                new Rect(570f, 492f, 460f, 78f),
                new Color(0.008f, 0.025f, 0.045f, 0.92f));
            GUI.color = color;
            GUI.Label(new Rect(590f, 502f, 420f, 30f), text, centerStyle);
            GUI.color = Color.white;
            DrawProgressBar(
                new Rect(640f, 542f, 320f, 10f),
                target != null ? target.Suppression01 : 0f,
                color);
        }

        private void DrawInteractionPrompt()
        {
            var text = interactionToastTimer > 0f
                ? interactionToast
                : interactionPrompt;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            var warning = text.Contains("TOO HOT") ||
                          text.Contains("ROOM TOO HOT");
            var color = warning
                ? new Color(1f, 0.38f, 0.08f)
                : text.Contains("RESCUED") || text.Contains("SAFE ZONE")
                    ? new Color(0.18f, 0.94f, 0.48f)
                    : new Color(0.25f, 0.86f, 1f);
            DrawPanel(
                new Rect(480f, 580f, 640f, 58f),
                new Color(0.008f, 0.025f, 0.045f, 0.94f));
            GUI.color = color;
            GUI.Label(new Rect(500f, 591f, 600f, 34f), text, centerStyle);
            GUI.color = Color.white;
        }

        private void DrawIntroCard()
        {
            var panel = new Rect(505f, 650f, 590f, 128f);
            DrawPanel(panel, new Color(0.02f, 0.04f, 0.07f, 0.94f));
            GUI.Label(new Rect(530f, 668f, 540f, 32f),
                "K-APARTMENT FIRE & RESCUE EXERCISE", centerStyle);
            GUI.Label(new Rect(530f, 704f, 540f, 54f),
                "Enter both apartment types, suppress each room fire, then press E to assist civilians.\n" +
                "E also lifts furniture; RMB throws small props or places heavy blockers.",
                bodyStyle);
        }

        private void DrawMissionCompleteOverlay()
        {
            DrawPanel(new Rect(440f, 275f, 720f, 330f),
                new Color(0.008f, 0.020f, 0.035f, 0.96f));
            GUI.Label(new Rect(475f, 315f, 650f, 70f), "MISSION COMPLETE", missionCompleteStyle);
            GUI.Label(new Rect(500f, 402f, 600f, 38f),
                $"{FireTargetCount} FIRES OUT   •   {RescueCivilianCount} CIVILIANS SAFE", centerStyle);
            GUI.Label(new Rect(500f, 454f, 600f, 70f),
                $"CLEAR TIME  {FormatTime(missionElapsed)}\n" +
                $"LOOPBACK PEERS  {NetworkConnectedPeerCount}/{ExpectedLoopbackPeerCount}   •   " +
                $"WET GRID  {AverageWetness01 * 100f:0}%",
                bodyStyle);
            GUI.Label(new Rect(500f, 548f, 600f, 30f), "PRESS R TO RUN THE EXERCISE AGAIN", sectionStyle);
        }

        private void DrawDownedOverlay()
        {
            DrawPanel(
                new Rect(470f, 292f, 660f, 270f),
                new Color(0.13f, 0.008f, 0.004f, 0.97f));
            GUI.Label(
                new Rect(500f, 326f, 600f, 70f),
                "FIREFIGHTER DOWN",
                downedStyle);
            GUI.Label(
                new Rect(525f, 414f, 550f, 64f),
                "FIRE EXPOSURE REDUCED HP TO ZERO\n" +
                "MOVEMENT, SPRAY AND INTERACTIONS DISABLED",
                centerStyle);
            GUI.color = new Color(1f, 0.70f, 0.16f);
            GUI.Label(
                new Rect(525f, 504f, 550f, 30f),
                "PRESS R TO RESTART THE RESCUE",
                sectionStyle);
            GUI.color = Color.white;
        }

        private void DrawCenteredOverlay(string title, string subtitle)
        {
            DrawPanel(new Rect(600f, 345f, 400f, 160f),
                new Color(0.01f, 0.02f, 0.035f, 0.96f));
            GUI.Label(new Rect(625f, 370f, 350f, 60f), title, missionCompleteStyle);
            GUI.Label(new Rect(625f, 445f, 350f, 30f), subtitle, centerStyle);
        }

        private void DrawProgressBar(Rect rect, float progress, Color fill)
        {
            progress = Mathf.Clamp01(progress);
            GUI.color = new Color(0.20f, 0.24f, 0.30f, 0.95f);
            GUI.DrawTexture(rect, whiteTexture);
            GUI.color = fill;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * progress, rect.height), whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawPanel(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, 0.09f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2f), whiteTexture);
            GUI.color = Color.white;
        }

        private void EnsureGuiStyles()
        {
            if (whiteTexture == null)
            {
                whiteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "FireCoop UI White",
                    hideFlags = HideFlags.DontSave,
                };
                whiteTexture.SetPixel(0, 0, Color.white);
                whiteTexture.Apply();
                runtimeTextures.Add(whiteTexture);
            }

            titleStyle ??= CreateGuiStyle(20, FontStyle.Bold, new Color(0.92f, 0.96f, 1f));
            sectionStyle ??= CreateGuiStyle(17, FontStyle.Bold, new Color(1f, 0.72f, 0.18f));
            bodyStyle ??= CreateGuiStyle(16, FontStyle.Normal, new Color(0.80f, 0.86f, 0.92f));
            smallStyle ??= CreateGuiStyle(13, FontStyle.Bold, new Color(0.50f, 0.64f, 0.76f));
            fireNameStyle ??= CreateGuiStyle(14, FontStyle.Bold, new Color(0.90f, 0.93f, 0.96f));
            centerStyle ??= CreateGuiStyle(18, FontStyle.Bold, new Color(0.90f, 0.95f, 1f));
            centerStyle.alignment = TextAnchor.MiddleCenter;
            missionCompleteStyle ??= CreateGuiStyle(44, FontStyle.Bold, new Color(0.20f, 0.92f, 0.58f));
            missionCompleteStyle.alignment = TextAnchor.MiddleCenter;
            downedStyle ??= CreateGuiStyle(44, FontStyle.Bold, new Color(1f, 0.24f, 0.08f));
            downedStyle.alignment = TextAnchor.MiddleCenter;
            customizationButtonStyle ??= CreateButtonStyle(
                new Color(0.72f, 0.80f, 0.88f));
            customizationActiveButtonStyle ??= CreateButtonStyle(
                new Color(0.20f, 0.90f, 1f));
        }

        private static GUIStyle CreateGuiStyle(
            int fontSize,
            FontStyle fontStyle,
            Color color)
        {
            return new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                fontStyle = fontStyle,
                normal = { textColor = color },
                richText = false,
                wordWrap = true,
            };
        }

        private static GUIStyle CreateButtonStyle(Color textColor)
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
            style.normal.textColor = textColor;
            style.hover.textColor = Color.white;
            style.active.textColor = Color.white;
            style.focused.textColor = textColor;
            return style;
        }

        private static string FormatTime(float seconds)
        {
            var totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        }
    }
}
