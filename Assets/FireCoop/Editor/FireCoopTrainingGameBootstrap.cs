using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FireCoop.Game;
using FireCoop.Networking;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FireCoop.Editor
{
    public static class FireCoopTrainingGameBootstrap
    {
        public const string GameScenePath =
            "Assets/FireCoop/Scenes/FireCoopTrainingGame.unity";
        public const string MacOSBuildPath = "Builds/FireCoopTrainingGame.app";

        private const string HarnessScenePath =
            "Assets/FireCoop/Scenes/FireCoopHarnessDemo.unity";
        private const string WetSurfaceHarnessPrefabPath =
            "Assets/FireCoop/Prefabs/WetSurfaceHarness.prefab";
        private const string NetworkProfilePath =
            "Assets/FireCoop/Settings/DefaultNetworkPhysicsProfile.asset";
        private const string SkyboxMaterialPath =
            "Assets/FireCoop/Game/Materials/FireCoopTrainingSkybox.mat";

        [MenuItem("FireCoop/Game/Create or Refresh Training Game")]
        public static void CreateTrainingGameScene()
        {
            TryCreateTrainingGameScene();
        }

        [MenuItem("FireCoop/Game/Open Training Game")]
        public static void OpenTrainingGameScene()
        {
            TryOpenTrainingGameScene();
        }

        [MenuItem("FireCoop/Game/Open and Play")]
        public static void OpenAndPlayTrainingGameScene()
        {
            if (TryOpenTrainingGameScene())
            {
                EditorApplication.isPlaying = true;
            }
        }

        [MenuItem("FireCoop/Game/Build macOS Training Game")]
        public static void BuildMacOSPlayer()
        {
            if (!CanProceedAfterSavingOpenScenes() || !EnsureTrainingGameSceneExists())
            {
                return;
            }

            AddGameToBuildSettings();
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Builds");
            var settings = CapturePlayerSettings();
            try
            {
                ConfigureGamePlayerSettings();
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { GameScenePath },
                    locationPathName = MacOSBuildPath,
                    target = BuildTarget.StandaloneOSX,
                    options = BuildOptions.Development,
                });

                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        "FireCoop training game macOS build failed: " +
                        $"result={report.summary.result} " +
                        $"errors={report.summary.totalErrors}");
                }

                Debug.Log(
                    $"[FIRECOOP_GAME_BUILD_PASS] path={MacOSBuildPath} " +
                    $"sizeBytes={report.summary.totalSize}");
            }
            finally
            {
                RestorePlayerSettings(settings);
                AssetDatabase.SaveAssets();
            }
        }

        private static bool TryCreateTrainingGameScene()
        {
            if (!CanProceedAfterSavingOpenScenes())
            {
                return false;
            }

            EnsureAssetFolder("Assets/FireCoop/Scenes");
            EnsureAssetFolder("Assets/FireCoop/Game/Materials");
            var harnessPrefab = LoadRequiredAsset<GameObject>(
                WetSurfaceHarnessPrefabPath);
            var networkProfile = LoadRequiredAsset<NetworkPhysicsProfile>(
                NetworkProfilePath);
            var skybox = LoadOrCreateSkybox();

            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            RenderSettings.skybox = skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.055f, 0.075f, 0.105f);
            RenderSettings.fogDensity = 0.0085f;

            var camera = CreateCamera();
            CreateLighting();
            var runnerObject = new GameObject("FireCoop Training Game");
            var runner = runnerObject.AddComponent<FireCoopTrainingGame>();
            runner.ConfigureForEditor(camera, harnessPrefab, networkProfile);

            if (!EditorSceneManager.SaveScene(scene, GameScenePath))
            {
                throw new InvalidOperationException(
                    $"Unable to save training game scene at {GameScenePath}.");
            }

            AddGameToBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[FIRECOOP_GAME_SCENE_CREATED] path={GameScenePath} " +
                $"fires={FireCoopTrainingGame.FireTargetCount} " +
                $"wetTiles={FireCoopTrainingGame.ExpectedWetTileCount}");
            return true;
        }

        private static bool TryOpenTrainingGameScene()
        {
            if (!EnsureTrainingGameSceneExists() || !CanProceedAfterSavingOpenScenes())
            {
                return false;
            }

            EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            return true;
        }

        private static bool EnsureTrainingGameSceneExists()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(GameScenePath) == null)
            {
                return TryCreateTrainingGameScene();
            }

            return true;
        }

        private static void AddGameToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes
                .Where(scene => scene.path != GameScenePath)
                .ToList();
            var gameScene = new EditorBuildSettingsScene(GameScenePath, true);
            var harnessIndex = scenes.FindIndex(scene => scene.path == HarnessScenePath);
            if (harnessIndex >= 0)
            {
                scenes.Insert(harnessIndex + 1, gameScene);
            }
            else
            {
                scenes.Add(gameScene);
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static bool CanProceedAfterSavingOpenScenes()
        {
            return Application.isBatchMode ||
                   EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }

        private static T LoadRequiredAsset<T>(string path) where T : UnityEngine.Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                throw new InvalidOperationException(
                    $"Required FireCoop asset is missing: {path}");
            }

            return asset;
        }

        private static Camera CreateCamera()
        {
            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(
                new Vector3(0f, 4.1f, -12.2f),
                Quaternion.Euler(14f, 0f, 0f));
            cameraObject.AddComponent<AudioListener>();
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            camera.nearClipPlane = 0.03f;
            camera.farClipPlane = 320f;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = true;
            return camera;
        }

        private static void CreateLighting()
        {
            var sunObject = new GameObject("Training Yard Sun");
            sunObject.transform.rotation = Quaternion.Euler(42f, -36f, 0f);
            var sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.18f;
            sun.color = new Color(1f, 0.86f, 0.72f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.72f;
            RenderSettings.sun = sun;

            var fillObject = new GameObject("Cool Fill Light");
            fillObject.transform.SetPositionAndRotation(
                new Vector3(0f, 8f, -6f),
                Quaternion.Euler(55f, 150f, 0f));
            var fill = fillObject.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.28f;
            fill.color = new Color(0.35f, 0.55f, 0.82f);
            fill.shadows = LightShadows.None;
        }

        private static Material LoadOrCreateSkybox()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkyboxMaterialPath);
            var shader = Shader.Find("Skybox/Procedural");
            if (shader == null)
            {
                throw new InvalidOperationException(
                    "Skybox/Procedural shader is unavailable.");
            }

            if (material == null)
            {
                material = new Material(shader)
                {
                    name = "FireCoop Training Skybox",
                };
                AssetDatabase.CreateAsset(material, SkyboxMaterialPath);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.SetColor("_SkyTint", new Color(0.11f, 0.19f, 0.31f));
            material.SetColor("_GroundColor", new Color(0.055f, 0.065f, 0.085f));
            material.SetFloat("_AtmosphereThickness", 0.72f);
            material.SetFloat("_Exposure", 0.88f);
            material.SetFloat("_SunSize", 0.035f);
            material.SetFloat("_SunSizeConvergence", 5f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ConfigureGamePlayerSettings()
        {
            PlayerSettings.companyName = "FireCoop";
            PlayerSettings.productName = "FireCoop Training Yard";
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
        }

        private static PlayerSettingsSnapshot CapturePlayerSettings()
        {
            return new PlayerSettingsSnapshot
            {
                CompanyName = PlayerSettings.companyName,
                ProductName = PlayerSettings.productName,
                Width = PlayerSettings.defaultScreenWidth,
                Height = PlayerSettings.defaultScreenHeight,
                FullScreenMode = PlayerSettings.fullScreenMode,
                Resizable = PlayerSettings.resizableWindow,
                RunInBackground = PlayerSettings.runInBackground,
            };
        }

        private static void RestorePlayerSettings(PlayerSettingsSnapshot snapshot)
        {
            PlayerSettings.companyName = snapshot.CompanyName;
            PlayerSettings.productName = snapshot.ProductName;
            PlayerSettings.defaultScreenWidth = snapshot.Width;
            PlayerSettings.defaultScreenHeight = snapshot.Height;
            PlayerSettings.fullScreenMode = snapshot.FullScreenMode;
            PlayerSettings.resizableWindow = snapshot.Resizable;
            PlayerSettings.runInBackground = snapshot.RunInBackground;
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

        private sealed class PlayerSettingsSnapshot
        {
            public string CompanyName;
            public string ProductName;
            public int Width;
            public int Height;
            public FullScreenMode FullScreenMode;
            public bool Resizable;
            public bool RunInBackground;
        }
    }
}
