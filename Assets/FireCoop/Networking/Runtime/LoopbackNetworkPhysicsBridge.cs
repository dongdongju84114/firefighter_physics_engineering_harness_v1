using System;
using FireCoop.Core.Networking;
using UnityEngine;

namespace FireCoop.Networking
{
    public interface ICommandValidationContextProvider
    {
        bool TryCreateContext(
            in CharacterPhysicsCommand command,
            ulong sourcePeerId,
            uint serverTick,
            out CommandValidationContext context);

        void NotifyCommandAccepted(
            in CharacterPhysicsCommand command,
            ulong sourcePeerId);
    }

    /// <summary>
    /// Framework-independent bridge that deliberately uses the production serializers and server
    /// validator. Optional deterministic impairment occurs before the transport boundary.
    /// </summary>
    public sealed class LoopbackNetworkPhysicsBridge : INetworkPhysicsBridge
    {
        private const int MaximumPacketsPerPump = 256;
        private const int SnapshotSequenceCapacity = 16;
        private const int CommandInboxCapacity = 64;
        private const int SnapshotInboxCapacity = 32;
        private const int SurfaceInboxCapacity = 128;

        private struct SnapshotSequenceSlot
        {
            public bool Occupied;
            public NetworkObjectId CharacterId;
            public uint Sequence;
            public uint ServerTick;
        }

        private sealed class PacketInbox
        {
            private struct PacketSlot
            {
                public NetworkPacketHeader Header;
                public NetworkPacketKind Kind;
                public NetworkDelivery Delivery;
                public ulong SourcePeerId;
                public ulong DestinationPeerId;
                public byte[] Buffer;
                public int Length;
            }

            private readonly PacketSlot[] slots;
            private int head;
            private int tail;
            private int count;

            public int Count => count;
            public bool IsFull => count == slots.Length;

            public PacketInbox(int capacity, int maximumPacketBytes)
            {
                if (capacity <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(capacity));
                }

                if (maximumPacketBytes <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(maximumPacketBytes));
                }

                slots = new PacketSlot[capacity];
                for (var i = 0; i < slots.Length; i++)
                {
                    slots[i].Buffer = new byte[maximumPacketBytes];
                }
            }

            public bool TryEnqueue(in NetworkPacket packet)
            {
                if (count == slots.Length ||
                    !packet.HasValidPayload ||
                    packet.Length > slots[tail].Buffer.Length)
                {
                    return false;
                }

                ref var slot = ref slots[tail];
                Buffer.BlockCopy(packet.Buffer, packet.Offset, slot.Buffer, 0, packet.Length);
                slot.Header = packet.Header;
                slot.Kind = packet.Kind;
                slot.Delivery = packet.Delivery;
                slot.SourcePeerId = packet.SourcePeerId;
                slot.DestinationPeerId = packet.DestinationPeerId;
                slot.Length = packet.Length;
                tail++;
                if (tail == slots.Length)
                {
                    tail = 0;
                }

                count++;
                return true;
            }

            public bool TryPeek(out NetworkPacket packet)
            {
                if (count == 0)
                {
                    packet = default;
                    return false;
                }

                ref var slot = ref slots[head];
                packet = new NetworkPacket(
                    slot.Header,
                    slot.Kind,
                    slot.Delivery,
                    slot.SourcePeerId,
                    slot.DestinationPeerId,
                    slot.Buffer,
                    0,
                    slot.Length);
                return true;
            }

            public void ReleaseHead()
            {
                if (count == 0)
                {
                    return;
                }

                head++;
                if (head == slots.Length)
                {
                    head = 0;
                }

                count--;
            }

