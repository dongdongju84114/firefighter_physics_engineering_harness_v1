using System;
using System.Collections;
using System.Collections.Generic;
using FireCoop.Core.Hose;
using FireCoop.Core.Surface;
using FireCoop.Hose;
using FireCoop.Physics;
using FireCoop.Surface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FireCoop.Tests.PlayMode
{
    public sealed class SurfacePlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int TestSeed = 20260720;

        [UnityTest]
        public IEnumerator ThirtyPairedSlides_DryDampWetHaveOrderedSignificantDistance()
        {
            using var fixture = SlideFixture.Create();
            const int trialCount = 30;
            var dryDistances = new float[trialCount];
            var dampDistances = new float[trialCount];
            var wetDistances = new float[trialCount];
            var dampMinusDry = new float[trialCount];
            var wetMinusDamp = new float[trialCount];

            for (var trial = 0; trial < trialCount; trial++)
            {
                var speed = 0.45f + HashToUnitFloat(TestSeed, trial) * 0.1f;
                fixture.ResetBodies();
                fixture.Settle(2);
                var dryStart = fixture.DryBody.position.z;
                var dampStart = fixture.DampBody.position.z;
                var wetStart = fixture.WetBody.position.z;
                fixture.StartSlide(speed);
                fixture.SimulateUntilAllStopped(1800, 15, 0.02f);

                dryDistances[trial] = fixture.DryBody.position.z - dryStart;
                dampDistances[trial] = fixture.DampBody.position.z - dampStart;
                wetDistances[trial] = fixture.WetBody.position.z - wetStart;
                dampMinusDry[trial] = dampDistances[trial] - dryDistances[trial];
                wetMinusDamp[trial] = wetDistances[trial] - dampDistances[trial];

                Assert.That(
                    dampDistances[trial],
                    Is.GreaterThan(dryDistances[trial]),
                    $"trial={trial} speed={speed:F4}");
                Assert.That(
                    wetDistances[trial],
                    Is.GreaterThan(dampDistances[trial]),
                    $"trial={trial} speed={speed:F4}");
            }

            var dryMean = Mean(dryDistances);
            var dampMean = Mean(dampDistances);
            var wetMean = Mean(wetDistances);
            var dampLower95 = PairedDifferenceLower95(dampMinusDry);
            var wetLower95 = PairedDifferenceLower95(wetMinusDamp);

            Assert.That(dampMean, Is.GreaterThan(dryMean + 0.2f));
            Assert.That(wetMean, Is.GreaterThan(dampMean + 1f));
            Assert.That(wetMean, Is.GreaterThan(dryMean * 1.5f));
            Assert.That(dampLower95, Is.GreaterThan(0f));
            Assert.That(wetLower95, Is.GreaterThan(0f));
            Debug.Log(
                $"[HARNESS_STEP4_SLIDE] seed={TestSeed} trials={trialCount} " +
                $"dryMean={dryMean:F4} dampMean={dampMean:F4} wetMean={wetMean:F4} " +
                $"dampMinusDryLower95={dampLower95:F4} " +
                $"wetMinusDampLower95={wetLower95:F4} profileVersion=1");
            yield return null;
        }

        [UnityTest]
        public IEnumerator SoleAndTorsoContactProxies_WetSlideFartherThanDry()
        {
            using var fixture = ContactProxyFixture.Create();
            fixture.Settle(2);
            var starts = fixture.CaptureStartZ();
            fixture.StartSlide(2f);
            fixture.Simulate(360);
            var distances = fixture.CaptureDistances(starts);

            Assert.That(distances.SoleWet, Is.GreaterThan(distances.SoleDry * 1.5f));
            Assert.That(
                distances.TorsoWet,
                Is.GreaterThan(distances.TorsoDry * 1.5f));
            Assert.That(IsFinite(distances.SoleWet), Is.True);
            Assert.That(IsFinite(distances.TorsoWet), Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CasterDose_WithVfxDisabled_TransitionsThenDecaysBackToDry()
        {
            using var scenario = WetSurfaceScenario.Create(
                surfaceDecayRate: 0.5f,
                surfaceTickDivisor: 1,
                hoseDosePerSecond: 15f);
            var nozzle = scenario.CreateNozzle(vfxEnabled: false);
            var surface = scenario.CreateSurface(101UL, Vector3.zero);
            var sawWetOnDecay = false;
            var sawDampOnDecay = false;
            surface.StateChanged += state =>
            {
                if (state.State == SurfaceState.Wet)
                {
                    sawWetOnDecay = true;
                }
                else if (state.State == SurfaceState.Damp)
                {
                    sawDampOnDecay = true;
                }
            };
            scenario.Aim(nozzle, surface.TargetCollider.bounds.center);
            nozzle.Pressure.SetTargetPressure(1f);

            scenario.Tick(1, true);
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Damp));
            scenario.Tick(2, true);
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Wet));
            scenario.Tick(1, true);
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Saturated));
            Assert.That(nozzle.Presenter.enabled, Is.False);
            Assert.That(surface.TargetCollider.sharedMaterial, Is.SameAs(scenario.Saturated));

            sawWetOnDecay = false;
            sawDampOnDecay = false;
            nozzle.Pressure.SetTargetPressure(0f);
            scenario.Tick(120, true);

            Assert.That(surface.State, Is.EqualTo(SurfaceState.Dry));
            Assert.That(surface.Wetness01, Is.LessThan(0.1f));
            Assert.That(sawWetOnDecay, Is.True);
            Assert.That(sawDampOnDecay, Is.True);
            Assert.That(surface.TargetCollider.sharedMaterial, Is.SameAs(scenario.Dry));
            Assert.That(surface.Telemetry.HasFiniteState, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CasterHit_OnlyTargetTileReceivesWetness()
        {
            using var scenario = WetSurfaceScenario.Create(
                surfaceDecayRate: 0f,
                surfaceTickDivisor: 1,
                hoseDosePerSecond: 15f);
            var nozzle = scenario.CreateNozzle(vfxEnabled: false);
            var target = scenario.CreateSurface(201UL, Vector3.zero, 0.8f);
            var adjacent = scenario.CreateSurface(202UL, Vector3.right, 0.8f);
            scenario.Aim(nozzle, target.TargetCollider.bounds.center);
            nozzle.Pressure.SetTargetPressure(1f);

            scenario.Tick(4, true);

            Assert.That(target.State, Is.EqualTo(SurfaceState.Saturated));
            Assert.That(adjacent.State, Is.EqualTo(SurfaceState.Dry));
            Assert.That(adjacent.Wetness01, Is.Zero);
            Assert.That(adjacent.StateTransitionCount, Is.Zero);
            yield return null;
        }

        [UnityTest]
        public IEnumerator NonAuthority_RejectsLocalDoseAndDecayButAcceptsReplicatedState()
        {
            using var scenario = WetSurfaceScenario.Create(
                surfaceDecayRate: 0f,
                surfaceTickDivisor: 1);
            var surface = scenario.CreateSurface(301UL, Vector3.zero);
            var initialContact = CreateFluidContact(
                scenario.Coordinator.SimulationTick,
                surface.StableId,
                0.25f);
            surface.ReceiveFluid(in initialContact);
            scenario.Tick(1, false);
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Damp));
            var mutationBaseline = surface.MutationCount;
            var assignmentBaseline = surface.MaterialAssignmentCount;

            Assert.That(scenario.Coordinator.SetSimulationAuthority(false), Is.True);
            var rejectedContact = CreateFluidContact(
                scenario.Coordinator.SimulationTick,
                surface.StableId,
                1f);
            surface.ReceiveFluid(in rejectedContact);
            scenario.Tick(100, false);

            Assert.That(surface.Wetness01, Is.EqualTo(0.25f).Within(0.000001f));
            Assert.That(surface.MutationCount, Is.EqualTo(mutationBaseline));
            Assert.That(
                surface.MaterialAssignmentCount,
                Is.EqualTo(assignmentBaseline));
            Assert.That(surface.RejectedNonAuthorityDoseCount, Is.EqualTo(1));
            Assert.That(surface.NonAuthorityMutationCount, Is.Zero);

            var zeroIdState = new SurfaceWetnessState(
                scenario.Coordinator.SimulationTick,
                0UL,
                0.8f,
                SurfaceState.Wet,
                true,
                false);
            Assert.That(surface.TryApplyReplicatedState(in zeroIdState), Is.False);
            var inconsistentState = new SurfaceWetnessState(
                scenario.Coordinator.SimulationTick,
                surface.StableId,
                0.2f,
                SurfaceState.Wet,
                true,
                false);
            Assert.That(
                surface.TryApplyReplicatedState(in inconsistentState),
                Is.False);
            var replicated = new SurfaceWetnessState(
                scenario.Coordinator.SimulationTick,
                surface.StableId,
                0.8f,
                SurfaceState.Wet,
                true,
                false);
            Assert.That(surface.TryApplyReplicatedState(in replicated), Is.True);
            Assert.That(surface.Wetness01, Is.EqualTo(0.8f).Within(0.000001f));
            Assert.That(surface.TargetCollider.sharedMaterial, Is.SameAs(scenario.Wet));
            var stale = new SurfaceWetnessState(
                scenario.Coordinator.SimulationTick - 1U,
                surface.StableId,
                0.6f,
                SurfaceState.Wet,
                false,
                false);
            Assert.That(surface.TryApplyReplicatedState(in stale), Is.False);
            Assert.That(surface.Wetness01, Is.EqualTo(0.8f).Within(0.000001f));
            Assert.That(scenario.Coordinator.SetSimulationAuthority(true), Is.True);
            scenario.Tick(1, false);
            Assert.That(surface.Wetness01, Is.EqualTo(0.8f).Within(0.000001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DisableEnable_RestoresOriginalPreservesWetnessAndReappliesState()
        {
            using var scenario = WetSurfaceScenario.Create(
                surfaceDecayRate: 0f,
                surfaceTickDivisor: 1);
            var surface = scenario.CreateSurface(401UL, Vector3.zero);
            for (var i = 0; i < 4; i++)
            {
                var contact = CreateFluidContact(
                    scenario.Coordinator.SimulationTick,
                    surface.StableId,
                    0.25f);
                surface.ReceiveFluid(in contact);
                scenario.Tick(1, false);
            }

            Assert.That(surface.State, Is.EqualTo(SurfaceState.Saturated));
            var wetness = surface.Wetness01;
            surface.enabled = false;
            Assert.That(surface.TargetCollider.sharedMaterial, Is.SameAs(scenario.Original));
            Assert.That(surface.IsSchedulerRegistered, Is.False);

            surface.enabled = true;
            Assert.That(surface.Wetness01, Is.EqualTo(wetness).Within(0.000001f));
            scenario.Tick(1, false);

            Assert.That(surface.IsSchedulerRegistered, Is.True);
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Saturated));
            Assert.That(surface.TargetCollider.sharedMaterial, Is.SameAs(scenario.Saturated));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FourHosesTwoHundredTiles_TenMinuteSoak_IsFiniteAndMaterialStable()
        {
            using var scenario = WetSurfaceScenario.Create(
                surfaceDecayRate: 0f,
                surfaceTickDivisor: 3,
                hoseDosePerSecond: 15f);
            var materialIdsBeforeSurfaceInitialization =
                CapturePhysicsMaterialIds();
            const int tileCount = 200;
            const int hoseCount = 4;
            var surfaces = new WettableSurface[tileCount];
            for (var index = 0; index < tileCount; index++)
            {
                var x = index % 20;
                var z = index / 20;
                surfaces[index] = scenario.CreateSurface(
                    (ulong)(10001 + index),
                    new Vector3(x, 0f, z),
                    0.8f);
            }

            var nozzles = new WetSurfaceScenario.NozzleRig[hoseCount];
            for (var index = 0; index < hoseCount; index++)
            {
                nozzles[index] = scenario.CreateNozzle(vfxEnabled: false);
                nozzles[index].Pressure.SetTargetPressure(1f);
            }

            UnityEngine.Physics.SyncTransforms();
            var materialIdsAfterSurfaceInitialization =
                CapturePhysicsMaterialIds();
            Assert.That(
                materialIdsAfterSurfaceInitialization.SetEquals(
                    materialIdsBeforeSurfaceInitialization),
                Is.True,
                "Surface initialization must not create or replace PhysicsMaterial instances.");
            const int soakTickCount = 36000;
            var allFinite = true;
            var materialIdsStable = true;
            var finiteCheckpointCount = 0;
            for (var tick = 0; tick < soakTickCount; tick++)
            {
                for (var hoseIndex = 0; hoseIndex < hoseCount; hoseIndex++)
                {
                    var targetIndex = (tick * hoseCount + hoseIndex) % tileCount;
                    scenario.Aim(
                        nozzles[hoseIndex],
                        surfaces[targetIndex].TargetCollider.bounds.center);
                }

                scenario.Tick(1, true);
                if ((tick + 1) % 600 != 0)
                {
                    continue;
                }

                for (var surfaceIndex = 0; surfaceIndex < tileCount; surfaceIndex++)
                {
                    var surface = surfaces[surfaceIndex];
                    allFinite &= IsFinite(surface.Wetness01);
                    allFinite &= surface.Wetness01 >= 0f && surface.Wetness01 <= 1f;
                    allFinite &= surface.Telemetry.HasFiniteState;
                }

                for (var hoseIndex = 0; hoseIndex < hoseCount; hoseIndex++)
                {
                    var nozzle = nozzles[hoseIndex];
                    allFinite &= IsFinite(nozzle.Body.position);
                    allFinite &= IsFinite(nozzle.Body.linearVelocity);
                    allFinite &= IsFinite(nozzle.Body.angularVelocity);
                    allFinite &= IsFinite(nozzle.Pressure.CurrentPressure01);
                }

                materialIdsStable &= CapturePhysicsMaterialIds().SetEquals(
                    materialIdsBeforeSurfaceInitialization);
                finiteCheckpointCount++;
            }

            Assert.That(allFinite, Is.True);
            Assert.That(finiteCheckpointCount, Is.EqualTo(60));
            Assert.That(materialIdsStable, Is.True);
            Assert.That(scenario.Registry.ReceiverCount, Is.EqualTo(tileCount));
            Assert.That(scenario.Scheduler.SurfaceCount, Is.EqualTo(tileCount));
            for (var surfaceIndex = 0; surfaceIndex < tileCount; surfaceIndex++)
            {
                var surface = surfaces[surfaceIndex];
                Assert.That(surface.State, Is.EqualTo(SurfaceState.Saturated));
                Assert.That(
                    scenario.MaterialSet.Contains(surface.TargetCollider.sharedMaterial),
                    Is.True,
                    $"surfaceIndex={surfaceIndex}");
                Assert.That(
                    surface.MaterialAssignmentCount,
                    Is.LessThanOrEqualTo(4));
                Assert.That(surface.HasSharedAssetMutation, Is.False);
                Assert.That(surface.HasUnexpectedRuntimeMaterial, Is.False);
            }

            for (var hoseIndex = 0; hoseIndex < hoseCount; hoseIndex++)
            {
                Assert.That(nozzles[hoseIndex].Caster.OverflowCount, Is.Zero);
                Assert.That(
                    nozzles[hoseIndex].Caster.DispatchCount,
                    Is.EqualTo(soakTickCount));
            }

            scenario.DisableNozzles();
            scenario.Tick(2, false);
            GC.Collect();
            var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
            for (var tick = 0; tick < 2000; tick++)
            {
                scenario.Coordinator.RunSingleTick(FixedStep);
            }

            var allocationAfter = GC.GetAllocatedBytesForCurrentThread();
            var allocatedBytes = allocationAfter - allocationBefore;
            Assert.That(
                allocatedBytes,
                Is.Zero,
                "Warm steady coordinator/surface ticks must allocate 0 B on this thread.");
            Assert.That(
                CapturePhysicsMaterialIds().SetEquals(
                    materialIdsBeforeSurfaceInitialization),
                Is.True);
            Debug.Log(
                $"[HARNESS_STEP4_SOAK] seed={TestSeed} hoses={hoseCount} " +
                $"tiles={tileCount} actualPhysicsTicks={soakTickCount} " +
                $"finiteCheckpoints={finiteCheckpointCount} " +
                $"surfaceSchedulerManagedAllocationBytes={allocatedBytes} " +
                "physicsMaterialIdSetDelta=0 checkedScope=surface+nozzle nonFinite=0");
            yield return null;
        }

        private static FluidContact CreateFluidContact(
            uint tick,
            ulong receiverId,
            float dose)
        {
            return new FluidContact(
                tick,
                9901UL,
                receiverId,
                1,
                FluidType.Water,
                dose,
                Vector3.zero,
                Vector3.up,
                1f,
                0f);
        }

        private static float HashToUnitFloat(int seed, int index)
        {
            unchecked
            {
                var value = (uint)(seed + index * 747796405);
                value ^= value >> 16;
                value *= 2246822519U;
                value ^= value >> 13;
                return (value & 0x00FFFFFFU) / 16777215f;
            }
        }

        private static float Mean(float[] values)
        {
            var sum = 0f;
            for (var i = 0; i < values.Length; i++)
            {
                sum += values[i];
            }

            return sum / values.Length;
        }

        private static float PairedDifferenceLower95(float[] differences)
        {
            var mean = Mean(differences);
            var squaredDeviation = 0f;
            for (var i = 0; i < differences.Length; i++)
            {
                var deviation = differences[i] - mean;
                squaredDeviation += deviation * deviation;
            }

            var sampleVariance = differences.Length > 1
                ? squaredDeviation / (differences.Length - 1)
                : 0f;
            var standardError = Mathf.Sqrt(sampleVariance / differences.Length);
            const float pairedTCritical29DegreesFreedom = 2.045f;
            return mean - pairedTCritical29DegreesFreedom * standardError;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static HashSet<int> CapturePhysicsMaterialIds()
        {
            var materials = Resources.FindObjectsOfTypeAll<PhysicsMaterial>();
            var result = new HashSet<int>();
            for (var i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null)
                {
                    result.Add(materials[i].GetInstanceID());
                }
            }

            return result;
        }

        private sealed class WetSurfaceScenario : IDisposable
        {
            public sealed class NozzleRig
            {
                public NozzleRig(
                    GameObject root,
                    Transform outlet,
                    Rigidbody body,
                    HosePressureController pressure,
                    FluidJetGameplayCaster caster,
                    FluidJetVfxPresenter presenter)
                {
                    Root = root;
                    Outlet = outlet;
                    Body = body;
                    Pressure = pressure;
                    Caster = caster;
                    Presenter = presenter;
                }

                public GameObject Root { get; }
                public Transform Outlet { get; }
                public Rigidbody Body { get; }
                public HosePressureController Pressure { get; }
                public FluidJetGameplayCaster Caster { get; }
                public FluidJetVfxPresenter Presenter { get; }
            }

            private readonly SimulationMode previousSimulationMode;
            private readonly List<NozzleRig> nozzles = new List<NozzleRig>(4);
            private HoseProfile hoseProfile;

            private WetSurfaceScenario(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public PhysicsForceQueue ForceQueue { get; private set; }
            public FluidReceiverRegistry Registry { get; private set; }
            public SurfaceUpdateScheduler Scheduler { get; private set; }
            public SurfaceProfile Profile { get; private set; }
            public SurfaceMaterialSet MaterialSet { get; private set; }
            public PhysicsMaterial Original { get; private set; }
            public PhysicsMaterial Dry { get; private set; }
            public PhysicsMaterial Damp { get; private set; }
            public PhysicsMaterial Wet { get; private set; }
            public PhysicsMaterial Saturated { get; private set; }

            public static WetSurfaceScenario Create(
                float surfaceDecayRate = 0f,
                int surfaceTickDivisor = 1,
                float hoseDosePerSecond = 10f)
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var scenario = new WetSurfaceScenario(previousMode)
                {
                    Root = new GameObject("WetSurfacePlayModeScenario"),
                    Original = CreateMaterial("RuntimeFixtureOriginal", 0.7f),
                    Dry = CreateMaterial("RuntimeFixtureDry", 0.6f),
                    Damp = CreateMaterial("RuntimeFixtureDamp", 0.18f),
                    Wet = CreateMaterial("RuntimeFixtureWet", 0.04f),
                    Saturated = CreateMaterial("RuntimeFixtureSaturated", 0.03f),
                    MaterialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>(),
                    Profile = ScriptableObject.CreateInstance<SurfaceProfile>(),
                    hoseProfile = ScriptableObject.CreateInstance<HoseProfile>(),
                };
                scenario.Root.SetActive(false);
                try
                {
                    scenario.MaterialSet.ConfigureForTests(
                        scenario.Dry,
                        scenario.Damp,
                        scenario.Wet,
                        scenario.Saturated);
                    scenario.Profile.ConfigureForTests(
                        scenario.MaterialSet,
                        maxDosePerTick: 0.25f,
                        evaporationRate: surfaceDecayRate,
                        drainRate: 0f,
                        tickDivisor: surfaceTickDivisor,
                        restoreMaterialOnDisable: true,
                        enableContactModification: false,
                        version: 1);
                    scenario.hoseProfile.ConfigureForTests(
                        pressureRiseRate: 100f,
                        pressureFallRate: 100f,
                        inputTimeoutSeconds: 1000f,
                        maximumRecoilForce: 0f,
                        castRange: 4f,
                        castRadius: 0.03f,
                        castSubstepCount: 1,
                        castBufferCapacity: 16,
                        dosePerSecond: hoseDosePerSecond,
                        physicalHitImpulse: 0f,
                        maximumReceiversPerTick: 1,
                        wobbleAmplitudeDegrees: 0f,
                        wobbleFrequencyHz: 0f,
                        wobbleSeed: TestSeed);
                    scenario.Coordinator =
                        scenario.Root.AddComponent<PhysicsTickCoordinator>();
                    scenario.ForceQueue = scenario.Root.AddComponent<PhysicsForceQueue>();
                    scenario.ForceQueue.Initialize(scenario.Coordinator, 128);
                    scenario.Registry = scenario.Root.AddComponent<FluidReceiverRegistry>();
                    scenario.Scheduler =
                        scenario.Root.AddComponent<SurfaceUpdateScheduler>();
                    scenario.Scheduler.ConfigureForTests(
                        scenario.Coordinator,
                        null,
                        7700);
                    scenario.Root.SetActive(true);
                    return scenario;
                }
                catch
                {
                    scenario.Dispose();
                    throw;
                }
            }

            public WettableSurface CreateSurface(
                ulong stableId,
                Vector3 position,
                float horizontalSize = 1f)
            {
                var surfaceObject = new GameObject($"WetSurface_{stableId}");
                surfaceObject.SetActive(false);
                surfaceObject.transform.SetParent(Root.transform, false);
                surfaceObject.transform.position = position;
                var collider = surfaceObject.AddComponent<BoxCollider>();
                collider.size = new Vector3(horizontalSize, 0.2f, horizontalSize);
                collider.sharedMaterial = Original;
                var surface = surfaceObject.AddComponent<WettableSurface>();
                surface.ConfigureForTests(
                    stableId,
                    collider,
                    Profile,
                    Scheduler);
                var binding = surfaceObject.AddComponent<FluidReceiverBinding>();
                binding.Configure(
                    surface,
                    new Collider[] { collider },
                    new[] { 1 },
                    Registry);
                surfaceObject.SetActive(true);
                UnityEngine.Physics.SyncTransforms();
                Assert.That(surface.IsInitialized, Is.True);
                Assert.That(surface.IsSchedulerRegistered, Is.True);
                Assert.That(binding.IsRegistered, Is.True);
                return surface;
            }

            public NozzleRig CreateNozzle(bool vfxEnabled)
            {
                var index = nozzles.Count;
                var nozzleObject = new GameObject($"SurfaceHose_{index + 1}");
                nozzleObject.SetActive(false);
                nozzleObject.transform.SetParent(Root.transform, false);
                nozzleObject.transform.position = new Vector3(-100f + index * 2f, 10f, 0f);
                var nozzleCollider = nozzleObject.AddComponent<BoxCollider>();
                nozzleCollider.size = new Vector3(0.2f, 0.2f, 0.8f);
                var body = nozzleObject.AddComponent<Rigidbody>();
                body.mass = 2f;
                body.useGravity = false;
                body.linearDamping = 0f;
                body.angularDamping = 0f;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;

                var outlet = new GameObject("Outlet").transform;
                outlet.SetParent(nozzleObject.transform, false);
                var pressure = nozzleObject.AddComponent<HosePressureController>();
                var nozzle = nozzleObject.AddComponent<HoseNozzle>();
                var recoil = nozzleObject.AddComponent<HoseNozzleRecoil>();
                var caster = nozzleObject.AddComponent<FluidJetGameplayCaster>();
                var presenter = nozzleObject.AddComponent<FluidJetVfxPresenter>();
                var registrationBase = 8000 + index * 10;
                pressure.Configure(
                    hoseProfile,
                    Coordinator,
                    null,
                    HoseConnectionState.Connected,
                    registrationBase + 1);
                nozzle.Configure(
                    (ulong)(8401 + index),
                    body,
                    outlet,
                    pressure,
                    null,
                    null,
                    ForceQueue,
                    Coordinator,
                    8201 + index,
                    8301 + index,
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
                presenter.Configure(caster);
                presenter.enabled = vfxEnabled;
                nozzleObject.SetActive(true);
                var rig = new NozzleRig(
                    nozzleObject,
                    outlet,
                    body,
                    pressure,
                    caster,
                    presenter);
                nozzles.Add(rig);
                Assert.That(nozzle.IsValidDynamic, Is.True);
                return rig;
            }

            public void Aim(NozzleRig nozzle, Vector3 target)
            {
                nozzle.Outlet.position = target + Vector3.up * 2f;
                nozzle.Outlet.rotation = Quaternion.LookRotation(
                    Vector3.down,
                    Vector3.forward);
            }

            public void Tick(int count, bool simulatePhysics)
            {
                for (var i = 0; i < count; i++)
                {
                    Coordinator.RunSingleTick(FixedStep);
                    if (simulatePhysics)
                    {
                        UnityEngine.Physics.Simulate(FixedStep);
                    }
                }
            }

            public void DisableNozzles()
            {
                for (var i = 0; i < nozzles.Count; i++)
                {
                    nozzles[i].Root.SetActive(false);
                }
            }

            public void Dispose()
            {
                if (Coordinator != null && !Coordinator.HasSimulationAuthority)
                {
                    Coordinator.SetSimulationAuthority(true);
                }

                UnityEngine.Object.DestroyImmediate(Root);
                UnityEngine.Object.DestroyImmediate(Profile);
                UnityEngine.Object.DestroyImmediate(MaterialSet);
                UnityEngine.Object.DestroyImmediate(hoseProfile);
                UnityEngine.Object.DestroyImmediate(Original);
                UnityEngine.Object.DestroyImmediate(Dry);
                UnityEngine.Object.DestroyImmediate(Damp);
                UnityEngine.Object.DestroyImmediate(Wet);
                UnityEngine.Object.DestroyImmediate(Saturated);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }
        }

        private sealed class SlideFixture : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;

            private SlideFixture(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
            }

            public GameObject Root { get; private set; }
            public PhysicsMaterial DryMaterial { get; private set; }
            public PhysicsMaterial DampMaterial { get; private set; }
            public PhysicsMaterial WetMaterial { get; private set; }
            public PhysicsMaterial ContactMaterial { get; private set; }
            public Rigidbody DryBody { get; private set; }
            public Rigidbody DampBody { get; private set; }
            public Rigidbody WetBody { get; private set; }

            public static SlideFixture Create()
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var fixture = new SlideFixture(previousMode)
                {
                    Root = new GameObject("SurfaceSlideFixture"),
                    DryMaterial = CreateMaterial("SlideDry", 0.65f, 0.50f),
                    DampMaterial = CreateMaterial("SlideDamp", 0.25f, 0.18f),
                    WetMaterial = CreateMaterial("SlideWet", 0.06f, 0.04f),
                    ContactMaterial = CreateMaterial("SlideAgent", 0.10f, 0.06f),
                };

                try
                {
                    fixture.DryBody = fixture.CreateLane(-4f, fixture.DryMaterial, "Dry");
                    fixture.DampBody = fixture.CreateLane(0f, fixture.DampMaterial, "Damp");
                    fixture.WetBody = fixture.CreateLane(4f, fixture.WetMaterial, "Wet");
                    UnityEngine.Physics.SyncTransforms();
                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public void ResetBodies()
            {
                ResetBody(DryBody, -4f);
                ResetBody(DampBody, 0f);
                ResetBody(WetBody, 4f);
                UnityEngine.Physics.SyncTransforms();
            }

            public void Settle(int ticks)
            {
                Simulate(ticks);
            }

            public void StartSlide(float speed)
            {
                var velocity = Vector3.forward * speed;
                DryBody.linearVelocity = velocity;
                DampBody.linearVelocity = velocity;
                WetBody.linearVelocity = velocity;
                DryBody.WakeUp();
                DampBody.WakeUp();
                WetBody.WakeUp();
            }

            public void SimulateUntilAllStopped(
                int maximumTicks,
                int consecutiveStopTicks,
                float stopSpeed)
            {
                var stoppedTicks = 0;
                for (var tick = 0; tick < maximumTicks; tick++)
                {
                    UnityEngine.Physics.Simulate(FixedStep);
                    if (DryBody.linearVelocity.magnitude < stopSpeed &&
                        DampBody.linearVelocity.magnitude < stopSpeed &&
                        WetBody.linearVelocity.magnitude < stopSpeed)
                    {
                        stoppedTicks++;
                        if (stoppedTicks >= consecutiveStopTicks)
                        {
                            return;
                        }
                    }
                    else
                    {
                        stoppedTicks = 0;
                    }
                }

                Assert.Fail("All slide bodies did not settle inside the deterministic horizon.");
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Root);
                UnityEngine.Object.DestroyImmediate(DryMaterial);
                UnityEngine.Object.DestroyImmediate(DampMaterial);
                UnityEngine.Object.DestroyImmediate(WetMaterial);
                UnityEngine.Object.DestroyImmediate(ContactMaterial);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }

            private Rigidbody CreateLane(
                float x,
                PhysicsMaterial surfaceMaterial,
                string label)
            {
                var floorObject = new GameObject($"{label}Floor");
                floorObject.transform.SetParent(Root.transform, false);
                floorObject.transform.position = new Vector3(x, 0f, 0f);
                var floor = floorObject.AddComponent<BoxCollider>();
                floor.size = new Vector3(3f, 0.2f, 16f);
                floor.sharedMaterial = surfaceMaterial;

                var bodyObject = new GameObject($"{label}Body");
                bodyObject.transform.SetParent(Root.transform, false);
                var collider = bodyObject.AddComponent<BoxCollider>();
                collider.size = Vector3.one * 0.5f;
                collider.sharedMaterial = ContactMaterial;
                var body = bodyObject.AddComponent<Rigidbody>();
                ConfigureBody(body);
                ResetBody(body, x);
                return body;
            }

            private void Simulate(int ticks)
            {
                for (var i = 0; i < ticks; i++)
                {
                    UnityEngine.Physics.Simulate(FixedStep);
                }
            }

            private static void ResetBody(Rigidbody body, float x)
            {
                body.position = new Vector3(x, 0.36f, -6f);
                body.rotation = Quaternion.identity;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.WakeUp();
            }
        }

        private sealed class ContactProxyFixture : IDisposable
        {
            public readonly struct ProxyStarts
            {
                public ProxyStarts(float soleDry, float soleWet, float torsoDry, float torsoWet)
                {
                    SoleDry = soleDry;
                    SoleWet = soleWet;
                    TorsoDry = torsoDry;
                    TorsoWet = torsoWet;
                }

                public float SoleDry { get; }
                public float SoleWet { get; }
                public float TorsoDry { get; }
                public float TorsoWet { get; }
            }

            public readonly struct ProxyDistances
            {
                public ProxyDistances(float soleDry, float soleWet, float torsoDry, float torsoWet)
                {
                    SoleDry = soleDry;
                    SoleWet = soleWet;
                    TorsoDry = torsoDry;
                    TorsoWet = torsoWet;
                }

                public float SoleDry { get; }
                public float SoleWet { get; }
                public float TorsoDry { get; }
                public float TorsoWet { get; }
            }

            private readonly SimulationMode previousSimulationMode;

            private ContactProxyFixture(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
            }

            private GameObject Root { get; set; }
            private PhysicsMaterial DryMaterial { get; set; }
            private PhysicsMaterial WetMaterial { get; set; }
            private PhysicsMaterial ContactMaterial { get; set; }
            private Rigidbody SoleDry { get; set; }
            private Rigidbody SoleWet { get; set; }
            private Rigidbody TorsoDry { get; set; }
            private Rigidbody TorsoWet { get; set; }

            public static ContactProxyFixture Create()
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var fixture = new ContactProxyFixture(previousMode)
                {
                    Root = new GameObject("SurfaceContactProxyFixture"),
                    DryMaterial = CreateMaterial("ProxyDry", 0.6f),
                    WetMaterial = CreateMaterial("ProxyWet", 0.04f),
                    ContactMaterial = CreateMaterial("ProxyContact", 1f),
                };
                try
                {
                    fixture.SoleDry = fixture.CreateProxy(-6f, false, false);
                    fixture.SoleWet = fixture.CreateProxy(-2f, false, true);
                    fixture.TorsoDry = fixture.CreateProxy(2f, true, false);
                    fixture.TorsoWet = fixture.CreateProxy(6f, true, true);
                    UnityEngine.Physics.SyncTransforms();
                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public void Settle(int ticks)
            {
                Simulate(ticks);
            }

            public ProxyStarts CaptureStartZ()
            {
                return new ProxyStarts(
                    SoleDry.position.z,
                    SoleWet.position.z,
                    TorsoDry.position.z,
                    TorsoWet.position.z);
            }

            public void StartSlide(float speed)
            {
                var velocity = Vector3.forward * speed;
                SoleDry.linearVelocity = velocity;
                SoleWet.linearVelocity = velocity;
                TorsoDry.linearVelocity = velocity;
                TorsoWet.linearVelocity = velocity;
            }

            public void Simulate(int ticks)
            {
                for (var i = 0; i < ticks; i++)
                {
                    UnityEngine.Physics.Simulate(FixedStep);
                }
            }

            public ProxyDistances CaptureDistances(ProxyStarts starts)
            {
                return new ProxyDistances(
                    SoleDry.position.z - starts.SoleDry,
                    SoleWet.position.z - starts.SoleWet,
                    TorsoDry.position.z - starts.TorsoDry,
                    TorsoWet.position.z - starts.TorsoWet);
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Root);
                UnityEngine.Object.DestroyImmediate(DryMaterial);
                UnityEngine.Object.DestroyImmediate(WetMaterial);
                UnityEngine.Object.DestroyImmediate(ContactMaterial);
                UnityEngine.Physics.simulationMode = previousSimulationMode;
                Root = null;
            }

            private Rigidbody CreateProxy(float x, bool torso, bool wet)
            {
                var floorObject = new GameObject($"ProxyFloor_{x}");
                floorObject.transform.SetParent(Root.transform, false);
                floorObject.transform.position = new Vector3(x, 0f, 0f);
                var floor = floorObject.AddComponent<BoxCollider>();
                floor.size = new Vector3(3f, 0.2f, 16f);
                floor.sharedMaterial = wet ? WetMaterial : DryMaterial;

                var bodyObject = new GameObject(torso ? "TorsoProxy" : "SoleProxy");
                bodyObject.transform.SetParent(Root.transform, false);
                bodyObject.transform.position = new Vector3(x, torso ? 0.36f : 0.26f, -6f);
                Collider collider;
                if (torso)
                {
                    var capsule = bodyObject.AddComponent<CapsuleCollider>();
                    capsule.direction = 2;
                    capsule.radius = 0.25f;
                    capsule.height = 0.8f;
                    collider = capsule;
                }
                else
                {
                    var box = bodyObject.AddComponent<BoxCollider>();
                    box.size = new Vector3(0.5f, 0.3f, 0.8f);
                    collider = box;
                }

                collider.sharedMaterial = ContactMaterial;
                var body = bodyObject.AddComponent<Rigidbody>();
                ConfigureBody(body);
                return body;
            }
        }

        private static void ConfigureBody(Rigidbody body)
        {
            body.mass = 1f;
            body.useGravity = true;
            body.linearDamping = 0f;
            body.angularDamping = 0f;
            body.constraints = RigidbodyConstraints.FreezeRotation;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.solverIterations = 12;
            body.solverVelocityIterations = 6;
        }

        private static PhysicsMaterial CreateMaterial(string name, float friction)
        {
            return CreateMaterial(name, friction, friction);
        }

        private static PhysicsMaterial CreateMaterial(
            string name,
            float staticFriction,
            float dynamicFriction)
        {
            return new PhysicsMaterial(name)
            {
                staticFriction = staticFriction,
                dynamicFriction = dynamicFriction,
                bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Multiply,
                bounceCombine = PhysicsMaterialCombine.Multiply,
            };
        }
    }
}
