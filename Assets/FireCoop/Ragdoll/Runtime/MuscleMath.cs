using UnityEngine;

namespace FireCoop.Ragdoll
{
    public static class MuscleMath
    {
        public static void CalculateDrive(
            float naturalFrequencyHz,
            float dampingRatio,
            out float spring,
            out float damper)
        {
            var angularFrequency = 2f * Mathf.PI * Mathf.Max(0f, naturalFrequencyHz);
            spring = angularFrequency * angularFrequency;
            damper = 2f * Mathf.Max(0f, dampingRatio) * angularFrequency;
        }
    }
}
