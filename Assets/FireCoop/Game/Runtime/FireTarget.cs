using System;
using FireCoop.Core.Hose;
using UnityEngine;

namespace FireCoop.Game
{
    [DisallowMultipleComponent]
    public sealed class FireTarget : MonoBehaviour, IFluidReceiver
    {
        private const float SuppressionPerNormalizedDose = 1f;
        private const float SuppressionLabelVisibleSeconds = 0.32f;
        private const float SuppressionBurstIntervalSeconds = 0.08f;
        private static readonly Color FireLightColor = new Color(1f, 0.20f, 0.015f);
        private static readonly Color WaterHitColor = new Color(0.20f, 0.88f, 1f);

        private ParticleSystem flameParticles;
        private ParticleSystem smokeParticles;
        private ParticleSystem emberParticles;
        private ParticleSystem suppressionMistParticles;
        private Transform effectRoot;
        private Light fireLight;
        private TextMesh suppressionLabel;
        private Collider receiverCollider;
        private Transform emitterOutlet;
        private float heat01 = 1f;
        private float suppressionPulse01;
        private float lastSuppressionTime = float.NegativeInfinity;
        private float nextSuppressionBurstTime;
        private bool initialized;

        public event Action<FireTarget, float> SuppressionApplied;
        public event Action<FireTarget> Extinguished;

        public ulong StableId { get; private set; }
        public string DisplayName { get; private set; } = "Fire";
        public float Heat01 => heat01;
        public float Suppression01 => 1f - heat01;
        public bool IsExtinguished => heat01 <= 0.0001f;
        public int ContactCount { get; private set; }
        public float AccumulatedDose { get; private set; }
        public FluidContact LastContact { get; private set; }
        public int OccludedContactRejectCount { get; private set; }
        public int SuppressionAppliedCount { get; private set; }
        public int SuppressionBurstCount { get; private set; }
        public float LastSuppressionDelta01 { get; private set; }
        public float LastSuppressionTime => lastSuppressionTime;
        public float SuppressionPulse01 => suppressionPulse01;
        public string WorldFeedbackText =>
            suppressionLabel != null && suppressionLabel.gameObject.activeSelf
                ? suppressionLabel.text
                : string.Empty;

        public void Configure(
            ulong stableId,
            string displayName,
            FireCoopGamePalette palette,
            Collider targetCollider,
            Transform waterEmitterOutlet,
            float initialHeat01 = 1f)
        {
            StableId = stableId != 0UL ? stableId : 8101UL;
            DisplayName = string.IsNullOrWhiteSpace(displayName)
                ? "Fire"
                : displayName;
            heat01 = Mathf.Clamp01(initialHeat01);
            ContactCount = 0;
            AccumulatedDose = 0f;
            LastContact = default;
            OccludedContactRejectCount = 0;
            SuppressionAppliedCount = 0;
            SuppressionBurstCount = 0;
            LastSuppressionDelta01 = 0f;
            lastSuppressionTime = float.NegativeInfinity;
            nextSuppressionBurstTime = 0f;
            suppressionPulse01 = 0f;
            receiverCollider = targetCollider;
            emitterOutlet = waterEmitterOutlet;
            gameObject.name = $"Fire Target - {DisplayName}";
            if (!initialized)
            {
                initialized = true;
                BuildVisuals(palette);
            }

            ApplyHeatPresentation();
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            if (IsExtinguished ||
                contact.ReceiverId != StableId ||
                contact.NormalizedDose <= 0f ||
                float.IsNaN(contact.NormalizedDose) ||
                float.IsInfinity(contact.NormalizedDose) ||
                (contact.FluidType != FluidType.Water &&
                 contact.FluidType != FluidType.Foam &&
                 contact.FluidType != FluidType.FireSuppressantAgent))
            {
                return;
            }

            if (!FluidLineOfSight.HasClearPath(
                    emitterOutlet,
                    receiverCollider,
                    contact.WorldPoint))
            {
                OccludedContactRejectCount++;
                return;
            }

            LastContact = contact;
            ContactCount++;
            var dose = Mathf.Clamp01(contact.NormalizedDose);
            AccumulatedDose = Mathf.Clamp(AccumulatedDose + dose, 0f, 10f);
            ApplySuppression(
                dose * SuppressionPerNormalizedDose,
                contact.WorldPoint);
        }

