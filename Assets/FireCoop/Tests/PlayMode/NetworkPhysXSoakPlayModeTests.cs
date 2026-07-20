using System;
using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using FireCoop.Core.Hose;
using FireCoop.Hose;
using FireCoop.Physics;
using FireCoop.Surface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.PlayMode
{
    /// <summary>
    /// Step 5's real-PhysX gate. The networking state-machine soak intentionally remains
    /// separate so a passing logical transport run cannot stand in for native physics work.
    /// </summary>
    public sealed class NetworkPhysXSoakPlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int PlayerCount = 4;
        private const int HoseCount = 4;
        private const int PropCount = 30;
        private const int WetTileCount = 200;
        private const int SoakTickCount = 108000;
        private const int WarmupTickCount = 120;
        private const int FiniteCheckpointInterval = 600;
        private const double MedianBudgetMilliseconds = 4d;
        private const double P95BudgetMilliseconds = 8d;
        private const int TestSeed = 20260720;

        [UnityTest]
        [Timeout(300000)]
        public IEnumerator ThirtyMinuteActualPhysXSoak_PassesAllStepFiveGates()
        {
            var fixture = ActualPhysXFixture.Create();
            try
            {
                Assert.That(fixture.PlayerBodies.Length, Is.EqualTo(PlayerCount));
                Assert.That(fixture.HoseBodies.Length, Is.EqualTo(HoseCount));
                Assert.That(fixture.PropBodies.Length, Is.EqualTo(PropCount));
                Assert.That(fixture.Surfaces.Length, Is.EqualTo(WetTileCount));
                Assert.That(fixture.Registry.ReceiverCount, Is.EqualTo(WetTileCount));
                Assert.That(fixture.Scheduler.SurfaceCount, Is.EqualTo(WetTileCount));

                fixture.Tick(WarmupTickCount);
                fixture.ResetDynamicBodies();
                UnityEngine.Physics.SyncTransforms();
                Assert.That(fixture.CountNonFiniteState(), Is.Zero);

                var stepTimestampDeltas = new long[SoakTickCount];
                _ = Stopwatch.GetTimestamp();
                _ = GC.GetAllocatedBytesForCurrentThread();
                GC.Collect();
                var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
                var nonFiniteCount = 0;
                var finiteCheckpointCount = 0;
                for (var tick = 0; tick < SoakTickCount; tick++)
                {
                    var started = Stopwatch.GetTimestamp();
                    fixture.TickOnce();
                    stepTimestampDeltas[tick] = Stopwatch.GetTimestamp() - started;

                    if ((tick + 1) % FiniteCheckpointInterval == 0)
                    {
                        nonFiniteCount += fixture.CountNonFiniteState();
                        finiteCheckpointCount++;
                    }
                }

                var allocatedAfter = GC.GetAllocatedBytesForCurrentThread();
                var steadyManagedAllocationBytes = allocatedAfter - allocatedBefore;
                Array.Sort(stepTimestampDeltas);
                var medianMilliseconds = ToMilliseconds(
                    stepTimestampDeltas[(SoakTickCount - 1) / 2]);
                var p95Index = (int)Math.Ceiling(SoakTickCount * 0.95d) - 1;
                var p95Milliseconds = ToMilliseconds(stepTimestampDeltas[p95Index]);

                Assert.That(finiteCheckpointCount, Is.EqualTo(180));
                Assert.That(nonFiniteCount, Is.Zero);
                Assert.That(
                    steadyManagedAllocationBytes,
                    Is.Zero,
                    "The warmed production tick plus Physics.Simulate path must allocate 0 B.");
                Assert.That(
                    medianMilliseconds,
                    Is.LessThan(MedianBudgetMilliseconds),
                    "Actual fixed-step median exceeded the Step 5 4 ms budget.");
                Assert.That(
                    p95Milliseconds,
                    Is.LessThan(P95BudgetMilliseconds),
                    "Actual fixed-step P95 exceeded the Step 5 8 ms budget.");
                Assert.That(fixture.ForceQueue.PendingCount, Is.Zero);
                Assert.That(fixture.ForceQueue.DuplicateRecoilRejectCount, Is.Zero);
                for (var index = 0; index < fixture.HoseCasters.Length; index++)
                {
                    Assert.That(fixture.HoseCasters[index].OverflowCount, Is.Zero);
                    Assert.That(
                        fixture.HoseCasters[index].DispatchCount,
                        Is.EqualTo(SoakTickCount + WarmupTickCount));
                }

                var cleanupLeakCount = fixture.DeactivateAndCountRegistryLeaks();
                Assert.That(cleanupLeakCount, Is.Zero);
                WriteActualPhysXMetrics(
                    finiteCheckpointCount,
                    nonFiniteCount,
                    steadyManagedAllocationBytes,
                    medianMilliseconds,
                    p95Milliseconds,
                    cleanupLeakCount);

                Debug.Log(
                    $"[HARNESS_STEP5_PHYSX] seed={TestSeed} players={PlayerCount} " +
                    $"hoses={HoseCount} props={PropCount} wetTiles={WetTileCount} " +
                    $"actualPhysicsTicks={SoakTickCount} finiteCheckpoints={finiteCheckpointCount} " +
                    $"nonFinite={nonFiniteCount} steadyManagedAllocationBytes=" +
                    $"{steadyManagedAllocationBytes} fixedStepMedianMs={medianMilliseconds:F4} " +
                    $"fixedStepP95Ms={p95Milliseconds:F4} cleanupLeakCount={cleanupLeakCount}");
            }
            finally
            {
                fixture.Dispose();
            }

            Assert.That(fixture.IsDisposed, Is.True);
            Assert.That(PhysicsTickCoordinator.Instance, Is.Null);
            Assert.That(PhysicsForceQueue.Instance, Is.Null);
            Assert.That(FluidReceiverRegistry.Instance, Is.Null);
            Assert.That(SurfaceUpdateScheduler.Instance, Is.Null);
            yield return null;
        }

        private static void WriteActualPhysXMetrics(
            int finiteCheckpointCount,
            int nonFiniteCount,
            long steadyManagedAllocationBytes,
            double medianMilliseconds,
            double p95Milliseconds,
            int cleanupLeakCount)
        {
            var resultsDirectory = Path.GetFullPath(
                Path.Combine(Application.dataPath, "..", "TestResults"));
            Directory.CreateDirectory(resultsDirectory);
            var median = medianMilliseconds.ToString("F4", CultureInfo.InvariantCulture);
            var p95 = p95Milliseconds.ToString("F4", CultureInfo.InvariantCulture);
            var medianBudget = MedianBudgetMilliseconds.ToString(
                "F1",
                CultureInfo.InvariantCulture);
            var p95Budget = P95BudgetMilliseconds.ToString(
                "F1",
                CultureInfo.InvariantCulture);
            var json =
                "{\n" +
                "  \"scenario\": \"actual_physx_step5_soak\",\n" +
                "  \"actualPhysXSoak\": true,\n" +
                "  \"playerFixture\": " +
                "\"bare Rigidbody and CapsuleCollider proxies; no active ragdoll or avatar controller\",\n" +
                $"  \"players\": {PlayerCount},\n" +
                $"  \"hoses\": {HoseCount},\n" +
                $"  \"props\": {PropCount},\n" +
                $"  \"wetTiles\": {WetTileCount},\n" +
                $"  \"actualPhysicsTicks\": {SoakTickCount},\n" +
                $"  \"finiteCheckpoints\": {finiteCheckpointCount},\n" +
                $"  \"nonFiniteCount\": {nonFiniteCount},\n" +
                $"  \"steadyManagedAllocationBytes\": {steadyManagedAllocationBytes},\n" +
                $"  \"fixedStepMedianMilliseconds\": {median},\n" +
                $"  \"fixedStepP95Milliseconds\": {p95},\n" +
                $"  \"medianBudgetMilliseconds\": {medianBudget},\n" +
                $"  \"p95BudgetMilliseconds\": {p95Budget},\n" +
                $"  \"cleanupLeakCount\": {cleanupLeakCount}\n" +
                "}\n";
            File.WriteAllText(
                Path.Combine(resultsDirectory, "network-step5-physx-metrics.json"),
                json);
        }

        private static double ToMilliseconds(long timestampDelta)
        {
            return timestampDelta * 1000d / Stopwatch.Frequency;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) && IsFinite(value.y) &&
                   IsFinite(value.z) && IsFinite(value.w);
        }

        private sealed class ActualPhysXFixture : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;
            private readonly PhysicsMaterial originalMaterial;
            private readonly PhysicsMaterial dryMaterial;
            private readonly PhysicsMaterial dampMaterial;
            private readonly PhysicsMaterial wetMaterial;
            private readonly PhysicsMaterial saturatedMaterial;
            private readonly SurfaceMaterialSet materialSet;
            private readonly SurfaceProfile surfaceProfile;
            private readonly HoseProfile hoseProfile;

            private ActualPhysXFixture(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
                Root = new GameObject("Step5ActualPhysXSoak");
                Root.SetActive(false);
                originalMaterial = CreateMaterial("Step5Original", 0.7f);
                dryMaterial = CreateMaterial("Step5Dry", 0.6f);
                dampMaterial = CreateMaterial("Step5Damp", 0.18f);
                wetMaterial = CreateMaterial("Step5Wet", 0.04f);
                saturatedMaterial = CreateMaterial("Step5Saturated", 0.03f);
                materialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>();
                surfaceProfile = ScriptableObject.CreateInstance<SurfaceProfile>();
                hoseProfile = ScriptableObject.CreateInstance<HoseProfile>();
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public PhysicsForceQueue ForceQueue { get; private set; }
            public FluidReceiverRegistry Registry { get; private set; }
            public SurfaceUpdateScheduler Scheduler { get; private set; }
            public Rigidbody[] PlayerBodies { get; private set; }
            public Rigidbody[] HoseBodies { get; private set; }
            public Rigidbody[] PropBodies { get; private set; }
            public WettableSurface[] Surfaces { get; private set; }
            public FluidJetGameplayCaster[] HoseCasters { get; private set; }
            public bool IsDisposed => Root == null;

            public static ActualPhysXFixture Create()
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var fixture = new ActualPhysXFixture(previousMode);
                try
                {
                    fixture.ConfigureProfiles();
                    fixture.BuildWorld();
                    fixture.Root.SetActive(true);
                    UnityEngine.Physics.SyncTransforms();
                    fixture.ResetDynamicBodies();
                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public void Tick(int count)
            {
                for (var index = 0; index < count; index++)
                {
                    TickOnce();
                }
            }

            public void TickOnce()
            {
                Coordinator.RunSingleTick(FixedStep);
                UnityEngine.Physics.Simulate(FixedStep);
            }

            public void ResetDynamicBodies()
            {
                for (var index = 0; index < PlayerBodies.Length; index++)
                {
                    var body = PlayerBodies[index];
                    body.position = new Vector3(index * 3f, 20f, 0f);
                    body.rotation = Quaternion.identity;
                    body.linearVelocity = new Vector3(0.1f + index * 0.02f, 0f, 0.08f);
                    body.angularVelocity = new Vector3(0f, 0.02f, 0f);
                }

                for (var index = 0; index < PropBodies.Length; index++)
                {
                    var row = index / 10;
                    var column = index % 10;
                    var body = PropBodies[index];
                    body.position = new Vector3(column * 1.5f, 30f + row * 2f, 0f);
                    body.rotation = Quaternion.identity;
                    body.linearVelocity = new Vector3(
                        0.03f + column * 0.001f,
                        0f,
                        0.02f + row * 0.001f);
                    body.angularVelocity = new Vector3(0.01f, 0.02f, 0.01f);
                }

                for (var index = 0; index < HoseBodies.Length; index++)
                {
                    var body = HoseBodies[index];
                    body.position = new Vector3(-20f + index * 3f, 10f, -20f);
                    body.rotation = Quaternion.identity;
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            public int CountNonFiniteState()
            {
                var count = CountNonFiniteBodies(PlayerBodies) +
                            CountNonFiniteBodies(HoseBodies) +
                            CountNonFiniteBodies(PropBodies);
                for (var index = 0; index < Surfaces.Length; index++)
                {
                    var surface = Surfaces[index];
                    if (!IsFinite(surface.Wetness01) ||
                        surface.Wetness01 < 0f ||
                        surface.Wetness01 > 1f ||
                        !surface.Telemetry.HasFiniteState)
                    {
                        count++;
                    }
                }

                return count;
            }

            public int DeactivateAndCountRegistryLeaks()
            {
                Root.SetActive(false);
                return Registry.ReceiverCount +
                       Registry.ColliderCount +
                       Scheduler.SurfaceCount +
                       ForceQueue.PendingCount;
            }

            public void Dispose()
            {
                if (Root == null)
                {
                    return;
                }

                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(surfaceProfile);
                Object.DestroyImmediate(materialSet);
                Object.DestroyImmediate(hoseProfile);
                Object.DestroyImmediate(originalMaterial);
                Object.DestroyImmediate(dryMaterial);
                Object.DestroyImmediate(dampMaterial);
                Object.DestroyImmediate(wetMaterial);
                Object.DestroyImmediate(saturatedMaterial);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }

            private void ConfigureProfiles()
            {
                materialSet.ConfigureForTests(
                    dryMaterial,
                    dampMaterial,
                    wetMaterial,
                    saturatedMaterial);
                surfaceProfile.ConfigureForTests(
                    materialSet,
                    maxDosePerTick: 0.25f,
                    evaporationRate: 0f,
                    drainRate: 0f,
                    tickDivisor: 3,
                    restoreMaterialOnDisable: true,
                    enableContactModification: false,
                    version: 1);
                hoseProfile.ConfigureForTests(
                    pressureRiseRate: 100f,
                    pressureFallRate: 100f,
                    inputTimeoutSeconds: 0f,
                    maximumRecoilForce: 0f,
                    castRange: 4f,
                    castRadius: 0.03f,
                    castSubstepCount: 1,
                    castBufferCapacity: 16,
                    dosePerSecond: 15f,
                    physicalHitImpulse: 0f,
                    maximumReceiversPerTick: 1,
                    wobbleAmplitudeDegrees: 0f,
                    wobbleFrequencyHz: 0f,
                    wobbleSeed: TestSeed);
            }

            private void BuildWorld()
            {
                Coordinator = Root.AddComponent<PhysicsTickCoordinator>();
                Coordinator.SetSimulationAuthority(true);
                ForceQueue = Root.AddComponent<PhysicsForceQueue>();
                ForceQueue.Initialize(Coordinator, 128);
                Registry = Root.AddComponent<FluidReceiverRegistry>();
                Scheduler = Root.AddComponent<SurfaceUpdateScheduler>();
                Scheduler.ConfigureForTests(Coordinator, null, 9700);

                PlayerBodies = new Rigidbody[PlayerCount];
                for (var index = 0; index < PlayerBodies.Length; index++)
                {
                    PlayerBodies[index] = CreateDynamicBody(
                        $"Player_{index + 1}",
                        new Vector3(index * 3f, 20f, 0f),
                        true);
                }

                PropBodies = new Rigidbody[PropCount];
                for (var index = 0; index < PropBodies.Length; index++)
                {
                    PropBodies[index] = CreateDynamicBody(
                        $"Prop_{index + 1}",
                        new Vector3(index % 10, 30f + index / 10, 0f),
                        false);
                }

                Surfaces = new WettableSurface[WetTileCount];
                for (var index = 0; index < Surfaces.Length; index++)
                {
                    Surfaces[index] = CreateWetTile(index);
                }

                HoseBodies = new Rigidbody[HoseCount];
                HoseCasters = new FluidJetGameplayCaster[HoseCount];
                for (var index = 0; index < HoseBodies.Length; index++)
                {
                    CreateHose(index, out HoseBodies[index], out HoseCasters[index]);
                }
            }

            private Rigidbody CreateDynamicBody(string name, Vector3 position, bool player)
            {
                var bodyObject = new GameObject(name);
                bodyObject.transform.SetParent(Root.transform, false);
                bodyObject.transform.position = position;
                if (player)
                {
                    var capsule = bodyObject.AddComponent<CapsuleCollider>();
                    capsule.height = 1.8f;
                    capsule.radius = 0.35f;
                }
                else
                {
                    var box = bodyObject.AddComponent<BoxCollider>();
                    box.size = Vector3.one * 0.6f;
                }

                var body = bodyObject.AddComponent<Rigidbody>();
                body.mass = player ? 80f : 5f;
                body.useGravity = false;
                body.linearDamping = 0f;
                body.angularDamping = 0f;
                body.maxLinearVelocity = 10f;
                body.maxAngularVelocity = 10f;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                return body;
            }

            private WettableSurface CreateWetTile(int index)
            {
                var tile = new GameObject($"WetTile_{index + 1}");
                tile.SetActive(false);
                tile.transform.SetParent(Root.transform, false);
                tile.transform.position = new Vector3(index % 20, 0f, index / 20);
                var collider = tile.AddComponent<BoxCollider>();
                collider.size = new Vector3(0.8f, 0.2f, 0.8f);
                collider.sharedMaterial = originalMaterial;
                var surface = tile.AddComponent<WettableSurface>();
                surface.ConfigureForTests(
                    (ulong)(20001 + index),
                    collider,
                    surfaceProfile,
                    Scheduler);
                var binding = tile.AddComponent<FluidReceiverBinding>();
                binding.Configure(
                    surface,
                    new Collider[] { collider },
                    new[] { 1 },
                    Registry);
                tile.SetActive(true);
                return surface;
            }

            private void CreateHose(
                int index,
                out Rigidbody body,
                out FluidJetGameplayCaster caster)
            {
                var hose = new GameObject($"Hose_{index + 1}");
                hose.SetActive(false);
                hose.transform.SetParent(Root.transform, false);
                hose.transform.position = new Vector3(-20f + index * 3f, 10f, -20f);
                var collider = hose.AddComponent<BoxCollider>();
                collider.size = new Vector3(0.2f, 0.2f, 0.8f);
                body = hose.AddComponent<Rigidbody>();
                body.mass = 2f;
                body.useGravity = false;
                body.linearDamping = 0f;
                body.angularDamping = 0f;
                body.maxLinearVelocity = 10f;
                body.maxAngularVelocity = 50f;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;

                var outlet = new GameObject("Outlet").transform;
                outlet.SetParent(hose.transform, false);
                var targetIndex = index * 50;
                var target = new Vector3(targetIndex % 20, 0f, targetIndex / 20);
                outlet.position = target + Vector3.up * 2f;
                outlet.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);

                var pressure = hose.AddComponent<HosePressureController>();
                var nozzle = hose.AddComponent<HoseNozzle>();
                var recoil = hose.AddComponent<HoseNozzleRecoil>();
                caster = hose.AddComponent<FluidJetGameplayCaster>();
                var registrationBase = 10000 + index * 10;
                pressure.Configure(
                    hoseProfile,
                    Coordinator,
                    null,
                    HoseConnectionState.Connected,
                    registrationBase + 1);
                nozzle.Configure(
                    (ulong)(30001 + index),
                    body,
                    outlet,
                    pressure,
                    null,
                    null,
                    ForceQueue,
                    Coordinator,
                    11001 + index,
                    12001 + index,
                    registrationBase + 4);
                recoil.Configure(
                    nozzle,
                    hoseProfile,
                    Coordinator,
                    null,
                    registrationBase + 2);
                caster.Configure(
                    nozzle,
                    hoseProfile,
                    Registry,
                    Coordinator,
                    null,
                    FluidType.Water,
                    registrationBase + 3);
                hose.SetActive(true);
                pressure.SetTargetPressure(1f);
            }

            private static int CountNonFiniteBodies(Rigidbody[] bodies)
            {
                var count = 0;
                for (var index = 0; index < bodies.Length; index++)
                {
                    var body = bodies[index];
                    if (!IsFinite(body.position) ||
                        !IsFinite(body.rotation) ||
                        !IsFinite(body.linearVelocity) ||
                        !IsFinite(body.angularVelocity))
                    {
                        count++;
                    }
                }

                return count;
            }

            private static PhysicsMaterial CreateMaterial(string name, float friction)
            {
                return new PhysicsMaterial(name)
                {
                    staticFriction = friction,
                    dynamicFriction = friction,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }
        }
    }
}
