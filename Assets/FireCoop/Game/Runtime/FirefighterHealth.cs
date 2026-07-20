using UnityEngine;

namespace FireCoop.Game
{
    [DisallowMultipleComponent]
    public sealed class FirefighterHealth : MonoBehaviour
    {
        public const float MaximumHealth = 100f;
        public const float DefaultFireDamagePerSecondPerExposure = 18f;
        public const float DefaultDamagePulseDecayPerSecond = 3.5f;

        [SerializeField, Min(0f)]
        private float fireDamagePerSecondPerExposure =
            DefaultFireDamagePerSecondPerExposure;

        [SerializeField, Min(0f)]
        private float damagePulseDecayPerSecond =
            DefaultDamagePulseDecayPerSecond;

        private float currentHealth = MaximumHealth;
        private float damagePulse01;

        public float CurrentHealth => currentHealth;
        public float MaxHealth => MaximumHealth;
        public float NormalizedHealth01 => currentHealth / MaximumHealth;
        public bool IsDowned => currentHealth <= 0f;
        public float DamagePulse01 => damagePulse01;
        public float DamagePerSecond => FireDamagePerSecondPerExposure;
        public float FireDamagePerSecondPerExposure =>
            ResolveNonNegative(
                fireDamagePerSecondPerExposure,
                DefaultFireDamagePerSecondPerExposure);
        public float DamagePulseDecayPerSecond =>
            ResolveNonNegative(
                damagePulseDecayPerSecond,
                DefaultDamagePulseDecayPerSecond);

        public float TickFireExposure(
            int activeSourceCount,
            float normalizedExposurePerSource,
            float deltaTime)
        {
            var accumulatedExposure = activeSourceCount > 0
                ? activeSourceCount * Mathf.Clamp01(normalizedExposurePerSource)
                : 0f;
            return TickAccumulatedFireExposure(accumulatedExposure, deltaTime);
        }

        public float TickAccumulatedFireExposure(
            float accumulatedExposure,
            float deltaTime)
        {
            if (!IsFinite(accumulatedExposure) ||
                !IsFinite(deltaTime) ||
                deltaTime < 0f)
            {
                return 0f;
            }

            damagePulse01 = Mathf.MoveTowards(
                damagePulse01,
                0f,
                DamagePulseDecayPerSecond * deltaTime);
            if (IsDowned || accumulatedExposure <= 0f || deltaTime <= 0f)
            {
                return 0f;
            }

            var requestedDamage = (double)accumulatedExposure *
                                  FireDamagePerSecondPerExposure *
                                  deltaTime;
            if (requestedDamage <= 0d)
            {
                return 0f;
            }

            var previousHealth = currentHealth;
            var boundedDamage = (float)System.Math.Min(
                previousHealth,
                requestedDamage);
            currentHealth = Mathf.Max(0f, previousHealth - boundedDamage);
            var appliedDamage = previousHealth - currentHealth;
            if (appliedDamage > 0f)
            {
                damagePulse01 = 1f;
            }

            return appliedDamage;
        }

        public void ResetHealth()
        {
            currentHealth = MaximumHealth;
            damagePulse01 = 0f;
        }

        private void OnValidate()
        {
            fireDamagePerSecondPerExposure = ResolveNonNegative(
                fireDamagePerSecondPerExposure,
                DefaultFireDamagePerSecondPerExposure);
            damagePulseDecayPerSecond = ResolveNonNegative(
                damagePulseDecayPerSecond,
                DefaultDamagePulseDecayPerSecond);
        }

        private static float ResolveNonNegative(float value, float fallback)
        {
            return IsFinite(value) && value >= 0f ? value : fallback;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
