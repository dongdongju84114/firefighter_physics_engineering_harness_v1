using System.Linq;
using FireCoop.Editor;
using FireCoop.Game;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FireCoop.Tests.EditMode
{
    public sealed class TrainingGameEditModeTests
    {
        [Test]
        public void TrainingGameScene_IsConfiguredWithoutReplacingHarnessEntryPoint()
        {
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(
                FireCoopTrainingGameBootstrap.GameScenePath);
            Assert.That(sceneAsset, Is.Not.Null);
            Assert.That(EditorBuildSettings.scenes, Has.Length.GreaterThanOrEqualTo(2));
            Assert.That(
                EditorBuildSettings.scenes[0].path,
                Is.EqualTo(FireCoopPlayableBootstrap.DemoScenePath));
            Assert.That(EditorBuildSettings.scenes[0].enabled, Is.True);
            Assert.That(
                EditorBuildSettings.scenes.Count(scene =>
                    scene.path == FireCoopTrainingGameBootstrap.GameScenePath),
                Is.EqualTo(1));
            Assert.That(
                EditorBuildSettings.scenes.Single(scene =>
                    scene.path == FireCoopTrainingGameBootstrap.GameScenePath).enabled,
                Is.True);

            var scene = EditorSceneManager.OpenScene(
                FireCoopTrainingGameBootstrap.GameScenePath,
                OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var runners = roots
                    .SelectMany(root =>
                        root.GetComponentsInChildren<FireCoopTrainingGame>(true))
                    .ToArray();
                var cameras = roots
                    .SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                    .ToArray();
                var missingScriptCount = roots
                    .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Sum(transform =>
                        GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(
                            transform.gameObject));

                Assert.That(runners, Has.Length.EqualTo(1));
                Assert.That(runners[0].IsConfigured, Is.True);
                Assert.That(cameras, Has.Length.EqualTo(1));
                Assert.That(cameras[0].CompareTag("MainCamera"), Is.True);
                Assert.That(missingScriptCount, Is.Zero);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
