using System;
using UnityEngine;

namespace FireCoop.Hose
{
    public static class DeterministicHoseWobble
    {
        public const float MaximumAmplitudeDegrees = 15f;
        public const float MaximumFrequencyHz = 30f;

        private const double FullTurnRadians = Math.PI * 2d;
        private const float MinimumDirectionSqrMagnitude = 0.000001f;

        public static Vector2 SampleAngularOffsetDegrees(
            uint tick,
            ulong nozzleStableId,
            int seed,
            float fixedDeltaTime,
            float frequencyHz,
            float maxAmplitudeDegrees)
        {
            if (!IsFinite(fixedDeltaTime) || fixedDeltaTime <= 0f ||
                !IsFinite(frequencyHz) || frequencyHz <= 0f ||
                !IsFinite(maxAmplitudeDegrees) || maxAmplitudeDegrees <= 0f)
            {
                return Vector2.zero;
            }

            var clampedFrequency = Mathf.Min(frequencyHz, MaximumFrequencyHz);
            var clampedAmplitude = Mathf.Min(maxAmplitudeDegrees, MaximumAmplitudeDegrees);
            var elapsedCycles = (double)tick * fixedDeltaTime * clampedFrequency;
            var wrappedCycles = elapsedCycles - Math.Floor(elapsedCycles);
            var phaseOffset = HashToUnitInterval(nozzleStableId, seed) * FullTurnRadians;
            var phase = wrappedCycles * FullTurnRadians + phaseOffset;

            return new Vector2(
                (float)Math.Sin(phase),
                (float)Math.Cos(phase)) * clampedAmplitude;
        }

        public static Vector3 ApplyToDirection(
            Vector3 forward,
            Vector3 referenceUp,
            uint tick,
            ulong nozzleStableId,
            int seed,
            float fixedDeltaTime,
            float frequencyHz,
            float maxAmplitudeDegrees)
        {
            if (!IsFinite(forward) || forward.sqrMagnitude < MinimumDirectionSqrMagnitude)
            {
                return Vector3.zero;
            }

            var normalizedForward = forward.normalized;
            var normalizedUp = ResolvePerpendicularUp(normalizedForward, referenceUp);
            var right = Vector3.Cross(normalizedUp, normalizedForward).normalized;
            var offsets = SampleAngularOffsetDegrees(
                tick,
                nozzleStableId,
                seed,
                fixedDeltaTime,
                frequencyHz,
                maxAmplitudeDegrees);

            var pitched = Quaternion.AngleAxis(offsets.y, right) * normalizedForward;
            var wobbled = Quaternion.AngleAxis(offsets.x, normalizedUp) * pitched;
            return IsFinite(wobbled) ? wobbled.normalized : normalizedForward;
        }

        private static Vector3 ResolvePerpendicularUp(Vector3 forward, Vector3 referenceUp)
        {
            var up = IsFinite(referenceUp) &&
                     referenceUp.sqrMagnitude >= MinimumDirectionSqrMagnitude
                ? referenceUp.normalized
                : Vector3.up;
            up -= Vector3.Dot(up, forward) * forward;

            if (up.sqrMagnitude < MinimumDirectionSqrMagnitude)
            {
                var fallback = Mathf.Abs(forward.y) < 0.9f ? Vector3.up : Vector3.right;
                up = fallback - Vector3.Dot(fallback, forward) * forward;
            }

            return up.normalized;
        }

        private static double HashToUnitInterval(ulong stableId, int seed)
        {
            var hash = Hash(stableId, unchecked((uint)seed));
            return hash / ((double)uint.MaxValue + 1d);
        }

        private static uint Hash(ulong stableId, uint seed)
        {
            unchecked
            {
                var value = (uint)stableId ^ (uint)(stableId >> 32) ^ seed ^ 0x9E3779B9u;
                value ^= value >> 16;
                value *= 0x7FEB352Du;
                value ^= value >> 15;
                value *= 0x846CA68Bu;
                value ^= value >> 16;
                return value;
            }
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
