using UnityEngine;

namespace FireCoop.Hose
{
    [CreateAssetMenu(menuName = "FireCoop/Hose/Hose Profile", fileName = "HoseProfile")]
    public sealed class HoseProfile : ScriptableObject
    {
        public const float DefaultPressureRiseRate = 1.5f;
        public const float DefaultPressureFallRate = 2.5f;
        public const float DefaultInputTimeoutSeconds = 0.5f;
        public const float DefaultMaximumFlow = 1f;
        public const float DefaultMaximumRecoilForce = 220f;
        public const float DefaultCastRange = 12f;
        public const float DefaultCastRadius = 0.08f;
        public const int DefaultCastSubstepCount = 3;
        public const int DefaultCastBufferCapacity = 64;
        public const float DefaultDosePerSecond = 0.5f;
        public const float DefaultPhysicalHitImpulse = 0f;
        public const float DefaultWobbleAmplitudeDegrees = 2f;
        public const float DefaultWobbleFrequencyHz = 1.5f;
        public const int DefaultWobbleSeed = 13879;
        public const int DefaultMaximumReceiversPerTick = 16;
        public const int MinimumHoseSegmentCount = 4;
        public const int DefaultHoseSegmentCount = 6;
        public const int MaximumHoseSegmentCount = 8;
        public const float DefaultHoseSegmentMass = 1.5f;
        public const float DefaultHoseSegmentAngularLimitDegrees = 30f;
        public const float DefaultHoseSegmentSpring = 800f;
        public const float DefaultHoseSegmentDamper = 80f;
        public const float DefaultHoseSegmentMaximumForce = 1500f;
        public const int DefaultHoseSegmentSolverIterations = 12;
        public const int DefaultHoseSegmentSolverVelocityIterations = 6;

        public const int MaximumCastSubstepCount = 3;
        public const int MaximumCastBufferCapacity = 1024;

        private const float MinimumPositiveValue = 0.0001f;

