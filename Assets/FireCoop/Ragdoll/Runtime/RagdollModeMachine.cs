using FireCoop.Core.Ragdoll;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollModeMachine
    {
        private float recoveryElapsed;
        private float recoveryDuration = 0.75f;

        public RagdollMode Mode { get; private set; } = RagdollMode.Disabled;
        public float DriveMultiplier { get; private set; }

        public void SetRecoveryDuration(float value)
        {
            recoveryDuration = Mathf.Max(0.01f, value);
        }

        public void Request(RagdollMode requestedMode)
        {
            if (requestedMode == RagdollMode.Active && Mode == RagdollMode.Limp)
            {
                Mode = RagdollMode.Recovering;
                recoveryElapsed = 0f;
                DriveMultiplier = 0f;
                return;
            }

            Mode = requestedMode;
            recoveryElapsed = 0f;
            DriveMultiplier = requestedMode == RagdollMode.Active ? 1f : 0f;
        }

        public void Tick(float deltaTime)
        {
            if (Mode != RagdollMode.Recovering)
            {
                return;
            }

            recoveryElapsed += Mathf.Max(0f, deltaTime);
            DriveMultiplier = Mathf.Clamp01(recoveryElapsed / recoveryDuration);
            if (DriveMultiplier >= 1f)
            {
                Mode = RagdollMode.Active;
            }
        }
    }
}
