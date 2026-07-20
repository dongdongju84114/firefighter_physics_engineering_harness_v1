using UnityEngine;

namespace FireCoop.Networking
{
    [CreateAssetMenu(
        fileName = "NetworkPhysicsProfile",
        menuName = "FireCoop/Networking/Network Physics Profile")]
    public sealed class NetworkPhysicsProfile : ScriptableObject
    {
        public const int DefaultPhysicsRateHz = 60;
        public const int DefaultCommandSendRateHz = 60;
        public const int DefaultSnapshotSendRateHz = 20;
        public const int DefaultSurfaceSendRateHz = 10;
        public const float DefaultInterpolationDelaySeconds = 0.1f;
        public const float DefaultMaximumCommandAgeSeconds = 0.3f;
        public const int DefaultMaximumFutureCommandTicks = 2;
        public const int DefaultSnapshotBufferCapacity = 32;
        public const float DefaultTeleportDistanceThreshold = 3f;
        public const float DefaultTeleportAngleThreshold = 55f;
        public const float DefaultPendingStateTimeoutSeconds = 2f;
        public const float DefaultSurfaceDeltaThreshold = 0.02f;
        public const float DefaultRootPositionRange = 512f;
        public const float DefaultRootPositionPrecision = 0.01f;
        public const float DefaultLinearVelocityRange = 64f;
        public const float DefaultLinearVelocityPrecision = 0.005f;
        public const float DefaultAngularVelocityRange = 128f;
        public const float DefaultAngularVelocityPrecision = 0.005f;
        public const float DefaultGripAnchorRange = 16f;
        public const float DefaultGripAnchorPrecision = 0.001f;
        public const int DefaultMaximumRagdollBones = 64;
        public const int DefaultMaximumPitchMagnitude = 16384;

        private const float MinimumPositiveValue = 0.000001f;

        [Header("Rates")]
        [SerializeField, Range(1, 240)]
        private int physicsRateHz = DefaultPhysicsRateHz;

        [SerializeField, Range(1, 240)]
        private int commandSendRateHz = DefaultCommandSendRateHz;

        [SerializeField, Range(1, 120)]
        private int snapshotSendRateHz = DefaultSnapshotSendRateHz;

        [SerializeField, Range(1, 60)]
        private int surfaceSendRateHz = DefaultSurfaceSendRateHz;

