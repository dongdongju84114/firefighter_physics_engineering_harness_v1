using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Ragdoll;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Networking
{
    public static class RagdollSnapshotSerializer
    {
        public const int CompressedQuaternionSize = 7;
        public const int QuantizedVectorSize = 7;
        public const int EscapedVectorSize = 13;
        public const int BoneSize = CompressedQuaternionSize + 1;

        private const float SmallestThreeLimit = 0.7071067811865475f;
        private const float MaximumEscapedMagnitude = 1000000f;
        private const int FixedSizeExcludingVectorsAndBones = 248;

        public static int GetMaximumSerializedSize(int boneCount)
        {
            if (boneCount < 0 || boneCount > NetworkProtocol.MaximumRagdollBones)
            {
                return -1;
            }

            return FixedSizeExcludingVectorsAndBones +
                   (EscapedVectorSize * 5) +
                   (BoneSize * boneCount);
        }

        public static int GetSerializedSize(
            in RagdollSnapshot snapshot,
            NetworkPhysicsProfile profile)
        {
            if (!IsValidSnapshot(snapshot, profile))
            {
                return -1;
            }

            var size = FixedSizeExcludingVectorsAndBones;
            size += GetVectorSize(
                snapshot.RootPosition,
                profile.RootPositionRange,
                profile.RootPositionPrecision);
            size += GetVectorSize(
                snapshot.RootLinearVelocity,
                profile.LinearVelocityRange,
                profile.LinearVelocityPrecision);
            size += GetVectorSize(
                snapshot.RootAngularVelocity,
                profile.AngularVelocityRange,
                profile.AngularVelocityPrecision);
            size += GetVectorSize(
                snapshot.LeftGrip.LocalAnchor,
                profile.GripAnchorRange,
                profile.GripAnchorPrecision);
            size += GetVectorSize(
                snapshot.RightGrip.LocalAnchor,
                profile.GripAnchorRange,
                profile.GripAnchorPrecision);
            size += snapshot.BoneCount * BoneSize;
            return size;
        }

        public static bool TryWrite(
            in RagdollSnapshot snapshot,
            NetworkPhysicsProfile profile,
            byte[] destination,
            int offset,
            out int bytesWritten)
        {
            bytesWritten = 0;
            var size = GetSerializedSize(snapshot, profile);
            if (size < 0 || !NetworkByteCodec.HasRange(destination, offset, size))
            {
                return false;
            }

            var position = offset;
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                (byte)NetworkPacketKind.RagdollSnapshot);
            NetworkByteCodec.WriteSnapshotHeader(destination, ref position, snapshot.Header);
            NetworkByteCodec.WriteObjectId(destination, ref position, snapshot.CharacterId);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)snapshot.Mode);
            NetworkByteCodec.WriteUInt32(destination, ref position, snapshot.RigMappingHash);
            NetworkByteCodec.WriteUInt16(destination, ref position, snapshot.RigMappingVersion);
            WriteVector(
                destination,
                ref position,
                snapshot.RootPosition,
                profile.RootPositionRange,
                profile.RootPositionPrecision);
            WriteQuaternion(destination, ref position, snapshot.RootRotation);
            WriteVector(
                destination,
                ref position,
                snapshot.RootLinearVelocity,
                profile.LinearVelocityRange,
                profile.LinearVelocityPrecision);
            WriteVector(
                destination,
                ref position,
                snapshot.RootAngularVelocity,
                profile.AngularVelocityRange,
                profile.AngularVelocityPrecision);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)snapshot.BoneCount);
            NetworkByteCodec.WriteByte(
                destination,
                ref position,
                (byte)snapshot.CorrectionFlags);
            NetworkByteCodec.WriteByte(destination, ref position, snapshot.Stamina);
            WriteGrip(destination, ref position, snapshot.LeftGrip, profile);
            WriteGrip(destination, ref position, snapshot.RightGrip, profile);
            WriteHose(destination, ref position, snapshot.Hose);

            for (var i = 0; i < snapshot.BoneCount; i++)
            {
                WriteQuaternion(
                    destination,
                    ref position,
                    snapshot.BoneLocalRotations[i]);
                NetworkByteCodec.WriteByte(
                    destination,
                    ref position,
                    snapshot.BoneSleepingFlags[i]);
            }

            bytesWritten = position - offset;
            return bytesWritten == size;
        }

        public static bool TryRead(
            byte[] source,
            int offset,
            int length,
            NetworkPhysicsProfile profile,
            Quaternion[] boneRotationBuffer,
            byte[] sleepingFlagBuffer,
            out RagdollSnapshot snapshot)
        {
            snapshot = default;
            if (!IsValidProfile(profile) ||
                boneRotationBuffer == null ||
                sleepingFlagBuffer == null ||
                length < FixedSizeExcludingVectorsAndBones + (QuantizedVectorSize * 5) ||
                !NetworkByteCodec.HasRange(source, offset, length))
            {
                return false;
            }

            var reader = new NetworkByteReader(source, offset, length);
            if (!reader.TryReadByte(out var kind) ||
                kind != (byte)NetworkPacketKind.RagdollSnapshot ||
                !reader.TryReadSnapshotHeader(out var header) ||
                !reader.TryReadObjectId(out var characterId) ||
                !reader.TryReadByte(out var modeRaw) ||
                !reader.TryReadUInt32(out var rigMappingHash) ||
                !reader.TryReadUInt16(out var rigMappingVersion) ||
                !TryReadVector(
                    ref reader,
                    profile.RootPositionRange,
                    profile.RootPositionPrecision,
                    out var rootPosition) ||
                !TryReadQuaternion(ref reader, out var rootRotation) ||
                !TryReadVector(
                    ref reader,
                    profile.LinearVelocityRange,
                    profile.LinearVelocityPrecision,
                    out var rootLinearVelocity) ||
                !TryReadVector(
                    ref reader,
                    profile.AngularVelocityRange,
                    profile.AngularVelocityPrecision,
                    out var rootAngularVelocity) ||
                !reader.TryReadByte(out var boneCountRaw) ||
                !reader.TryReadByte(out var correctionFlagsRaw) ||
                !reader.TryReadByte(out var stamina) ||
                !TryReadGrip(ref reader, profile, out var leftGrip) ||
                !TryReadGrip(ref reader, profile, out var rightGrip) ||
                !TryReadHose(ref reader, out var hose))
            {
                return false;
            }

            var boneCount = (int)boneCountRaw;
            if (boneCount > profile.MaximumRagdollBones ||
                boneCount > boneRotationBuffer.Length ||
                boneCount > sleepingFlagBuffer.Length ||
                reader.Remaining != boneCount * BoneSize)
            {
                return false;
            }

            var boneDataOffset = reader.Position;
            for (var i = 0; i < boneCount; i++)
            {
                if (!TryReadQuaternion(ref reader, out _) ||
                    !reader.TryReadByte(out var sleepingFlag) ||
                    sleepingFlag > 1)
                {
                    return false;
                }
            }

            if (reader.Remaining != 0)
            {
                return false;
            }

            var validationCandidate = new RagdollSnapshot(
                header,
                characterId,
                (RagdollMode)modeRaw,
                rigMappingHash,
                rigMappingVersion,
                rootPosition,
                rootRotation,
                rootLinearVelocity,
                rootAngularVelocity,
                boneRotationBuffer,
                sleepingFlagBuffer,
                0,
                leftGrip,
                rightGrip,
                stamina,
                hose,
                (RagdollCorrectionFlags)correctionFlagsRaw);
            if (!IsValidSnapshot(validationCandidate, profile))
            {
                return false;
            }

            var boneReader = new NetworkByteReader(
                source,
                boneDataOffset,
                boneCount * BoneSize);
            for (var i = 0; i < boneCount; i++)
            {
                if (!TryReadQuaternion(ref boneReader, out boneRotationBuffer[i]) ||
                    !boneReader.TryReadByte(out sleepingFlagBuffer[i]))
                {
                    return false;
                }
            }

            snapshot = new RagdollSnapshot(
                header,
                characterId,
                (RagdollMode)modeRaw,
                rigMappingHash,
                rigMappingVersion,
                rootPosition,
                rootRotation,
                rootLinearVelocity,
                rootAngularVelocity,
                boneRotationBuffer,
                sleepingFlagBuffer,
                boneCount,
                leftGrip,
                rightGrip,
                stamina,
                hose,
                (RagdollCorrectionFlags)correctionFlagsRaw);
            return true;
        }

        public static bool TryCompressQuaternion(
            Quaternion value,
            byte[] destination,
            int offset,
            out int bytesWritten)
        {
            bytesWritten = 0;
            if (!NetworkByteCodec.HasRange(destination, offset, CompressedQuaternionSize) ||
                !TryGetSmallestThree(value, out var largestIndex, out var a, out var b, out var c))
            {
                return false;
            }

            var position = offset;
            NetworkByteCodec.WriteByte(destination, ref position, largestIndex);
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(a));
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(b));
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(c));
            bytesWritten = CompressedQuaternionSize;
            return true;
        }

        public static bool TryDecompressQuaternion(
            byte[] source,
            int offset,
            int length,
            out Quaternion value,
            out int bytesRead)
        {
            value = Quaternion.identity;
            bytesRead = 0;
            if (length < CompressedQuaternionSize ||
                !NetworkByteCodec.HasRange(source, offset, length))
            {
                return false;
            }

            var reader = new NetworkByteReader(source, offset, length);
            if (!TryReadQuaternion(ref reader, out value))
            {
                return false;
            }

            bytesRead = CompressedQuaternionSize;
            return true;
        }

        private static bool IsValidSnapshot(
            in RagdollSnapshot snapshot,
            NetworkPhysicsProfile profile)
        {
            if (!IsValidProfile(profile) ||
                !snapshot.Header.IsValid ||
                snapshot.Header.ProtocolVersion != NetworkProtocol.CurrentVersion ||
                !snapshot.CharacterId.IsValid ||
                snapshot.CharacterId.SessionEpoch != snapshot.Header.SessionEpoch ||
                !snapshot.HasValidBuffers ||
                snapshot.BoneCount > profile.MaximumRagdollBones ||
                snapshot.RigMappingHash == 0U ||
                snapshot.RigMappingVersion == 0 ||
                !IsValidMode(snapshot.Mode) ||
                !IsValidCorrectionFlags(snapshot.CorrectionFlags) ||
                !IsFinite(snapshot.RootPosition) ||
                !IsFinite(snapshot.RootLinearVelocity) ||
                !IsFinite(snapshot.RootAngularVelocity) ||
                !IsValidQuaternion(snapshot.RootRotation) ||
                !IsValidGrip(snapshot.LeftGrip, snapshot.Header, snapshot.CharacterId) ||
                !IsValidGrip(snapshot.RightGrip, snapshot.Header, snapshot.CharacterId) ||
                !IsValidHose(snapshot.Hose, snapshot.Header))
            {
                return false;
            }

            if (GetVectorSize(
                    snapshot.RootPosition,
                    profile.RootPositionRange,
                    profile.RootPositionPrecision) < 0 ||
                GetVectorSize(
                    snapshot.RootLinearVelocity,
                    profile.LinearVelocityRange,
                    profile.LinearVelocityPrecision) < 0 ||
                GetVectorSize(
                    snapshot.RootAngularVelocity,
                    profile.AngularVelocityRange,
                    profile.AngularVelocityPrecision) < 0 ||
                GetVectorSize(
                    snapshot.LeftGrip.LocalAnchor,
                    profile.GripAnchorRange,
                    profile.GripAnchorPrecision) < 0 ||
                GetVectorSize(
                    snapshot.RightGrip.LocalAnchor,
                    profile.GripAnchorRange,
                    profile.GripAnchorPrecision) < 0)
            {
                return false;
            }

            for (var i = 0; i < snapshot.BoneCount; i++)
            {
                if (!IsValidQuaternion(snapshot.BoneLocalRotations[i]) ||
                    snapshot.BoneSleepingFlags[i] > 1)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsValidProfile(NetworkPhysicsProfile profile)
        {
            return profile != null &&
                   profile.MaximumRagdollBones > 0 &&
                   profile.MaximumRagdollBones <= NetworkProtocol.MaximumRagdollBones &&
                   IsFinitePositive(profile.RootPositionRange) &&
                   IsFinitePositive(profile.RootPositionPrecision) &&
                   IsFinitePositive(profile.LinearVelocityRange) &&
                   IsFinitePositive(profile.LinearVelocityPrecision) &&
                   IsFinitePositive(profile.AngularVelocityRange) &&
                   IsFinitePositive(profile.AngularVelocityPrecision) &&
                   IsFinitePositive(profile.GripAnchorRange) &&
                   IsFinitePositive(profile.GripAnchorPrecision);
        }

        private static bool IsValidGrip(
            in GripSnapshot grip,
            in SnapshotHeader rootHeader,
            in NetworkObjectId characterId)
        {
            if (!HeadersMatch(grip.Header, rootHeader) ||
                grip.CharacterId != characterId ||
                (grip.Hand != HandSide.Left && grip.Hand != HandSide.Right) ||
                (byte)grip.Role > (byte)GripNetworkRole.Secondary ||
                (byte)grip.State > (byte)GripState.Cooldown ||
                !IsFinite(grip.LocalAnchor))
            {
                return false;
            }

            var requiresTarget = grip.Role == GripNetworkRole.Primary ||
                                 grip.Role == GripNetworkRole.Secondary;
            var hasValidTarget = grip.TargetId.IsValid &&
                                 grip.TargetId.SessionEpoch == rootHeader.SessionEpoch;
            if (requiresTarget != hasValidTarget ||
                (!requiresTarget && !NetworkByteCodec.IsDefaultObjectId(grip.TargetId)) ||
                (!requiresTarget && grip.LocalAnchor != Vector3.zero))
            {
                return false;
            }

            return grip.Role switch
            {
                GripNetworkRole.None =>
                    grip.State != GripState.LatchedPrimary &&
                    grip.State != GripState.LatchedSecondary,
                GripNetworkRole.Primary => grip.State == GripState.LatchedPrimary,
                GripNetworkRole.Secondary => grip.State == GripState.LatchedSecondary,
                _ => false,
            };
        }

        private static bool IsValidHose(
            in HoseSnapshot hose,
            in SnapshotHeader rootHeader)
        {
            if (!HeadersMatch(hose.Header, rootHeader) ||
                hose.NozzleState > (byte)HoseConnectionState.Invalid ||
                (hose.NozzleState != (byte)HoseConnectionState.Connected &&
                 hose.Pressure != 0))
            {
                return false;
            }

            var bothDefault = NetworkByteCodec.IsDefaultObjectId(hose.HoseId) &&
                              NetworkByteCodec.IsDefaultObjectId(hose.NozzleId);
            var bothValid = hose.HoseId.IsValid &&
                            hose.NozzleId.IsValid &&
                            hose.HoseId.SessionEpoch == rootHeader.SessionEpoch &&
                            hose.NozzleId.SessionEpoch == rootHeader.SessionEpoch;
            if (hose.NozzleState == (byte)HoseConnectionState.Disconnected)
            {
                return bothDefault &&
                       hose.Pressure == 0 &&
                       hose.WobbleSeed == 0 &&
                       hose.WobbleTick == 0U;
            }

            return bothValid;
        }

        private static bool IsValidMode(RagdollMode mode)
        {
            return (byte)mode <= (byte)RagdollMode.Recovering;
        }

        private static bool HeadersMatch(
            in SnapshotHeader candidate,
            in SnapshotHeader expected)
        {
            return candidate.IsValid &&
                   candidate.ProtocolVersion == expected.ProtocolVersion &&
                   candidate.SessionEpoch == expected.SessionEpoch &&
                   candidate.ServerTick == expected.ServerTick &&
                   candidate.Sequence == expected.Sequence;
        }

        private static bool IsValidCorrectionFlags(RagdollCorrectionFlags flags)
        {
            const RagdollCorrectionFlags knownFlags =
                RagdollCorrectionFlags.Teleport |
                RagdollCorrectionFlags.AuthorityReset |
                RagdollCorrectionFlags.FullState;
            return (flags & ~knownFlags) == 0;
        }

        private static int GetVectorSize(Vector3 value, float range, float precision)
        {
            if (!IsFinite(value) ||
                !IsFinitePositive(range) ||
                !IsFinitePositive(precision) ||
                !IsWithinEscapeLimit(value))
            {
                return -1;
            }

            return CanQuantize(value, range, precision)
                ? QuantizedVectorSize
                : EscapedVectorSize;
        }

        private static bool CanQuantize(Vector3 value, float range, float precision)
        {
            var maximumQuantizedMagnitude = precision * short.MaxValue;
            var usableRange = Mathf.Min(range, maximumQuantizedMagnitude);
            return Mathf.Abs(value.x) <= usableRange &&
                   Mathf.Abs(value.y) <= usableRange &&
                   Mathf.Abs(value.z) <= usableRange;
        }

        private static void WriteVector(
            byte[] destination,
            ref int position,
            Vector3 value,
            float range,
            float precision)
        {
            if (CanQuantize(value, range, precision))
            {
                NetworkByteCodec.WriteByte(destination, ref position, 0);
                NetworkByteCodec.WriteInt16(
                    destination,
                    ref position,
                    QuantizeVectorPart(value.x, precision));
                NetworkByteCodec.WriteInt16(
                    destination,
                    ref position,
                    QuantizeVectorPart(value.y, precision));
                NetworkByteCodec.WriteInt16(
                    destination,
                    ref position,
                    QuantizeVectorPart(value.z, precision));
                return;
            }

            NetworkByteCodec.WriteByte(destination, ref position, 1);
            NetworkByteCodec.WriteSingle(destination, ref position, value.x);
            NetworkByteCodec.WriteSingle(destination, ref position, value.y);
            NetworkByteCodec.WriteSingle(destination, ref position, value.z);
        }

        private static bool TryReadVector(
            ref NetworkByteReader reader,
            float range,
            float precision,
            out Vector3 value)
        {
            value = Vector3.zero;
            if (!reader.TryReadByte(out var marker))
            {
                return false;
            }

            if (marker == 0)
            {
                if (!reader.TryReadInt16(out var x) ||
                    !reader.TryReadInt16(out var y) ||
                    !reader.TryReadInt16(out var z))
                {
                    return false;
                }

                value = new Vector3(x * precision, y * precision, z * precision);
                var tolerance = precision * 0.51f;
                return Mathf.Abs(value.x) <= range + tolerance &&
                       Mathf.Abs(value.y) <= range + tolerance &&
                       Mathf.Abs(value.z) <= range + tolerance &&
                       IsFinite(value);
            }

            if (marker != 1 ||
                !reader.TryReadSingle(out var escapedX) ||
                !reader.TryReadSingle(out var escapedY) ||
                !reader.TryReadSingle(out var escapedZ))
            {
                return false;
            }

            value = new Vector3(escapedX, escapedY, escapedZ);
            return IsFinite(value) && IsWithinEscapeLimit(value);
        }

        private static short QuantizeVectorPart(float value, float precision)
        {
            return (short)Mathf.Clamp(
                Mathf.RoundToInt(value / precision),
                -short.MaxValue,
                short.MaxValue);
        }

        private static void WriteQuaternion(
            byte[] destination,
            ref int position,
            Quaternion value)
        {
            TryGetSmallestThree(value, out var largestIndex, out var a, out var b, out var c);
            NetworkByteCodec.WriteByte(destination, ref position, largestIndex);
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(a));
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(b));
            NetworkByteCodec.WriteUInt16(destination, ref position, QuantizeQuaternionPart(c));
        }

        private static bool TryReadQuaternion(
            ref NetworkByteReader reader,
            out Quaternion value)
        {
            value = Quaternion.identity;
            if (!reader.TryReadByte(out var largestIndex) ||
                !reader.TryReadUInt16(out var aRaw) ||
                !reader.TryReadUInt16(out var bRaw) ||
                !reader.TryReadUInt16(out var cRaw) ||
                largestIndex > 3)
            {
                return false;
            }

            var a = DequantizeQuaternionPart(aRaw);
            var b = DequantizeQuaternionPart(bRaw);
            var c = DequantizeQuaternionPart(cRaw);
            var missingSquared = 1f - ((a * a) + (b * b) + (c * c));
            if (!IsFinite(missingSquared) || missingSquared < -0.0001f)
            {
                return false;
            }

            var missing = Mathf.Sqrt(Mathf.Max(0f, missingSquared));
            var largestStoredPart = Mathf.Max(
                Mathf.Abs(a),
                Mathf.Max(Mathf.Abs(b), Mathf.Abs(c)));
            if (missing + 0.0001f < largestStoredPart)
            {
                return false;
            }

            switch (largestIndex)
            {
                case 0:
                    value = new Quaternion(missing, a, b, c);
                    break;
                case 1:
                    value = new Quaternion(a, missing, b, c);
                    break;
                case 2:
                    value = new Quaternion(a, b, missing, c);
                    break;
                default:
                    value = new Quaternion(a, b, c, missing);
                    break;
            }

            value = Normalize(value);
            return IsFinite(value);
        }

        private static bool TryGetSmallestThree(
            Quaternion value,
            out byte largestIndex,
            out float a,
            out float b,
            out float c)
        {
            largestIndex = 0;
            a = 0f;
            b = 0f;
            c = 0f;
            if (!IsFinite(value))
            {
                return false;
            }

            var magnitudeSquared = (value.x * value.x) +
                                   (value.y * value.y) +
                                   (value.z * value.z) +
                                   (value.w * value.w);
            if (!IsFinite(magnitudeSquared) || magnitudeSquared < 0.00000001f)
            {
                return false;
            }

            value = Normalize(value);
            var xAbs = Mathf.Abs(value.x);
            var yAbs = Mathf.Abs(value.y);
            var zAbs = Mathf.Abs(value.z);
            var wAbs = Mathf.Abs(value.w);
            var largest = xAbs;
            largestIndex = 0;
            if (yAbs > largest)
            {
                largest = yAbs;
                largestIndex = 1;
            }

            if (zAbs > largest)
            {
                largest = zAbs;
                largestIndex = 2;
            }

            if (wAbs > largest)
            {
                largestIndex = 3;
            }

            var dropped = GetQuaternionPart(value, largestIndex);
            if (dropped < 0f)
            {
                value = new Quaternion(-value.x, -value.y, -value.z, -value.w);
            }

            var writeIndex = 0;
            for (byte sourceIndex = 0; sourceIndex < 4; sourceIndex++)
            {
                if (sourceIndex == largestIndex)
                {
                    continue;
                }

                var part = GetQuaternionPart(value, sourceIndex);
                if (writeIndex == 0)
                {
                    a = part;
                }
                else if (writeIndex == 1)
                {
                    b = part;
                }
                else
                {
                    c = part;
                }

                writeIndex++;
            }

            return true;
        }

        private static float GetQuaternionPart(Quaternion value, byte index)
        {
            return index switch
            {
                0 => value.x,
                1 => value.y,
                2 => value.z,
                _ => value.w,
            };
        }

        private static ushort QuantizeQuaternionPart(float value)
        {
            var normalized = Mathf.Clamp01(
                (value + SmallestThreeLimit) / (SmallestThreeLimit * 2f));
            return (ushort)Mathf.RoundToInt(normalized * ushort.MaxValue);
        }

        private static float DequantizeQuaternionPart(ushort value)
        {
            return ((value / (float)ushort.MaxValue) * (SmallestThreeLimit * 2f)) -
                   SmallestThreeLimit;
        }

        private static void WriteGrip(
            byte[] destination,
            ref int position,
            in GripSnapshot grip,
            NetworkPhysicsProfile profile)
        {
            NetworkByteCodec.WriteSnapshotHeader(destination, ref position, grip.Header);
            NetworkByteCodec.WriteObjectId(destination, ref position, grip.CharacterId);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)grip.Hand);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)grip.Role);
            NetworkByteCodec.WriteByte(destination, ref position, (byte)grip.State);
            NetworkByteCodec.WriteObjectId(destination, ref position, grip.TargetId);
            WriteVector(
                destination,
                ref position,
                grip.LocalAnchor,
                profile.GripAnchorRange,
                profile.GripAnchorPrecision);
            NetworkByteCodec.WriteByte(destination, ref position, grip.Stamina);
        }

        private static bool TryReadGrip(
            ref NetworkByteReader reader,
            NetworkPhysicsProfile profile,
            out GripSnapshot grip)
        {
            grip = default;
            if (!reader.TryReadSnapshotHeader(out var header) ||
                !reader.TryReadObjectId(out var characterId) ||
                !reader.TryReadByte(out var handRaw) ||
                !reader.TryReadByte(out var roleRaw) ||
                !reader.TryReadByte(out var stateRaw) ||
                !reader.TryReadObjectId(out var targetId) ||
                !TryReadVector(
                    ref reader,
                    profile.GripAnchorRange,
                    profile.GripAnchorPrecision,
                    out var localAnchor) ||
                !reader.TryReadByte(out var stamina))
            {
                return false;
            }

            grip = new GripSnapshot(
                header,
                characterId,
                (HandSide)handRaw,
                (GripNetworkRole)roleRaw,
                (GripState)stateRaw,
                targetId,
                localAnchor,
                stamina);
            return true;
        }

        private static void WriteHose(
            byte[] destination,
            ref int position,
            in HoseSnapshot hose)
        {
            NetworkByteCodec.WriteSnapshotHeader(destination, ref position, hose.Header);
            NetworkByteCodec.WriteObjectId(destination, ref position, hose.HoseId);
            NetworkByteCodec.WriteObjectId(destination, ref position, hose.NozzleId);
            NetworkByteCodec.WriteByte(destination, ref position, hose.Pressure);
            NetworkByteCodec.WriteByte(destination, ref position, hose.NozzleState);
            NetworkByteCodec.WriteInt32(destination, ref position, hose.WobbleSeed);
            NetworkByteCodec.WriteUInt32(destination, ref position, hose.WobbleTick);
        }

        private static bool TryReadHose(
            ref NetworkByteReader reader,
            out HoseSnapshot hose)
        {
            hose = default;
            if (!reader.TryReadSnapshotHeader(out var header) ||
                !reader.TryReadObjectId(out var hoseId) ||
                !reader.TryReadObjectId(out var nozzleId) ||
                !reader.TryReadByte(out var pressure) ||
                !reader.TryReadByte(out var nozzleState) ||
                !reader.TryReadInt32(out var wobbleSeed) ||
                !reader.TryReadUInt32(out var wobbleTick))
            {
                return false;
            }

            hose = new HoseSnapshot(
                header,
                hoseId,
                nozzleId,
                pressure,
                nozzleState,
                wobbleSeed,
                wobbleTick);
            return true;
        }

        private static Quaternion Normalize(Quaternion value)
        {
            var magnitude = Mathf.Sqrt(
                (value.x * value.x) +
                (value.y * value.y) +
                (value.z * value.z) +
                (value.w * value.w));
            if (!IsFinite(magnitude) || magnitude < 0.0000001f)
            {
                return Quaternion.identity;
            }

            var inverse = 1f / magnitude;
            return new Quaternion(
                value.x * inverse,
                value.y * inverse,
                value.z * inverse,
                value.w * inverse);
        }

        private static bool IsWithinEscapeLimit(Vector3 value)
        {
            return Mathf.Abs(value.x) <= MaximumEscapedMagnitude &&
                   Mathf.Abs(value.y) <= MaximumEscapedMagnitude &&
                   Mathf.Abs(value.z) <= MaximumEscapedMagnitude;
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.x) &&
                   IsFinite(value.y) &&
                   IsFinite(value.z) &&
                   IsFinite(value.w);
        }

        private static bool IsValidQuaternion(Quaternion value)
        {
            if (!IsFinite(value))
            {
                return false;
            }

            var magnitudeSquared = (value.x * value.x) +
                                   (value.y * value.y) +
                                   (value.z * value.z) +
                                   (value.w * value.w);
            return IsFinite(magnitudeSquared) && magnitudeSquared >= 0.00000001f;
        }

        private static bool IsFinitePositive(float value)
        {
            return IsFinite(value) && value > 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