            public void Clear()
            {
                head = 0;
                tail = 0;
                count = 0;
            }
        }

        private readonly INetworkTransport transport;
        private readonly INetworkClock clock;
        private readonly IServerCommandValidator commandValidator;
        private readonly ICommandValidationContextProvider validationContextProvider;
        private readonly NetworkPhysicsProfile profile;
        private readonly DeterministicNetworkSimulator simulator;
        private readonly NetworkPhysicsDiagnostics diagnostics;
        private readonly bool configuredAuthority;
        private readonly ulong serverPeerId;
        private readonly ulong boundLocalPeerId;
        private readonly byte[] commandSendBuffer;
        private readonly byte[] snapshotSendBuffer;
        private readonly byte[] surfaceSendBuffer;
        private readonly Quaternion[] decodeBoneRotations;
        private readonly byte[] decodeSleepingFlags;
        private readonly SnapshotSequenceSlot[] snapshotSequences;
        private readonly PacketInbox[] packetInboxes;
        private uint manualTick;
        private int snapshotSequenceReplacementIndex;
        private bool hasDiagnosticSample;
        private bool disconnected;
        private NetworkDiagnosticSample lastDiagnosticSample;

        public bool HasSimulationAuthority =>
            !disconnected && configuredAuthority && transport.IsRunning && transport.IsServer;

        public ulong SessionEpoch =>
            !disconnected && transport.IsRunning ? transport.SessionEpoch : 0UL;

        public ulong LocalPeerId =>
            !disconnected && transport.IsRunning ? transport.LocalPeerId : 0UL;
        public int PendingSimulatedPacketCount => simulator != null ? simulator.PendingCount : 0;

        public LoopbackNetworkPhysicsBridge(
            INetworkTransport transport,
            NetworkPhysicsProfile profile,
            bool hasSimulationAuthority,
            ulong serverPeerId = 1UL,
            INetworkClock clock = null,
            IServerCommandValidator commandValidator = null,
            ICommandValidationContextProvider validationContextProvider = null,
            DeterministicNetworkSimulator simulator = null,
            NetworkPhysicsDiagnostics diagnostics = null)
        {
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            this.profile = profile ?? throw new ArgumentNullException(nameof(profile));
            if (!profile.IsValid(out var profileDiagnostic))
            {
                throw new ArgumentException(profileDiagnostic, nameof(profile));
            }

            if (serverPeerId == 0UL)
            {
                throw new ArgumentOutOfRangeException(nameof(serverPeerId));
            }

            configuredAuthority = hasSimulationAuthority;
            this.serverPeerId = serverPeerId;
            boundLocalPeerId = transport.LocalPeerId;
            this.clock = clock;
            this.commandValidator = commandValidator;
            this.validationContextProvider = validationContextProvider;
            this.simulator = simulator;
            this.diagnostics = diagnostics;
            commandSendBuffer = new byte[CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate];
            var maximumSnapshotBytes =
                RagdollSnapshotSerializer.GetMaximumSerializedSize(profile.MaximumRagdollBones);
            snapshotSendBuffer = new byte[maximumSnapshotBytes];
            surfaceSendBuffer = new byte[SurfaceDeltaSnapshotSerializer.SerializedSize];
            decodeBoneRotations = new Quaternion[profile.MaximumRagdollBones];
            decodeSleepingFlags = new byte[profile.MaximumRagdollBones];
            snapshotSequences = new SnapshotSequenceSlot[SnapshotSequenceCapacity];
            packetInboxes = new PacketInbox[(int)NetworkPacketKind.SessionControl + 1];
            packetInboxes[(int)NetworkPacketKind.CharacterCommand] = new PacketInbox(
                CommandInboxCapacity,
                CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate);
            packetInboxes[(int)NetworkPacketKind.RagdollSnapshot] = new PacketInbox(
                SnapshotInboxCapacity,
                maximumSnapshotBytes);
            packetInboxes[(int)NetworkPacketKind.SurfaceDelta] = new PacketInbox(
                SurfaceInboxCapacity,
                SurfaceDeltaSnapshotSerializer.SerializedSize);
        }

        public void SetManualTick(uint tick)
        {
            manualTick = tick;
        }

        public bool Pump()
        {
            if (disconnected || !transport.IsRunning)
            {
                return false;
            }

            if (simulator != null)
            {
                var tick = CurrentTick;
                for (var i = 0; i < MaximumPacketsPerPump; i++)
                {
                    if (!simulator.TryDequeueNext(tick, transport.LocalPeerId, out var packet))
                    {
                        break;
                    }

                    if (!transport.TrySend(packet))
                    {
                        if (packet.Delivery == NetworkDelivery.ReliableOrdered &&
                            transport.IsRunning &&
                            transport.IsPeerConnected(packet.DestinationPeerId) &&
                            simulator.TryRetryReliable(in packet, tick))
                        {
                            continue;
                        }

                        RecordDrop(
                            packet.DestinationPeerId,
                            NetworkDiagnosticCode.TransportDisconnected,
                            packet.Header,
                            default,
                            packet.Length);
                        return false;
                    }
                }
            }

            DrainTransportToInboxes();
            return true;
        }

        public int GetPendingPacketCount(NetworkPacketKind kind)
        {
            var inbox = GetInbox(kind);
            return inbox != null ? inbox.Count : 0;
        }

        public bool TrySubmitCommand(in CharacterPhysicsCommand command)
        {
            if (!transport.IsRunning ||
                command.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                command.Header.SessionEpoch != transport.SessionEpoch ||
                command.CharacterId.SessionEpoch != transport.SessionEpoch ||
                !CharacterPhysicsCommandSerializer.TryWrite(
                    command,
                    commandSendBuffer,
                    0,
                    out var bytesWritten))
            {
                return false;
            }

            var packet = new NetworkPacket(
                command.Header,
                NetworkPacketKind.CharacterCommand,
                NetworkDelivery.UnreliableSequenced,
                transport.LocalPeerId,
                serverPeerId,
                commandSendBuffer,
                0,
                bytesWritten);
            return TrySendOrSchedule(packet);
        }

        public bool TryConsumeCommand(out CharacterPhysicsCommand command)
        {
            return TryConsumeCommand(out _, out command);
        }

        public bool TryConsumeCommand(
            out ulong sourcePeerId,
            out CharacterPhysicsCommand command)
        {
            sourcePeerId = 0UL;
            command = default;
            if (!HasSimulationAuthority ||
                commandValidator == null ||
                validationContextProvider == null ||
                !Pump())
            {
                return false;
            }

            var inbox = GetInbox(NetworkPacketKind.CharacterCommand);
            for (var i = 0; i < MaximumPacketsPerPump; i++)
            {
                if (!inbox.TryPeek(out var packet))
                {
                    return false;
                }

                if (!IsExpectedCommandPacket(packet) ||
                    !CharacterPhysicsCommandSerializer.TryRead(
                        packet.Buffer,
                        packet.Offset,
                        packet.Length,
                        out var decoded) ||
                    !HeadersMatch(packet.Header, decoded.Header))
                {
                    diagnostics?.RecordCommandDropped(packet.SourcePeerId);
                    RecordDrop(
                        packet.SourcePeerId,
                        GetPacketDiagnosticCode(packet),
                        packet.Header,
                        default,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                if (!validationContextProvider.TryCreateContext(
                        decoded,
                        packet.SourcePeerId,
                        CurrentTick,
                        out var context) ||
                    !commandValidator.TryValidate(
                        decoded,
                        context,
                        out var sanitized,
                        out _))
                {
                    diagnostics?.RecordCommandDropped(packet.SourcePeerId);
                    RecordDiagnostic(
                        packet.SourcePeerId,
                        NetworkDiagnosticCode.CommandDropped,
                        packet.Header,
                        decoded.CharacterId,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                validationContextProvider.NotifyCommandAccepted(sanitized, packet.SourcePeerId);
                var ageTicks = NetworkProtocol.IsNewerSequence(sanitized.ClientTick, CurrentTick)
                    ? 0U
                    : unchecked(CurrentTick - sanitized.ClientTick);
                diagnostics?.RecordCommandAccepted(packet.SourcePeerId, ageTicks);
                sourcePeerId = packet.SourcePeerId;
                command = sanitized;
                inbox.ReleaseHead();
                return true;
            }

            return false;
        }

        public bool TryPublishSnapshot(in RagdollSnapshot snapshot)
        {
            return TryPublishSnapshotToPeer(snapshot, 0UL);
        }

        public bool TryPublishSnapshotToPeer(in RagdollSnapshot snapshot, ulong destinationPeerId)
        {
            return TryPublishSnapshotToPeer(
                in snapshot,
                destinationPeerId,
                NetworkDelivery.UnreliableSequenced);
        }

        public bool TryPublishFullSnapshotToPeer(
            in RagdollSnapshot snapshot,
            ulong destinationPeerId)
        {
            if (destinationPeerId == 0UL ||
                (snapshot.CorrectionFlags & RagdollCorrectionFlags.FullState) == 0)
            {
                return false;
            }

            return TryPublishSnapshotToPeer(
                in snapshot,
                destinationPeerId,
                NetworkDelivery.ReliableOrdered);
        }

        private bool TryPublishSnapshotToPeer(
            in RagdollSnapshot snapshot,
            ulong destinationPeerId,
            NetworkDelivery delivery)
        {
            if (!HasSimulationAuthority ||
                snapshot.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                snapshot.Header.SessionEpoch != transport.SessionEpoch ||
                !RagdollSnapshotSerializer.TryWrite(
                    snapshot,
                    profile,
                    snapshotSendBuffer,
                    0,
                    out var bytesWritten))
            {
                return false;
            }

            var packet = new NetworkPacket(
                snapshot.Header.ToPacketHeader(),
                NetworkPacketKind.RagdollSnapshot,
                delivery,
                transport.LocalPeerId,
                destinationPeerId,
                snapshotSendBuffer,
                0,
                bytesWritten);
            if (!TrySendOrSchedule(packet))
            {
                return false;
            }

            diagnostics?.RecordSnapshotSent(destinationPeerId, bytesWritten);
            return true;
        }

        public bool TryConsumeSnapshot(
            Quaternion[] boneRotationBuffer,
            byte[] sleepingFlagBuffer,
            out RagdollSnapshot snapshot)
        {
            snapshot = default;
            if (HasSimulationAuthority ||
                !transport.IsRunning ||
                boneRotationBuffer == null ||
                sleepingFlagBuffer == null ||
                !Pump())
            {
                return false;
            }

            var inbox = GetInbox(NetworkPacketKind.RagdollSnapshot);
            for (var i = 0; i < MaximumPacketsPerPump; i++)
            {
                if (!inbox.TryPeek(out var packet))
                {
                    return false;
                }

                if (!IsExpectedSnapshotPacket(packet) ||
                    !RagdollSnapshotSerializer.TryRead(
                        packet.Buffer,
                        packet.Offset,
                        packet.Length,
                        profile,
                        decodeBoneRotations,
                        decodeSleepingFlags,
                        out var decoded) ||
                    !HeadersMatch(packet.Header, decoded.Header.ToPacketHeader()))
                {
                    RecordDrop(
                        packet.SourcePeerId,
                        GetPacketDiagnosticCode(packet),
                        packet.Header,
                        default,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                if (decoded.BoneCount > boneRotationBuffer.Length ||
                    decoded.BoneCount > sleepingFlagBuffer.Length)
                {
                    RecordDrop(
                        packet.SourcePeerId,
                        NetworkDiagnosticCode.SnapshotDropped,
                        packet.Header,
                        decoded.CharacterId,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                if (!TryAcceptSnapshotSequence(
                        decoded.CharacterId,
                        decoded.Header.ServerTick,
                        decoded.Header.Sequence))
                {
                    RecordDrop(
                        packet.SourcePeerId,
                        NetworkDiagnosticCode.SnapshotDropped,
                        packet.Header,
                        decoded.CharacterId,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                Array.Copy(decodeBoneRotations, 0, boneRotationBuffer, 0, decoded.BoneCount);
                Array.Copy(decodeSleepingFlags, 0, sleepingFlagBuffer, 0, decoded.BoneCount);
                snapshot = new RagdollSnapshot(
                    decoded.Header,
                    decoded.CharacterId,
                    decoded.Mode,
                    decoded.RigMappingHash,
                    decoded.RigMappingVersion,
                    decoded.RootPosition,
                    decoded.RootRotation,
                    decoded.RootLinearVelocity,
                    decoded.RootAngularVelocity,
                    boneRotationBuffer,
                    sleepingFlagBuffer,
                    decoded.BoneCount,
                    decoded.LeftGrip,
                    decoded.RightGrip,
                    decoded.Stamina,
                    decoded.Hose,
                    decoded.CorrectionFlags);
                diagnostics?.RecordSnapshotReceived(packet.SourcePeerId, packet.Length);
                inbox.ReleaseHead();
                return true;
            }

            return false;
        }

        public bool TryPublishSurfaceDelta(
            in SurfaceDeltaSnapshot snapshot,
            ulong destinationPeerId)
        {
            return TryPublishSurfaceDelta(
                in snapshot,
                destinationPeerId,
                NetworkDelivery.UnreliableSequenced);
        }

        public bool TryPublishFullSurfaceState(
            in SurfaceDeltaSnapshot snapshot,
            ulong destinationPeerId)
        {
            if (destinationPeerId == 0UL || !snapshot.IsFullState)
            {
                return false;
            }

            return TryPublishSurfaceDelta(
                in snapshot,
                destinationPeerId,
                NetworkDelivery.ReliableOrdered);
        }

        private bool TryPublishSurfaceDelta(
            in SurfaceDeltaSnapshot snapshot,
            ulong destinationPeerId,
            NetworkDelivery delivery)
        {
            if (!HasSimulationAuthority ||
                destinationPeerId == 0UL ||
                destinationPeerId == transport.LocalPeerId ||
                snapshot.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                snapshot.Header.SessionEpoch != transport.SessionEpoch ||
                !SurfaceDeltaSnapshotSerializer.TryWrite(
                    snapshot,
                    surfaceSendBuffer,
                    0,
                    out var bytesWritten))
            {
                return false;
            }

            var packet = new NetworkPacket(
                snapshot.Header.ToPacketHeader(),
                NetworkPacketKind.SurfaceDelta,
                delivery,
                transport.LocalPeerId,
                destinationPeerId,
                surfaceSendBuffer,
                0,
                bytesWritten);
            return TrySendOrSchedule(packet);
        }

        public bool TryConsumeSurfaceDelta(out SurfaceDeltaSnapshot snapshot)
        {
            snapshot = default;
            if (HasSimulationAuthority || !transport.IsRunning || !Pump())
            {
                return false;
            }

            var inbox = GetInbox(NetworkPacketKind.SurfaceDelta);
            for (var i = 0; i < MaximumPacketsPerPump; i++)
            {
                if (!inbox.TryPeek(out var packet))
                {
                    return false;
                }

                if (!IsExpectedSurfacePacket(packet) ||
                    !SurfaceDeltaSnapshotSerializer.TryRead(
                        packet.Buffer,
                        packet.Offset,
                        packet.Length,
                        out var decoded) ||
                    !HeadersMatch(packet.Header, decoded.Header.ToPacketHeader()))
                {
                    RecordDrop(
                        packet.SourcePeerId,
                        GetPacketDiagnosticCode(packet),
                        packet.Header,
                        default,
                        packet.Length);
                    inbox.ReleaseHead();
                    continue;
                }

                snapshot = decoded;
                inbox.ReleaseHead();
                return true;
            }

            return false;
        }

        public bool TryTakeDiagnosticSample(out NetworkDiagnosticSample sample)
        {
            if (!hasDiagnosticSample)
            {
                sample = default;
                return false;
            }

            sample = lastDiagnosticSample;
            hasDiagnosticSample = false;
            return true;
        }

        public bool Disconnect(NetworkSessionEndReason reason)
        {
            if (disconnected)
            {
                return true;
            }

            var localPeerId = transport.LocalPeerId != 0UL
                ? transport.LocalPeerId
                : boundLocalPeerId;
            if (transport.IsRunning && !transport.Shutdown(reason))
            {
                return false;
            }

            if (simulator != null && localPeerId != 0UL)
            {
                simulator.DiscardPeer(localPeerId);
            }

            Array.Clear(snapshotSequences, 0, snapshotSequences.Length);
            snapshotSequenceReplacementIndex = 0;
            for (var i = 0; i < packetInboxes.Length; i++)
            {
                packetInboxes[i]?.Clear();
            }

            hasDiagnosticSample = false;
            lastDiagnosticSample = default;
            disconnected = true;
            return true;
        }

        private uint CurrentTick => clock != null ? clock.LocalTick : manualTick;

        private bool TrySendOrSchedule(in NetworkPacket packet)
        {
            if (disconnected ||
                !transport.IsRunning ||
                !transport.IsPeerConnected(packet.DestinationPeerId))
            {
                return false;
            }

            if (simulator != null)
            {
                return simulator.TrySchedule(packet, CurrentTick);
            }

            return transport.TrySend(packet);
        }

        private void DrainTransportToInboxes()
        {
            for (var i = 0; i < MaximumPacketsPerPump; i++)
            {
                // INetworkTransport exposes a destructive receive rather than peek. Stop before
                // dequeueing when any typed inbox is full so an arbitrary burst remains owned by
                // the transport until consumers release capacity; otherwise reliable packets
                // could be removed and then dropped at the inbox boundary.
                if (HasFullInbox())
                {
                    return;
                }

                if (!transport.TryReceive(out var packet))
                {
                    return;
                }

                if (!IsValidInboxEnvelope(packet))
                {
                    if (packet.Kind == NetworkPacketKind.CharacterCommand)
                    {
                        diagnostics?.RecordCommandDropped(packet.SourcePeerId);
                    }

                    RecordDrop(
                        packet.SourcePeerId,
                        GetPacketDiagnosticCode(packet),
                        packet.Header,
                        default,
                        packet.Length);
                    continue;
                }

                var inbox = GetInbox(packet.Kind);
                if (inbox != null && inbox.TryEnqueue(packet))
                {
                    continue;
                }

                if (packet.Kind == NetworkPacketKind.CharacterCommand)
                {
                    diagnostics?.RecordCommandDropped(packet.SourcePeerId);
                }

                RecordDrop(
                    packet.SourcePeerId,
                    packet.Kind == NetworkPacketKind.CharacterCommand
                        ? NetworkDiagnosticCode.CommandDropped
                        : NetworkDiagnosticCode.SnapshotDropped,
                    packet.Header,
                    default,
                    packet.Length);
            }
        }

        private bool HasFullInbox()
        {
            for (var i = 0; i < packetInboxes.Length; i++)
            {
                if (packetInboxes[i] != null && packetInboxes[i].IsFull)
                {
                    return true;
                }
            }

            return false;
        }

        private PacketInbox GetInbox(NetworkPacketKind kind)
        {
            var index = (int)kind;
            return index > (int)NetworkPacketKind.Unknown && index < packetInboxes.Length
                ? packetInboxes[index]
                : null;
        }

        private bool IsValidInboxEnvelope(in NetworkPacket packet)
        {
            if (!packet.HasValidPayload ||
                !packet.Header.IsValid ||
                packet.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                packet.Header.SessionEpoch != transport.SessionEpoch ||
                packet.SourcePeerId == 0UL ||
                packet.SourcePeerId == transport.LocalPeerId ||
                GetInbox(packet.Kind) == null)
            {
                return false;
            }

            if (configuredAuthority)
            {
                return packet.Kind == NetworkPacketKind.CharacterCommand &&
                       packet.Delivery == NetworkDelivery.UnreliableSequenced &&
                       packet.DestinationPeerId == transport.LocalPeerId;
            }

            return packet.SourcePeerId == serverPeerId &&
                   (packet.Kind == NetworkPacketKind.RagdollSnapshot ||
                    packet.Kind == NetworkPacketKind.SurfaceDelta) &&
                   (packet.Delivery == NetworkDelivery.UnreliableSequenced ||
                    packet.Delivery == NetworkDelivery.ReliableOrdered) &&
                   (packet.DestinationPeerId == 0UL ||
                    packet.DestinationPeerId == transport.LocalPeerId);
        }

        private bool IsExpectedCommandPacket(in NetworkPacket packet)
        {
            return packet.Kind == NetworkPacketKind.CharacterCommand &&
                   packet.Delivery == NetworkDelivery.UnreliableSequenced &&
                   packet.HasValidPayload &&
                   packet.Header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   packet.Header.SessionEpoch == transport.SessionEpoch &&
                   packet.DestinationPeerId == transport.LocalPeerId &&
                   packet.SourcePeerId != 0UL;
        }

        private bool IsExpectedSnapshotPacket(in NetworkPacket packet)
        {
            return packet.Kind == NetworkPacketKind.RagdollSnapshot &&
                   (packet.Delivery == NetworkDelivery.UnreliableSequenced ||
                    packet.Delivery == NetworkDelivery.ReliableOrdered) &&
                   packet.HasValidPayload &&
                   packet.Header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   packet.Header.SessionEpoch == transport.SessionEpoch &&
                   packet.SourcePeerId == serverPeerId &&
                   (packet.DestinationPeerId == 0UL ||
                    packet.DestinationPeerId == transport.LocalPeerId);
        }

        private bool IsExpectedSurfacePacket(in NetworkPacket packet)
        {
            return packet.Kind == NetworkPacketKind.SurfaceDelta &&
                   (packet.Delivery == NetworkDelivery.UnreliableSequenced ||
                    packet.Delivery == NetworkDelivery.ReliableOrdered) &&
                   packet.HasValidPayload &&
                   packet.Header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   packet.Header.SessionEpoch == transport.SessionEpoch &&
                   packet.SourcePeerId == serverPeerId &&
                   (packet.DestinationPeerId == 0UL ||
                    packet.DestinationPeerId == transport.LocalPeerId);
        }

        private bool TryAcceptSnapshotSequence(
            in NetworkObjectId characterId,
            uint serverTick,
            uint sequence)
        {
            var freeIndex = -1;
            for (var i = 0; i < snapshotSequences.Length; i++)
            {
                ref var slot = ref snapshotSequences[i];
                if (!slot.Occupied)
                {
                    if (freeIndex < 0)
                    {
                        freeIndex = i;
                    }

                    continue;
                }

                if (slot.CharacterId != characterId)
                {
                    continue;
                }

                if (!NetworkProtocol.IsNewerSequence(sequence, slot.Sequence) ||
                    !NetworkProtocol.IsNewerSequence(serverTick, slot.ServerTick))
                {
                    return false;
                }

                slot.Sequence = sequence;
                slot.ServerTick = serverTick;
                return true;
            }

            var targetIndex = freeIndex >= 0
                ? freeIndex
                : snapshotSequenceReplacementIndex;
            snapshotSequences[targetIndex].Occupied = true;
            snapshotSequences[targetIndex].CharacterId = characterId;
            snapshotSequences[targetIndex].Sequence = sequence;
            snapshotSequences[targetIndex].ServerTick = serverTick;
            if (freeIndex < 0)
            {
                snapshotSequenceReplacementIndex++;
                if (snapshotSequenceReplacementIndex == snapshotSequences.Length)
                {
                    snapshotSequenceReplacementIndex = 0;
                }
            }

            return true;
        }

        private void RecordDrop(
            ulong peerId,
            NetworkDiagnosticCode code,
            in NetworkPacketHeader header,
            in NetworkObjectId objectId,
            int byteCount)
        {
            RecordDiagnostic(peerId, code, header, objectId, byteCount);
        }

        private void RecordDiagnostic(
            ulong peerId,
            NetworkDiagnosticCode code,
            in NetworkPacketHeader header,
            in NetworkObjectId objectId,
            int byteCount)
        {
            if (diagnostics == null)
            {
                return;
            }

            var snapshotHeader = new SnapshotHeader(
                header.ProtocolVersion,
                header.SessionEpoch,
                CurrentTick,
                header.Sequence);
            if (diagnostics.TryCreateRateLimitedSample(
                    snapshotHeader,
                    code,
                    peerId,
                    objectId,
                    0f,
                    byteCount,
                    unchecked((uint)Math.Max(1, profile.PhysicsRateHz)),
                    out var sample))
            {
                lastDiagnosticSample = sample;
                hasDiagnosticSample = true;
            }
        }

        private static bool HeadersMatch(
            in NetworkPacketHeader left,
            in NetworkPacketHeader right)
        {
            return left.ProtocolVersion == right.ProtocolVersion &&
                   left.SessionEpoch == right.SessionEpoch &&
                   left.Tick == right.Tick &&
                   left.Sequence == right.Sequence;
        }

        private NetworkDiagnosticCode GetPacketDiagnosticCode(in NetworkPacket packet)
        {
            if (packet.Header.ProtocolVersion != NetworkProtocol.CurrentVersion)
            {
                return NetworkDiagnosticCode.ProtocolMismatch;
            }

            if (packet.Header.SessionEpoch != transport.SessionEpoch)
            {
                return NetworkDiagnosticCode.SessionMismatch;
            }

            return NetworkDiagnosticCode.MalformedPacket;
        }
    }
}
