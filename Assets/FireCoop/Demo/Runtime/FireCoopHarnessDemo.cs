using System;
using System.Collections;
using System.Collections.Generic;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Ragdoll;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using FireCoop.Steam;
using FireCoop.Surface;
using UnityEngine;

namespace FireCoop.Demo
{
    [DefaultExecutionOrder(-9000)]
    [DisallowMultipleComponent]
    public sealed class FireCoopHarnessDemo : MonoBehaviour
    {
        public const int StageCount = 5;

        private static FireCoopHarnessDemo instance;

        private static readonly string[] StageNames =
        {
            "Active Ragdoll",
            "Dual-Hand Grip",
            "Hose / Recoil",
            "Wet Surface",
            "Loopback Network",
        };

        private static readonly Color[] StageColors =
        {
            new Color(1f, 0.38f, 0.20f),
            new Color(1f, 0.76f, 0.18f),
            new Color(0.12f, 0.72f, 1f),
            new Color(0.10f, 0.86f, 0.72f),
            new Color(0.66f, 0.42f, 1f),
        };

        private static readonly Vector3[] CameraPositions =
        {
            new Vector3(4.5f, 3.2f, -7.5f),
            new Vector3(4.2f, 3.0f, -7.0f),
            new Vector3(4.5f, 3.2f, -7.5f),
            new Vector3(7.5f, 7.0f, -5.5f),
            new Vector3(6.5f, 4.2f, -8.0f),
        };

        private static readonly Vector3[] CameraTargets =
        {
            new Vector3(0f, 1f, 0f),
            new Vector3(0f, 1f, 0f),
            new Vector3(0f, 1f, 2f),
            new Vector3(0f, 0.5f, 4.5f),
            new Vector3(2.2f, 1f, 0f),
        };

        [SerializeField]
        private Camera demoCamera;

        [SerializeField]
        private GameObject physicsWorldPrefab;

        [SerializeField]
        private GameObject[] stagePrefabs = new GameObject[StageCount];

        [SerializeField, Range(0, StageCount - 1)]
        private int startingStageIndex;

        private readonly List<Material> runtimeMaterials = new List<Material>(4);
        private readonly List<WetSurfaceVisual> wetSurfaceVisuals =
            new List<WetSurfaceVisual>(16);
        private MaterialPropertyBlock materialPropertyBlock;

        private GameObject activeStageRoot;
        private GameObject activeSupportRoot;
        private HandGripController[] activeHands = Array.Empty<HandGripController>();
        private HosePressureController[] activePressureControllers =
            Array.Empty<HosePressureController>();
        private WettableSurface[] activeWetSurfaces = Array.Empty<WettableSurface>();
        private Transform[] networkProxyTransforms = Array.Empty<Transform>();
        private Vector3[] networkProxyBasePositions = Array.Empty<Vector3>();
        private AnimationPoseCapture poseCapture;
        private ActiveRagdollPoseDriver poseDriver;
        private RagdollLocomotionController locomotionController;
        private Transform ragdollTargetChest;
        private NetworkPhysicsHarnessBootstrap networkBootstrap;
        private LoopbackTransportHub networkHub;
        private LoopbackTransportAdapter hostTransport;
        private LoopbackTransportAdapter[] clientTransports =
            Array.Empty<LoopbackTransportAdapter>();

        private bool automatedSmoke;
        private bool paused;
        private bool leftGripHeld;
        private bool rightGripHeld;
        private bool ragdollActive = true;
        private uint leftGripSequence;
        private uint rightGripSequence;
        private float originalFixedDeltaTime;
        private float originalTimeScale;
        private bool originalRunInBackground;
        private bool ownsGlobalSettings;

        public bool IsConfigured =>
            demoCamera != null &&
            physicsWorldPrefab != null &&
            stagePrefabs != null &&
            stagePrefabs.Length == StageCount &&
            Array.TrueForAll(stagePrefabs, prefab => prefab != null);

