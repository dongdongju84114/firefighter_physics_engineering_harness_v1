using FireCoop.Core.Networking;
using FireCoop.Core.Surface;

namespace FireCoop.Networking
{
    public static class SurfaceDeltaSnapshotSerializer
    {
        public const int SerializedSize = 43;

        public static bool TryWrite(
            in SurfaceDeltaSnapshot snapshot,
            byte[] destination,
            int offset,
            out int bytesWritten)
        {
            bytesWritten = 0;
            if (!IsValid(snapshot) ||
                !NetworkByteCodec.HasRange(destination, offset, SerializedSize))
            {
                return false;
            }

            var position = offset;
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                (byte)NetworkPacketKind.SurfaceDelta);
            NetworkByteCodec.WriteSnapshotHeader(destination, ref position, snapshot.Header);
            NetworkByteCodec.WriteObjectId(destination, ref position, snapshot.SurfaceId);
            NetworkByteCodec.WriteUInt16(destination, ref position, snapshot.QuantizedWetness);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)snapshot.State);
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                snapshot.IsFullState ? (byte)1 : (byte)0);
            bytesWritten = position - offset;
            return bytesWritten == SerializedSize;
        }

        public static bool TryRead(
            byte[] source,
            int offset,
            int length,
            out SurfaceDeltaSnapshot snapshot)
        {
            snapshot = default;
            if (length != SerializedSize ||
                !NetworkByteCodec.HasRange(source, offset, length))
            {
                return false;
            }

            var reader = new NetworkByteReader(source, offset, length);
            if (!reader.TryReadByte(out var kind) ||
                kind != (byte)NetworkPacketKind.SurfaceDelta ||
                !reader.TryReadSnapshotHeader(out var header) ||
                !reader.TryReadObjectId(out var surfaceId) ||
                !reader.TryReadUInt16(out var quantizedWetness) ||
                !reader.TryReadByte(out var stateRaw) ||
                !reader.TryReadByte(out var fullStateRaw) ||
                fullStateRaw > 1 ||
                reader.Remaining != 0)
            {
                return false;
            }

            snapshot = new SurfaceDeltaSnapshot(
                header,
                surfaceId,
                quantizedWetness,
                (SurfaceState)stateRaw,
                fullStateRaw == 1);
            if (IsValid(snapshot))
            {
                return true;
            }

            snapshot = default;
            return false;
        }

        private static bool IsValid(in SurfaceDeltaSnapshot snapshot)
        {
            return snapshot.Header.IsValid &&
                   snapshot.Header.ProtocolVersion == NetworkProtocol.CurrentVersion &&
                   snapshot.SurfaceId.IsValid &&
                   snapshot.SurfaceId.SessionEpoch == snapshot.Header.SessionEpoch &&
                   (byte)snapshot.State <= (byte)SurfaceState.Saturated;
        }
    }
}
