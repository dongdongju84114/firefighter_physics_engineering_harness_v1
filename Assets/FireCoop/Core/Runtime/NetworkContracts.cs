using System;
using FireCoop.Core.Interaction;
using FireCoop.Core.Ragdoll;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Core.Networking
{
    public static class NetworkProtocol
    {
        public const ushort CurrentVersion = 1;
        public const int MaximumRagdollBones = 96;

        public static bool IsNewerSequence(uint candidate, uint baseline)
        {
            return candidate != baseline && unchecked(candidate - baseline) < 0x80000000U;
        }
    }

    public enum NetworkPacketKind : byte
    {
        Unknown,
        CharacterCommand,
        RagdollSnapshot,
        GripSnapshot,
        HoseSnapshot,
        SurfaceDelta,
        FullStateRequest,
        SessionControl,
    }

    public enum NetworkDelivery : byte
    {
        Unreliable,
        UnreliableSequenced,
        ReliableOrdered,
    }

    public enum NetworkSessionState : byte
    {
        Offline,
        Creating,
        Joining,
        Connected,
        Leaving,
        Failed,
    }

    public enum NetworkSessionEndReason : byte
    {
        None,
        Requested,
        HostDisconnected,
        TransportFailure,
        ProtocolMismatch,
        Kicked,
        ApplicationShutdown,
    }

    public enum NetworkPeerEventKind : byte
    {
        None,
        Connected,
        Disconnected,
    }

    public enum CommandValidationFailure : byte
    {
        None,
        Malformed,
        ProtocolMismatch,
        SessionMismatch,
        OwnerMismatch,
        UnknownCharacter,
        DuplicateSequence,
        StaleSequence,
        FutureTick,
        ExpiredTick,
        RateExceeded,
        InvalidInput,
        CandidateHintInvalid,
    }

    public enum NetworkDiagnosticCode : byte
    {
        None,
        MalformedPacket,
        ProtocolMismatch,
        SessionMismatch,
        CommandDropped,
        SnapshotDropped,
        AuthorityViolation,
        GripValidationFailed,
        WetDeltaBacklog,
        TargetUnavailable,
        RigMappingMismatch,
        TransportDisconnected,
    }

    [Flags]
    public enum CharacterInputFlags : ushort
    {
        None = 0,
        JumpPressed = 1 << 0,
        LeftGripHeld = 1 << 1,
        LeftGripPressed = 1 << 2,
        LeftGripReleased = 1 << 3,
        RightGripHeld = 1 << 4,
        RightGripPressed = 1 << 5,
        RightGripReleased = 1 << 6,
    }

    [Flags]
    public enum RagdollCorrectionFlags : byte
    {
        None = 0,
        Teleport = 1 << 0,
        AuthorityReset = 1 << 1,
        FullState = 1 << 2,
    }

    public enum GripNetworkRole : byte
    {
        None,
        Primary,
        Secondary,
    }

    public readonly struct NetworkObjectId : IEquatable<NetworkObjectId>
    {
        public ulong SessionEpoch { get; }
        public ulong Value { get; }
        public uint Generation { get; }

        public bool IsValid => SessionEpoch != 0UL && Value != 0UL && Generation != 0U;

        public NetworkObjectId(ulong sessionEpoch, ulong value, uint generation)
        {
            SessionEpoch = sessionEpoch;
            Value = value;
            Generation = generation;
        }

        public bool Equals(NetworkObjectId other)
        {
            return SessionEpoch == other.SessionEpoch &&
                   Value == other.Value &&
                   Generation == other.Generation;
        }

        public override bool Equals(object obj)
        {
            return obj is NetworkObjectId other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                var hashCode = SessionEpoch.GetHashCode();
                hashCode = (hashCode * 397) ^ Value.GetHashCode();
                hashCode = (hashCode * 397) ^ (int)Generation;
                return hashCode;
            }
        }

        public static bool operator ==(NetworkObjectId left, NetworkObjectId right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(NetworkObjectId left, NetworkObjectId right)
        {
            return !left.Equals(right);
        }
    }

    public readonly struct NetworkPacketHeader
    {
        public ushort ProtocolVersion { get; }
        public ulong SessionEpoch { get; }
        public uint Tick { get; }
        public uint Sequence { get; }

        public bool IsValid => ProtocolVersion != 0 && SessionEpoch != 0UL;

        public NetworkPacketHeader(
            ushort protocolVersion,
            ulong sessionEpoch,
            uint tick,
            uint sequence)
        {
            ProtocolVersion = protocolVersion;
            SessionEpoch = sessionEpoch;
            Tick = tick;
            Sequence = sequence;
        }
    }

    public readonly struct SnapshotHeader
    {
        public ushort ProtocolVersion { get; }
        public ulong SessionEpoch { get; }
        public uint ServerTick { get; }
        public uint Sequence { get; }

        public bool IsValid => ProtocolVersion != 0 && SessionEpoch != 0UL;

        public SnapshotHeader(
            ushort protocolVersion,
            ulong sessionEpoch,
            uint serverTick,
            uint sequence)
        {
            ProtocolVersion = protocolVersion;
            SessionEpoch = sessionEpoch;
            ServerTick = serverTick;
            Sequence = sequence;
        }

        public NetworkPacketHeader ToPacketHeader()
        {
            return new NetworkPacketHeader(
                ProtocolVersion,
                SessionEpoch,
                ServerTick,
                Sequence);
        }
    }

    public readonly struct NetworkPacket
    {
        public NetworkPacketHeader Header { get; }
        public NetworkPacketKind Kind { get; }
        public NetworkDelivery Delivery { get; }
        public ulong SourcePeerId { get; }
        public ulong DestinationPeerId { get; }
        public byte[] Buffer { get; }
        public int Offset { get; }
        public int Length { get; }

        public bool HasValidPayload =>
            Buffer != null &&
            Offset >= 0 &&
            Length >= 0 &&
            Offset <= Buffer.Length - Length;

        public NetworkPacket(
            in NetworkPacketHeader header,
            NetworkPacketKind kind,
            NetworkDelivery delivery,
            ulong sourcePeerId,
            ulong destinationPeerId,
            byte[] buffer,
            int offset,
            int length)
        {
            Header = header;
            Kind = kind;
            Delivery = delivery;
            SourcePeerId = sourcePeerId;
            DestinationPeerId = destinationPeerId;
            Buffer = buffer;
            Offset = offset;
            Length = length;
        }
    }

    public readonly struct NetworkPeerEvent
    {
        public NetworkPeerEventKind Kind { get; }
        public ulong PeerId { get; }
        public NetworkSessionEndReason EndReason { get; }

        public bool IsValid =>
            PeerId != 0UL &&
            (Kind == NetworkPeerEventKind.Connected ||
             Kind == NetworkPeerEventKind.Disconnected);

        public NetworkPeerEvent(
            NetworkPeerEventKind kind,
            ulong peerId,
            NetworkSessionEndReason endReason)
        {
            Kind = kind;
            PeerId = peerId;
            EndReason = endReason;
        }
    }

    public readonly struct CharacterPhysicsCommand
    {
        public NetworkPacketHeader Header { get; }
        public NetworkObjectId CharacterId { get; }
        public sbyte MoveX { get; }
        public sbyte MoveY { get; }
        public short LookYaw { get; }
        public short LookPitch { get; }
        public CharacterInputFlags InputFlags { get; }
        public uint LeftGripEdgeSequence { get; }
        public uint RightGripEdgeSequence { get; }
        public byte PressureTarget { get; }
        public NetworkObjectId CandidateHintId { get; }

        public uint Sequence => Header.Sequence;
        public uint ClientTick => Header.Tick;
        public bool HasCandidateHint => CandidateHintId.IsValid;

        public CharacterPhysicsCommand(
            in NetworkPacketHeader header,
            in NetworkObjectId characterId,
            sbyte moveX,
            sbyte moveY,
            short lookYaw,
            short lookPitch,
            CharacterInputFlags inputFlags,
            uint leftGripEdgeSequence,
            uint rightGripEdgeSequence,
            byte pressureTarget,
            in NetworkObjectId candidateHintId)
        {
            Header = header;
            CharacterId = characterId;
            MoveX = moveX;
            MoveY = moveY;
            LookYaw = lookYaw;
            LookPitch = lookPitch;
            InputFlags = inputFlags;
            LeftGripEdgeSequence = leftGripEdgeSequence;
            RightGripEdgeSequence = rightGripEdgeSequence;
            PressureTarget = pressureTarget;
            CandidateHintId = candidateHintId;
        }

        public Vector2 GetMoveVector()
        {
            return new Vector2(MoveX / 127f, MoveY / 127f);
        }
    }

    public readonly struct GripSnapshot
    {
        public SnapshotHeader Header { get; }
        public NetworkObjectId CharacterId { get; }
        public HandSide Hand { get; }
        public GripNetworkRole Role { get; }
        public GripState State { get; }
        public NetworkObjectId TargetId { get; }
        public Vector3 LocalAnchor { get; }
        public byte Stamina { get; }

        public GripSnapshot(
            in SnapshotHeader header,
            in NetworkObjectId characterId,
            HandSide hand,
            GripNetworkRole role,
            GripState state,
            in NetworkObjectId targetId,
            Vector3 localAnchor,
            byte stamina)
        {
            Header = header;
            CharacterId = characterId;
            Hand = hand;
            Role = role;
            State = state;
            TargetId = targetId;
            LocalAnchor = localAnchor;
            Stamina = stamina;
        }
    }

    public readonly struct HoseSnapshot
    {
        public SnapshotHeader Header { get; }
        public NetworkObjectId HoseId { get; }
        public NetworkObjectId NozzleId { get; }
        public byte Pressure { get; }
        public byte NozzleState { get; }
        public int WobbleSeed { get; }
        public uint WobbleTick { get; }

        public HoseSnapshot(
            in SnapshotHeader header,
            in NetworkObjectId hoseId,
            in NetworkObjectId nozzleId,
            byte pressure,
            byte nozzleState,
            int wobbleSeed,
            uint wobbleTick)
        {
            Header = header;
            HoseId = hoseId;
            NozzleId = nozzleId;
            Pressure = pressure;
            NozzleState = nozzleState;
            WobbleSeed = wobbleSeed;
            WobbleTick = wobbleTick;
        }
    }

    public readonly struct SurfaceDeltaSnapshot
    {
        public SnapshotHeader Header { get; }
        public NetworkObjectId SurfaceId { get; }
        public ushort QuantizedWetness { get; }
        public SurfaceState State { get; }
        public bool IsFullState { get; }

        public SurfaceDeltaSnapshot(
            in SnapshotHeader header,
            in NetworkObjectId surfaceId,
            ushort quantizedWetness,
            SurfaceState state,
            bool isFullState)
        {
            Header = header;
            SurfaceId = surfaceId;
            QuantizedWetness = quantizedWetness;
            State = state;
            IsFullState = isFullState;
        }
    }

    public readonly struct RagdollSnapshot
    {
        public SnapshotHeader Header { get; }
        public NetworkObjectId CharacterId { get; }
        public RagdollMode Mode { get; }
        public uint RigMappingHash { get; }
        public ushort RigMappingVersion { get; }
        public Vector3 RootPosition { get; }
        public Quaternion RootRotation { get; }
        public Vector3 RootLinearVelocity { get; }
        public Vector3 RootAngularVelocity { get; }
        public Quaternion[] BoneLocalRotations { get; }
        public byte[] BoneSleepingFlags { get; }
        public int BoneCount { get; }
        public GripSnapshot LeftGrip { get; }
        public GripSnapshot RightGrip { get; }
        public byte Stamina { get; }
        public HoseSnapshot Hose { get; }
        public RagdollCorrectionFlags CorrectionFlags { get; }

        public bool HasValidBuffers =>
            BoneCount >= 0 &&
            BoneCount <= NetworkProtocol.MaximumRagdollBones &&
            BoneLocalRotations != null &&
            BoneSleepingFlags != null &&
            BoneCount <= BoneLocalRotations.Length &&
            BoneCount <= BoneSleepingFlags.Length;

        public RagdollSnapshot(
            in SnapshotHeader header,
            in NetworkObjectId characterId,
            RagdollMode mode,
            uint rigMappingHash,
            ushort rigMappingVersion,
            Vector3 rootPosition,
            Quaternion rootRotation,
            Vector3 rootLinearVelocity,
            Vector3 rootAngularVelocity,
            Quaternion[] boneLocalRotations,
            byte[] boneSleepingFlags,
            int boneCount,
            in GripSnapshot leftGrip,
            in GripSnapshot rightGrip,
            byte stamina,
            in HoseSnapshot hose,
            RagdollCorrectionFlags correctionFlags)
        {
            Header = header;
            CharacterId = characterId;
            Mode = mode;
            RigMappingHash = rigMappingHash;
            RigMappingVersion = rigMappingVersion;
            RootPosition = rootPosition;
            RootRotation = rootRotation;
            RootLinearVelocity = rootLinearVelocity;
            RootAngularVelocity = rootAngularVelocity;
            BoneLocalRotations = boneLocalRotations;
            BoneSleepingFlags = boneSleepingFlags;
            BoneCount = boneCount;
            LeftGrip = leftGrip;
            RightGrip = rightGrip;
            Stamina = stamina;
            Hose = hose;
            CorrectionFlags = correctionFlags;
        }
    }

    public readonly struct CommandValidationContext
    {
        public ulong SessionEpoch { get; }
        public ulong SourcePeerId { get; }
        public ulong CharacterOwnerPeerId { get; }
        public NetworkObjectId ExpectedCharacterId { get; }
        public uint ServerTick { get; }
        public uint LastAcceptedSequence { get; }
        public bool HasAcceptedSequence { get; }
        public uint MaximumCommandAgeTicks { get; }
        public uint MaximumFutureTicks { get; }
        public uint MinimumTicksBetweenCommands { get; }
        public uint LastAcceptedClientTick { get; }

        public CommandValidationContext(
            ulong sessionEpoch,
            ulong sourcePeerId,
            ulong characterOwnerPeerId,
            in NetworkObjectId expectedCharacterId,
            uint serverTick,
            uint lastAcceptedSequence,
            bool hasAcceptedSequence,
            uint maximumCommandAgeTicks,
            uint maximumFutureTicks,
            uint minimumTicksBetweenCommands,
            uint lastAcceptedClientTick)
        {
            SessionEpoch = sessionEpoch;
            SourcePeerId = sourcePeerId;
            CharacterOwnerPeerId = characterOwnerPeerId;
            ExpectedCharacterId = expectedCharacterId;
            ServerTick = serverTick;
            LastAcceptedSequence = lastAcceptedSequence;
            HasAcceptedSequence = hasAcceptedSequence;
            MaximumCommandAgeTicks = maximumCommandAgeTicks;
            MaximumFutureTicks = maximumFutureTicks;
            MinimumTicksBetweenCommands = minimumTicksBetweenCommands;
            LastAcceptedClientTick = lastAcceptedClientTick;
        }
    }

    public readonly struct NetworkDiagnosticSample
    {
        public SnapshotHeader Header { get; }
        public NetworkDiagnosticCode Code { get; }
        public ulong PeerId { get; }
        public NetworkObjectId ObjectId { get; }
        public float Value { get; }
        public int ByteCount { get; }

        public NetworkDiagnosticSample(
            in SnapshotHeader header,
            NetworkDiagnosticCode code,
            ulong peerId,
            in NetworkObjectId objectId,
            float value,
            int byteCount)
        {
            Header = header;
            Code = code;
            PeerId = peerId;
            ObjectId = objectId;
            Value = value;
            ByteCount = byteCount;
        }
    }

    public interface INetworkTransport
    {
        bool IsRunning { get; }
        bool IsServer { get; }
        ulong LocalPeerId { get; }
        ulong SessionEpoch { get; }

        bool TryStartServer(ulong sessionEpoch, int maximumPeerCount);
        bool TryStartClient(ulong sessionEpoch, ulong localPeerId);
        bool IsPeerConnected(ulong peerId);
        bool TrySend(in NetworkPacket packet);
        bool TryReceive(out NetworkPacket packet);
        bool TryDequeuePeerEvent(out NetworkPeerEvent peerEvent);
        bool TryReleasePeerReservation(ulong peerId);
        void DisconnectPeer(ulong peerId);
        bool Shutdown(NetworkSessionEndReason reason);
    }

    public interface ISessionService
    {
        NetworkSessionState State { get; }
        bool IsHost { get; }
        ulong SessionEpoch { get; }
        ulong LocalPeerId { get; }

        bool TryCreateSession(int maximumPlayers);
        bool TryJoinSession(ulong sessionEpoch);
        void LeaveSession(NetworkSessionEndReason reason);
        void PumpCallbacks();
    }

    public interface INetworkClock
    {
        uint LocalTick { get; }
        uint EstimatedServerTick { get; }
        float FixedDeltaTime { get; }
        double LocalTimeSeconds { get; }
    }

    public interface IServerCommandValidator
    {
        bool TryValidate(
            in CharacterPhysicsCommand command,
            in CommandValidationContext context,
            out CharacterPhysicsCommand sanitizedCommand,
            out CommandValidationFailure failure);
    }

    public interface INetworkPhysicsBridge
    {
        bool HasSimulationAuthority { get; }
        ulong SessionEpoch { get; }
        ulong LocalPeerId { get; }

        bool TrySubmitCommand(in CharacterPhysicsCommand command);
        bool TryConsumeCommand(out CharacterPhysicsCommand command);
        bool TryConsumeCommand(
            out ulong sourcePeerId,
            out CharacterPhysicsCommand command);
        bool TryPublishSnapshot(in RagdollSnapshot snapshot);
        bool TryPublishSnapshotToPeer(
            in RagdollSnapshot snapshot,
            ulong destinationPeerId);
        bool TryPublishFullSnapshotToPeer(
            in RagdollSnapshot snapshot,
            ulong destinationPeerId);
        bool TryConsumeSnapshot(
            Quaternion[] boneRotationBuffer,
            byte[] sleepingFlagBuffer,
            out RagdollSnapshot snapshot);
        bool TryPublishSurfaceDelta(
            in SurfaceDeltaSnapshot snapshot,
            ulong destinationPeerId);
        bool TryPublishFullSurfaceState(
            in SurfaceDeltaSnapshot snapshot,
            ulong destinationPeerId);
        bool TryConsumeSurfaceDelta(out SurfaceDeltaSnapshot snapshot);
        bool Disconnect(NetworkSessionEndReason reason);
    }
}
