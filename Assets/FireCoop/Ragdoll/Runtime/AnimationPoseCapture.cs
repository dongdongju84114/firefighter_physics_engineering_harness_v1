using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class AnimationPoseCapture : MonoBehaviour
    {
        [SerializeField]
        private RagdollRigRuntime rigRuntime;

        private AnimationPoseBuffer poseBuffer;

        public AnimationPoseBuffer PoseBuffer => poseBuffer;

        private void Awake()
        {
            Initialize();
        }

        private void LateUpdate()
        {
            CaptureNow();
        }

        public bool Initialize()
        {
            if (rigRuntime == null || !rigRuntime.IsInitialized)
            {
                return false;
            }

            poseBuffer = new AnimationPoseBuffer(rigRuntime.Bones.Length);
            return CaptureNow();
        }

        public void Configure(RagdollRigRuntime runtime)
        {
            rigRuntime = runtime;
        }

        public bool CaptureNow()
        {
            return poseBuffer != null && poseBuffer.Capture(rigRuntime.Bones);
        }
    }
}
