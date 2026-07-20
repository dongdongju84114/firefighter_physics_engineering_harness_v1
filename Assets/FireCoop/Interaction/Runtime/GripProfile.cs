using UnityEngine;

namespace FireCoop.Interaction
{
    [CreateAssetMenu(menuName = "FireCoop/Interaction/Grip Profile", fileName = "GripProfile")]
    public sealed class GripProfile : ScriptableObject
    {
        public const float DefaultScanRadius = 0.2f;
        public const float DefaultMaximumGripDistance = 0.45f;
        public const int DefaultScanBufferSize = 32;
        public const float DefaultPrimaryMaximumForce = 1200f;
        public const float DefaultPrimaryMaximumTorque = 120f;
        public const float DefaultSecondaryLinearLimit = 0.05f;
        public const float DefaultSecondarySpring = 3500f;
        public const float DefaultSecondaryDamper = 180f;
        public const float DefaultSecondaryMaximumForce = 600f;
        public const float DefaultSafeLoad = 0.65f;
        public const float DefaultHardOverload = 0.95f;
        public const int DefaultOverloadConsecutiveTicks = 4;
        public const float DefaultStaminaCapacity = 100f;
        public const float DefaultStaminaDrainRate = 25f;
        public const float DefaultStaminaRecoveryRate = 20f;
        public const float DefaultCooldownSeconds = 0.25f;
        public const float DefaultSevereAnchorError = 0.15f;
        public const int DefaultSevereErrorConsecutiveTicks = 3;

        private const float MinimumPositiveValue = 0.0001f;
        private const float DefaultLoadFilterFrequencyHz = 12f;
        private const float DefaultAllowedAnchorError = 0.05f;