        public int ConfiguredStageCount => stagePrefabs?.Length ?? 0;
        public int CurrentStageIndex { get; private set; } = -1;
        public string CurrentStageName =>
            CurrentStageIndex >= 0 && CurrentStageIndex < StageCount
                ? StageNames[CurrentStageIndex]
                : "Loading";
        public bool IsSwitching { get; private set; }
        public bool IsStageReady { get; private set; }
        public string LastError { get; private set; } = string.Empty;
        public int GeneratedVisualCount { get; private set; }
        public int ActiveCoordinatorCount => CountActiveCoordinators();
        public int NetworkConnectedPeerCount => networkHub?.ConnectedPeerCount ?? 0;
        public GameObject ActiveStageRoot => activeStageRoot;

        private sealed class WetSurfaceVisual
        {
            public WettableSurface Surface;
            public Renderer Renderer;
        }

        public void ConfigureForEditor(
            Camera sceneCamera,
            GameObject worldPrefab,
            GameObject[] prefabs,
            int initialStage = 0)
        {
            demoCamera = sceneCamera;
            physicsWorldPrefab = worldPrefab;
            stagePrefabs = prefabs;
            startingStageIndex = Mathf.Clamp(initialStage, 0, StageCount - 1);
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                LastError = "HARNESS_DEMO_INSTANCE_ALREADY_ACTIVE";
                Debug.LogError($"[HARNESS_DEMO] {LastError}", this);
                enabled = false;
                return;
            }

            instance = this;
            originalFixedDeltaTime = Time.fixedDeltaTime;
            originalTimeScale = Time.timeScale;
            originalRunInBackground = Application.runInBackground;
            ownsGlobalSettings = true;
            materialPropertyBlock = new MaterialPropertyBlock();
            Time.fixedDeltaTime = 1f / 60f;
            Application.runInBackground = true;
            automatedSmoke = Array.IndexOf(
                Environment.GetCommandLineArgs(),
                "-fireCoopSmoke") >= 0;

            if (IsConfigured)
            {
                return;
            }

            LastError = "HARNESS_DEMO_CONFIGURATION_INVALID";
            Debug.LogError($"[HARNESS_DEMO] {LastError}", this);
            enabled = false;
        }

        private void Start()
        {
            if (!enabled)
            {
                return;
            }

            if (automatedSmoke)
            {
                StartCoroutine(RunAutomatedSmoke());
                return;
            }

            SelectStage(startingStageIndex);
        }

        private void Update()
        {
            if (!automatedSmoke)
            {
                HandleStageSelectionInput();
                HandleStageInput();
            }

            AnimateCurrentStage();
            UpdateWetSurfaceVisuals();
        }

        private void OnDestroy()
        {
            ShutdownNetwork();
            DestroyRuntimeMaterials();
            if (instance == this)
            {
                instance = null;
            }

            if (ownsGlobalSettings)
            {
                Time.fixedDeltaTime = originalFixedDeltaTime;
                Time.timeScale = originalTimeScale;
                Application.runInBackground = originalRunInBackground;
            }
        }

        public bool SelectStage(int stageIndex)
        {
            if (!enabled ||
                IsSwitching ||
                stageIndex < 0 ||
                stageIndex >= StageCount)
            {
                return false;
            }

            StartCoroutine(SwitchStage(stageIndex));
            return true;
        }

        private IEnumerator SwitchStage(int stageIndex)
        {
            IsSwitching = true;
            IsStageReady = false;
            LastError = string.Empty;

            ReleaseAllGripIntents();
            SetPressureTarget(0f);
            ShutdownNetwork();
            DestroyRuntimeMaterials();
            ClearStageReferences();

            if (activeStageRoot != null)
            {
                activeStageRoot.SetActive(false);
                Destroy(activeStageRoot);
                activeStageRoot = null;
            }

            if (activeSupportRoot != null)
            {
                activeSupportRoot.SetActive(false);
                Destroy(activeSupportRoot);
                activeSupportRoot = null;
            }

            // PhysicsTickCoordinator owns a process-wide singleton. Wait until OnDestroy clears
            // the old instance before creating the next self-contained harness.
            yield return null;

            CurrentStageIndex = stageIndex;
            if (stageIndex == 0)
            {
                activeSupportRoot = Instantiate(physicsWorldPrefab, transform);
                activeSupportRoot.name = physicsWorldPrefab.name + " (Demo)";
            }

            activeStageRoot = Instantiate(stagePrefabs[stageIndex], transform);
            activeStageRoot.name = stagePrefabs[stageIndex].name + " (Demo)";
            activeStageRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            ConfigureCamera(stageIndex);
            CreateColliderVisuals(activeSupportRoot, StageColors[stageIndex]);
            CreateColliderVisuals(activeStageRoot, StageColors[stageIndex]);
            ConfigureLineRenderers(activeStageRoot);
            InitializeCurrentStage(stageIndex);

            // Allow Awake/OnEnable/Start and deferred destruction to settle. Frame waits also
            // keep stage switching functional while the user has paused timeScale.
            yield return null;
            yield return null;

            IsStageReady = ValidateCurrentStage(stageIndex);
            IsSwitching = false;
            if (IsStageReady)
            {
                Debug.Log(
                    $"[HARNESS_DEMO_STAGE_READY] stage={stageIndex + 1} " +
                    $"name={StageNames[stageIndex]} visuals={GeneratedVisualCount} " +
                    $"coordinators={ActiveCoordinatorCount}");
            }
        }

