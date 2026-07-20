using FireCoop.Core.Interaction;
using UnityEngine;

namespace FireCoop.Interaction
{
    public sealed class GripStrengthModel
    {
        private float filteredForceMagnitude;
        private float filteredTorqueMagnitude;
        private float filteredAnchorError;
        private float stamina = GripProfile.DefaultStaminaCapacity;
        private float load01;
        private float cooldownRemaining;
        private float relatchLoadThreshold = GripProfile.DefaultSafeLoad;
        private int overloadConsecutiveTicks;
        private int severeErrorConsecutiveTicks;

        public float FilteredForceMagnitude => filteredForceMagnitude;
        public float FilteredTorqueMagnitude => filteredTorqueMagnitude;
        public float FilteredAnchorError => filteredAnchorError;
        public float Stamina => stamina;
        public float Load01 => load01;
        public float CooldownRemaining => cooldownRemaining;
        public int OverloadConsecutiveTicks => overloadConsecutiveTicks;
        public int SevereErrorConsecutiveTicks => severeErrorConsecutiveTicks;
        public bool CanLatch => cooldownRemaining <= 0f && load01 <= relatchLoadThreshold;

        public GripStrengthModel()
        {
        }

        public GripStrengthModel(GripProfile profile)
        {
            Reset(profile);
        }

        public void Reset(GripProfile profile)
        {
            filteredForceMagnitude = 0f;
            filteredTorqueMagnitude = 0f;
            filteredAnchorError = 0f;
            stamina = profile != null
                ? profile.StaminaCapacity
                : GripProfile.DefaultStaminaCapacity;
            load01 = 0f;
            cooldownRemaining = 0f;
            relatchLoadThreshold = profile != null
                ? profile.SafeLoad
                : GripProfile.DefaultSafeLoad;
            overloadConsecutiveTicks = 0;
            severeErrorConsecutiveTicks = 0;
        }

        public void BeginGrip()
        {
            overloadConsecutiveTicks = 0;
            severeErrorConsecutiveTicks = 0;
        }

        public void BeginCooldown(GripProfile profile)
        {
            float duration = profile != null ? profile.CooldownSeconds : 0f;
            cooldownRemaining = Mathf.Max(cooldownRemaining, duration);
        }

        public GripReleaseReason Tick(
            GripProfile profile,
            bool isGripping,
            Vector3 currentForce,
            Vector3 currentTorque,
            float anchorError,
            float allowedForce,
            float allowedTorque,
            float deltaTime)
        {
            if (profile == null)
            {
                return GripReleaseReason.PolicyRejected;
            }

            if (!IsFinite(currentForce)
                || !IsFinite(currentTorque)
                || !IsFinite(anchorError)
                || !IsFinitePositive(allowedForce)
                || !IsFinitePositive(allowedTorque)
                || !IsFinite(deltaTime)
                || deltaTime < 0f)
            {
                BeginCooldown(profile);
                return GripReleaseReason.NonFiniteTelemetry;
            }

            relatchLoadThreshold = profile.SafeLoad;
            cooldownRemaining = Mathf.Max(0f, cooldownRemaining - deltaTime);

            float targetForce = isGripping ? currentForce.magnitude : 0f;
            float targetTorque = isGripping ? currentTorque.magnitude : 0f;
            float targetAnchorError = isGripping ? Mathf.Max(0f, anchorError) : 0f;
            float filterAlpha = ComputeFilterAlpha(profile.LoadFilterFrequencyHz, deltaTime);

            filteredForceMagnitude = Mathf.Lerp(
                filteredForceMagnitude,
                targetForce,
                filterAlpha);
            filteredTorqueMagnitude = Mathf.Lerp(
                filteredTorqueMagnitude,
                targetTorque,
                filterAlpha);
            filteredAnchorError = Mathf.Lerp(
                filteredAnchorError,
                targetAnchorError,
                filterAlpha);

            float forceLoad = filteredForceMagnitude / allowedForce;
            float torqueLoad = filteredTorqueMagnitude / allowedTorque;
            float errorLoad = filteredAnchorError / profile.AllowedAnchorError;
            load01 = Mathf.Clamp01(Mathf.Max(forceLoad, Mathf.Max(torqueLoad, errorLoad)));

            if (!isGripping)
            {
                stamina = Mathf.Min(
                    profile.StaminaCapacity,
                    stamina + (profile.StaminaRecoveryRate * deltaTime));
                overloadConsecutiveTicks = 0;
                severeErrorConsecutiveTicks = 0;
                return GripReleaseReason.None;
            }

            if (load01 > profile.SafeLoad)
            {
                stamina = Mathf.Max(0f, stamina - (profile.StaminaDrainRate * deltaTime));
            }
            else
            {
                stamina = Mathf.Min(
                    profile.StaminaCapacity,
                    stamina + (profile.StaminaRecoveryRate * deltaTime));
            }

            overloadConsecutiveTicks = load01 >= profile.HardOverload
                ? overloadConsecutiveTicks + 1
                : 0;
            severeErrorConsecutiveTicks = targetAnchorError >= profile.SevereAnchorError
                ? severeErrorConsecutiveTicks + 1
                : 0;

            if (overloadConsecutiveTicks >= profile.OverloadConsecutiveTicks)
            {
                BeginCooldown(profile);
                return GripReleaseReason.Overload;
            }

            if (severeErrorConsecutiveTicks >= profile.SevereErrorConsecutiveTicks)
            {
                BeginCooldown(profile);
                return GripReleaseReason.SevereAnchorError;
            }

            if (stamina <= 0f)
            {
                BeginCooldown(profile);
                return GripReleaseReason.StaminaDepleted;
            }

            return GripReleaseReason.None;
        }

        private static float ComputeFilterAlpha(float frequencyHz, float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return 0f;
            }

            return 1f - Mathf.Exp(-2f * Mathf.PI * frequencyHz * deltaTime);
        }

        private static bool IsFinitePositive(float value)
        {
            return IsFinite(value) && value > 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }
    }
}
