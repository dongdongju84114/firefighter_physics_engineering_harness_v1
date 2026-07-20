using System.Collections.Generic;
using FireCoop.Core.Ragdoll;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollGroundContactSensor : MonoBehaviour, IGroundContactSource
    {
        [SerializeField, Range(0f, 1f)]
        private float minimumGroundDot = 0.5f;

        private readonly HashSet<Collider> groundedColliders = new HashSet<Collider>();
        private Vector3 groundNormal = Vector3.up;

        public bool IsGrounded => groundedColliders.Count > 0;
        public Vector3 GroundNormal => groundNormal;

        private void OnDisable()
        {
            groundedColliders.Clear();
            groundNormal = Vector3.up;
        }

        private void OnCollisionEnter(Collision collision)
        {
            RefreshCollision(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            RefreshCollision(collision);
        }

        private void OnCollisionExit(Collision collision)
        {
            groundedColliders.Remove(collision.collider);
            if (groundedColliders.Count == 0)
            {
                groundNormal = Vector3.up;
            }
        }

        private void RefreshCollision(Collision collision)
        {
            var bestNormal = Vector3.zero;
            var bestDot = minimumGroundDot;
            for (var i = 0; i < collision.contactCount; i++)
            {
                var normal = collision.GetContact(i).normal;
                var dot = Vector3.Dot(normal, Vector3.up);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestNormal = normal;
                }
            }

            if (bestNormal.sqrMagnitude > 0.000001f)
            {
                groundedColliders.Add(collision.collider);
                groundNormal = bestNormal.normalized;
                return;
            }

            groundedColliders.Remove(collision.collider);
            if (groundedColliders.Count == 0)
            {
                groundNormal = Vector3.up;
            }
        }
    }
}
