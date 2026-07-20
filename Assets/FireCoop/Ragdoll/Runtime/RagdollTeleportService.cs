using System;
using System.Collections.Generic;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollTeleportService : MonoBehaviour
    {
        private const int OverlapBufferSize = 64;

        [SerializeField]
        private RagdollRigRuntime rigRuntime;

        [SerializeField]
        private AnimationPoseCapture poseCapture;

        [SerializeField]
        private LayerMask blockingLayers = ~0;

        private readonly Collider[] overlapBuffer = new Collider[OverlapBufferSize];
        private readonly HashSet<Collider> ownColliders = new HashSet<Collider>();
        private Vector3[] originalPositions = Array.Empty<Vector3>();
        private Quaternion[] originalRotations = Array.Empty<Quaternion>();
        private Vector3[] originalVelocities = Array.Empty<Vector3>();
        private Vector3[] originalAngularVelocities = Array.Empty<Vector3>();
        private Vector3[] destinationPositions = Array.Empty<Vector3>();
        private Quaternion[] destinationRotations = Array.Empty<Quaternion>();

        private void Awake()
        {
            InitializeBuffers();
        }

        public void Configure(RagdollRigRuntime runtime, AnimationPoseCapture capture = null)
        {
            rigRuntime = runtime;
            poseCapture = capture;
            InitializeBuffers();
        }

        public bool TryTeleport(in RagdollTeleportRequest request)
        {
            if (rigRuntime == null ||
                !rigRuntime.IsInitialized ||
                !PhysicsMath.IsFinite(request.RootPosition) ||
                !PhysicsMath.IsFinite(request.RootRotation))
            {
                return false;
            }

            var bones = rigRuntime.Bones;
            var rootBody = rigRuntime.RootBody;
            if (rootBody == null || destinationPositions.Length != bones.Length)
            {
                return false;
            }

            var deltaRotation = request.RootRotation.normalized * Quaternion.Inverse(rootBody.rotation);
            for (var i = 0; i < bones.Length; i++)
            {
                var body = bones[i].Body;
                originalPositions[i] = body.position;
                originalRotations[i] = body.rotation;
                originalVelocities[i] = body.linearVelocity;
                originalAngularVelocities[i] = body.angularVelocity;
                destinationPositions[i] = request.RootPosition + deltaRotation * (body.position - rootBody.position);
                destinationRotations[i] = deltaRotation * body.rotation;
            }

            if (!DestinationIsClear(rootBody, request.RootPosition, request.RootRotation))
            {
                return false;
            }

            for (var i = 0; i < bones.Length; i++)
            {
                var body = bones[i].Body;
                body.position = destinationPositions[i];
                body.rotation = destinationRotations[i];
                if (request.PreserveVelocity)
                {
                    body.linearVelocity = deltaRotation * originalVelocities[i];
                    body.angularVelocity = deltaRotation * originalAngularVelocities[i];
                }
                else
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }

            poseCapture?.CaptureNow();
            UnityEngine.Physics.SyncTransforms();
            return true;
        }

        private void InitializeBuffers()
        {
            ownColliders.Clear();
            if (rigRuntime == null || !rigRuntime.IsInitialized)
            {
                return;
            }

            var bones = rigRuntime.Bones;
            originalPositions = new Vector3[bones.Length];
            originalRotations = new Quaternion[bones.Length];
            originalVelocities = new Vector3[bones.Length];
            originalAngularVelocities = new Vector3[bones.Length];
            destinationPositions = new Vector3[bones.Length];
            destinationRotations = new Quaternion[bones.Length];

            for (var i = 0; i < bones.Length; i++)
            {
                var colliders = bones[i].Body.GetComponentsInChildren<Collider>(true);
                for (var j = 0; j < colliders.Length; j++)
                {
                    ownColliders.Add(colliders[j]);
                }
            }
        }

        private bool DestinationIsClear(Rigidbody rootBody, Vector3 rootPosition, Quaternion rootRotation)
        {
            var rootCollider = rootBody.GetComponent<Collider>();
            var extents = rootCollider != null ? rootCollider.bounds.extents : Vector3.one * 0.25f;
            var hitCount = UnityEngine.Physics.OverlapBoxNonAlloc(
                rootPosition,
                extents * 0.9f,
                overlapBuffer,
                rootRotation,
                blockingLayers,
                QueryTriggerInteraction.Ignore);

            for (var i = 0; i < hitCount; i++)
            {
                if (overlapBuffer[i] != null && !ownColliders.Contains(overlapBuffer[i]))
                {
                    return false;
                }
            }

            return hitCount < overlapBuffer.Length;
        }
    }
}
