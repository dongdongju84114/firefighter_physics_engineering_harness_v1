using System.Collections.Generic;
using FireCoop.Core.Hose;
using FireCoop.Core.Surface;
using FireCoop.Editor;
using FireCoop.Hose;
using FireCoop.Physics;
using FireCoop.Surface;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace FireCoop.Tests.EditMode
{
    public sealed class SurfaceEditModeTests
    {
        [Test]
        public void Dose_AppliesAbsorptionCombinedTickCapAndUnitClamp()
        {
            var model = new SurfaceWetnessModel();
            Assert.That(
                model.ConfigureForTests(
                    waterAbsorption: 1f,
                    foamAbsorption: 0.5f,
                    agentAbsorption: 2f,
                    unknownAbsorption: 0f,
                    maxDosePerTick: 0.3f,
                    decayRate: 0f),
                Is.True);

            model.BeginUpdate();
            Assert.That(model.ApplyDose(FluidType.Water, 0.1f).Accepted, Is.True);
            Assert.That(model.ApplyDose(FluidType.Foam, 0.2f).Accepted, Is.True);
            Assert.That(
                model.ApplyDose(FluidType.FireSuppressantAgent, 0.2f).Accepted,
                Is.True);
            Assert.That(model.ApplyDose(FluidType.Unknown, 1f).Accepted, Is.True);

            Assert.That(model.Wetness01, Is.EqualTo(0.3f).Within(0.000001f));
            Assert.That(model.AppliedDoseThisUpdate, Is.EqualTo(0.3f).Within(0.000001f));

            model.BeginUpdate();
            model.ApplyDose(FluidType.FireSuppressantAgent, 1f);
            model.BeginUpdate();
            model.ApplyDose(FluidType.FireSuppressantAgent, 1f);
            model.BeginUpdate();
            model.ApplyDose(FluidType.FireSuppressantAgent, 1f);

            Assert.That(model.Wetness01, Is.EqualTo(1f).Within(0.000001f));
            Assert.That(model.State, Is.EqualTo(SurfaceState.Saturated));
        }

        [Test]
        public void Decay_UsesFixedDeltaAndClampsAtZero()
        {
            var model = new SurfaceWetnessModel();
            Assert.That(
                model.ConfigureForTests(initialWetness: 0.5f, decayRate: 0.25f),
                Is.True);

            var first = model.TickDecay(17U, 0.4f);
            Assert.That(first.Accepted, Is.True);
            Assert.That(first.Tick, Is.EqualTo(17U));
            Assert.That(model.Wetness01, Is.EqualTo(0.4f).Within(0.000001f));

            model.TickDecay(10f);
            Assert.That(model.Wetness01, Is.Zero);
            Assert.That(model.State, Is.EqualTo(SurfaceState.Dry));
        }

        [TestCase(0.14f, 0.01f, SurfaceState.Dry, SurfaceState.Damp)]
        [TestCase(0.54f, 0.01f, SurfaceState.Damp, SurfaceState.Wet)]
        [TestCase(0.89f, 0.01f, SurfaceState.Wet, SurfaceState.Saturated)]
        public void Dose_CrossesEachForwardThreshold(
            float initialWetness,
            float dose,
            SurfaceState initialState,
            SurfaceState expectedState)
        {
            var model = CreateModel(initialWetness, 0f);
            Assert.That(model.State, Is.EqualTo(initialState));

            model.BeginUpdate();
            var result = model.ApplyDose(FluidType.Water, dose);

            Assert.That(result.Accepted, Is.True);
            Assert.That(result.StateChanged, Is.True);
            Assert.That(result.State, Is.EqualTo(expectedState));
        }

        [TestCase(0.90f, 0.09f, SurfaceState.Saturated, SurfaceState.Wet)]
        [TestCase(0.55f, 0.08f, SurfaceState.Wet, SurfaceState.Damp)]
        [TestCase(0.15f, 0.06f, SurfaceState.Damp, SurfaceState.Dry)]
        public void Decay_CrossesEachReverseThreshold(
            float initialWetness,
            float decayAmount,
            SurfaceState initialState,
            SurfaceState expectedState)
        {
            var model = CreateModel(initialWetness, 1f);
            Assert.That(model.State, Is.EqualTo(initialState));

            var result = model.TickDecay(decayAmount);

            Assert.That(result.Accepted, Is.True);
            Assert.That(result.StateChanged, Is.True);
            Assert.That(result.State, Is.EqualTo(expectedState));
        }

        [Test]
        public void Hysteresis_OscillatingAroundForwardBoundaryOneHundredTimes_DoesNotThrash()
        {
            var model = CreateModel(0.56f, 1f);
            var stateChangeCount = 0;

            for (var i = 0; i < 100; i++)
            {
                if (model.TickDecay(0.02f).StateChanged)
                {
                    stateChangeCount++;
                }

                model.BeginUpdate();
                if (model.ApplyDose(FluidType.Water, 0.02f).StateChanged)
                {
                    stateChangeCount++;
                }
            }

            Assert.That(stateChangeCount, Is.Zero);
            Assert.That(model.State, Is.EqualTo(SurfaceState.Wet));
            Assert.That(model.Wetness01, Is.EqualTo(0.56f).Within(0.00001f));
        }

        [Test]
        public void NonFiniteDoseAndDelta_AreRejectedWithoutMutation()
        {
            var model = CreateModel(0.4f, 0.1f);
            var baselineWetness = model.Wetness01;
            var baselineState = model.State;

            Assert.That(model.ApplyDose(FluidType.Water, float.NaN).Accepted, Is.False);
            Assert.That(
                model.ApplyDose(FluidType.Water, float.PositiveInfinity).Accepted,
                Is.False);
            Assert.That(model.TickDecay(float.NaN).Accepted, Is.False);
            Assert.That(model.TickDecay(float.NegativeInfinity).Accepted, Is.False);

            Assert.That(model.Wetness01, Is.EqualTo(baselineWetness));
            Assert.That(model.State, Is.EqualTo(baselineState));
            Assert.That(model.RejectedInputCount, Is.EqualTo(4));
        }

        [Test]
        public void DiscreteMaterialStrategy_UnchangedStateDoesNotReassignOrMutateAssets()
        {
            using var fixture = MaterialFixture.Create();
            fixture.Collider.sharedMaterial = fixture.Dry;
            var strategy = new DiscreteMaterialFrictionStrategy();
            strategy.ConfigureForTests(fixture.MaterialSet);

            Assert.That(strategy.TryInitialize(fixture.Collider), Is.True);
            Assert.That(strategy.TryApplyState(SurfaceState.Dry, 0f), Is.True);
            var assignmentBaseline = strategy.MaterialAssignmentCount;
            for (var i = 0; i < 1000; i++)
            {
                Assert.That(strategy.TryApplyState(SurfaceState.Dry, 0f), Is.True);
            }

            Assert.That(strategy.MaterialAssignmentCount, Is.EqualTo(assignmentBaseline));
            Assert.That(fixture.Collider.sharedMaterial, Is.SameAs(fixture.Dry));
            Assert.That(strategy.HasSharedAssetMutation(), Is.False);
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.False);
        }

        [Test]
        public void DiscreteMaterialStrategy_RestoreOriginalIsIdempotent()
        {
            using var fixture = MaterialFixture.Create();
            var strategy = new DiscreteMaterialFrictionStrategy();
            strategy.ConfigureForTests(fixture.MaterialSet);
            Assert.That(strategy.TryInitialize(fixture.Collider), Is.True);
            Assert.That(strategy.TryApplyState(SurfaceState.Wet, 0.6f), Is.True);
            Assert.That(fixture.Collider.sharedMaterial, Is.SameAs(fixture.Wet));

            strategy.RestoreOriginal();
            var assignmentCount = strategy.MaterialAssignmentCount;
            strategy.RestoreOriginal();

            Assert.That(strategy.MaterialAssignmentCount, Is.EqualTo(assignmentCount));
            Assert.That(fixture.Collider.sharedMaterial, Is.SameAs(fixture.Original));
            Assert.That(strategy.IsInitialized, Is.False);
        }

        [Test]
        public void DiscreteMaterialStrategy_UnexpectedMaterialMustMatchCurrentStateExactly()
        {
            using var fixture = MaterialFixture.Create();
            var strategy = new DiscreteMaterialFrictionStrategy();
            strategy.ConfigureForTests(fixture.MaterialSet);
            Assert.That(strategy.TryInitialize(fixture.Collider), Is.True);
            Assert.That(strategy.TryApplyState(SurfaceState.Wet, 0.6f), Is.True);
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.False);

            fixture.Collider.sharedMaterial = fixture.Dry;
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.True);
            fixture.Collider.sharedMaterial = fixture.Agent;
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.True);
            fixture.Collider.sharedMaterial = fixture.Original;
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.True);
            fixture.Collider.sharedMaterial = fixture.Wet;
            Assert.That(strategy.HasUnexpectedRuntimeMaterial(), Is.False);
        }

        [Test]
        public void ContactModificationExtension_IsExplicitlyUnsupportedAndRequiresFallback()
        {
            var strategy = new ContactModifyFrictionStrategy();

            Assert.That(strategy.IsSupported, Is.False);
            Assert.That(strategy.IsInitialized, Is.False);
            Assert.That(strategy.FallbackRequired, Is.True);
            Assert.That(strategy.MaterialAssignmentCount, Is.Zero);
        }

        [Test]
        public void Validator_ReportsMaximumCombineBouncinessAndLargeCollider()
        {
            using var fixture = MaterialFixture.Create();
            fixture.Wet.frictionCombine = PhysicsMaterialCombine.Maximum;
            fixture.Damp.bounciness = 0.1f;
            var profile = ScriptableObject.CreateInstance<SurfaceProfile>();
            try
            {
                profile.ConfigureForTests(
                    fixture.MaterialSet,
                    tileWarningThreshold: 2f);
                fixture.Collider.size = new Vector3(3f, 0.2f, 1f);
                UnityEngine.Physics.SyncTransforms();

                var profileReport = SurfaceFrictionValidator.ValidateProfile(profile);
                var colliderReport = SurfaceFrictionValidator.ValidateCollider(
                    fixture.Collider,
                    profile);

                Assert.That(
                    profileReport.ContainsCode(
                        SurfaceFrictionValidator.MaximumFrictionCombineCode),
                    Is.True);
                Assert.That(
                    profileReport.ContainsCode(
                        SurfaceFrictionValidator.BouncinessNonzeroCode),
                    Is.True);
                Assert.That(
                    colliderReport.ContainsCode(SurfaceFrictionValidator.LargeColliderCode),
                    Is.True);
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void Scheduler_AppliesAccumulatedDoseOnlyOnConfiguredDivisor()
        {
            using var fixture = SurfaceWorldFixture.Create(tickDivisor: 3, decayRate: 0f);
            var surface = fixture.CreateSurface(31UL);
            var contact = CreateContact(
                fixture.Coordinator.SimulationTick,
                surface.StableId,
                0.3f);
            surface.ReceiveFluid(in contact);

            fixture.Coordinator.RunSingleTick(1f / 60f);
            fixture.Coordinator.RunSingleTick(1f / 60f);
            Assert.That(surface.Wetness01, Is.Zero);
            Assert.That(surface.DoseAccumulator, Is.EqualTo(0.25f).Within(0.000001f));

            fixture.Coordinator.RunSingleTick(1f / 60f);
            Assert.That(surface.Wetness01, Is.EqualTo(0.25f).Within(0.000001f));
            Assert.That(surface.State, Is.EqualTo(SurfaceState.Damp));
            Assert.That(surface.DoseAccumulator, Is.Zero);
        }

        [Test]
        public void Scheduler_SortsStableIdsAndRejectsDuplicate()
        {
            using var fixture = SurfaceWorldFixture.Create();
            var high = fixture.CreateSurface(30UL);
            var low = fixture.CreateSurface(10UL);
            var middle = fixture.CreateSurface(20UL);
            var duplicate = fixture.CreateSurface(10UL, false);

            Assert.That(fixture.Scheduler.SurfaceCount, Is.EqualTo(3));
            Assert.That(fixture.Scheduler.GetSurfaceAt(0), Is.SameAs(low));
            Assert.That(fixture.Scheduler.GetSurfaceAt(1), Is.SameAs(middle));
            Assert.That(fixture.Scheduler.GetSurfaceAt(2), Is.SameAs(high));
            Assert.That(duplicate.IsSchedulerRegistered, Is.False);
            Assert.That(fixture.Scheduler.DuplicateStableIdRejectCount, Is.EqualTo(1));
            Assert.That(
                duplicate.TargetCollider.sharedMaterial,
                Is.SameAs(fixture.OriginalMaterial));

            Assert.That(fixture.Coordinator.SetSimulationAuthority(false), Is.True);
            var duplicateReplicatedState = new SurfaceWetnessState(
                fixture.Coordinator.SimulationTick,
                duplicate.StableId,
                0.8f,
                SurfaceState.Wet,
                true,
                false);
            Assert.That(
                duplicate.TryApplyReplicatedState(in duplicateReplicatedState),
                Is.False);
            Assert.That(duplicate.Wetness01, Is.Zero);
            Assert.That(
                duplicate.TargetCollider.sharedMaterial,
                Is.SameAs(fixture.OriginalMaterial));

            var report = SurfaceFrictionValidator.ValidateSurfaces(
                new[] { high, low, middle, duplicate });
            Assert.That(
                report.ContainsCode(SurfaceFrictionValidator.DuplicateStableIdCode),
                Is.True);
        }

        [Test]
        public void Surface_RejectsStableIdOrColliderReconfigureAfterInitialization()
        {
            using var fixture = SurfaceWorldFixture.Create();
            var surface = fixture.CreateSurface(41UL);
            var originalCollider = surface.TargetCollider;
            var replacementObject = new GameObject("ReplacementSurfaceCollider");
            replacementObject.transform.SetParent(fixture.Root.transform, false);
            var replacementCollider = replacementObject.AddComponent<BoxCollider>();

            Assert.That(
                surface.ConfigureForTests(
                    42UL,
                    originalCollider,
                    fixture.Profile,
                    fixture.Scheduler),
                Is.False);
            Assert.That(
                surface.ConfigureForTests(
                    surface.StableId,
                    replacementCollider,
                    fixture.Profile,
                    fixture.Scheduler),
                Is.False);
            Assert.That(surface.StableId, Is.EqualTo(41UL));
            Assert.That(surface.TargetCollider, Is.SameAs(originalCollider));
            Assert.That(surface.IsSchedulerRegistered, Is.True);
        }

        [Test]
        public void Scheduler_SurfaceUnregisteredDuringEarlierTelemetry_IsDeferredAndSkippedSafely()
        {
            using var fixture = SurfaceWorldFixture.Create(tickDivisor: 1, decayRate: 0f);
            var first = fixture.CreateSurface(10UL);
            var second = fixture.CreateSurface(20UL);
            var contact = CreateContact(
                fixture.Coordinator.SimulationTick,
                second.StableId,
                0.3f);
            second.ReceiveFluid(in contact);
            first.TelemetryProduced += _ =>
            {
                fixture.Scheduler.UnregisterSurface(second);
                second.enabled = false;
            };

            fixture.Coordinator.RunSingleTick(1f / 60f);

            Assert.That(second.Wetness01, Is.Zero);
            Assert.That(second.IsSchedulerRegistered, Is.False);
            Assert.That(fixture.Scheduler.SurfaceCount, Is.EqualTo(1));
            Assert.That(
                second.TargetCollider.sharedMaterial,
                Is.SameAs(fixture.OriginalMaterial));
        }

        [Test]
        public void Scheduler_ReconfigureDuringTick_IsRejectedWithoutIdOrOrderMutation()
        {
            using var fixture = SurfaceWorldFixture.Create();
            var first = fixture.CreateSurface(10UL);
            var second = fixture.CreateSurface(20UL);
            var reconfigureAccepted = true;
            first.TelemetryProduced += _ =>
            {
                reconfigureAccepted = first.ConfigureForTests(
                    20UL,
                    first.TargetCollider,
                    fixture.Profile,
                    fixture.Scheduler);
            };

            fixture.Coordinator.RunSingleTick(1f / 60f);

            Assert.That(reconfigureAccepted, Is.False);
            Assert.That(first.StableId, Is.EqualTo(10UL));
            Assert.That(fixture.Scheduler.SurfaceCount, Is.EqualTo(2));
            Assert.That(fixture.Scheduler.GetSurfaceAt(0), Is.SameAs(first));
            Assert.That(fixture.Scheduler.GetSurfaceAt(1), Is.SameAs(second));
        }

        [Test]
        public void LowAbsorption_MultipleEmittersAcrossDivisor_DoesNotLoseDose()
        {
            using var fixture = SurfaceWorldFixture.Create(
                tickDivisor: 60,
                decayRate: 0f,
                waterAbsorption: 0.001f);
            var surface = fixture.CreateSurface(41UL);
            for (var tick = 0; tick < 60; tick++)
            {
                for (var emitter = 0; emitter < 4; emitter++)
                {
                    var contact = CreateContact(
                        fixture.Coordinator.SimulationTick,
                        surface.StableId,
                        1f);
                    surface.ReceiveFluid(in contact);
                }

                fixture.Coordinator.RunSingleTick(1f / 60f);
            }

            Assert.That(surface.Wetness01, Is.EqualTo(0.24f).Within(0.00001f));
            Assert.That(surface.DoseAccumulator, Is.Zero);
        }

        [Test]
        public void TileAuthoring_CreatesUniqueOneMeterTilesAndPreventsDuplicateCreation()
        {
            using var fixture = SurfaceWorldFixture.Create();
            var sourceObject = new GameObject("WetTileSource");
            sourceObject.transform.SetParent(fixture.Root.transform, false);
            var source = sourceObject.AddComponent<BoxCollider>();
            source.size = new Vector3(4f, 0.2f, 2f);
            source.sharedMaterial = fixture.OriginalMaterial;
            source.includeLayers = 1 << 2;
            source.excludeLayers = 1 << 3;
            source.layerOverridePriority = 4;
            source.providesContacts = true;
            source.hasModifiableContacts = true;

            Assert.That(
                WetSurfaceTileAuthoring.TryCreateTiles(
                    source,
                    fixture.Profile,
                    fixture.Scheduler,
                    fixture.Registry,
                    null,
                    1f,
                    90001UL,
                    out var tileRoot,
                    out var errorCode),
                Is.True,
                errorCode);
            var tiles = tileRoot.GetComponentsInChildren<WettableSurface>(true);
            var bindings = tileRoot.GetComponentsInChildren<FluidReceiverBinding>(true);
            var stableIds = new HashSet<ulong>();
            Assert.That(tiles.Length, Is.EqualTo(8));
            Assert.That(bindings.Length, Is.EqualTo(tiles.Length));
            for (var i = 0; i < tiles.Length; i++)
            {
                Assert.That(stableIds.Add(tiles[i].StableId), Is.True);
                var box = tiles[i].TargetCollider as BoxCollider;
                Assert.That(box, Is.Not.Null);
                Assert.That(box.size.x, Is.EqualTo(1f).Within(0.000001f));
                Assert.That(box.size.z, Is.EqualTo(1f).Within(0.000001f));
                Assert.That(box.includeLayers, Is.EqualTo(source.includeLayers));
                Assert.That(box.excludeLayers, Is.EqualTo(source.excludeLayers));
                Assert.That(
                    box.layerOverridePriority,
                    Is.EqualTo(source.layerOverridePriority));
                Assert.That(box.providesContacts, Is.EqualTo(source.providesContacts));
                Assert.That(box.hasModifiableContacts, Is.False);
                var binding = tiles[i].GetComponent<FluidReceiverBinding>();
                Assert.That(binding, Is.Not.Null);
                Assert.That(binding.ReceiverSource, Is.SameAs(tiles[i]));
                Assert.That(binding.Colliders, Has.Length.EqualTo(1));
                Assert.That(binding.Colliders[0], Is.SameAs(box));
                Assert.That(binding.IsRegistered, Is.True);
            }

            Assert.That(source.enabled, Is.False);
            Assert.That(WetSurfaceTileAuthoring.HasExistingTiles(source), Is.True);
            source.enabled = true;
            Assert.That(
                WetSurfaceTileAuthoring.TryCreateTiles(
                    source,
                    fixture.Profile,
                    fixture.Scheduler,
                    null,
                    1f,
                    91001UL,
                    out _,
                    out errorCode),
                Is.False);
            Assert.That(errorCode, Is.EqualTo(WetSurfaceTileAuthoring.ExistingTilesCode));
        }

        [Test]
        public void GeneratedSurfaceAssetsAndPrefab_ArePersistentCompleteAndValid()
        {
            const string materialSetPath =
                "Assets/FireCoop/Settings/DefaultSurfaceMaterialSet.asset";
            const string profilePath =
                "Assets/FireCoop/Settings/DefaultSurfaceProfile.asset";
            const string prefabPath =
                "Assets/FireCoop/Prefabs/WetSurfaceHarness.prefab";
            var expectedMaterialPaths = new[]
            {
                "Assets/FireCoop/Surface/Materials/SurfaceDry.physicMaterial",
                "Assets/FireCoop/Surface/Materials/SurfaceDamp.physicMaterial",
                "Assets/FireCoop/Surface/Materials/SurfaceWet.physicMaterial",
                "Assets/FireCoop/Surface/Materials/SurfaceSaturated.physicMaterial",
                "Assets/FireCoop/Surface/Materials/SurfaceAgent.physicMaterial",
            };
            var materialSet = AssetDatabase.LoadAssetAtPath<SurfaceMaterialSet>(
                materialSetPath);
            var profile = AssetDatabase.LoadAssetAtPath<SurfaceProfile>(profilePath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            Assert.That(materialSet, Is.Not.Null, materialSetPath);
            Assert.That(profile, Is.Not.Null, profilePath);
            Assert.That(prefab, Is.Not.Null, prefabPath);
            Assert.That(EditorUtility.IsPersistent(materialSet), Is.True);
            Assert.That(EditorUtility.IsPersistent(profile), Is.True);
            Assert.That(profile.MaterialSet, Is.SameAs(materialSet));
            Assert.That(profile.ContactModificationEnabled, Is.False);
            Assert.That(
                SurfaceFrictionValidator.ValidateProfile(profile).HasErrors,
                Is.False);

            var expectedMaterials = new PhysicsMaterial[expectedMaterialPaths.Length];
            var expectedStaticFriction = new[] { 0.65f, 0.25f, 0.06f, 0.04f, 0.10f };
            var expectedDynamicFriction = new[] { 0.50f, 0.18f, 0.04f, 0.025f, 0.06f };
            for (var i = 0; i < expectedMaterialPaths.Length; i++)
            {
                expectedMaterials[i] = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(
                    expectedMaterialPaths[i]);
                Assert.That(
                    expectedMaterials[i],
                    Is.Not.Null,
                    expectedMaterialPaths[i]);
                Assert.That(EditorUtility.IsPersistent(expectedMaterials[i]), Is.True);
                Assert.That(
                    expectedMaterials[i].staticFriction,
                    Is.EqualTo(expectedStaticFriction[i]).Within(0.000001f));
                Assert.That(
                    expectedMaterials[i].dynamicFriction,
                    Is.EqualTo(expectedDynamicFriction[i]).Within(0.000001f));
                Assert.That(expectedMaterials[i].bounciness, Is.Zero);
                Assert.That(
                    expectedMaterials[i].frictionCombine,
                    Is.EqualTo(PhysicsMaterialCombine.Multiply));
            }

            Assert.That(materialSet.DryMaterial, Is.SameAs(expectedMaterials[0]));
            Assert.That(materialSet.DampMaterial, Is.SameAs(expectedMaterials[1]));
            Assert.That(materialSet.WetMaterial, Is.SameAs(expectedMaterials[2]));
            Assert.That(materialSet.SaturatedMaterial, Is.SameAs(expectedMaterials[3]));
            Assert.That(materialSet.AgentMaterial, Is.SameAs(expectedMaterials[4]));

            var components = prefab.GetComponentsInChildren<Component>(true);
            for (var i = 0; i < components.Length; i++)
            {
                Assert.That(components[i], Is.Not.Null, $"Missing script index={i}");
            }

            Assert.That(
                prefab.GetComponentInChildren<SurfaceUpdateScheduler>(true),
                Is.Not.Null);
            Assert.That(
                prefab.GetComponentInChildren<FluidReceiverRegistry>(true),
                Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<HoseNozzle>(true), Is.Not.Null);
            Assert.That(
                prefab.GetComponentInChildren<SurfaceSafetyMonitor>(true),
                Is.Not.Null);
            var surfaces = prefab.GetComponentsInChildren<WettableSurface>(true);
            var receiverBindings =
                prefab.GetComponentsInChildren<FluidReceiverBinding>(true);
            Assert.That(surfaces.Length, Is.EqualTo(8));
            Assert.That(receiverBindings.Length, Is.EqualTo(surfaces.Length));
            Assert.That(
                SurfaceFrictionValidator.ValidateSurfaces(surfaces).HasErrors,
                Is.False);
            var stableIds = new HashSet<ulong>();
            for (var i = 0; i < surfaces.Length; i++)
            {
                Assert.That(stableIds.Add(surfaces[i].StableId), Is.True);
                Assert.That(surfaces[i].Profile, Is.SameAs(profile));
                Assert.That(surfaces[i].TargetCollider, Is.Not.Null);
                var binding = surfaces[i].GetComponent<FluidReceiverBinding>();
                Assert.That(binding, Is.Not.Null);
                Assert.That(binding.ReceiverSource, Is.SameAs(surfaces[i]));
                Assert.That(binding.Colliders, Has.Length.EqualTo(1));
                Assert.That(binding.Colliders[0], Is.SameAs(surfaces[i].TargetCollider));
            }
        }

        private static FluidContact CreateContact(uint tick, ulong receiverId, float dose)
        {
            return new FluidContact(
                tick,
                9001UL,
                receiverId,
                1,
                FluidType.Water,
                dose,
                Vector3.zero,
                Vector3.up,
                1f,
                0f);
        }

        private static SurfaceWetnessModel CreateModel(float initialWetness, float decayRate)
        {
            var model = new SurfaceWetnessModel();
            Assert.That(
                model.ConfigureForTests(
                    initialWetness: initialWetness,
                    maxDosePerTick: 1f,
                    decayRate: decayRate),
                Is.True);
            return model;
        }

        private sealed class MaterialFixture : System.IDisposable
        {
            private MaterialFixture()
            {
            }

            public GameObject Root { get; private set; }
            public BoxCollider Collider { get; private set; }
            public SurfaceMaterialSet MaterialSet { get; private set; }
            public PhysicsMaterial Original { get; private set; }
            public PhysicsMaterial Dry { get; private set; }
            public PhysicsMaterial Damp { get; private set; }
            public PhysicsMaterial Wet { get; private set; }
            public PhysicsMaterial Saturated { get; private set; }
            public PhysicsMaterial Agent { get; private set; }

            public static MaterialFixture Create()
            {
                var fixture = new MaterialFixture
                {
                    Root = new GameObject("SurfaceEditModeMaterialFixture"),
                    Original = CreateMaterial("Original", 0.7f),
                    Dry = CreateMaterial("Dry", 0.6f),
                    Damp = CreateMaterial("Damp", 0.18f),
                    Wet = CreateMaterial("Wet", 0.04f),
                    Saturated = CreateMaterial("Saturated", 0.03f),
                    Agent = CreateMaterial("Agent", 0.06f),
                    MaterialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>(),
                };
                fixture.Collider = fixture.Root.AddComponent<BoxCollider>();
                fixture.Collider.sharedMaterial = fixture.Original;
                fixture.MaterialSet.ConfigureForTests(
                    fixture.Dry,
                    fixture.Damp,
                    fixture.Wet,
                    fixture.Saturated,
                    fixture.Agent);
                return fixture;
            }

            public void Dispose()
            {
                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(MaterialSet);
                Object.DestroyImmediate(Original);
                Object.DestroyImmediate(Dry);
                Object.DestroyImmediate(Damp);
                Object.DestroyImmediate(Wet);
                Object.DestroyImmediate(Saturated);
                Object.DestroyImmediate(Agent);
            }

            private static PhysicsMaterial CreateMaterial(string name, float friction)
            {
                return new PhysicsMaterial(name)
                {
                    staticFriction = friction,
                    dynamicFriction = friction,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Multiply,
                    bounceCombine = PhysicsMaterialCombine.Multiply,
                };
            }
        }

        private sealed class SurfaceWorldFixture : System.IDisposable
        {
            private SurfaceWorldFixture()
            {
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public SurfaceUpdateScheduler Scheduler { get; private set; }
            public FluidReceiverRegistry Registry { get; private set; }
            public SurfaceProfile Profile { get; private set; }
            public SurfaceMaterialSet MaterialSet { get; private set; }
            public PhysicsMaterial OriginalMaterial { get; private set; }
            public PhysicsMaterial DryMaterial { get; private set; }
            public PhysicsMaterial DampMaterial { get; private set; }
            public PhysicsMaterial WetMaterial { get; private set; }
            public PhysicsMaterial SaturatedMaterial { get; private set; }

            public static SurfaceWorldFixture Create(
                int tickDivisor = 1,
                float decayRate = 0f,
                float waterAbsorption = 1f)
            {
                var fixture = new SurfaceWorldFixture
                {
                    Root = new GameObject("SurfaceEditModeWorld"),
                    OriginalMaterial = CreateMaterial("SurfaceOriginal", 0.7f),
                    DryMaterial = CreateMaterial("SurfaceDry", 0.6f),
                    DampMaterial = CreateMaterial("SurfaceDamp", 0.18f),
                    WetMaterial = CreateMaterial("SurfaceWet", 0.04f),
                    SaturatedMaterial = CreateMaterial("SurfaceSaturated", 0.03f),
                    MaterialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>(),
                    Profile = ScriptableObject.CreateInstance<SurfaceProfile>(),
                };
                fixture.Root.SetActive(false);
                fixture.MaterialSet.ConfigureForTests(
                    fixture.DryMaterial,
                    fixture.DampMaterial,
                    fixture.WetMaterial,
                    fixture.SaturatedMaterial);
                fixture.Profile.ConfigureForTests(
                    fixture.MaterialSet,
                    waterAbsorption: waterAbsorption,
                    maxDosePerTick: 0.25f,
                    evaporationRate: decayRate,
                    drainRate: 0f,
                    tickDivisor: tickDivisor);
                fixture.Coordinator = fixture.Root.AddComponent<PhysicsTickCoordinator>();
                fixture.Registry = fixture.Root.AddComponent<FluidReceiverRegistry>();
                fixture.Scheduler = fixture.Root.AddComponent<SurfaceUpdateScheduler>();
                fixture.Root.SetActive(true);
                fixture.Scheduler.ConfigureForTests(fixture.Coordinator, null, 7700);
                return fixture;
            }

            public WettableSurface CreateSurface(
                ulong stableId,
                bool expectRegistration = true)
            {
                var surfaceObject = new GameObject($"Surface_{stableId}");
                surfaceObject.SetActive(false);
                surfaceObject.transform.SetParent(Root.transform, false);
                var collider = surfaceObject.AddComponent<BoxCollider>();
                collider.sharedMaterial = OriginalMaterial;
                var surface = surfaceObject.AddComponent<WettableSurface>();
                surfaceObject.SetActive(true);
                surface.ConfigureForTests(
                    stableId,
                    collider,
                    Profile,
                    Scheduler);
                Assert.That(surface.IsInitialized, Is.True);
                Assert.That(
                    surface.IsSchedulerRegistered,
                    Is.EqualTo(expectRegistration));
                return surface;
            }

            public void Dispose()
            {
                if (Coordinator != null && !Coordinator.HasSimulationAuthority)
                {
                    Coordinator.SetSimulationAuthority(true);
                }

                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(Profile);
                Object.DestroyImmediate(MaterialSet);
                Object.DestroyImmediate(OriginalMaterial);
                Object.DestroyImmediate(DryMaterial);
                Object.DestroyImmediate(DampMaterial);
                Object.DestroyImmediate(WetMaterial);
                Object.DestroyImmediate(SaturatedMaterial);
                Root = null;
            }

            private static PhysicsMaterial CreateMaterial(string name, float friction)
            {
                return new PhysicsMaterial(name)
                {
                    staticFriction = friction,
                    dynamicFriction = friction,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Multiply,
                    bounceCombine = PhysicsMaterialCombine.Multiply,
                };
            }
        }
    }
}
