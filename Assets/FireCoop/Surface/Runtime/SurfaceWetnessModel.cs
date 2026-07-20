using FireCoop.Core.Hose;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    public sealed class SurfaceWetnessModel
    {
        private float waterAbsorptionMultiplier;
        private float foamAbsorptionMultiplier;
        private float agentAbsorptionMultiplier;
        private float unknownAbsorptionMultiplier;
        private float maximumDosePerTick;
        private float decayRatePerSecond;
        private float dryToDampThreshold;
        private float dampToWetThreshold;
        private float wetToSaturatedThreshold;
        private float saturatedToWetThreshold;
        private float wetToDampThreshold;
        private float dampToDryThreshold;
        private float replicationDeltaThreshold;
        private float wetness01;
        private float appliedDoseThisUpdate;
        private float doseBudgetThisUpdate;
        private float lastReplicatedWetness01;
        private SurfaceState state;
        private SurfaceState lastReplicatedState;
        private bool replicationDirty;
        private bool initialized;

        public bool IsInitialized => initialized;
        public float Wetness01 => wetness01;
        public SurfaceState State => state;
        public bool ReplicationDirty => replicationDirty;
        public float AppliedDoseThisUpdate => appliedDoseThisUpdate;
        public int RejectedInputCount { get; private set; }

        public bool Initialize(SurfaceProfile profile)
        {
            if (profile == null ||
                !profile.IsWetnessConfigurationValid(out _))
            {
                Reset();
                return false;
            }

            return ConfigureInternal(
                profile.InitialWetness,
                profile.WaterAbsorptionMultiplier,
                profile.FoamAbsorptionMultiplier,
                profile.AgentAbsorptionMultiplier,
                profile.UnknownFluidAbsorptionMultiplier,
                profile.MaximumDosePerTick,
                profile.TotalDecayRatePerSecond,
                profile.DryToDampThreshold,
                profile.DampToWetThreshold,
                profile.WetToSaturatedThreshold,
                profile.SaturatedToWetThreshold,
                profile.WetToDampThreshold,
                profile.DampToDryThreshold,
                profile.ReplicationDeltaThreshold);
        }

        public bool ConfigureForTests(
            float initialWetness = 0f,
            float waterAbsorption = 1f,
            float foamAbsorption = 1f,
            float agentAbsorption = 1f,
            float unknownAbsorption = 0f,
            float maxDosePerTick = 0.25f,
            float decayRate = 0.025f,
            float dryToDamp = 0.15f,
            float dampToWet = 0.55f,
            float wetToSaturated = 0.90f,
            float saturatedToWet = 0.82f,
            float wetToDamp = 0.48f,
            float dampToDry = 0.10f,
            float replicationThreshold = 0.02f)
        {
            return ConfigureInternal(
                initialWetness,
                waterAbsorption,
                foamAbsorption,
                agentAbsorption,
                unknownAbsorption,
                maxDosePerTick,
                decayRate,
                dryToDamp,
                dampToWet,
                wetToSaturated,
                saturatedToWet,
                wetToDamp,
                dampToDry,
                replicationThreshold);
        }

        public void BeginUpdate(int accumulatedPhysicsTickCount = 1)
        {
            appliedDoseThisUpdate = 0f;
            doseBudgetThisUpdate = maximumDosePerTick *
                                   Mathf.Max(1, accumulatedPhysicsTickCount);
        }

        public SurfaceWetnessState ApplyDose(FluidType fluidType, float amount)
        {
            var dose = new WetnessDose(fluidType, amount);
            return ApplyDose(in dose);
        }

        public SurfaceWetnessState ApplyDose(in WetnessDose dose)
        {
            if (!initialized ||
                !IsFinite(dose.Amount) ||
                dose.Amount < 0f)
            {
                RejectedInputCount++;
                return CreateState(dose.Tick, false, false);
            }

            var absorption = GetAbsorptionMultiplier(dose.FluidType);
            var absorbedDose = dose.Amount * absorption;
            if (!IsFinite(absorbedDose) || absorbedDose < 0f)
            {
                RejectedInputCount++;
                return CreateState(dose.Tick, false, false);
            }

            return ApplyAbsorbedDose(dose.Tick, absorbedDose);
        }

        internal SurfaceWetnessState ApplyAbsorbedDose(uint tick, float absorbedDose)
        {
            if (!initialized || !IsFinite(absorbedDose) || absorbedDose < 0f)
            {
                RejectedInputCount++;
                return CreateState(tick, false, false);
            }

            var remainingDose = Mathf.Max(
                0f,
                doseBudgetThisUpdate - appliedDoseThisUpdate);
            var acceptedDose = Mathf.Min(absorbedDose, remainingDose);
            if (acceptedDose <= 0f)
            {
                return CreateState(tick, false, true);
            }

            var previousState = state;
            wetness01 = Mathf.Clamp01(wetness01 + acceptedDose);
            appliedDoseThisUpdate += acceptedDose;
            state = ResolveState(state, wetness01);
            UpdateReplicationDirty();
            return CreateState(tick, state != previousState, true);
        }

        public SurfaceWetnessState TickDecay(float deltaTime)
        {
            return TickDecay(0U, deltaTime);
        }

        public SurfaceWetnessState TickDecay(uint tick, float deltaTime)
        {
            if (!initialized || !IsFinite(deltaTime) || deltaTime < 0f)
            {
                RejectedInputCount++;
                return CreateState(tick, false, false);
            }

            var previousState = state;
            var decay = decayRatePerSecond * deltaTime;
            if (!IsFinite(decay) || decay < 0f)
            {
                RejectedInputCount++;
                return CreateState(tick, false, false);
            }

            wetness01 = Mathf.Clamp01(wetness01 - decay);
            state = ResolveState(state, wetness01);
            appliedDoseThisUpdate = 0f;
            doseBudgetThisUpdate = maximumDosePerTick;
            UpdateReplicationDirty();
            return CreateState(tick, state != previousState, true);
        }

        public bool TryApplyReplicatedState(in SurfaceWetnessState replicatedState)
        {
            if (!initialized ||
                !replicatedState.HasFiniteState ||
                !replicatedState.Accepted ||
                !IsValidState(replicatedState.State) ||
                !IsStateConsistent(replicatedState.State, replicatedState.Wetness01))
            {
                RejectedInputCount++;
                return false;
            }

            wetness01 = replicatedState.Wetness01;
            state = replicatedState.State;
            appliedDoseThisUpdate = 0f;
            doseBudgetThisUpdate = maximumDosePerTick;
            lastReplicatedWetness01 = wetness01;
            lastReplicatedState = state;
            replicationDirty = false;
            return true;
        }

        public void MarkReplicationClean()
        {
            if (!initialized)
            {
                return;
            }

            lastReplicatedWetness01 = wetness01;
            lastReplicatedState = state;
            replicationDirty = false;
        }

        private bool ConfigureInternal(
            float initialWetness,
            float waterAbsorption,
            float foamAbsorption,
            float agentAbsorption,
            float unknownAbsorption,
            float maxDosePerTick,
            float decayRate,
            float dryToDamp,
            float dampToWet,
            float wetToSaturated,
            float saturatedToWet,
            float wetToDamp,
            float dampToDry,
            float replicationThreshold)
        {
            if (!IsUnitInterval(initialWetness) ||
                !IsFiniteNonNegative(waterAbsorption) ||
                !IsFiniteNonNegative(foamAbsorption) ||
                !IsFiniteNonNegative(agentAbsorption) ||
                !IsFiniteNonNegative(unknownAbsorption) ||
                !IsUnitInterval(maxDosePerTick) ||
                !IsFiniteNonNegative(decayRate) ||
                !AreValidThresholds(
                    dryToDamp,
                    dampToWet,
                    wetToSaturated,
                    saturatedToWet,
                    wetToDamp,
                    dampToDry) ||
                !IsUnitInterval(replicationThreshold) ||
                replicationThreshold <= 0f)
            {
                Reset();
                return false;
            }

            waterAbsorptionMultiplier = waterAbsorption;
            foamAbsorptionMultiplier = foamAbsorption;
            agentAbsorptionMultiplier = agentAbsorption;
            unknownAbsorptionMultiplier = unknownAbsorption;
            maximumDosePerTick = maxDosePerTick;
            decayRatePerSecond = decayRate;
            dryToDampThreshold = dryToDamp;
            dampToWetThreshold = dampToWet;
            wetToSaturatedThreshold = wetToSaturated;
            saturatedToWetThreshold = saturatedToWet;
            wetToDampThreshold = wetToDamp;
            dampToDryThreshold = dampToDry;
            replicationDeltaThreshold = replicationThreshold;
            wetness01 = initialWetness;
            state = ClassifyInitialState(initialWetness);
            appliedDoseThisUpdate = 0f;
            doseBudgetThisUpdate = maximumDosePerTick;
            lastReplicatedWetness01 = initialWetness;
            lastReplicatedState = state;
            replicationDirty = false;
            RejectedInputCount = 0;
            initialized = true;
            return true;
        }

        private void Reset()
        {
            wetness01 = 0f;
            appliedDoseThisUpdate = 0f;
            doseBudgetThisUpdate = 0f;
            lastReplicatedWetness01 = 0f;
            state = SurfaceState.Dry;
            lastReplicatedState = SurfaceState.Dry;
            replicationDirty = false;
            RejectedInputCount = 0;
            initialized = false;
        }

        private SurfaceState ClassifyInitialState(float wetness)
        {
            if (wetness >= wetToSaturatedThreshold)
            {
                return SurfaceState.Saturated;
            }

            if (wetness >= dampToWetThreshold)
            {
                return SurfaceState.Wet;
            }

            return wetness >= dryToDampThreshold
                ? SurfaceState.Damp
                : SurfaceState.Dry;
        }

        private SurfaceState ResolveState(SurfaceState current, float wetness)
        {
            var resolved = current;
            for (var i = 0; i < 4; i++)
            {
                var next = resolved switch
                {
                    SurfaceState.Dry when wetness >= dryToDampThreshold =>
                        SurfaceState.Damp,
                    SurfaceState.Damp when wetness >= dampToWetThreshold =>
                        SurfaceState.Wet,
                    SurfaceState.Damp when wetness < dampToDryThreshold =>
                        SurfaceState.Dry,
                    SurfaceState.Wet when wetness >= wetToSaturatedThreshold =>
                        SurfaceState.Saturated,
                    SurfaceState.Wet when wetness < wetToDampThreshold =>
                        SurfaceState.Damp,
                    SurfaceState.Saturated when wetness < saturatedToWetThreshold =>
                        SurfaceState.Wet,
                    _ => resolved,
                };
                if (next == resolved)
                {
                    break;
                }

                resolved = next;
            }

            return resolved;
        }

        private float GetAbsorptionMultiplier(FluidType fluidType)
        {
            return fluidType switch
            {
                FluidType.Water => waterAbsorptionMultiplier,
                FluidType.Foam => foamAbsorptionMultiplier,
                FluidType.FireSuppressantAgent => agentAbsorptionMultiplier,
                _ => unknownAbsorptionMultiplier,
            };
        }

        private void UpdateReplicationDirty()
        {
            replicationDirty |= state != lastReplicatedState ||
                                Mathf.Abs(wetness01 - lastReplicatedWetness01) >=
                                replicationDeltaThreshold;
        }

        private bool IsStateConsistent(SurfaceState value, float wetness)
        {
            return value switch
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

        private SurfaceWetnessState CreateState(
            uint tick,
            bool stateChanged,
            bool accepted)
        {
            return new SurfaceWetnessState(
                tick,
                wetness01,
                state,
                stateChanged,
                replicationDirty,
                accepted);
        }

        private static bool AreValidThresholds(
            float dryToDamp,
            float dampToWet,
            float wetToSaturated,
            float saturatedToWet,
            float wetToDamp,
            float dampToDry)
        {
            return IsUnitInterval(dryToDamp) &&
                   IsUnitInterval(dampToWet) &&
                   IsUnitInterval(wetToSaturated) &&
                   IsUnitInterval(saturatedToWet) &&
                   IsUnitInterval(wetToDamp) &&
                   IsUnitInterval(dampToDry) &&
                   dryToDamp < dampToWet &&
                   dampToWet < wetToSaturated &&
                   dampToDry < wetToDamp &&
                   wetToDamp < saturatedToWet &&
                   dampToDry < dryToDamp &&
                   wetToDamp < dampToWet &&
                   saturatedToWet < wetToSaturated;
        }

        private static bool IsValidState(SurfaceState value)
        {
            return value == SurfaceState.Dry ||
                   value == SurfaceState.Damp ||
                   value == SurfaceState.Wet ||
                   value == SurfaceState.Saturated;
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
    }
}