        [Header("Scan")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float scanRadius = DefaultScanRadius;

        [SerializeField, Min(MinimumPositiveValue)]
        private float maximumGripDistance = DefaultMaximumGripDistance;

        [SerializeField, Min(1)]
        private int scanBufferSize = DefaultScanBufferSize;

        [SerializeField]
        private LayerMask scanLayerMask = ~0;

        [SerializeField]
        private LayerMask lineOfSightLayerMask = ~0;

        [Header("Primary Constraint")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float primaryMaximumForce = DefaultPrimaryMaximumForce;

        [SerializeField, Min(MinimumPositiveValue)]
        private float primaryMaximumTorque = DefaultPrimaryMaximumTorque;

        [Header("Secondary Constraint")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float secondaryLinearLimit = DefaultSecondaryLinearLimit;

        [SerializeField, Min(0f)]
        private float secondarySpring = DefaultSecondarySpring;

        [SerializeField, Min(0f)]
        private float secondaryDamper = DefaultSecondaryDamper;

        [SerializeField, Min(MinimumPositiveValue)]
        private float secondaryMaximumForce = DefaultSecondaryMaximumForce;

        [Header("Load and Stamina")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float allowedAnchorError = DefaultAllowedAnchorError;

        [SerializeField, Min(MinimumPositiveValue)]
        private float loadFilterFrequencyHz = DefaultLoadFilterFrequencyHz;

        [SerializeField, Range(0f, 1f)]
        private float safeLoad = DefaultSafeLoad;

        [SerializeField, Range(0f, 1f)]
        private float hardOverload = DefaultHardOverload;

        [SerializeField, Min(1)]
        private int overloadConsecutiveTicks = DefaultOverloadConsecutiveTicks;

        [SerializeField, Min(MinimumPositiveValue)]
        private float staminaCapacity = DefaultStaminaCapacity;

        [SerializeField, Min(0f)]
        private float staminaDrainRate = DefaultStaminaDrainRate;

        [SerializeField, Min(0f)]
        private float staminaRecoveryRate = DefaultStaminaRecoveryRate;

        [SerializeField, Min(0f)]
        private float cooldownSeconds = DefaultCooldownSeconds;

        [Header("Safety")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float severeAnchorError = DefaultSevereAnchorError;

        [SerializeField, Min(1)]
        private int severeErrorConsecutiveTicks = DefaultSevereErrorConsecutiveTicks;

        [SerializeField]
        private bool ignoreTargetCollision = true;

        [SerializeField]
        private bool allowStaticWorld = true;

        public float ScanRadius => scanRadius;
        public float MaximumGripDistance => maximumGripDistance;
        public int ScanBufferSize => scanBufferSize;
        public LayerMask ScanLayerMask => scanLayerMask;
        public LayerMask LineOfSightLayerMask => lineOfSightLayerMask;
        public float PrimaryMaximumForce => primaryMaximumForce;
        public float PrimaryMaximumTorque => primaryMaximumTorque;
        public float SecondaryLinearLimit => secondaryLinearLimit;
        public float SecondarySpring => secondarySpring;
        public float SecondaryDamper => secondaryDamper;
        public float SecondaryMaximumForce => secondaryMaximumForce;
        public float AllowedAnchorError => allowedAnchorError;
        public float LoadFilterFrequencyHz => loadFilterFrequencyHz;
        public float SafeLoad => safeLoad;
        public float HardOverload => hardOverload;
        public int OverloadConsecutiveTicks => overloadConsecutiveTicks;
        public float StaminaCapacity => staminaCapacity;
        public float StaminaDrainRate => staminaDrainRate;
        public float StaminaRecoveryRate => staminaRecoveryRate;
        public float CooldownSeconds => cooldownSeconds;
        public float SevereAnchorError => severeAnchorError;
        public int SevereErrorConsecutiveTicks => severeErrorConsecutiveTicks;
        public bool IgnoreTargetCollision => ignoreTargetCollision;
        public bool AllowStaticWorld => allowStaticWorld;

        public void ConfigureForTests(
            float scanRadius = DefaultScanRadius,
            float maximumGripDistance = DefaultMaximumGripDistance,
            int scanBufferSize = DefaultScanBufferSize,
            int scanLayerMask = ~0,
            float primaryMaximumForce = DefaultPrimaryMaximumForce,
            float primaryMaximumTorque = DefaultPrimaryMaximumTorque,
            float secondaryLinearLimit = DefaultSecondaryLinearLimit,
            float secondarySpring = DefaultSecondarySpring,
            float secondaryDamper = DefaultSecondaryDamper,
            float secondaryMaximumForce = DefaultSecondaryMaximumForce,
            float allowedAnchorError = DefaultAllowedAnchorError,
            float loadFilterFrequencyHz = DefaultLoadFilterFrequencyHz,
            float safeLoad = DefaultSafeLoad,
            float hardOverload = DefaultHardOverload,
            int overloadConsecutiveTicks = DefaultOverloadConsecutiveTicks,
            float staminaCapacity = DefaultStaminaCapacity,
            float staminaDrainRate = DefaultStaminaDrainRate,
            float staminaRecoveryRate = DefaultStaminaRecoveryRate,
            float cooldownSeconds = DefaultCooldownSeconds,
            float severeAnchorError = DefaultSevereAnchorError,
            int severeErrorConsecutiveTicks = DefaultSevereErrorConsecutiveTicks,
            bool ignoreTargetCollision = true,
            bool allowStaticWorld = true,
            int lineOfSightLayerMask = ~0)
        {
            this.scanRadius = scanRadius;
            this.maximumGripDistance = maximumGripDistance;
            this.scanBufferSize = scanBufferSize;
            this.scanLayerMask = scanLayerMask;
            this.lineOfSightLayerMask = lineOfSightLayerMask;
            this.primaryMaximumForce = primaryMaximumForce;
            this.primaryMaximumTorque = primaryMaximumTorque;
            this.secondaryLinearLimit = secondaryLinearLimit;
            this.secondarySpring = secondarySpring;
            this.secondaryDamper = secondaryDamper;
            this.secondaryMaximumForce = secondaryMaximumForce;
            this.allowedAnchorError = allowedAnchorError;
            this.loadFilterFrequencyHz = loadFilterFrequencyHz;
            this.safeLoad = safeLoad;
            this.hardOverload = hardOverload;
            this.overloadConsecutiveTicks = overloadConsecutiveTicks;
            this.staminaCapacity = staminaCapacity;
            this.staminaDrainRate = staminaDrainRate;
            this.staminaRecoveryRate = staminaRecoveryRate;
            this.cooldownSeconds = cooldownSeconds;
            this.severeAnchorError = severeAnchorError;
            this.severeErrorConsecutiveTicks = severeErrorConsecutiveTicks;
            this.ignoreTargetCollision = ignoreTargetCollision;
            this.allowStaticWorld = allowStaticWorld;
            Sanitize();
        }

        private void OnEnable()
        {
            Sanitize();
        }

        private void OnValidate()
        {
            Sanitize();
        }

        private void Sanitize()
        {
            scanRadius = FinitePositiveOrDefault(scanRadius, DefaultScanRadius);
            maximumGripDistance = Mathf.Max(
                scanRadius,
                FinitePositiveOrDefault(maximumGripDistance, DefaultMaximumGripDistance));
            scanBufferSize = Mathf.Clamp(scanBufferSize, 1, 1024);
            primaryMaximumForce = FinitePositiveOrDefault(
                primaryMaximumForce,
                DefaultPrimaryMaximumForce);
            primaryMaximumTorque = FinitePositiveOrDefault(
                primaryMaximumTorque,
                DefaultPrimaryMaximumTorque);
            secondaryLinearLimit = FinitePositiveOrDefault(
                secondaryLinearLimit,
                DefaultSecondaryLinearLimit);
            secondarySpring = FiniteNonNegativeOrDefault(secondarySpring, DefaultSecondarySpring);
            secondaryDamper = FiniteNonNegativeOrDefault(secondaryDamper, DefaultSecondaryDamper);
            secondaryMaximumForce = Mathf.Min(
                primaryMaximumForce,
                FinitePositiveOrDefault(secondaryMaximumForce, DefaultSecondaryMaximumForce));
            allowedAnchorError = FinitePositiveOrDefault(
                allowedAnchorError,
                DefaultAllowedAnchorError);
            loadFilterFrequencyHz = FinitePositiveOrDefault(
                loadFilterFrequencyHz,
                DefaultLoadFilterFrequencyHz);
            safeLoad = Mathf.Clamp01(FiniteOrDefault(safeLoad, DefaultSafeLoad));
            hardOverload = Mathf.Clamp01(FiniteOrDefault(hardOverload, DefaultHardOverload));
            hardOverload = Mathf.Max(safeLoad, hardOverload);
            overloadConsecutiveTicks = Mathf.Max(1, overloadConsecutiveTicks);
            staminaCapacity = FinitePositiveOrDefault(staminaCapacity, DefaultStaminaCapacity);
            staminaDrainRate = FiniteNonNegativeOrDefault(
                staminaDrainRate,
                DefaultStaminaDrainRate);
            staminaRecoveryRate = FiniteNonNegativeOrDefault(
                staminaRecoveryRate,
                DefaultStaminaRecoveryRate);
            cooldownSeconds = FiniteNonNegativeOrDefault(cooldownSeconds, DefaultCooldownSeconds);
            severeAnchorError = Mathf.Max(
                allowedAnchorError,
                FinitePositiveOrDefault(severeAnchorError, DefaultSevereAnchorError));
            severeErrorConsecutiveTicks = Mathf.Max(1, severeErrorConsecutiveTicks);
        }

        private static float FinitePositiveOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value > 0f ? value : fallback;
        }

        private static float FiniteNonNegativeOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value >= 0f ? value : fallback;
        }

        private static float FiniteOrDefault(float value, float fallback)
        {
            return IsFinite(value) ? value : fallback;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
