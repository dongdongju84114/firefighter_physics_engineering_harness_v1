using UnityEngine;

namespace FireCoop.Ragdoll
{
    [CreateAssetMenu(menuName = "FireCoop/Ragdoll/Bone Drive Profile", fileName = "BoneDriveProfile")]
    public sealed class BoneDriveProfile : ScriptableObject
    {
        [SerializeField, Min(0.1f)]
        private float naturalFrequencyHz = 4.5f;

        [SerializeField, Range(0.1f, 2f)]
        private float dampingRatio = 1f;

        [SerializeField, Min(0f)]
        private float maximumTorque = 1500f;

        [SerializeField, Range(0f, 1f)]
        private float muscleWeight = 1f;

        public float NaturalFrequencyHz => naturalFrequencyHz;
        public float DampingRatio => dampingRatio;
        public float MaximumTorque => maximumTorque;
        public float MuscleWeight => muscleWeight;

        public void Configure(float frequencyHz, float damping, float maxTorque, float weight = 1f)
        {
            naturalFrequencyHz = Mathf.Max(0.1f, frequencyHz);
            dampingRatio = Mathf.Clamp(damping, 0.1f, 2f);
            maximumTorque = Mathf.Max(0f, maxTorque);
            muscleWeight = Mathf.Clamp01(weight);
        }

        private void OnValidate()
        {
            naturalFrequencyHz = Mathf.Max(0.1f, naturalFrequencyHz);
            dampingRatio = Mathf.Clamp(dampingRatio, 0.1f, 2f);
            maximumTorque = Mathf.Max(0f, maximumTorque);
            muscleWeight = Mathf.Clamp01(muscleWeight);
        }
    }
}