        private void InitializeCurrentStage(int stageIndex)
        {
            var coordinators = FindObjectsByType<PhysicsTickCoordinator>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            for (var i = 0; i < coordinators.Length; i++)
            {
                coordinators[i].SetSimulationAuthority(true);
            }

            activeHands = activeStageRoot.GetComponentsInChildren<HandGripController>();
            activePressureControllers =
                activeStageRoot.GetComponentsInChildren<HosePressureController>();
            activeWetSurfaces = activeStageRoot.GetComponentsInChildren<WettableSurface>();

            if (stageIndex == 0)
            {
                poseCapture = activeStageRoot.GetComponent<AnimationPoseCapture>();
                poseDriver = activeStageRoot.GetComponent<ActiveRagdollPoseDriver>();
                locomotionController =
                    activeStageRoot.GetComponent<RagdollLocomotionController>();
                ragdollTargetChest = activeStageRoot.transform.Find(
                    "TargetRig/TargetPelvis/TargetChest");
                if (poseCapture != null &&
                    poseDriver != null &&
                    poseCapture.Initialize())
                {
                    poseDriver.SetPoseSource(poseCapture.PoseBuffer);
                    poseDriver.SetGlobalMuscleWeight(1f);
                    poseDriver.RequestMode(RagdollMode.Active);
                }

                return;
            }

            if (stageIndex == 4)
            {
                SetupNetworkLoopback();
                CacheNetworkProxies();
            }
        }

        private bool ValidateCurrentStage(int stageIndex)
        {
            if (ActiveCoordinatorCount != 1)
            {
                return FailStage("HARNESS_DEMO_COORDINATOR_COUNT_INVALID");
            }

            switch (stageIndex)
            {
                case 0:
                    var runtime = activeStageRoot.GetComponent<RagdollRigRuntime>();
                    return (runtime != null && runtime.IsInitialized && poseDriver != null) ||
                           FailStage("HARNESS_DEMO_RAGDOLL_NOT_READY");
                case 1:
                    return activeHands.Length == 2 ||
                           FailStage("HARNESS_DEMO_GRIP_NOT_READY");
                case 2:
                    return activePressureControllers.Length > 0 &&
                           activeStageRoot.GetComponentInChildren<HoseNozzle>() != null ||
                           FailStage("HARNESS_DEMO_HOSE_NOT_READY");
                case 3:
                    return activeWetSurfaces.Length > 0 &&
                           activePressureControllers.Length > 0 ||
                           FailStage("HARNESS_DEMO_SURFACE_NOT_READY");
                case 4:
                    return networkBootstrap != null &&
                           networkBootstrap.IsInitialized &&
                           networkBootstrap.RuntimeBridge != null &&
                           NetworkConnectedPeerCount == 4 ||
                           FailStage("HARNESS_DEMO_NETWORK_NOT_READY");
                default:
                    return FailStage("HARNESS_DEMO_STAGE_INDEX_INVALID");
            }
        }

        private bool FailStage(string error)
        {
            LastError = error;
            Debug.LogError($"[HARNESS_DEMO] {error}", this);
            return false;
        }

