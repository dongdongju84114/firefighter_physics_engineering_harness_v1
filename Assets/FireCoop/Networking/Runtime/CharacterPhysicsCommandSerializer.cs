using System;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    public static class CharacterPhysicsCommandSerializer
    {
        public const int SerializedSizeWithoutCandidate = 57;
        public const int SerializedSizeWithCandidate = 77;

        private const CharacterInputFlags KnownInputFlags =
            CharacterInputFlags.JumpPressed |
            CharacterInputFlags.LeftGripHeld |
            CharacterInputFlags.LeftGripPressed |
            CharacterInputFlags.LeftGripReleased |
            CharacterInputFlags.RightGripHeld |
            CharacterInputFlags.RightGripPressed |
            CharacterInputFlags.RightGripReleased;

        public static int GetSerializedSize(in CharacterPhysicsCommand command)
        {
            return command.HasCandidateHint
                ? SerializedSizeWithCandidate
                : SerializedSizeWithoutCandidate;
        }

        public static bool TryWrite(
            in CharacterPhysicsCommand command,
            byte[] destination,
            int offset,
            out int bytesWritten)
        {
            bytesWritten = 0;
            var size = GetSerializedSize(command);
            if (!IsValidForSerialization(command) ||
                !NetworkByteCodec.HasRange(destination, offset, size))
            {
                return false;
            }

            var position = offset;
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                (byte)NetworkPacketKind.CharacterCommand);
            NetworkByteCodec.WriteHeader(destination, ref position, command.Header);
            NetworkByteCodec.WriteObjectId(destination, ref position, command.CharacterId);
            NetworkByteCodec.WriteByte(destination, ref position, unchecked((byte)command.MoveX));
            NetworkByteCodec.WriteByte(destination, ref position, unchecked((byte)command.MoveY));
            NetworkByteCodec.WriteInt16(destination, ref position, command.LookYaw);
            NetworkByteCodec.WriteInt16(destination, ref position, command.LookPitch);
            NetworkByteCodec.WriteUInt16(
                destination,
                ref position,
                (ushort)command.InputFlags);
            NetworkByteCodec.WriteUInt32(
                destination,
                ref position,
                command.LeftGripEdgeSequence);
            NetworkByteCodec.WriteUInt32(
                destination,
                ref position,
                command.RightGripEdgeSequence);
            NetworkByteCodec.WriteByte(destination, ref position, command.PressureTarget);
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                command.HasCandidateHint ? (byte)1 : (byte)0);

            if (command.HasCandidateHint)
            {
                NetworkByteCodec.WriteObjectId(
                    destination,
                    ref position,
                    command.CandidateHintId);
            }

            bytesWritten = position - offset;
            return bytesWritten == size;
        }

        public static bool TryRead(
            byte[] source,
            int offset,
            int length,
            out CharacterPhysicsCommand command)
        {
            command = default;
            if (length < SerializedSizeWithoutCandidate ||
                !NetworkByteCodec.HasRange(source, offset, length))
            {
                return false;
            }

            var reader = new NetworkByteReader(source, offset, length);
            if (!reader.TryReadByte(out var kind) ||
                kind != (byte)NetworkPacketKind.CharacterCommand ||
                !reader.TryReadHeader(out var header) ||
                !reader.TryReadObjectId(out var characterId) ||
                !reader.TryReadByte(out var moveXRaw) ||
                !reader.TryReadByte(out var moveYRaw) ||
                !reader.TryReadInt16(out var lookYaw) ||
                !reader.TryReadInt16(out var lookPitch) ||
                !reader.TryReadUInt16(out var flagsRaw) ||
                !reader.TryReadUInt32(out var leftGripEdgeSequence) ||
                !reader.TryReadUInt32(out var rightGripEdgeSequence) ||
                !reader.TryReadByte(out var pressureTarget) ||
                !reader.TryReadByte(out var candidatePresence))
            {
                return false;
            }

            if (candidatePresence > 1 ||
                (candidatePresence == 0 && length != SerializedSizeWithoutCandidate) ||
                (candidatePresence == 1 && length != SerializedSizeWithCandidate))
            {
                return false;
            }

            var candidateHintId = default(NetworkObjectId);
            if (candidatePresence == 1 && !reader.TryReadObjectId(out candidateHintId))
            {
                return false;
            }

            if (reader.Remaining != 0)
            {
                return false;
            }

            command = new CharacterPhysicsCommand(
                header,
                characterId,
                unchecked((sbyte)moveXRaw),
                unchecked((sbyte)moveYRaw),
                lookYaw,
                lookPitch,
                (CharacterInputFlags)flagsRaw,
                leftGripEdgeSequence,
                rightGripEdgeSequence,
                pressureTarget,
                candidateHintId);

            if (!IsValidForSerialization(command))
            {
                command = default;
                return false;
            }

            return true;
        }

        private static bool IsValidForSerialization(in CharacterPhysicsCommand command)
        {
            if (!command.Header.IsValid ||
                command.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                !command.CharacterId.IsValid ||
                command.CharacterId.SessionEpoch != command.Header.SessionEpoch ||
                command.MoveX == sbyte.MinValue ||
                command.MoveY == sbyte.MinValue ||
                (command.InputFlags & ~KnownInputFlags) != 0)
            {
                return false;
            }

            if (command.HasCandidateHint)
            {
                return command.CandidateHintId.SessionEpoch == command.Header.SessionEpoch;
            }

            return NetworkByteCodec.IsDefaultObjectId(command.CandidateHintId);
        }
    }

    internal static class NetworkByteCodec
    {
        public const int HeaderSize = 18;
        public const int ObjectIdSize = 20;

        public static bool HasRange(byte[] buffer, int offset, int length)
        {
            return buffer != null &&
                   offset >= 0 &&
                   length >= 0 &&
                   offset <= buffer.Length - length;
        }

        public static bool IsDefaultObjectId(in NetworkObjectId objectId)
        {
            return objectId.SessionEpoch == 0UL &&
                   objectId.Value == 0UL &&
                   objectId.Generation == 0U;
        }

        public static void WriteByte(byte[] buffer, ref int position, byte value)
        {
            buffer[position++] = value;
        }

        public static void WriteUInt16(byte[] buffer, ref int position, ushort value)
        {
            buffer[position++] = (byte)value;
            buffer[position++] = (byte)(value >> 8);
        }

        public static void WriteInt16(byte[] buffer, ref int position, short value)
        {
            WriteUInt16(buffer, ref position, unchecked((ushort)value));
        }

        public static void WriteUInt32(byte[] buffer, ref int position, uint value)
        {
            buffer[position++] = (byte)value;
            buffer[position++] = (byte)(value >> 8);
            buffer[position++] = (byte)(value >> 16);
            buffer[position++] = (byte)(value >> 24);
        }

        public static void WriteInt32(byte[] buffer, ref int position, int value)
        {
            WriteUInt32(buffer, ref position, unchecked((uint)value));
        }

        public static void WriteUInt64(byte[] buffer, ref int position, ulong value)
        {
            WriteUInt32(buffer, ref position, (uint)value);
            WriteUInt32(buffer, ref position, (uint)(value >> 32));
        }

        public static void WriteSingle(byte[] buffer, ref int position, float value)
        {
            WriteInt32(buffer, ref position, BitConverter.SingleToInt32Bits(value));
        }

        public static void WriteHeader(
            byte[] buffer,
            ref int position,
            in NetworkPacketHeader header)
        {
            WriteUInt16(buffer, ref position, header.ProtocolVersion);
            WriteUInt64(buffer, ref position, header.SessionEpoch);
            WriteUInt32(buffer, ref position, header.Tick);
            WriteUInt32(buffer, ref position, header.Sequence);
        }

        public static void WriteSnapshotHeader(
            byte[] buffer,
            ref int position,
            in SnapshotHeader header)
        {
            WriteUInt16(buffer, ref position, header.ProtocolVersion);
            WriteUInt64(buffer, ref position, header.SessionEpoch);
            WriteUInt32(buffer, ref position, header.ServerTick);
            WriteUInt32(buffer, ref position, header.Sequence);
        }

        public static void WriteObjectId(
            byte[] buffer,
            ref int position,
            in NetworkObjectId objectId)
        {
            WriteUInt64(buffer, ref position, objectId.SessionEpoch);
            WriteUInt64(buffer, ref position, objectId.Value);
            WriteUInt32(buffer, ref position, objectId.Generation);
        }
    }

    internal struct NetworkByteReader
    {
        private readonly byte[] buffer;
        private readonly int end;
        private int position;

        public int Remaining => end - position;
        public int Position => position;

        public NetworkByteReader(byte[] buffer, int offset, int length)
        {
            this.buffer = buffer;
            position = offset;
            end = offset + length;
        }

        public bool TryReadByte(out byte value)
        {
            value = 0;
            if (position >= end)
            {
                return false;
            }

            value = buffer[position++];
            return true;
        }

        public bool TryReadUInt16(out ushort value)
        {
            value = 0;
            if (Remaining < 2)
            {
                return false;
            }

            value = (ushort)(buffer[position] | (buffer[position + 1] << 8));
            position += 2;
            return true;
        }

        public bool TryReadInt16(out short value)
        {
            value = 0;
            if (!TryReadUInt16(out var raw))
            {
                return false;
            }

            value = unchecked((short)raw);
            return true;
        }

        public bool TryReadUInt32(out uint value)
        {
            value = 0U;
            if (Remaining < 4)
            {
                return false;
            }

            value = buffer[position] |
                    ((uint)buffer[position + 1] << 8) |
                    ((uint)buffer[position + 2] << 16) |
                    ((uint)buffer[position + 3] << 24);
            position += 4;
            return true;
        }

        public bool TryReadInt32(out int value)
        {
            value = 0;
            if (!TryReadUInt32(out var raw))
            {
                return false;
            }

            value = unchecked((int)raw);
            return true;
        }

        public bool TryReadUInt64(out ulong value)
        {
            value = 0UL;
            if (!TryReadUInt32(out var low) || !TryReadUInt32(out var high))
            {
                return false;
            }

            value = low | ((ulong)high << 32);
            return true;
        }

        public bool TryReadSingle(out float value)
        {
            value = 0f;
            if (!TryReadInt32(out var raw))
            {
                return false;
            }

            value = BitConverter.Int32BitsToSingle(raw);
            return true;
        }

        public bool TryReadHeader(out NetworkPacketHeader header)
        {
            header = default;
            if (!TryReadUInt16(out var protocolVersion) ||
                !TryReadUInt64(out var sessionEpoch) ||
                !TryReadUInt32(out var tick) ||
                !TryReadUInt32(out var sequence))
            {
                return false;
            }

            header = new NetworkPacketHeader(
                protocolVersion,
                sessionEpoch,
                tick,
                sequence);
            return true;
        }

        public bool TryReadSnapshotHeader(out SnapshotHeader header)
        {
            header = default;
            if (!TryReadUInt16(out var protocolVersion) ||
                !TryReadUInt64(out var sessionEpoch) ||
                !TryReadUInt32(out var serverTick) ||
                !TryReadUInt32(out var sequence))
            {
                return false;
            }

            header = new SnapshotHeader(
                protocolVersion,
                sessionEpoch,
                serverTick,
                sequence);
            return true;
        }

        public bool TryReadObjectId(out NetworkObjectId objectId)
        {
            objectId = default;
            if (!TryReadUInt64(out var sessionEpoch) ||
                !TryReadUInt64(out var value) ||
                !TryReadUInt32(out var generation))
            {
                return false;
            }

            objectId = new NetworkObjectId(sessionEpoch, value, generation);
            return true;
        }
    }
}