        public void ResetTarget(float restoredHeat01 = 1f)
        {
            heat01 = Mathf.Clamp01(restoredHeat01);
            ContactCount = 0;
            AccumulatedDose = 0f;
            LastContact = default;
            OccludedContactRejectCount = 0;
            SuppressionAppliedCount = 0;
            SuppressionBurstCount = 0;
            LastSuppressionDelta01 = 0f;
            lastSuppressionTime = float.NegativeInfinity;
            nextSuppressionBurstTime = 0f;
            suppressionPulse01 = 0f;
            if (flameParticles != null)
            {
                flameParticles.Clear(true);
                flameParticles.Play(true);
            }

            if (smokeParticles != null)
            {
                smokeParticles.Clear(true);
                smokeParticles.Play(true);
            }

            if (emberParticles != null)
            {
                emberParticles.Clear(true);
                emberParticles.Play(true);
            }

            if (suppressionMistParticles != null)
            {
                suppressionMistParticles.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (suppressionLabel != null)
            {
                suppressionLabel.text = string.Empty;
                suppressionLabel.gameObject.SetActive(false);
            }

            ApplyHeatPresentation();
        }

        private void Update()
        {
            if (!initialized)
            {
                return;
            }

            var time = Time.time;
            suppressionPulse01 = Mathf.MoveTowards(
                suppressionPulse01,
                0f,
                Time.deltaTime * 4.5f);
            UpdateSuppressionLabel(time);
            if (IsExtinguished)
            {
                return;
            }

            if (effectRoot != null)
            {
                effectRoot.localRotation = Quaternion.Euler(
                    0f,
                    Mathf.Sin(time * 1.7f + StableId % 13UL) * 7f,
                    0f);
            }

            if (fireLight != null)
            {
                fireLight.color = Color.Lerp(
                    FireLightColor,
                    WaterHitColor,
                    suppressionPulse01);
                fireLight.intensity = heat01 *
                                      (2.7f + Mathf.PerlinNoise(time * 7f, StableId % 17UL) * 1.8f);
            }
        }

        private void ApplySuppression(float amount, Vector3 worldPoint)
        {
            if (amount <= 0f || IsExtinguished)
            {
                return;
            }

            var wasActive = !IsExtinguished;
            var previousHeat = heat01;
            heat01 = Mathf.Clamp01(heat01 - amount);
            var appliedDelta = previousHeat - heat01;
            if (appliedDelta <= 0f)
            {
                return;
            }

            LastSuppressionDelta01 = appliedDelta;
            lastSuppressionTime = Time.time;
            SuppressionAppliedCount++;
            suppressionPulse01 = 1f;
            ApplyHeatPresentation();
            EmitSuppressionFeedback(worldPoint, IsExtinguished);
            RefreshSuppressionLabel();
            SuppressionApplied?.Invoke(this, appliedDelta);
            if (wasActive && IsExtinguished)
            {
                flameParticles?.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
                emberParticles?.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmittingAndClear);
                smokeParticles?.Stop(
                    true,
                    ParticleSystemStopBehavior.StopEmitting);
                Extinguished?.Invoke(this);
            }
        }

        private void BuildVisuals(FireCoopGamePalette palette)
        {
            effectRoot = new GameObject("Fire Effects").transform;
            effectRoot.SetParent(transform, false);

            var scorch = ProceduralSceneUtility.CreatePrimitive(
                transform,
                "Scorched Ground",
                PrimitiveType.Cylinder,
                new Vector3(0f, 0.02f, 0f),
                new Vector3(0.72f, 0.025f, 0.72f),
                palette.Black);
            var renderer = scorch.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            CreateHazardCorner(new Vector3(-0.78f, 0.04f, -0.78f), palette);
            CreateHazardCorner(new Vector3(0.78f, 0.04f, -0.78f), palette);
            CreateHazardCorner(new Vector3(-0.78f, 0.04f, 0.78f), palette);
            CreateHazardCorner(new Vector3(0.78f, 0.04f, 0.78f), palette);

            flameParticles = CreateFlameParticles(palette);
            smokeParticles = CreateSmokeParticles(palette);
            emberParticles = CreateEmberParticles(palette);
            suppressionMistParticles = CreateSuppressionMistParticles(palette);
            suppressionLabel = CreateSuppressionLabel();

            var lightObject = new GameObject("Fire Light");
            lightObject.transform.SetParent(effectRoot, false);
            lightObject.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            fireLight = lightObject.AddComponent<Light>();
            fireLight.type = LightType.Point;
            fireLight.color = FireLightColor;
            fireLight.range = 6f;
            fireLight.intensity = 4f;
            fireLight.shadows = LightShadows.None;
        }

        private void CreateHazardCorner(Vector3 position, FireCoopGamePalette palette)
        {
            ProceduralSceneUtility.CreatePrimitive(
                transform,
                "Hazard Marker",
                PrimitiveType.Cube,
                position,
                new Vector3(0.24f, 0.05f, 0.24f),
                palette.SafetyYellow,
                Quaternion.Euler(0f, 45f, 0f));
        }

        private ParticleSystem CreateFlameParticles(FireCoopGamePalette palette)
        {
            var system = CreateParticleSystem("Flames", palette.FlameParticle);
            var main = system.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.88f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 1.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.34f, 0.88f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.72f, 0.08f, 0.92f),
                new Color(1f, 0.06f, 0.005f, 0.82f));
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = -0.08f;

