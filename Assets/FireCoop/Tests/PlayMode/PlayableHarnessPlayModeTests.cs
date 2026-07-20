using System.Collections;
using System.Linq;
using FireCoop.Demo;
using FireCoop.Physics;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace FireCoop.Tests.PlayMode
{
    public sealed class PlayableHarnessPlayModeTests
    {
        private const string DemoScenePath =
            "Assets/FireCoop/Scenes/FireCoopHarnessDemo.unity";
        private const int StageReadyFrameBudget = 180;

        private Scene demoScene;
        private float originalFixedDeltaTime;
        private float originalTimeScale;
        private bool originalRunInBackground;
        private bool capturedGlobalSettings;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (demoScene.IsValid() && demoScene.isLoaded)
            {
                var unloadOperation = SceneManager.UnloadSceneAsync(demoScene);
                if (unloadOperation != null)
                {
                    while (!unloadOperation.isDone)
                    {
                        yield return null;
                    }
                }
            }

            demoScene = default;
            yield return null;
            Assert.That(PhysicsTickCoordinator.Instance, Is.Null);
            if (capturedGlobalSettings)
            {
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(originalFixedDeltaTime));
                Assert.That(Time.timeScale, Is.EqualTo(originalTimeScale));
                Assert.That(
                    Application.runInBackground,
                    Is.EqualTo(originalRunInBackground));
            }
        }

        [UnityTest]
        public IEnumerator PlayableScene_CyclesAllHarnessStagesWithoutSingletonLeaks()
        {
            originalFixedDeltaTime = Time.fixedDeltaTime;
            originalTimeScale = Time.timeScale;
            originalRunInBackground = Application.runInBackground;
            capturedGlobalSettings = true;
            var loadOperation = SceneManager.LoadSceneAsync(
                DemoScenePath,
                LoadSceneMode.Additive);
            Assert.That(loadOperation, Is.Not.Null);
            while (!loadOperation.isDone)
            {
                yield return null;
            }

            demoScene = SceneManager.GetSceneByPath(DemoScenePath);
            Assert.That(demoScene.IsValid(), Is.True);
            Assert.That(demoScene.isLoaded, Is.True);
            var runner = demoScene
                .GetRootGameObjects()
                .SelectMany(root =>
                    root.GetComponentsInChildren<FireCoopHarnessDemo>(true))
                .Single();

            for (var stageIndex = 0;
                 stageIndex < FireCoopHarnessDemo.StageCount;
                 stageIndex++)
            {
                if (!runner.IsSwitching &&
                    (runner.CurrentStageIndex != stageIndex || !runner.IsStageReady))
                {
                    Assert.That(runner.SelectStage(stageIndex), Is.True);
                }

                var frameCount = 0;
                while ((runner.IsSwitching ||
                        runner.CurrentStageIndex != stageIndex ||
                        !runner.IsStageReady) &&
                       frameCount < StageReadyFrameBudget)
                {
                    frameCount++;
                    yield return null;
                }

                Assert.That(
                    runner.IsStageReady,
                    Is.True,
                    $"Stage {stageIndex + 1} failed: {runner.LastError}");
                Assert.That(runner.CurrentStageIndex, Is.EqualTo(stageIndex));
                Assert.That(runner.ActiveStageRoot, Is.Not.Null);
                Assert.That(runner.ActiveCoordinatorCount, Is.EqualTo(1));
                Assert.That(runner.GeneratedVisualCount, Is.GreaterThan(0));
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.That(runner.IsStageReady, Is.True, runner.LastError);
                Assert.That(runner.ActiveCoordinatorCount, Is.EqualTo(1));
                if (stageIndex == 4)
                {
                    Assert.That(runner.NetworkConnectedPeerCount, Is.EqualTo(4));
                }
            }

        }
    }
}
