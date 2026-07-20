using UnityEngine;

namespace FireCoop.Ragdoll
{
    [CreateAssetMenu(menuName = "FireCoop/Ragdoll/Tuning Profile", fileName = "RagdollTuningProfile")]
    public sealed class RagdollTuningProfile : ScriptableObject
    {
        [SerializeField]
        private string profileVersion = "step1-v1";

        [Header("Simulation")]
        [SerializeField, Min(0.001f)]
        private float expectedFixedStep = 1f / 60f;

        [SerializeField, Range(0f, 1f)]
        private float globalMuscleWeight = 1f;

        [SerializeField, Min(0.01f)]
        private float recoveryDuration = 0.75f;

        [Header("Drive Starting Ranges")]
        [SerializeField]
        private Vector2 limbFrequencyRangeHz = new Vector2(3.5f, 5f);

        [SerializeField]
        private Vector2 coreFrequencyRangeHz = new Vector2(5f, 6.5f);

        [SerializeField]
        private Vector2 dampingRatioRange = new Vector2(0.9f, 1.1f);

        [SerializeField, Min(0f)]
        private float finiteMaximumTorque = 1500f;

        [Header("Rigidbody")]
        [SerializeField, Min(1)]
        private int solverIterations = 16;

        [SerializeField, Min(1)]
        private int solverVelocityIterations = 8;

        [SerializeField, Min(0f)]
        private float maximumAngularVelocity = 25f;

        [SerializeField, Min(0f)]
        private float maximumDepenetrationVelocity = 4f;

        [Header("Balance and Locomotion")]
        [SerializeField, Min(0f)]
        private float balanceStrength = 180f;

        [SerializeField, Min(0f)]
        private float balanceDamping = 18f;

        [SerializeField, Min(0f)]
        private float maximumBalanceTorque = 600f;

        [SerializeField, Min(0f)]
        private float locomotionGain = 80f;

        [SerializeField, Min(0f)]
        private float maximumLocomotionForce = 1000f;

        [SerializeField, Range(0f, 1f)]
        private float airborneControlMultiplier = 0.2f;

        public float ExpectedFixedStep => expectedFixedStep;
        public string ProfileVersion => profileVersion;
        public float GlobalMuscleWeight => globalMuscleWeight;
        public float RecoveryDuration => recoveryDuration;
        public Vector2 LimbFrequencyRangeHz => limbFrequencyRangeHz;
        public Vector2 CoreFrequencyRangeHz => coreFrequencyRangeHz;
        public Vector2 DampingRatioRange => dampingRatioRange;
        public float FiniteMaximumTorque => finiteMaximumTorque;
        public int SolverIterations => solverIterations;
        public int SolverVelocityIterations => solverVelocityIterations;
        public float MaximumAngularVelocity => maximumAngularVelocity;
        public float MaximumDepenetrationVelocity => maximumDepenetrationVelocity;
        public float BalanceStrength => balanceStrength;
        public float BalanceDamping => balanceDamping;
        public float MaximumBalanceTorque => maximumBalanceTorque;
        public float LocomotionGain => locomotionGain;
        public float MaximumLocomotionForce => maximumLocomotionForce;
        public float AirborneControlMultiplier => airborneControlMultiplier;

        private void OnValidate()
        {
            expectedFixedStep = Mathf.Max(0.001f, expectedFixedStep);
            globalMuscleWeight = Mathf.Clamp01(globalMuscleWeight);
            recoveryDuration = Mathf.Max(0.01f, recoveryDuration);
            maximumAngularVelocity = Mathf.Max(0f, maximumAngularVelocity);
            maximumDepenetrationVelocity = Mathf.Max(0f, maximumDepenetrationVelocity);
        }
    }
}
