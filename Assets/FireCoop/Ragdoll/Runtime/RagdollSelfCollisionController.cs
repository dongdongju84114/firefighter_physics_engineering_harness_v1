using System;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollSelfCollisionController : MonoBehaviour
    {
        [SerializeField]
        private Collider[] avatarColliders = Array.Empty<Collider>();

        private RagdollSelfCollisionUtility.IgnoredPair[] ignoredPairs =
            Array.Empty<RagdollSelfCollisionUtility.IgnoredPair>();

        private void OnEnable()
        {
            Apply();
        }

        private void OnDisable()
        {
            RagdollSelfCollisionUtility.Restore(ignoredPairs);
            ignoredPairs = Array.Empty<RagdollSelfCollisionUtility.IgnoredPair>();
        }

        public void Configure(Collider[] colliders)
        {
            RagdollSelfCollisionUtility.Restore(ignoredPairs);
            avatarColliders = colliders ?? Array.Empty<Collider>();
            ignoredPairs = Array.Empty<RagdollSelfCollisionUtility.IgnoredPair>();
            if (isActiveAndEnabled)
            {
                Apply();
            }
        }

        private void Apply()
        {
            if (ignoredPairs.Length > 0 || avatarColliders.Length < 2)
            {
                return;
            }

            ignoredPairs = RagdollSelfCollisionUtility.IgnoreWithinAvatar(avatarColliders);
        }
    }
}
