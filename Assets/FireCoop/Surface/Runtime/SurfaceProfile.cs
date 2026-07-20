using FireCoop.Core.Hose;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    [CreateAssetMenu(fileName = "SurfaceProfile", menuName = "FireCoop/Surface Profile")]
    public sealed class SurfaceProfile : ScriptableObject
    {
        [Header("Absorption")]
        [SerializeField]
        private float waterAbsorptionMultiplier = 1f;

        [SerializeField]
        private float foamAbsorptionMultiplier = 1f;

        [SerializeField]
        private float agentAbsorptionMultiplier = 1f;

        [SerializeField]
        private float unknownFluidAbsorptionMultiplier;

        [SerializeField]
        private float maximumDosePerTick = 0.25f;

        [Header("Decay")]
        [SerializeField]
        private float evaporationRatePerSecond = 0.01f;

        [SerializeField]
        private float drainRatePerSecond = 0.015f;

        [Header("Forward Thresholds")]
        [SerializeField]
        private float dryToDampThreshold = 0.15f;

        [SerializeField]
        private float dampToWetThreshold = 0.55f;

        [SerializeField]
        private float wetToSaturatedThreshold = 0.90f;

        [Header("Reverse Thresholds")]
        [SerializeField]
        private float saturatedToWetThreshold = 0.82f;

        [SerializeField]
        private float wetToDampThreshold = 0.48f;

        [SerializeField]
        private float dampToDryThreshold = 0.10f;

        [Header("Materials and Scheduling")]
        [SerializeField]
        private SurfaceMaterialSet materialSet;

        [SerializeField]
        [Min(1)]
        private int updateTickDivisor = 3;

        [SerializeField]
        private float replicationDeltaThreshold = 0.02f;

        [SerializeField]
        private float tileSizeWarningThreshold = 2f;

        [SerializeField]
        [Range(0f, 1f)]
        private float initialWetness;

        [SerializeField]
        private bool restoreOriginalOnDisable = true;

        [SerializeField]
        private bool contactModificationEnabled;

        [SerializeField]
        [Min(1)]
        private int profileVersion = 1;

        public float WaterAbsorptionMultiplier => waterAbsorptionMultiplier;
        public float FoamAbsorptionMultiplier => foamAbsorptionMultiplier;
        public float AgentAbsorptionMultiplier => agentAbsorptionMultiplier;
        public float UnknownFluidAbsorptionMultiplier => unknownFluidAbsorptionMultiplier;
        public float MaximumDosePerTick => maximumDosePerTick;
        public float EvaporationRatePerSecond => evaporationRatePerSecond;
        public float DrainRatePerSecond => drainRatePerSecond;
        public float DryToDampThreshold => dryToDampThreshold;
        public float DampToWetThreshold => dampToWetThreshold;
        public float WetToSaturatedThreshold => wetToSaturatedThreshold;
        public float SaturatedToWetThreshold => saturatedToWetThreshold;
        public float WetToDampThreshold => wetToDampThreshold;
        public float DampToDryThreshold => dampToDryThreshold;
        public SurfaceMaterialSet MaterialSet => materialSet;
        public int UpdateTickDivisor => updateTickDivisor;
        public float ReplicationDeltaThreshold => replicationDeltaThreshold;
        public float TileSizeWarningThreshold => tileSizeWarningThreshold;
        public float InitialWetness => initialWetness;
        public bool RestoreOriginalOnDisable => restoreOriginalOnDisable;
        public bool ContactModificationEnabled => contactModificationEnabled;
        public int ProfileVersion => profileVersion;
        public float TotalDecayRatePerSecond =>
            evaporationRatePerSecond + drainRatePerSecond;

        private void OnValidate()
        {
            waterAbsorptionMultiplier = ClampFinite(waterAbsorptionMultiplier, 0f, 10f, 1f);
            foamAbsorptionMultiplier = ClampFinite(foamAbsorptionMultiplier, 0f, 10f, 1f);
            agentAbsorptionMultiplier = ClampFinite(agentAbsorptionMultiplier, 0f, 10f, 1f);
            unknownFluidAbsorptionMultiplier = ClampFinite(
                unknownFluidAbsorptionMultiplier,
                0f,
                10f,
                0f);
            maximumDosePerTick = ClampFinite(maximumDosePerTick, 0f, 1f, 0.25f);
            evaporationRatePerSecond = ClampFinite(
                evaporationRatePerSecond,
                0f,
                10f,
                0.01f);
            drainRatePerSecond = ClampFinite(drainRatePerSecond, 0f, 10f, 0.015f);
            dryToDampThreshold = ClampFinite(dryToDampThreshold, 0f, 1f, 0.15f);
            dampToWetThreshold = ClampFinite(dampToWetThreshold, 0f, 1f, 0.55f);
            wetToSaturatedThreshold = ClampFinite(
                wetToSaturatedThreshold,
                0f,
                1f,
                0.90f);
            saturatedToWetThreshold = ClampFinite(
                saturatedToWetThreshold,
                0f,
                1f,
                0.82f);
            wetToDampThreshold = ClampFinite(wetToDampThreshold, 0f, 1f, 0.48f);
            dampToDryThreshold = ClampFinite(dampToDryThreshold, 0f, 1f, 0.10f);
            updateTickDivisor = Mathf.Clamp(updateTickDivisor, 1, 60);
            replicationDeltaThreshold = ClampFinite(
                replicationDeltaThreshold,
                0.0001f,
                1f,
                0.02f);
            tileSizeWarningThreshold = ClampFinite(
                tileSizeWarningThreshold,
                0.1f,
                100f,
                2f);
            initialWetness = ClampFinite(initialWetness, 0f, 1f, 0f);
            profileVersion = Mathf.Max(1, profileVersion);
        }

        public void Configure(
            SurfaceMaterialSet materials,
            float waterAbsorption = 1f,
            float foamAbsorption = 1f,
            float agentAbsorption = 1f,
            float unknownAbsorption = 0f,
            float maxDosePerTick = 0.25f,
            float evaporationRate = 0.01f,
            float drainRate = 0.015f,
            float dryToDamp = 0.15f,
            float dampToWet = 0.55f,
            float wetToSaturated = 0.90f,
            float saturatedToWet = 0.82f,
            float wetToDamp = 0.48f,
            float dampToDry = 0.10f,
            int tickDivisor = 3,
            float replicationThreshold = 0.02f,
            float tileWarningThreshold = 2f,
            float startingWetness = 0f,
            bool restoreMaterialOnDisable = true,
            bool enableContactModification = false,
            int version = 1)
        {
            materialSet = materials;
            waterAbsorptionMultiplier = waterAbsorption;
            foamAbsorptionMultiplier = foamAbsorption;
            agentAbsorptionMultiplier = agentAbsorption;
            unknownFluidAbsorptionMultiplier = unknownAbsorption;
            maximumDosePerTick = maxDosePerTick;
            evaporationRatePerSecond = evaporationRate;
            drainRatePerSecond = drainRate;
            dryToDampThreshold = dryToDamp;
            dampToWetThreshold = dampToWet;
            wetToSaturatedThreshold = wetToSaturated;
            saturatedToWetThreshold = saturatedToWet;
            wetToDampThreshold = wetToDamp;
            dampToDryThreshold = dampToDry;
            updateTickDivisor = tickDivisor;
            replicationDeltaThreshold = replicationThreshold;
            tileSizeWarningThreshold = tileWarningThreshold;
            initialWetness = startingWetness;
            restoreOriginalOnDisable = restoreMaterialOnDisable;
            contactModificationEnabled = enableContactModification;
            profileVersion = version;
        }

        public void ConfigureForTests(
            SurfaceMaterialSet materials,
            float waterAbsorption = 1f,
            float foamAbsorption = 1f,
            float agentAbsorption = 1f,
            float unknownAbsorption = 0f,
            float maxDosePerTick = 0.25f,
            float evaporationRate = 0.01f,
            float drainRate = 0.015f,
            float dryToDamp = 0.15f,
            float dampToWet = 0.55f,
            float wetToSaturated = 0.90f,
            float saturatedToWet = 0.82f,
            float wetToDamp = 0.48f,
            float dampToDry = 0.10f,
            int tickDivisor = 3,
            float replicationThreshold = 0.02f,
            float tileWarningThreshold = 2f,
            float startingWetness = 0f,
            bool restoreMaterialOnDisable = true,
            bool enableContactModification = false,
            int version = 1)
        {
            Configure(
                materials,
                waterAbsorption,
                foamAbsorption,
                agentAbsorption,
                unknownAbsorption,
                maxDosePerTick,
                evaporationRate,
                drainRate,
                dryToDamp,
                dampToWet,
                wetToSaturated,
                saturatedToWet,
                wetToDamp,
                dampToDry,
                tickDivisor,
                replicationThreshold,
                tileWarningThreshold,
                startingWetness,
                restoreMaterialOnDisable,
                enableContactModification,
                version);
        }

        public float GetAbsorptionMultiplier(FluidType fluidType)
        {
            return fluidType switch
            {
                FluidType.Water => waterAbsorptionMultiplier,
                FluidType.Foam => foamAbsorptionMultiplier,
                FluidType.FireSuppressantAgent => agentAbsorptionMultiplier,
                _ => unknownFluidAbsorptionMultiplier,
            };
        }

        public bool IsStateConsistent(SurfaceState state, float wetness)
        {
            if (!IsUnitInterval(wetness))
            {
                return false;
            }

            return state switch
            {
                SurfaceState.Dry => wetness < dryToDampThreshold,
                SurfaceState.Damp =>
                    wetness >= dampToDryThreshold && wetness < dampToWetThreshold,
                SurfaceState.Wet =>
                    wetness >= wetToDampThreshold && wetness < wetToSaturatedThreshold,
                SurfaceState.Saturated => wetness >= saturatedToWetThreshold,
                _ => false,
            };
        }

        public bool IsValid(out string diagnosticCode)
        {
            if (!IsWetnessConfigurationValid(out diagnosticCode))
            {
                return false;
            }

            if (materialSet == null)
            {
                diagnosticCode = "SURFACE_MATERIAL_SET_INVALID";
                return false;
            }

            if (!materialSet.IsValid(out diagnosticCode))
            {
                return false;
            }

            diagnosticCode = string.Empty;
            return true;
        }

        public bool IsWetnessConfigurationValid(out string diagnosticCode)
        {
            if (!AreFiniteAndNonNegative(
                    waterAbsorptionMultiplier,
                    foamAbsorptionMultiplier,
                    agentAbsorptionMultiplier,
                    unknownFluidAbsorptionMultiplier,
                    maximumDosePerTick,
                    evaporationRatePerSecond,
                    drainRatePerSecond))
            {
                diagnosticCode = "SURFACE_PROFILE_NON_FINITE_OR_NEGATIVE";
                return false;
            }

            if (maximumDosePerTick > 1f ||
                !IsUnitInterval(initialWetness) ||
                !IsUnitInterval(replicationDeltaThreshold) ||
                replicationDeltaThreshold <= 0f ||
                updateTickDivisor < 1 ||
                updateTickDivisor > 60 ||
                !IsFinite(tileSizeWarningThreshold) ||
                tileSizeWarningThreshold <= 0f ||
                !IsFinite(TotalDecayRatePerSecond) ||
                profileVersion < 1)
            {
                diagnosticCode = "SURFACE_PROFILE_VALUE_OUT_OF_RANGE";
                return false;
            }

            if (!AreValidThresholds())
            {
                diagnosticCode = "SURFACE_PROFILE_THRESHOLD_ORDER_INVALID";
                return false;
            }

            diagnosticCode = string.Empty;
            return true;
        }

        private bool AreValidThresholds()
        {
            return IsUnitInterval(dryToDampThreshold) &&
                   IsUnitInterval(dampToWetThreshold) &&
                   IsUnitInterval(wetToSaturatedThreshold) &&
                   IsUnitInterval(saturatedToWetThreshold) &&
                   IsUnitInterval(wetToDampThreshold) &&
                   IsUnitInterval(dampToDryThreshold) &&
                   dryToDampThreshold < dampToWetThreshold &&
                   dampToWetThreshold < wetToSaturatedThreshold &&
                   dampToDryThreshold < wetToDampThreshold &&
                   wetToDampThreshold < saturatedToWetThreshold &&
                   dampToDryThreshold < dryToDampThreshold &&
                   wetToDampThreshold < dampToWetThreshold &&
                   saturatedToWetThreshold < wetToSaturatedThreshold;
        }

        private static bool AreFiniteAndNonNegative(
            float first,
            float second,
            float third,
            float fourth,
            float fifth,
            float sixth,
            float seventh)
        {
            return IsFiniteNonNegative(first) &&
                   IsFiniteNonNegative(second) &&
                   IsFiniteNonNegative(third) &&
                   IsFiniteNonNegative(fourth) &&
                   IsFiniteNonNegative(fifth) &&
                   IsFiniteNonNegative(sixth) &&
                   IsFiniteNonNegative(seventh);
        }

        private static bool IsFiniteNonNegative(float value)
        {
            return IsFinite(value) && value >= 0f;
        }

        private static bool IsUnitInterval(float value)
        {
            return IsFinite(value) && value >= 0f && value <= 1f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float ClampFinite(
            float value,
            float minimum,
            float maximum,
            float fallback)
        {
            return IsFinite(value) ? Mathf.Clamp(value, minimum, maximum) : fallback;
        }
    }
}