        private void SetupNetworkLoopback()
        {
            networkBootstrap =
                activeStageRoot.GetComponent<NetworkPhysicsHarnessBootstrap>();
            if (networkBootstrap == null)
            {
                FailStage("HARNESS_DEMO_NETWORK_BOOTSTRAP_MISSING");
                return;
            }

            networkHub = new LoopbackTransportHub(5, 128, 8192);
            hostTransport = new LoopbackTransportAdapter(networkHub, 1UL);
            if (!hostTransport.TryStartServer(
                    networkBootstrap.SessionEpoch,
                    networkBootstrap.MaximumPlayers) ||
                !networkBootstrap.TryBindRuntimeTransport(hostTransport, 1UL))
            {
                FailStage("HARNESS_DEMO_NETWORK_HOST_START_FAILED");
                return;
            }

            clientTransports = new LoopbackTransportAdapter[3];
            for (var i = 0; i < clientTransports.Length; i++)
            {
                var client = new LoopbackTransportAdapter(networkHub, 1UL);
                clientTransports[i] = client;
                if (!client.TryStartClient(
                        networkBootstrap.SessionEpoch,
                        unchecked((ulong)(i + 2))))
                {
                    FailStage("HARNESS_DEMO_NETWORK_CLIENT_START_FAILED");
                    return;
                }
            }

            if (!networkBootstrap.TryInitialize())
            {
                FailStage(networkBootstrap.InitializationError);
            }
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

            if (networkBootstrap != null && networkBootstrap.RuntimeBridge != null)
            {
                networkBootstrap.PumpRuntime();
            }

            if (hostTransport != null && hostTransport.IsRunning)
            {
                hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
            }

            if (networkBootstrap != null && networkBootstrap.RuntimeBridge != null)
            {
                networkBootstrap.PumpRuntime();
            }

            clientTransports = Array.Empty<LoopbackTransportAdapter>();
            hostTransport = null;
            networkHub = null;
            networkBootstrap = null;
        }

        private void CacheNetworkProxies()
        {
            var identities = activeStageRoot.GetComponentsInChildren<NetworkStableId>();
            var proxies = new List<Transform>(4);
            for (var i = 0; i < identities.Length; i++)
            {
                if (identities[i].transform == activeStageRoot.transform)
                {
                    continue;
                }

                proxies.Add(identities[i].transform);
            }

            networkProxyTransforms = proxies.ToArray();
            networkProxyBasePositions = new Vector3[networkProxyTransforms.Length];
            for (var i = 0; i < networkProxyTransforms.Length; i++)
            {
                networkProxyBasePositions[i] = networkProxyTransforms[i].localPosition;
            }
        }

        private void ClearStageReferences()
        {
            activeHands = Array.Empty<HandGripController>();
            activePressureControllers = Array.Empty<HosePressureController>();
            activeWetSurfaces = Array.Empty<WettableSurface>();
            networkProxyTransforms = Array.Empty<Transform>();
            networkProxyBasePositions = Array.Empty<Vector3>();
            poseCapture = null;
            poseDriver = null;
            locomotionController = null;
            ragdollTargetChest = null;
            networkBootstrap = null;
            wetSurfaceVisuals.Clear();
            GeneratedVisualCount = 0;
            leftGripHeld = false;
            rightGripHeld = false;
            ragdollActive = true;
        }

        private void HandleStageSelectionInput()
        {
            for (var i = 0; i < StageCount; i++)
            {
                var key = (KeyCode)((int)KeyCode.Alpha1 + i);
                if (Input.GetKeyDown(key))
                {
                    SelectStage(i);
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.R) && CurrentStageIndex >= 0)
            {
                SelectStage(CurrentStageIndex);
            }

            if (Input.GetKeyDown(KeyCode.P))
            {
                paused = !paused;
                Time.timeScale = paused ? 0f : originalTimeScale;
            }
        }

