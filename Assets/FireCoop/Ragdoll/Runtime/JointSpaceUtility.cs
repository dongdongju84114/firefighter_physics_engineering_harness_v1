using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public readonly struct JointSpaceCache
    {
        public Quaternion BindLocalRotation { get; }
        public Quaternion JointSpace { get; }

        public JointSpaceCache(Quaternion bindLocalRotation, Quaternion jointSpace)
        {
            BindLocalRotation = bindLocalRotation;
            JointSpace = jointSpace;
        }
    }

    public static class JointSpaceUtility
    {
        private const float AxisMinimumSqrMagnitude = 0.000001f;
        private const float MaximumAxisDot = 0.999f;

        public static bool TryCreateCache(
            Quaternion bindLocalRotation,
            Vector3 axis,
            Vector3 secondaryAxis,
            out JointSpaceCache cache)
        {
            cache = default;
            if (!PhysicsMath.IsFinite(bindLocalRotation) ||
                !PhysicsMath.IsFinite(axis) ||
                !PhysicsMath.IsFinite(secondaryAxis) ||
                axis.sqrMagnitude < AxisMinimumSqrMagnitude ||
                secondaryAxis.sqrMagnitude < AxisMinimumSqrMagnitude)
            {
                return false;
            }

            axis.Normalize();
            secondaryAxis.Normalize();
            if (Mathf.Abs(Vector3.Dot(axis, secondaryAxis)) > MaximumAxisDot)
            {
                return false;
            }

            var jointSpace = Quaternion.LookRotation(axis, secondaryAxis);
            if (!PhysicsMath.IsFinite(jointSpace))
            {
                return false;
            }

            cache = new JointSpaceCache(bindLocalRotation.normalized, jointSpace.normalized);
            return true;
        }

        public static bool TryGetTargetRotation(
            in JointSpaceCache cache,
            Quaternion targetLocalRotation,
            out Quaternion targetRotation)
        {
            targetRotation = Quaternion.identity;
            if (!PhysicsMath.IsFinite(cache.BindLocalRotation) ||
                !PhysicsMath.IsFinite(cache.JointSpace) ||
                !PhysicsMath.IsFinite(targetLocalRotation))
            {
                return false;
            }

            var jointSpaceInverse = Quaternion.Inverse(cache.JointSpace);
            targetRotation = jointSpaceInverse *
                             (cache.BindLocalRotation * Quaternion.Inverse(targetLocalRotation.normalized)) *
                             cache.JointSpace;
            targetRotation.Normalize();
            return PhysicsMath.IsFinite(targetRotation);
        }
    }
}