        [Header("Validation And Smoothing")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float interpolationDelaySeconds = DefaultInterpolationDelaySeconds;

        [SerializeField, Min(MinimumPositiveValue)]
        private float maximumCommandAgeSeconds = DefaultMaximumCommandAgeSeconds;

        [SerializeField, Min(0)]
        private int maximumFutureCommandTicks = DefaultMaximumFutureCommandTicks;

        [SerializeField, Range(2, 256)]
        private int snapshotBufferCapacity = DefaultSnapshotBufferCapacity;

        [SerializeField, Min(MinimumPositiveValue)]
        private float teleportDistanceThreshold = DefaultTeleportDistanceThreshold;

        [SerializeField, Range(MinimumPositiveValue, 180f)]
        private float teleportAngleThreshold = DefaultTeleportAngleThreshold;

        [SerializeField, Min(MinimumPositiveValue)]
        private float pendingStateTimeoutSeconds = DefaultPendingStateTimeoutSeconds;

        [SerializeField, Range(MinimumPositiveValue, 1f)]
        private float surfaceDeltaThreshold = DefaultSurfaceDeltaThreshold;

        [Header("Snapshot Quantization")]
        [SerializeField, Min(MinimumPositiveValue)]
        private float rootPositionRange = DefaultRootPositionRange;

        [SerializeField, Min(MinimumPositiveValue)]
        private float rootPositionPrecision = DefaultRootPositionPrecision;

        [SerializeField, Min(MinimumPositiveValue)]
        private float linearVelocityRange = DefaultLinearVelocityRange;

        [SerializeField, Min(MinimumPositiveValue)]
        private float linearVelocityPrecision = DefaultLinearVelocityPrecision;

        [SerializeField, Min(MinimumPositiveValue)]
        private float angularVelocityRange = DefaultAngularVelocityRange;

        [SerializeField, Min(MinimumPositiveValue)]
        private float angularVelocityPrecision = DefaultAngularVelocityPrecision;

        [SerializeField, Min(MinimumPositiveValue)]
        private float gripAnchorRange = DefaultGripAnchorRange;

        [SerializeField, Min(MinimumPositiveValue)]
        private float gripAnchorPrecision = DefaultGripAnchorPrecision;

        [SerializeField, Range(1, 96)]
        private int maximumRagdollBones = DefaultMaximumRagdollBones;

        [SerializeField, Range(1, short.MaxValue)]
        private int maximumPitchMagnitude = DefaultMaximumPitchMagnitude;

        public int PhysicsRateHz => physicsRateHz;
        public int CommandSendRateHz => commandSendRateHz;
        public int SnapshotSendRateHz => snapshotSendRateHz;
        public int SurfaceSendRateHz => surfaceSendRateHz;
        public float InterpolationDelaySeconds => interpolationDelaySeconds;
        public int InterpolationDelayTicks => Mathf.Max(
            1,
            Mathf.CeilToInt(interpolationDelaySeconds * physicsRateHz));
        public float MaximumCommandAgeSeconds => maximumCommandAgeSeconds;
        public uint MaximumCommandAgeTicks => (uint)Mathf.Max(
            1,
            Mathf.CeilToInt(maximumCommandAgeSeconds * physicsRateHz));
        public uint MaximumFutureCommandTicks => (uint)maximumFutureCommandTicks;
        public uint MinimumTicksBetweenCommands => (uint)Mathf.Max(
            1,
            Mathf.CeilToInt((float)physicsRateHz / commandSendRateHz));
        public int SnapshotBufferCapacity => snapshotBufferCapacity;
        public float TeleportDistanceThreshold => teleportDistanceThreshold;
        public float TeleportAngleThreshold => teleportAngleThreshold;
        public float PendingStateTimeoutSeconds => pendingStateTimeoutSeconds;
        public float SurfaceDeltaThreshold => surfaceDeltaThreshold;
        public float RootPositionRange => rootPositionRange;
        public float RootPositionPrecision => rootPositionPrecision;
        public float LinearVelocityRange => linearVelocityRange;
        public float LinearVelocityPrecision => linearVelocityPrecision;
        public float AngularVelocityRange => angularVelocityRange;
        public float AngularVelocityPrecision => angularVelocityPrecision;
        public float GripAnchorRange => gripAnchorRange;
        public float GripAnchorPrecision => gripAnchorPrecision;
        public int MaximumRagdollBones => maximumRagdollBones;
        public int MaximumPitchMagnitude => maximumPitchMagnitude;

        public void ConfigureForTests(
            int physicsRate = DefaultPhysicsRateHz,
            int commandRate = DefaultCommandSendRateHz,
            int snapshotRate = DefaultSnapshotSendRateHz,
            int surfaceRate = DefaultSurfaceSendRateHz,
            float interpolationDelay = DefaultInterpolationDelaySeconds,
            float commandAge = DefaultMaximumCommandAgeSeconds,
            int futureCommandTicks = DefaultMaximumFutureCommandTicks,
            int bufferCapacity = DefaultSnapshotBufferCapacity,
            float teleportDistance = DefaultTeleportDistanceThreshold,
            float teleportAngle = DefaultTeleportAngleThreshold,
            float pendingTimeout = DefaultPendingStateTimeoutSeconds,
            float surfaceThreshold = DefaultSurfaceDeltaThreshold,
            float positionRange = DefaultRootPositionRange,
            float positionPrecision = DefaultRootPositionPrecision,
            float linearRange = DefaultLinearVelocityRange,
            float linearPrecision = DefaultLinearVelocityPrecision,
            float angularRange = DefaultAngularVelocityRange,
            float angularPrecision = DefaultAngularVelocityPrecision,
            float anchorRange = DefaultGripAnchorRange,
            float anchorPrecision = DefaultGripAnchorPrecision,
            int ragdollBones = DefaultMaximumRagdollBones,
            int pitchMagnitude = DefaultMaximumPitchMagnitude)
        {
            physicsRateHz = physicsRate;
            commandSendRateHz = commandRate;
            snapshotSendRateHz = snapshotRate;
            surfaceSendRateHz = surfaceRate;
            interpolationDelaySeconds = interpolationDelay;
            maximumCommandAgeSeconds = commandAge;
            maximumFutureCommandTicks = futureCommandTicks;
            snapshotBufferCapacity = bufferCapacity;
            teleportDistanceThreshold = teleportDistance;
            teleportAngleThreshold = teleportAngle;
            pendingStateTimeoutSeconds = pendingTimeout;
            surfaceDeltaThreshold = surfaceThreshold;
            rootPositionRange = positionRange;
            rootPositionPrecision = positionPrecision;
            linearVelocityRange = linearRange;
            linearVelocityPrecision = linearPrecision;
            angularVelocityRange = angularRange;
            angularVelocityPrecision = angularPrecision;
            gripAnchorRange = anchorRange;
            gripAnchorPrecision = anchorPrecision;
            maximumRagdollBones = ragdollBones;
            maximumPitchMagnitude = pitchMagnitude;
            Sanitize();
        }

        public bool IsValid(out string diagnosticCode)
        {
            if (!IsFinitePositive(interpolationDelaySeconds) ||
                !IsFinitePositive(maximumCommandAgeSeconds) ||
                !IsFinitePositive(teleportDistanceThreshold) ||
                !IsFinitePositive(teleportAngleThreshold) ||
                !IsFinitePositive(pendingStateTimeoutSeconds) ||
                !IsFinitePositive(surfaceDeltaThreshold) ||
                !IsFinitePositive(rootPositionRange) ||
                !IsFinitePositive(rootPositionPrecision) ||
                !IsFinitePositive(linearVelocityRange) ||
                !IsFinitePositive(linearVelocityPrecision) ||
                !IsFinitePositive(angularVelocityRange) ||
                !IsFinitePositive(angularVelocityPrecision) ||
                !IsFinitePositive(gripAnchorRange) ||
                !IsFinitePositive(gripAnchorPrecision))
            {
                diagnosticCode = "NETWORK_PROFILE_NON_FINITE_OR_NON_POSITIVE";
                return false;
            }

            if (physicsRateHz <= 0 ||
                commandSendRateHz <= 0 ||
                commandSendRateHz > physicsRateHz ||
                snapshotSendRateHz <= 0 ||
                snapshotSendRateHz > physicsRateHz ||
                surfaceSendRateHz <= 0 ||
                surfaceSendRateHz > snapshotSendRateHz ||
                maximumFutureCommandTicks < 0 ||
                snapshotBufferCapacity < 2 ||
                maximumRagdollBones < 1 ||
                maximumRagdollBones > FireCoop.Core.Networking.NetworkProtocol.MaximumRagdollBones ||
                maximumPitchMagnitude < 1 ||
                maximumPitchMagnitude > short.MaxValue)
            {
                diagnosticCode = "NETWORK_PROFILE_RANGE_INVALID";
                return false;
            }

            diagnosticCode = string.Empty;
            return true;
        }

        private void OnEnable()
        {
            Sanitize();
        }

        private void OnValidate()
        {
            Sanitize();
        }

        private void Sanitize()
        {
            physicsRateHz = Mathf.Clamp(physicsRateHz, 1, 240);
            commandSendRateHz = Mathf.Clamp(commandSendRateHz, 1, physicsRateHz);
            snapshotSendRateHz = Mathf.Clamp(snapshotSendRateHz, 1, physicsRateHz);
            surfaceSendRateHz = Mathf.Clamp(surfaceSendRateHz, 1, snapshotSendRateHz);
            interpolationDelaySeconds = PositiveOrDefault(
                interpolationDelaySeconds,
                DefaultInterpolationDelaySeconds);
            maximumCommandAgeSeconds = PositiveOrDefault(
                maximumCommandAgeSeconds,
                DefaultMaximumCommandAgeSeconds);
            maximumFutureCommandTicks = Mathf.Max(0, maximumFutureCommandTicks);
            snapshotBufferCapacity = Mathf.Clamp(snapshotBufferCapacity, 2, 256);
            teleportDistanceThreshold = PositiveOrDefault(
                teleportDistanceThreshold,
                DefaultTeleportDistanceThreshold);
            teleportAngleThreshold = Mathf.Clamp(
                PositiveOrDefault(teleportAngleThreshold, DefaultTeleportAngleThreshold),
                MinimumPositiveValue,
                180f);
            pendingStateTimeoutSeconds = PositiveOrDefault(
                pendingStateTimeoutSeconds,
                DefaultPendingStateTimeoutSeconds);
            surfaceDeltaThreshold = Mathf.Clamp(
                PositiveOrDefault(surfaceDeltaThreshold, DefaultSurfaceDeltaThreshold),
                MinimumPositiveValue,
                1f);
            rootPositionRange = PositiveOrDefault(
                rootPositionRange,
                DefaultRootPositionRange);
            rootPositionPrecision = PositiveOrDefault(
                rootPositionPrecision,
                DefaultRootPositionPrecision);
            linearVelocityRange = PositiveOrDefault(
                linearVelocityRange,
                DefaultLinearVelocityRange);
            linearVelocityPrecision = PositiveOrDefault(
                linearVelocityPrecision,
                DefaultLinearVelocityPrecision);
            angularVelocityRange = PositiveOrDefault(
                angularVelocityRange,
                DefaultAngularVelocityRange);
            angularVelocityPrecision = PositiveOrDefault(
                angularVelocityPrecision,
                DefaultAngularVelocityPrecision);
            gripAnchorRange = PositiveOrDefault(gripAnchorRange, DefaultGripAnchorRange);
            gripAnchorPrecision = PositiveOrDefault(
                gripAnchorPrecision,
                DefaultGripAnchorPrecision);
            maximumRagdollBones = Mathf.Clamp(
                maximumRagdollBones,
                1,
                FireCoop.Core.Networking.NetworkProtocol.MaximumRagdollBones);
            maximumPitchMagnitude = Mathf.Clamp(maximumPitchMagnitude, 1, short.MaxValue);
        }

        private static float PositiveOrDefault(float value, float fallback)
        {
            return IsFinitePositive(value) ? value : fallback;
        }

        private static bool IsFinitePositive(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value > 0f;
        }
    }
}
