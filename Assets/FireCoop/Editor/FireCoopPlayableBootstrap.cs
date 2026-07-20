using System;
using System.IO;
using System.Linq;
using FireCoop.Demo;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FireCoop.Editor
{
    public static class FireCoopPlayableBootstrap
    {
        public const string DemoScenePath =
            "Assets/FireCoop/Scenes/FireCoopHarnessDemo.unity";
        public const string MacOSBuildPath = "Builds/FireCoopHarness.app";

        private const string PhysicsWorldPrefabPath =
            "Assets/FireCoop/Prefabs/FireCoopPhysicsWorld.prefab";
        private const string GroundMaterialPath =
            "Assets/FireCoop/Demo/Materials/FireCoopDemoGround.mat";

        private static readonly string[] StagePrefabPaths =
        {
            "Assets/FireCoop/Prefabs/FirefighterActiveRagdoll.prefab",
            "Assets/FireCoop/Prefabs/DualHandGripHarness.prefab",
            "Assets/FireCoop/Prefabs/HoseNozzleHarness.prefab",
            "Assets/FireCoop/Prefabs/WetSurfaceHarness.prefab",
            "Assets/FireCoop/Prefabs/NetworkPhysicsHarness.prefab",
        };

        [MenuItem("FireCoop/Demo/Create or Refresh Playable Scene")]
        public static void CreateDemoScene()
        {
            TryCreateDemoScene();
        }

        private static bool TryCreateDemoScene()
        {
            if (!CanProceedAfterSavingOpenScenes())
            {
                return false;
            }

            EnsureAssetFolder("Assets/FireCoop/Scenes");
            EnsureAssetFolder("Assets/FireCoop/Demo/Materials");
            var physicsWorldPrefab = LoadRequiredPrefab(PhysicsWorldPrefabPath);
            var groundMaterial = LoadOrCreateGroundMaterial();
            var stagePrefabs = new GameObject[StagePrefabPaths.Length];
            for (var i = 0; i < StagePrefabPaths.Length; i++)
            {
                stagePrefabs[i] = LoadRequiredPrefab(StagePrefabPaths[i]);
            }

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            var runnerObject = new GameObject("FireCoop Harness Demo");
            var demoCamera = CreateCamera();
            CreateDirectionalLight();
            CreateGround(groundMaterial);

            var runner = runnerObject.AddComponent<FireCoopHarnessDemo>();
            runner.ConfigureForEditor(
                demoCamera,
                physicsWorldPrefab,
                stagePrefabs,
                initialStage: 0);

            if (!EditorSceneManager.SaveScene(scene, DemoScenePath))
            {
                throw new InvalidOperationException(
                    $"Unable to save playable demo scene at {DemoScenePath}.");
            }

            AddDemoToBuildSettings();
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[HARNESS_DEMO_SCENE_CREATED] path={DemoScenePath} " +
                $"stages={FireCoopHarnessDemo.StageCount}");
            return true;
        }

        [MenuItem("FireCoop/Demo/Open Playable Scene")]
        public static void OpenDemoScene()
        {
            TryOpenDemoScene();
        }

        [MenuItem("FireCoop/Demo/Open and Play")]
        public static void OpenAndPlayDemoScene()
        {
            if (TryOpenDemoScene())
            {
                EditorApplication.isPlaying = true;
            }
        }

        [MenuItem("FireCoop/Demo/Build macOS Player")]
        public static void BuildMacOSPlayer()
        {
            if (!CanProceedAfterSavingOpenScenes() || !EnsureDemoSceneExists())
            {
                return;
            }

            AddDemoToBuildSettings();
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Builds");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { DemoScenePath },
                locationPathName = MacOSBuildPath,
                target = BuildTarget.StandaloneOSX,
                options = BuildOptions.Development,
            });

            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "FireCoop macOS player build failed: " +
                    $"result={report.summary.result} errors={report.summary.totalErrors}");
            }

            Debug.Log(
                $"[HARNESS_DEMO_BUILD_PASS] path={MacOSBuildPath} " +
                $"sizeBytes={report.summary.totalSize}");
        }

        private static bool TryOpenDemoScene()
        {
            if (!EnsureDemoSceneExists() || !CanProceedAfterSavingOpenScenes())
            {
                return false;
            }

            EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Single);
            return true;
        }

        private static bool EnsureDemoSceneExists()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(DemoScenePath) == null)
            {
                return TryCreateDemoScene();
            }

            return true;
        }

        private static bool CanProceedAfterSavingOpenScenes()
        {
            return Application.isBatchMode ||
                   EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }

        private static void AddDemoToBuildSettings()
        {
            var existingScenes = EditorBuildSettings.scenes
                .Where(scene => scene.path != DemoScenePath)
                .ToList();
            existingScenes.Insert(
                0,
                new EditorBuildSettingsScene(DemoScenePath, true));
            EditorBuildSettings.scenes = existingScenes.ToArray();
        }

        private static GameObject LoadRequiredPrefab(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                throw new InvalidOperationException(
                    $"Required FireCoop prefab is missing: {path}");
            }

            return prefab;
        }

        private static Camera CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.AddComponent<AudioListener>();
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 55f;
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 250f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.025f, 0.035f, 0.055f);
            return camera;
        }

        private static void CreateDirectionalLight()
        {
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.93f, 0.84f);
            light.shadows = LightShadows.Soft;
        }

        private static Material LoadOrCreateGroundMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ??
                         Shader.Find("Standard");
            if (material == null)
            {
                if (shader == null)
                {
                    throw new InvalidOperationException(
                        "No supported shader was found for the demo ground.");
                }

                material = new Material(shader)
                {
                    name = "FireCoop Demo Ground",
                };
                AssetDatabase.CreateAsset(material, GroundMaterialPath);
            }

            material.color = new Color(0.08f, 0.10f, 0.14f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void CreateGround(Material material)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Demo Ground";
            ground.transform.SetPositionAndRotation(
                new Vector3(0f, -0.55f, 3f),
                Quaternion.identity);
            ground.transform.localScale = new Vector3(24f, 0.5f, 24f);
            var renderer = ground.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = "FireCoop";
            PlayerSettings.productName = "FireCoop Physics Harness";
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
        }

        private static void EnsureAssetFolder(string path)
        {
            var segments = path.Split('/');
            var current = segments[0];
            for (var i = 1; i < segments.Length; i++)
            {
                var next = current + "/" + segments[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, segments[i]);
                }

                current = next;
            }
        }
    }
}
