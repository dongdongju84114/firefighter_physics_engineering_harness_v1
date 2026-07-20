using System.Linq;
using FireCoop.Demo;
using FireCoop.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FireCoop.Tests.EditMode
{
    public sealed class PlayableHarnessEditModeTests
    {
        [Test]
        public void PlayableScene_IsConfiguredAndEnabledForBuild()
        {
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(
                FireCoopPlayableBootstrap.DemoScenePath);
            Assert.That(sceneAsset, Is.Not.Null);
            Assert.That(EditorBuildSettings.scenes, Is.Not.Empty);
            Assert.That(EditorBuildSettings.scenes[0].enabled, Is.True);
            Assert.That(
                EditorBuildSettings.scenes[0].path,
                Is.EqualTo(FireCoopPlayableBootstrap.DemoScenePath));
            Assert.That(
                EditorBuildSettings.scenes.Count(scene =>
                    scene.path == FireCoopPlayableBootstrap.DemoScenePath),
                Is.EqualTo(1));

            var scene = EditorSceneManager.OpenScene(
                FireCoopPlayableBootstrap.DemoScenePath,
                OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var runners = roots
                    .SelectMany(root => root.GetComponentsInChildren<FireCoopHarnessDemo>(true))
                    .ToArray();
                var missingScriptCount = roots
                    .SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .Sum(transform =>
                        GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(
                            transform.gameObject));

                Assert.That(runners, Has.Length.EqualTo(1));
                Assert.That(runners[0].IsConfigured, Is.True);
                Assert.That(
                    runners[0].ConfiguredStageCount,
                    Is.EqualTo(FireCoopHarnessDemo.StageCount));
                Assert.That(
                    roots.SelectMany(root =>
                        root.GetComponentsInChildren<Camera>(true)).ToArray(),
                    Has.Length.EqualTo(1));
                Assert.That(missingScriptCount, Is.Zero);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