            var emission = system.emission;
            emission.rateOverTime = 44f;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 16f;
            shape.radius = 0.44f;
            shape.position = new Vector3(0f, 0.04f, 0f);

            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.42f), 0f),
                    new GradientColorKey(new Color(1f, 0.20f, 0.01f), 0.42f),
                    new GradientColorKey(new Color(0.28f, 0.015f, 0.005f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0.92f, 0f),
                    new GradientAlphaKey(0.78f, 0.62f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = gradient;
            system.Play(true);
            return system;
        }

        private ParticleSystem CreateSmokeParticles(FireCoopGamePalette palette)
        {
            var system = CreateParticleSystem("Smoke", palette.SmokeParticle);
            var main = system.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.9f, 3.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.38f, 0.82f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.05f, 0.055f, 0.065f, 0.56f),
                new Color(0.22f, 0.24f, 0.27f, 0.36f));
            main.maxParticles = 100;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = -0.03f;

            var emission = system.emission;
            emission.rateOverTime = 11f;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.36f;
            shape.position = new Vector3(0f, 0.72f, 0f);

            var sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(
                1f,
                AnimationCurve.EaseInOut(0f, 0.45f, 1f, 1.45f));
            system.Play(true);
            return system;
        }

        private ParticleSystem CreateEmberParticles(FireCoopGamePalette palette)
        {
            var system = CreateParticleSystem("Embers", palette.EmberParticle);
            var main = system.main;
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1f, 0.92f, 0.28f, 1f),
                new Color(1f, 0.18f, 0.01f, 0.85f));
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var emission = system.emission;
            emission.rateOverTime = 17f;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.45f;
            system.Play(true);
            return system;
        }

        private ParticleSystem CreateSuppressionMistParticles(FireCoopGamePalette palette)
        {
            var system = CreateParticleSystem("Suppression Mist", palette.Water);
            var main = system.main;
            main.loop = false;
            main.duration = 0.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.34f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.72f, 0.95f, 1f, 0.92f),
                new Color(0.18f, 0.72f, 1f, 0.54f));
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.04f;

            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.16f;
            return system;
        }

        private TextMesh CreateSuppressionLabel()
        {
            var labelObject = new GameObject("Suppression Status");
            labelObject.transform.SetParent(transform, false);
            labelObject.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            var label = labelObject.AddComponent<TextMesh>();
            label.anchor = TextAnchor.LowerCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 64;
            label.characterSize = 0.026f;
            label.fontStyle = FontStyle.Bold;
            label.color = WaterHitColor;
            label.text = string.Empty;
            labelObject.SetActive(false);
            return label;
        }

        private ParticleSystem CreateParticleSystem(string name, Material material)
        {
            var particleObject = new GameObject(name);
            particleObject.transform.SetParent(effectRoot, false);
            var system = particleObject.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var renderer = particleObject.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            return system;
        }

        private void ApplyHeatPresentation()
        {
            if (!initialized)
            {
                return;
            }

            SetEmission(flameParticles, 44f * heat01);
            SetEmission(smokeParticles, IsExtinguished ? 0f : 6f + 8f * heat01);
            SetEmission(emberParticles, 17f * heat01);
            if (fireLight != null)
            {
                fireLight.enabled = !IsExtinguished;
                fireLight.range = Mathf.Lerp(1.5f, 6f, heat01);
                fireLight.color = Color.Lerp(
                    FireLightColor,
                    WaterHitColor,
                    suppressionPulse01);
            }
        }

        private void EmitSuppressionFeedback(Vector3 worldPoint, bool extinguished)
        {
            if (suppressionMistParticles == null ||
                (!extinguished && Time.time < nextSuppressionBurstTime))
            {
                return;
            }

            suppressionMistParticles.transform.position = worldPoint;
            suppressionMistParticles.Emit(extinguished ? 30 : 5);
            SuppressionBurstCount++;
            nextSuppressionBurstTime = Time.time + SuppressionBurstIntervalSeconds;
        }

        private void UpdateSuppressionLabel(float time)
        {
            if (suppressionLabel == null)
            {
                return;
            }

            var shouldShow = IsExtinguished ||
                             time - lastSuppressionTime <= SuppressionLabelVisibleSeconds;
            suppressionLabel.gameObject.SetActive(shouldShow);
            if (!shouldShow)
            {
                return;
            }

            RefreshSuppressionLabel();
            if (Camera.main != null)
            {
                var direction = suppressionLabel.transform.position -
                                Camera.main.transform.position;
                if (direction.sqrMagnitude > 0.001f)
                {
                    suppressionLabel.transform.rotation = Quaternion.LookRotation(
                        direction.normalized,
                        Vector3.up);
                }
            }
        }

        private void RefreshSuppressionLabel()
        {
            if (suppressionLabel == null)
            {
                return;
            }

            suppressionLabel.color = IsExtinguished
                ? new Color(0.20f, 0.96f, 0.58f)
                : WaterHitColor;
            suppressionLabel.text = IsExtinguished
                ? $"FIRE OUT\n{DisplayName}"
                : $"WATER ON TARGET\n{Suppression01 * 100f:0}% SUPPRESSED";
            suppressionLabel.gameObject.SetActive(true);
        }

        private static void SetEmission(ParticleSystem system, float rate)
        {
            if (system == null)
            {
                return;
            }

            var emission = system.emission;
            emission.enabled = rate > 0f;
            emission.rateOverTime = Mathf.Max(0f, rate);
        }
    }
}