        private void HandleStageInput()
        {
            if (!IsStageReady)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Q))
            {
                SetGripHeld(HandSide.Left, true);
            }
            else if (Input.GetKeyUp(KeyCode.Q))
            {
                SetGripHeld(HandSide.Left, false);
            }

            if (Input.GetKeyDown(KeyCode.E))
            {
                SetGripHeld(HandSide.Right, true);
            }
            else if (Input.GetKeyUp(KeyCode.E))
            {
                SetGripHeld(HandSide.Right, false);
            }

            SetPressureTarget(Input.GetKey(KeyCode.Space) ? 1f : 0f);

            if (locomotionController != null)
            {
                var move = Vector3.zero;
                move.x = (Input.GetKey(KeyCode.D) ? 1f : 0f) -
                         (Input.GetKey(KeyCode.A) ? 1f : 0f);
                move.z = (Input.GetKey(KeyCode.W) ? 1f : 0f) -
                         (Input.GetKey(KeyCode.S) ? 1f : 0f);
                locomotionController.SetMoveIntent(move.normalized);
            }

            if (poseDriver != null && Input.GetKeyDown(KeyCode.L))
            {
                ragdollActive = !ragdollActive;
                poseDriver.RequestMode(
                    ragdollActive ? RagdollMode.Active : RagdollMode.Limp);
            }
        }

        private void SetGripHeld(HandSide side, bool held)
        {
            if (side == HandSide.Left)
            {
                leftGripSequence++;
                leftGripHeld = held;
            }
            else
            {
                rightGripSequence++;
                rightGripHeld = held;
            }

            var sequence = side == HandSide.Left
                ? leftGripSequence
                : rightGripSequence;
            var intent = new GripIntent(held, held, !held, sequence);
            for (var i = 0; i < activeHands.Length; i++)
            {
                if (activeHands[i].Hand == side)
                {
                    activeHands[i].SetIntent(in intent);
                }
            }
        }

        private void ReleaseAllGripIntents()
        {
            if (leftGripHeld)
            {
                SetGripHeld(HandSide.Left, false);
            }

            if (rightGripHeld)
            {
                SetGripHeld(HandSide.Right, false);
            }
        }

        private void SetPressureTarget(float pressure01)
        {
            for (var i = 0; i < activePressureControllers.Length; i++)
            {
                var pressure = activePressureControllers[i];
                if (Mathf.Approximately(pressure.TargetPressure01, pressure01))
                {
                    continue;
                }

                pressure.TrySetTargetPressure(pressure01);
            }
        }

        private void AnimateCurrentStage()
        {
            if (!IsStageReady)
            {
                return;
            }

            var time = Time.unscaledTime;
            if (ragdollTargetChest != null && ragdollActive)
            {
                ragdollTargetChest.localRotation = Quaternion.Euler(
                    4f * Mathf.Sin(time * 1.3f),
                    10f * Mathf.Sin(time * 0.7f),
                    5f * Mathf.Sin(time));
            }

            for (var i = 0; i < networkProxyTransforms.Length; i++)
            {
                var proxy = networkProxyTransforms[i];
                if (proxy == null)
                {
                    continue;
                }

                var basePosition = networkProxyBasePositions[i];
                proxy.localPosition = basePosition + new Vector3(
                    0f,
                    0.15f * Mathf.Sin(time * 2f + i),
                    0.35f * Mathf.Sin(time * 0.8f + i * 0.7f));
            }
        }

        private void CreateColliderVisuals(GameObject root, Color color)
        {
            if (root == null)
            {
                return;
            }

            var colliders = root.GetComponentsInChildren<Collider>();
            for (var i = 0; i < colliders.Length; i++)
            {
                var collider = colliders[i];
                if (!collider.enabled)
                {
                    continue;
                }

                var existingRenderer = collider.GetComponent<Renderer>();
                if (existingRenderer != null)
                {
                    ApplyRendererColor(existingRenderer, color);
                    RegisterWetVisual(collider, existingRenderer);
                    continue;
                }

                var primitiveType = PrimitiveType.Cube;
                var localPosition = Vector3.zero;
                var localRotation = Quaternion.identity;
                var localScale = Vector3.one;
                if (collider is BoxCollider box)
                {
                    primitiveType = PrimitiveType.Cube;
                    localPosition = box.center;
                    localScale = box.size;
                }
                else if (collider is SphereCollider sphere)
                {
                    primitiveType = PrimitiveType.Sphere;
                    localPosition = sphere.center;
                    localScale = Vector3.one * sphere.radius * 2f;
                }
                else if (collider is CapsuleCollider capsule)
                {
                    primitiveType = PrimitiveType.Capsule;
                    localPosition = capsule.center;
                    localScale = new Vector3(
                        capsule.radius * 2f,
                        Mathf.Max(capsule.height, capsule.radius * 2f) * 0.5f,
                        capsule.radius * 2f);
                    if (capsule.direction == 0)
                    {
                        localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
                    else if (capsule.direction == 2)
                    {
                        localRotation = Quaternion.Euler(90f, 0f, 0f);
                    }
                }
                else
                {
                    continue;
                }

                var visual = GameObject.CreatePrimitive(primitiveType);
                visual.name = "__DemoVisual";
                visual.transform.SetParent(collider.transform, false);
                visual.transform.localPosition = localPosition;
                visual.transform.localRotation = localRotation;
                visual.transform.localScale = localScale;
                var generatedCollider = visual.GetComponent<Collider>();
                generatedCollider.enabled = false;
                Destroy(generatedCollider);
                var renderer = visual.GetComponent<Renderer>();
                ApplyRendererColor(renderer, color);
                RegisterWetVisual(collider, renderer);
                GeneratedVisualCount++;
            }
        }

        private void RegisterWetVisual(Collider collider, Renderer renderer)
        {
            var surface = collider.GetComponent<WettableSurface>();
            if (surface == null || renderer == null)
            {
                return;
            }

            wetSurfaceVisuals.Add(new WetSurfaceVisual
            {
                Surface = surface,
                Renderer = renderer,
            });
        }

        private void ApplyRendererColor(Renderer renderer, Color color)
        {
            if (renderer == null)
            {
                return;
            }

            materialPropertyBlock ??= new MaterialPropertyBlock();
            renderer.GetPropertyBlock(materialPropertyBlock);
            materialPropertyBlock.SetColor("_Color", color);
            materialPropertyBlock.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(materialPropertyBlock);
        }

        private void UpdateWetSurfaceVisuals()
        {
            var dryColor = new Color(0.35f, 0.55f, 0.48f);
            var wetColor = new Color(0.05f, 0.40f, 1f);
            for (var i = 0; i < wetSurfaceVisuals.Count; i++)
            {
                var entry = wetSurfaceVisuals[i];
                if (entry.Surface == null || entry.Renderer == null)
                {
                    continue;
                }

                ApplyRendererColor(
                    entry.Renderer,
                    Color.Lerp(dryColor, wetColor, entry.Surface.Wetness01));
            }
        }

        private void ConfigureLineRenderers(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (shader == null)
            {
                return;
            }

            var renderers = root.GetComponentsInChildren<LineRenderer>(true);
            for (var i = 0; i < renderers.Length; i++)
            {
                var material = new Material(shader)
                {
                    name = "FireCoop Demo Jet Material",
                    color = new Color(0.1f, 0.75f, 1f, 0.9f),
                };
                runtimeMaterials.Add(material);
                renderers[i].material = material;
            }
        }

        private void DestroyRuntimeMaterials()
        {
            for (var i = 0; i < runtimeMaterials.Count; i++)
            {
                if (runtimeMaterials[i] != null)
                {
                    Destroy(runtimeMaterials[i]);
                }
            }

            runtimeMaterials.Clear();
        }

        private void ConfigureCamera(int stageIndex)
        {
            if (demoCamera == null)
            {
                return;
            }

            demoCamera.transform.position = CameraPositions[stageIndex];
            demoCamera.transform.LookAt(CameraTargets[stageIndex]);
        }

        private static int CountActiveCoordinators()
        {
            var coordinators = FindObjectsByType<PhysicsTickCoordinator>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None);
            var count = 0;
            for (var i = 0; i < coordinators.Length; i++)
            {
                if (coordinators[i].enabled)
                {
                    count++;
                }
            }

            return count;
        }

        private IEnumerator RunAutomatedSmoke()
        {
            yield return null;
            for (var stageIndex = 0; stageIndex < StageCount; stageIndex++)
            {
                yield return SwitchStage(stageIndex);
                if (!IsStageReady)
                {
                    Debug.LogError(
                        $"[HARNESS_DEMO_SMOKE_FAIL] stage={stageIndex + 1} " +
                        $"error={LastError}");
                    Application.Quit(1);
                    yield break;
                }

                yield return new WaitForFixedUpdate();
                yield return null;
            }

            Debug.Log(
                $"[HARNESS_DEMO_SMOKE_PASS] stages={StageCount} " +
                "network=loopback steamSdk=false");
            Application.Quit(0);
        }

        private void OnGUI()
        {
            if (automatedSmoke)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(16f, 16f, 460f, Screen.height - 32f), GUI.skin.box);
            GUILayout.Label("FireCoop Physics Engineering Harness");
            GUILayout.Label("Unity Playable Demo — one isolated physics world at a time");
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            for (var i = 0; i < StageCount; i++)
            {
                GUI.enabled = !IsSwitching && i != CurrentStageIndex;
                if (GUILayout.Button($"{i + 1}"))
                {
                    SelectStage(i);
                }
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.Label($"Stage: {CurrentStageIndex + 1} — {CurrentStageName}");
            GUILayout.Label(
                IsSwitching
                    ? "Status: switching safely..."
                    : IsStageReady
                        ? "Status: READY"
                        : $"Status: {LastError}");
            GUILayout.Label(
                $"Active coordinator: {ActiveCoordinatorCount} | Visual proxies: " +
                $"{GeneratedVisualCount}");
            GUILayout.Space(6f);
            DrawStageControls();
            GUILayout.Space(6f);
            DrawTelemetry();
            GUILayout.Space(8f);
            GUILayout.Label("Common: 1–5 stage | R reset | P pause");
            GUILayout.EndArea();
        }

        private void DrawStageControls()
        {
            switch (CurrentStageIndex)
            {
                case 0:
                    GUILayout.Label("Controls: WASD move intent | L Active/Limp");
                    break;
                case 1:
                    GUILayout.Label("Controls: hold Q left grip | hold E right grip");
                    break;
                case 2:
                    GUILayout.Label("Controls: Q/E grip | hold Space for pressure");
                    break;
                case 3:
                    GUILayout.Label("Controls: hold Space to wet the surface grid");
                    break;
                case 4:
                    GUILayout.Label("Local loopback only — Steam lobby/relay is not connected");
                    break;
            }
        }

        private void DrawTelemetry()
        {
            for (var i = 0; i < activeHands.Length; i++)
            {
                var hand = activeHands[i];
                GUILayout.Label(
                    $"{hand.Hand}: {hand.State} | target={hand.ActiveTargetId} " +
                    $"latch/release={hand.LatchCount}/{hand.ReleaseCount}");
            }

            if (activePressureControllers.Length > 0)
            {
                var pressure = activePressureControllers[0];
                var recoil = activeStageRoot?.GetComponentInChildren<HoseNozzleRecoil>();
                var caster = activeStageRoot?.GetComponentInChildren<FluidJetGameplayCaster>();
                GUILayout.Label(
                    $"Pressure: {pressure.CurrentPressure01:P0} → " +
                    $"{pressure.TargetPressure01:P0} | state={pressure.ConnectionState}");
                GUILayout.Label(
                    $"Recoil applications: {recoil?.RecoilApplicationCount ?? 0} | " +
                    $"Jet dispatch: {caster?.DispatchCount ?? 0}");
            }

            if (activeWetSurfaces.Length > 0)
            {
                var sum = 0f;
                var maximum = 0f;
                for (var i = 0; i < activeWetSurfaces.Length; i++)
                {
                    sum += activeWetSurfaces[i].Wetness01;
                    maximum = Mathf.Max(maximum, activeWetSurfaces[i].Wetness01);
                }

                GUILayout.Label(
                    $"Wet tiles: {activeWetSurfaces.Length} | average=" +
                    $"{sum / activeWetSurfaces.Length:P0} | max={maximum:P0}");
            }

            if (CurrentStageIndex == 4)
            {
                GUILayout.Label(
                    $"Loopback peers: {NetworkConnectedPeerCount}/4 | " +
                    $"bootstrap={networkBootstrap?.IsInitialized ?? false}");
                GUILayout.Label(
                    $"Lifecycle connect/disconnect: " +
                    $"{networkBootstrap?.RuntimeLifecycleRouter?.ConnectedEventCount ?? 0}/" +
                    $"{networkBootstrap?.RuntimeLifecycleRouter?.DisconnectedEventCount ?? 0}");
            }
        }
    }
}