        [Header("Pressure")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float pressureRiseRate = DefaultPressureRiseRate;

        [SerializeField, Min(MinimumPositiveValue)]
        private float pressureFallRate = DefaultPressureFallRate;

        [SerializeField, Min(0f)]
        private float inputTimeoutSeconds = DefaultInputTimeoutSeconds;

        [SerializeField, Min(0f)]
        private float maximumFlow = DefaultMaximumFlow;

        [Header("Recoil")]
        [SerializeField, Min(0f)]
        private float maximumRecoilForce = DefaultMaximumRecoilForce;

        [SerializeField]
        private AnimationCurve pressureToRecoilCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Header("Gameplay Cast")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float castRange = DefaultCastRange;

        [SerializeField, Min(0f)]
        private float castRadius = DefaultCastRadius;

        [SerializeField, Range(1, MaximumCastSubstepCount)]
        private int castSubstepCount = DefaultCastSubstepCount;

        [SerializeField, Range(1, MaximumCastBufferCapacity)]
        private int castBufferCapacity = DefaultCastBufferCapacity;

        [SerializeField, Min(0f)]
        private float dosePerSecond = DefaultDosePerSecond;

        [SerializeField, Min(0f)]
        private float physicalHitImpulse = DefaultPhysicalHitImpulse;

        [SerializeField]
        private LayerMask queryLayerMask = ~0;

        [SerializeField, Range(1, MaximumCastBufferCapacity)]
        private int maximumReceiversPerTick = DefaultMaximumReceiversPerTick;

        [Header("Deterministic Wobble")]
        [SerializeField, Range(0f, DeterministicHoseWobble.MaximumAmplitudeDegrees)]
        private float wobbleAmplitudeDegrees = DefaultWobbleAmplitudeDegrees;

        [SerializeField, Range(0f, DeterministicHoseWobble.MaximumFrequencyHz)]
        private float wobbleFrequencyHz = DefaultWobbleFrequencyHz;

        [SerializeField]
        private int wobbleSeed = DefaultWobbleSeed;

        [Header("Optional Physics Chain (4-8 Segments)")]
        [SerializeField]
        private bool hoseChainEnabled;

        [SerializeField, Range(MinimumHoseSegmentCount, MaximumHoseSegmentCount)]
        private int hoseSegmentCount = DefaultHoseSegmentCount;

        [SerializeField, Min(MinimumPositiveValue)]
        private float hoseSegmentMass = DefaultHoseSegmentMass;

        [SerializeField, Range(0f, 90f)]
        private float hoseSegmentAngularLimitDegrees = DefaultHoseSegmentAngularLimitDegrees;

        [SerializeField, Min(0f)]
        private float hoseSegmentSpring = DefaultHoseSegmentSpring;

        [SerializeField, Min(0f)]
        private float hoseSegmentDamper = DefaultHoseSegmentDamper;

        [SerializeField, Min(MinimumPositiveValue)]
        private float hoseSegmentMaximumForce = DefaultHoseSegmentMaximumForce;

        [SerializeField, Range(DefaultHoseSegmentSolverIterations, 64)]
        private int hoseSegmentSolverIterations = DefaultHoseSegmentSolverIterations;

        [SerializeField, Range(DefaultHoseSegmentSolverVelocityIterations, 64)]
        private int hoseSegmentSolverVelocityIterations = DefaultHoseSegmentSolverVelocityIterations;

        [SerializeField]
        private bool ignoreTwoHopSegmentCollisions = true;

        public float PressureRiseRate => pressureRiseRate;
        public float PressureFallRate => pressureFallRate;
        public float InputTimeoutSeconds => inputTimeoutSeconds;
        public float MaximumFlow => maximumFlow;
        public float MaximumRecoilForce => maximumRecoilForce;
        public float CastRange => castRange;
        public float CastRadius => castRadius;
        public int CastSubstepCount => castSubstepCount;
        public int CastBufferCapacity => castBufferCapacity;
        public float DosePerSecond => dosePerSecond;
        public float PhysicalHitImpulse => physicalHitImpulse;
        public LayerMask QueryLayerMask => queryLayerMask;
        public int MaximumReceiversPerTick => maximumReceiversPerTick;
        public float WobbleAmplitudeDegrees => wobbleAmplitudeDegrees;
        public float WobbleFrequencyHz => wobbleFrequencyHz;
        public int WobbleSeed => wobbleSeed;
        public bool HoseChainEnabled => hoseChainEnabled;
        public int HoseSegmentCount => hoseSegmentCount;
        public float HoseSegmentMass => hoseSegmentMass;
        public float HoseSegmentAngularLimitDegrees => hoseSegmentAngularLimitDegrees;
        public float HoseSegmentSpring => hoseSegmentSpring;
        public float HoseSegmentDamper => hoseSegmentDamper;
        public float HoseSegmentMaximumForce => hoseSegmentMaximumForce;
        public int HoseSegmentSolverIterations => hoseSegmentSolverIterations;
        public int HoseSegmentSolverVelocityIterations => hoseSegmentSolverVelocityIterations;
        public bool IgnoreTwoHopSegmentCollisions => ignoreTwoHopSegmentCollisions;

        public float EvaluateRecoil01(float pressure01)
        {
            if (!IsFinite(pressure01) || pressureToRecoilCurve == null)
            {
                return 0f;
            }

            var value = pressureToRecoilCurve.Evaluate(Mathf.Clamp01(pressure01));
            return IsFinite(value) ? Mathf.Clamp01(value) : 0f;
        }

        public void ConfigureForTests(
            float pressureRiseRate = DefaultPressureRiseRate,
            float pressureFallRate = DefaultPressureFallRate,
            float inputTimeoutSeconds = DefaultInputTimeoutSeconds,
            float maximumFlow = DefaultMaximumFlow,
            float maximumRecoilForce = DefaultMaximumRecoilForce,
            AnimationCurve pressureToRecoilCurve = null,
            float castRange = DefaultCastRange,
            float castRadius = DefaultCastRadius,
            int castSubstepCount = DefaultCastSubstepCount,
            int castBufferCapacity = DefaultCastBufferCapacity,
            float dosePerSecond = DefaultDosePerSecond,
            float physicalHitImpulse = DefaultPhysicalHitImpulse,
            int queryLayerMask = ~0,
            int maximumReceiversPerTick = DefaultMaximumReceiversPerTick,
            float wobbleAmplitudeDegrees = DefaultWobbleAmplitudeDegrees,
            float wobbleFrequencyHz = DefaultWobbleFrequencyHz,
            int wobbleSeed = DefaultWobbleSeed,
            bool hoseChainEnabled = false,
            int hoseSegmentCount = DefaultHoseSegmentCount,
            float hoseSegmentMass = DefaultHoseSegmentMass,
            float hoseSegmentAngularLimitDegrees = DefaultHoseSegmentAngularLimitDegrees,
            float hoseSegmentSpring = DefaultHoseSegmentSpring,
            float hoseSegmentDamper = DefaultHoseSegmentDamper,
            float hoseSegmentMaximumForce = DefaultHoseSegmentMaximumForce,
            int hoseSegmentSolverIterations = DefaultHoseSegmentSolverIterations,
            int hoseSegmentSolverVelocityIterations = DefaultHoseSegmentSolverVelocityIterations,
            bool ignoreTwoHopSegmentCollisions = true)
        {
            this.pressureRiseRate = pressureRiseRate;
            this.pressureFallRate = pressureFallRate;
            this.inputTimeoutSeconds = inputTimeoutSeconds;
            this.maximumFlow = maximumFlow;
            this.maximumRecoilForce = maximumRecoilForce;
            this.pressureToRecoilCurve = CopyCurveOrDefault(pressureToRecoilCurve);
            this.castRange = castRange;
            this.castRadius = castRadius;
            this.castSubstepCount = castSubstepCount;
            this.castBufferCapacity = castBufferCapacity;
            this.dosePerSecond = dosePerSecond;
            this.physicalHitImpulse = physicalHitImpulse;
            this.queryLayerMask = queryLayerMask;
            this.maximumReceiversPerTick = maximumReceiversPerTick;
            this.wobbleAmplitudeDegrees = wobbleAmplitudeDegrees;
            this.wobbleFrequencyHz = wobbleFrequencyHz;
            this.wobbleSeed = wobbleSeed;
            this.hoseChainEnabled = hoseChainEnabled;
            this.hoseSegmentCount = hoseSegmentCount;
            this.hoseSegmentMass = hoseSegmentMass;
            this.hoseSegmentAngularLimitDegrees = hoseSegmentAngularLimitDegrees;
            this.hoseSegmentSpring = hoseSegmentSpring;
            this.hoseSegmentDamper = hoseSegmentDamper;
            this.hoseSegmentMaximumForce = hoseSegmentMaximumForce;
            this.hoseSegmentSolverIterations = hoseSegmentSolverIterations;
            this.hoseSegmentSolverVelocityIterations = hoseSegmentSolverVelocityIterations;
            this.ignoreTwoHopSegmentCollisions = ignoreTwoHopSegmentCollisions;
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
            pressureRiseRate = FinitePositiveOrDefault(
                pressureRiseRate,
                DefaultPressureRiseRate);
            pressureFallRate = FinitePositiveOrDefault(
                pressureFallRate,
                DefaultPressureFallRate);
            inputTimeoutSeconds = FiniteNonNegativeOrDefault(
                inputTimeoutSeconds,
                DefaultInputTimeoutSeconds);
            maximumFlow = FiniteNonNegativeOrDefault(maximumFlow, DefaultMaximumFlow);
            maximumRecoilForce = FiniteNonNegativeOrDefault(
                maximumRecoilForce,
                DefaultMaximumRecoilForce);
            pressureToRecoilCurve = SanitizeCurve(pressureToRecoilCurve);
            castRange = FinitePositiveOrDefault(castRange, DefaultCastRange);
            castRadius = Mathf.Min(
                castRange,
                FiniteNonNegativeOrDefault(castRadius, DefaultCastRadius));
            castSubstepCount = Mathf.Clamp(castSubstepCount, 1, MaximumCastSubstepCount);
            castBufferCapacity = Mathf.Clamp(castBufferCapacity, 1, MaximumCastBufferCapacity);
            dosePerSecond = FiniteNonNegativeOrDefault(dosePerSecond, DefaultDosePerSecond);
            physicalHitImpulse = FiniteNonNegativeOrDefault(
                physicalHitImpulse,
                DefaultPhysicalHitImpulse);
            maximumReceiversPerTick = Mathf.Clamp(
                maximumReceiversPerTick,
                1,
                castBufferCapacity);
            wobbleAmplitudeDegrees = Mathf.Clamp(
                FiniteNonNegativeOrDefault(
                    wobbleAmplitudeDegrees,
                    DefaultWobbleAmplitudeDegrees),
                0f,
                DeterministicHoseWobble.MaximumAmplitudeDegrees);
            wobbleFrequencyHz = Mathf.Clamp(
                FiniteNonNegativeOrDefault(wobbleFrequencyHz, DefaultWobbleFrequencyHz),
                0f,
                DeterministicHoseWobble.MaximumFrequencyHz);
            hoseSegmentCount = Mathf.Clamp(
                hoseSegmentCount,
                MinimumHoseSegmentCount,
                MaximumHoseSegmentCount);
            hoseSegmentMass = FinitePositiveOrDefault(
                hoseSegmentMass,
                DefaultHoseSegmentMass);
            hoseSegmentAngularLimitDegrees = Mathf.Clamp(
                FiniteNonNegativeOrDefault(
                    hoseSegmentAngularLimitDegrees,
                    DefaultHoseSegmentAngularLimitDegrees),
                0f,
                90f);
            hoseSegmentSpring = FiniteNonNegativeOrDefault(
                hoseSegmentSpring,
                DefaultHoseSegmentSpring);
            hoseSegmentDamper = FiniteNonNegativeOrDefault(
                hoseSegmentDamper,
                DefaultHoseSegmentDamper);
            hoseSegmentMaximumForce = FinitePositiveOrDefault(
                hoseSegmentMaximumForce,
                DefaultHoseSegmentMaximumForce);
            hoseSegmentSolverIterations = Mathf.Clamp(
                hoseSegmentSolverIterations,
                DefaultHoseSegmentSolverIterations,
                64);
            hoseSegmentSolverVelocityIterations = Mathf.Clamp(
                hoseSegmentSolverVelocityIterations,
                DefaultHoseSegmentSolverVelocityIterations,
                64);
        }

        private static AnimationCurve SanitizeCurve(AnimationCurve curve)
        {
            if (curve == null || curve.length < 2)
            {
                return CreateDefaultRecoilCurve();
            }

            var keys = curve.keys;
            var changed = curve.preWrapMode != WrapMode.ClampForever ||
                          curve.postWrapMode != WrapMode.ClampForever;
            for (var index = 0; index < keys.Length; index++)
            {
                if (!IsFinite(keys[index].time) || !IsFinite(keys[index].value))
                {
                    return CreateDefaultRecoilCurve();
                }

                var clampedTime = Mathf.Clamp01(keys[index].time);
                var clampedValue = Mathf.Clamp01(keys[index].value);
                changed |= clampedTime != keys[index].time || clampedValue != keys[index].value;
                keys[index].time = clampedTime;
                keys[index].value = clampedValue;
            }

            if (changed)
            {
                curve.keys = keys;
                curve.preWrapMode = WrapMode.ClampForever;
                curve.postWrapMode = WrapMode.ClampForever;
            }

            return curve;
        }

        private static AnimationCurve CopyCurveOrDefault(AnimationCurve source)
        {
            if (source == null)
            {
                return CreateDefaultRecoilCurve();
            }

            var copy = new AnimationCurve(source.keys)
            {
                preWrapMode = source.preWrapMode,
                postWrapMode = source.postWrapMode,
            };
            return copy;
        }

        private static AnimationCurve CreateDefaultRecoilCurve()
        {
            return AnimationCurve.Linear(0f, 0f, 1f, 1f);
        }

        private static float FinitePositiveOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value > 0f ? value : fallback;
        }

        private static float FiniteNonNegativeOrDefault(float value, float fallback)
        {
            return IsFinite(value) && value >= 0f ? value : fallback;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
