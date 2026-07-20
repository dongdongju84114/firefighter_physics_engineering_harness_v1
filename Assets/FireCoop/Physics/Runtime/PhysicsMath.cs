using UnityEngine;

namespace FireCoop.Physics
{
    public static class PhysicsMath
    {
        public static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        public static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        public static bool IsFinite(Quaternion value)
        {
            var sqrMagnitude = value.x * value.x +
                               value.y * value.y +
                               value.z * value.z +
                               value.w * value.w;
            return IsFinite(value.x) &&
                   IsFinite(value.y) &&
                   IsFinite(value.z) &&
                   IsFinite(value.w) &&
                   sqrMagnitude > 0.000001f;
        }
    }
}
