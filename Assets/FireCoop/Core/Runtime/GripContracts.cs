using UnityEngine;

namespace FireCoop.Core.Interaction
{
    public enum HandSide : byte
    {
        Left,
        Right,
    }

    public enum GripState : byte
    {
        Idle,
        Seeking,
        LatchedPrimary,
        LatchedSecondary,
        Releasing,
        Cooldown,
    }

    public enum GripReleaseReason : byte
    {
        None,
        IntentReleased,
        ValidationRejected,
        TargetInvalid,
        StaminaDepleted,
        Overload,
        DistanceExceeded,
        SevereAnchorError,
        AuthorityLost,
        NonFiniteTelemetry,
        ConstraintMissing,
        SelfTarget,
        LayerRejected,
        LineOfSightBlocked,
        MassExceeded,
        PolicyRejected,
        ExclusiveLeaseDenied,
        ExclusiveTargetOccupied = ExclusiveLeaseDenied,
        Disabled,
    }

    public readonly struct GripIntent
    {
        public bool Held { get; }
        public bool Pressed { get; }
        public bool Released { get; }
        public uint Sequence { get; }

        public GripIntent(bool held, bool pressed, bool released, uint sequence)
        {
            Held = held;
            Pressed = pressed;
            Released = released;
            Sequence = sequence;
        }
    }

    public readonly struct GripQuery
    {
        public HandSide Hand { get; }
        public Rigidbody HandBody { get; }
        public Vector3 WorldAnchor { get; }
        public Vector3 AimDirection { get; }
        public float MaxDistance { get; }
        public int LayerMask { get; }
        public uint Tick { get; }

        public GripQuery(
            HandSide hand,
            Rigidbody handBody,
            Vector3 worldAnchor,
            Vector3 aimDirection,
            float maxDistance,
            int layerMask,
            uint tick)
        {
            Hand = hand;
            HandBody = handBody;
            WorldAnchor = worldAnchor;
            AimDirection = aimDirection;
            MaxDistance = maxDistance;
            LayerMask = layerMask;
            Tick = tick;
        }
    }

    public readonly struct GripCandidate
    {
        public ulong StableTargetId { get; }
        public Rigidbody ConnectedBody { get; }
        public Collider Collider { get; }
        public int ColliderId { get; }
        public int SubtargetId { get; }
        public Vector3 WorldPoint { get; }
        public Vector3 WorldNormal { get; }
        public Vector3 LocalAnchor { get; }
        public int Priority { get; }
        public float Distance { get; }
        public float Alignment { get; }
        public float ForceMultiplier { get; }
        public float TorqueMultiplier { get; }
        public ulong ConstraintGroupId { get; }

        public bool IsStaticWorld => ConnectedBody == null;

        public GripCandidate(
            ulong stableTargetId,
            Rigidbody connectedBody,
            Collider collider,
            int colliderId,
            int subtargetId,
            Vector3 worldPoint,
            Vector3 worldNormal,
            Vector3 localAnchor,
            int priority,
            float distance,
            float alignment,
            float forceMultiplier,
            float torqueMultiplier,
            ulong constraintGroupId)
        {
            StableTargetId = stableTargetId;
            ConnectedBody = connectedBody;
            Collider = collider;
            ColliderId = colliderId;
            SubtargetId = subtargetId;
            WorldPoint = worldPoint;
            WorldNormal = worldNormal;
            LocalAnchor = localAnchor;
            Priority = priority;
            Distance = distance;
            Alignment = alignment;
            ForceMultiplier = forceMultiplier;
            TorqueMultiplier = torqueMultiplier;
            ConstraintGroupId = constraintGroupId;
        }
    }

    public readonly struct GripPolicy
    {
        public bool AllowLeftHand { get; }
        public bool AllowRightHand { get; }
        public bool AllowStaticWorld { get; }
        public bool AllowKinematic { get; }
        public bool Exclusive { get; }
        public bool IgnoreHandCollision { get; }
        public float MaxMass { get; }
        public int Priority { get; }
        public float ForceMultiplier { get; }
        public float TorqueMultiplier { get; }

        public static GripPolicy Default => new GripPolicy(
            true,
            true,
            true,
            false,
            false,
            true,
            50f,
            0,
            1f,
            1f);

        public GripPolicy(
            bool allowLeftHand,
            bool allowRightHand,
            bool allowStaticWorld,
            bool allowKinematic,
            bool exclusive,
            bool ignoreHandCollision,
            float maxMass,
            int priority,
            float forceMultiplier,
            float torqueMultiplier)
        {
            AllowLeftHand = allowLeftHand;
            AllowRightHand = allowRightHand;
            AllowStaticWorld = allowStaticWorld;
            AllowKinematic = allowKinematic;
            Exclusive = exclusive;
            IgnoreHandCollision = ignoreHandCollision;
            MaxMass = maxMass;
            Priority = priority;
            ForceMultiplier = forceMultiplier;
            TorqueMultiplier = torqueMultiplier;
        }

        public bool AllowsHand(HandSide hand)
        {
            return hand == HandSide.Left ? AllowLeftHand : AllowRightHand;
        }
    }

    public readonly struct GripEvent
    {
        public HandSide Hand { get; }
        public GripState PreviousState { get; }
        public GripState State { get; }
        public GripReleaseReason ReleaseReason { get; }
        public ulong StableTargetId { get; }
        public uint Tick { get; }

        public GripEvent(
            HandSide hand,
            GripState previousState,
            GripState state,
            GripReleaseReason releaseReason,
            ulong stableTargetId,
            uint tick)
        {
            Hand = hand;
            PreviousState = previousState;
            State = state;
            ReleaseReason = releaseReason;
            StableTargetId = stableTargetId;
            Tick = tick;
        }
    }

    public readonly struct GripTelemetry
    {
        public ulong StableTargetId { get; }
        public Vector3 CurrentForce { get; }
        public Vector3 CurrentTorque { get; }
        public float AnchorError { get; }
        public float Load01 { get; }
        public float Stamina { get; }
        public int OverloadConsecutiveTicks { get; }
        public int SevereErrorConsecutiveTicks { get; }
        public bool HasFiniteState { get; }

        public GripTelemetry(
            ulong stableTargetId,
            Vector3 currentForce,
            Vector3 currentTorque,
            float anchorError,
            float load01,
            float stamina,
            int overloadConsecutiveTicks,
            int severeErrorConsecutiveTicks,
            bool hasFiniteState)
        {
            StableTargetId = stableTargetId;
            CurrentForce = currentForce;
            CurrentTorque = currentTorque;
            AnchorError = anchorError;
            Load01 = load01;
            Stamina = stamina;
            OverloadConsecutiveTicks = overloadConsecutiveTicks;
            SevereErrorConsecutiveTicks = severeErrorConsecutiveTicks;
            HasFiniteState = hasFiniteState;
        }
    }

    public interface IGrippable
    {
        ulong StableId { get; }
        GripPolicy Policy { get; }

        bool TryGetGripCandidate(in GripQuery query, out GripCandidate candidate);
        void NotifyGripEvent(in GripEvent gripEvent);
    }

    public interface IGripController
    {
        HandSide Hand { get; }
        GripState State { get; }
        GripTelemetry Telemetry { get; }

        void SetIntent(in GripIntent intent);
        void ForceRelease(GripReleaseReason reason);
    }

    public interface IGripAuthorityValidator
    {
        bool TryValidate(
            in GripQuery query,
            in GripCandidate candidateHint,
            out GripCandidate validatedCandidate,
            out GripReleaseReason rejectionReason);
    }
}
