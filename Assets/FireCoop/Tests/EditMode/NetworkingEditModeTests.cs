using System;
using System.Collections.Generic;
using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Ragdoll;
using FireCoop.Core.Surface;
using FireCoop.Editor;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using FireCoop.Surface;
using FireCoop.Steam;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.EditMode
{
    public sealed class NetworkingEditModeTests
    {
        private const ulong SessionEpoch = 9001UL;
        private const ulong CharacterValue = 41UL;
        private const ulong ClientPeerId = 2UL;
        private const ulong ServerPeerId = 1UL;

        [Test]
        public void StableId_RebindAdvancesGenerationAndRejectsOldSessionIdentity()
        {
            var gameObject = new GameObject("NetworkStableIdTest");
            try
            {
                var stableId = gameObject.AddComponent<NetworkStableId>();
                Assert.That(stableId.ConfigureForTests(CharacterValue, 7U), Is.True);
                Assert.That(stableId.TryBindSession(SessionEpoch), Is.True);
                var firstIdentity = stableId.ObjectId;

                Assert.That(firstIdentity.IsValid, Is.True);
                Assert.That(firstIdentity.Generation, Is.EqualTo(7U));
                Assert.That(stableId.TryBindSession(SessionEpoch + 1UL), Is.False);
                Assert.That(stableId.TryReleaseSession(SessionEpoch + 1UL), Is.False);
                Assert.That(stableId.TryReleaseSession(SessionEpoch), Is.True);
                Assert.That(stableId.IsSessionBound, Is.False);
                Assert.That(stableId.Generation, Is.EqualTo(8U));

                Assert.That(stableId.TryBindSession(SessionEpoch + 1UL), Is.True);
                var secondIdentity = stableId.ObjectId;
                Assert.That(secondIdentity.SessionEpoch, Is.EqualTo(SessionEpoch + 1UL));
                Assert.That(secondIdentity.Generation, Is.EqualTo(8U));
                Assert.That(secondIdentity, Is.Not.EqualTo(firstIdentity));
                Assert.That(stableId.Matches(firstIdentity), Is.False);
                Assert.That(stableId.Matches(secondIdentity), Is.True);

                Assert.That(
                    stableId.TryRebindSession(SessionEpoch + 1UL, SessionEpoch + 2UL),
                    Is.True);
                Assert.That(stableId.SessionEpoch, Is.EqualTo(SessionEpoch + 2UL));
                Assert.That(stableId.Generation, Is.EqualTo(9U));
                Assert.That(stableId.TryAdvanceGeneration(SessionEpoch), Is.False);
                Assert.That(
                    stableId.TryAdvanceGeneration(SessionEpoch + 2UL),
                    Is.True);
                Assert.That(stableId.Generation, Is.EqualTo(10U));
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void StableId_DefaultRequiresExplicitUniqueValueBeforeSessionBind()
        {
            var firstObject = new GameObject("DefaultNetworkStableIdFirst");
            var secondObject = new GameObject("DefaultNetworkStableIdSecond");
            try
            {
                var first = firstObject.AddComponent<NetworkStableId>();
                var second = secondObject.AddComponent<NetworkStableId>();

                Assert.That(first.StableValue, Is.Zero);
                Assert.That(second.StableValue, Is.Zero);
                Assert.That(first.TryBindSession(SessionEpoch), Is.False);
                Assert.That(second.TryBindSession(SessionEpoch), Is.False);
                Assert.That(first.ObjectId.IsValid, Is.False);
                Assert.That(second.ObjectId.IsValid, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(secondObject);
                Object.DestroyImmediate(firstObject);
            }
        }

        [Test]
        public void Step5Bootstrap_CreatesValidProfileAndAuthoritySafeHarnessPrefab()
        {
            const string profilePath =
                "Assets/FireCoop/Settings/DefaultNetworkPhysicsProfile.asset";
            const string prefabPath =
                "Assets/FireCoop/Prefabs/NetworkPhysicsHarness.prefab";
            FireCoopProjectBootstrap.CreateStep5Assets();

            var profile = AssetDatabase.LoadAssetAtPath<NetworkPhysicsProfile>(profilePath);
            Assert.That(profile, Is.Not.Null);
            Assert.That(profile.IsValid(out var diagnosticCode), Is.True, diagnosticCode);
            Assert.That(profile.PhysicsRateHz, Is.EqualTo(60));
            Assert.That(profile.CommandSendRateHz, Is.EqualTo(60));
            Assert.That(profile.SnapshotSendRateHz, Is.EqualTo(20));
            Assert.That(profile.SurfaceSendRateHz, Is.EqualTo(10));
            Assert.That(profile.InterpolationDelaySeconds, Is.EqualTo(0.1f));
            Assert.That(profile.MaximumCommandAgeTicks, Is.EqualTo(18U));

            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefabAsset, Is.Not.Null);
            var prefabRoot = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var bootstrap = prefabRoot.GetComponent<NetworkPhysicsHarnessBootstrap>();
                var coordinator = prefabRoot.GetComponent<PhysicsTickCoordinator>();
                var serverAuthority = prefabRoot.GetComponent<ServerPhysicsAuthority>();
                Assert.That(bootstrap, Is.Not.Null);
                Assert.That(coordinator, Is.Not.Null);
                Assert.That(serverAuthority, Is.Not.Null);
                Assert.That(bootstrap.Profile, Is.SameAs(profile));
                Assert.That(bootstrap.SessionEpoch, Is.EqualTo(20260720UL));
                Assert.That(bootstrap.MaximumPlayers, Is.EqualTo(4));
                Assert.That(bootstrap.ServerRole, Is.True);
                Assert.That(bootstrap.TryInitialize(), Is.True, bootstrap.InitializationError);
                Assert.That(bootstrap.IsInitialized, Is.True);
                Assert.That(coordinator.HasSimulationAuthority, Is.True);
                Assert.That(serverAuthority.HasSimulationAuthority, Is.True);

                var rigidbodies = prefabRoot.GetComponentsInChildren<Rigidbody>(true);
                Assert.That(rigidbodies.Length, Is.EqualTo(4));
                for (var i = 0; i < rigidbodies.Length; i++)
                {
                    Assert.That(rigidbodies[i].isKinematic, Is.True);
                    Assert.That(
                        rigidbodies[i].interpolation,
                        Is.EqualTo(RigidbodyInterpolation.None));
                }

                var identities = prefabRoot.GetComponentsInChildren<NetworkStableId>(true);
                Assert.That(identities.Length, Is.EqualTo(5));
                var stableValues = new HashSet<ulong>();
                for (var i = 0; i < identities.Length; i++)
                {
                    Assert.That(identities[i].StableValue, Is.Not.Zero);
                    Assert.That(identities[i].Generation, Is.Not.Zero);
                    Assert.That(stableValues.Add(identities[i].StableValue), Is.True);
                }

                var transforms = prefabRoot.GetComponentsInChildren<Transform>(true);
                var missingScriptCount = 0;
                for (var i = 0; i < transforms.Length; i++)
                {
                    missingScriptCount +=
                        GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(
                            transforms[i].gameObject);
                }

                Assert.That(missingScriptCount, Is.Zero);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        [Test]
        public void SequenceComparison_IsWrapSafeAndRejectsReorderOrHalfRangeAmbiguity()
        {
            Assert.That(NetworkProtocol.IsNewerSequence(0U, uint.MaxValue), Is.True);
            Assert.That(NetworkProtocol.IsNewerSequence(1U, uint.MaxValue), Is.True);
            Assert.That(NetworkProtocol.IsNewerSequence(uint.MaxValue, 0U), Is.False);
            Assert.That(NetworkProtocol.IsNewerSequence(10U, 10U), Is.False);
            Assert.That(NetworkProtocol.IsNewerSequence(9U, 10U), Is.False);
            Assert.That(NetworkProtocol.IsNewerSequence(11U, 10U), Is.True);
            Assert.That(NetworkProtocol.IsNewerSequence(0x80000000U, 0U), Is.False);
        }

        [Test]
        public void CommandSerializer_RoundTripsExact57And77BytePackets()
        {
            var withoutCandidate = CreateCommand(17U, 91U, false);
            var withCandidate = CreateCommand(18U, 92U, true);

            AssertCommandRoundTrip(
                withoutCandidate,
                CharacterPhysicsCommandSerializer.SerializedSizeWithoutCandidate);
            AssertCommandRoundTrip(
                withCandidate,
                CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate);
        }

        [Test]
        public void SurfaceDeltaSerializer_RoundTripsExactPacketAndRejectsMalformedEnums()
        {
            var snapshot = new SurfaceDeltaSnapshot(
                Header(321U, 44U),
                new NetworkObjectId(SessionEpoch, 901UL, 3U),
                43210,
                SurfaceState.Wet,
                true);
            var buffer = new byte[SurfaceDeltaSnapshotSerializer.SerializedSize + 1];

            Assert.That(
                SurfaceDeltaSnapshotSerializer.TryWrite(
                    snapshot,
                    buffer,
                    0,
                    out var bytesWritten),
                Is.True);
            Assert.That(bytesWritten, Is.EqualTo(SurfaceDeltaSnapshotSerializer.SerializedSize));
            Assert.That(
                SurfaceDeltaSnapshotSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten,
                    out var decoded),
                Is.True);
            AssertSurfaceSnapshotsEqual(snapshot, decoded);
            Assert.That(
                SurfaceDeltaSnapshotSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten + 1,
                    out _),
                Is.False);

            buffer[bytesWritten - 1] = 2;
            Assert.That(
                SurfaceDeltaSnapshotSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten,
                    out _),
                Is.False);
            buffer[bytesWritten - 1] = 1;
            buffer[bytesWritten - 2] = byte.MaxValue;
            Assert.That(
                SurfaceDeltaSnapshotSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten,
                    out _),
                Is.False);
        }

        [Test]
        public void CommandSerializer_RejectsEveryTruncationAndMalformedEnvelope()
        {
            var command = CreateCommand(101U, 202U, true);
            var buffer = new byte[CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate + 1];
            Assert.That(
                CharacterPhysicsCommandSerializer.TryWrite(
                    command,
                    buffer,
                    0,
                    out var bytesWritten),
                Is.True);

            for (var length = 0; length < bytesWritten; length++)
            {
                Assert.That(
                    CharacterPhysicsCommandSerializer.TryRead(
                        buffer,
                        0,
                        length,
                        out _),
                    Is.False,
                    $"Truncated command length {length} was accepted.");
            }

            Assert.That(
                CharacterPhysicsCommandSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten + 1,
                    out _),
                Is.False,
                "Trailing bytes must not be accepted.");
            Assert.That(
                CharacterPhysicsCommandSerializer.TryRead(
                    buffer,
                    -1,
                    bytesWritten,
                    out _),
                Is.False);
            Assert.That(
                CharacterPhysicsCommandSerializer.TryRead(
                    null,
                    0,
                    bytesWritten,
                    out _),
                Is.False);

            AssertMalformedCommandByte(buffer, bytesWritten, 0, 0xFF);
            AssertMalformedCommandByte(buffer, bytesWritten, 1, 0x02);
            AssertMalformedCommandByte(buffer, bytesWritten, 3, (byte)(buffer[3] ^ 0x01));
            AssertMalformedCommandByte(buffer, bytesWritten, 45, 0x80);
            AssertMalformedCommandByte(buffer, bytesWritten, 56, 0x02);

            var wrongProtocol = CreateCommand(
                1U,
                1U,
                false,
                protocolVersion: NetworkProtocol.CurrentVersion + 1);
            Assert.That(
                CharacterPhysicsCommandSerializer.TryWrite(
                    wrongProtocol,
                    buffer,
                    0,
                    out _),
                Is.False);

            var wrongSessionId = new NetworkObjectId(SessionEpoch + 1UL, 1UL, 1U);
            var sessionMismatch = new CharacterPhysicsCommand(
                new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    1U,
                    1U),
                wrongSessionId,
                0,
                0,
                0,
                0,
                CharacterInputFlags.None,
                0U,
                0U,
                0,
                default);
            Assert.That(
                CharacterPhysicsCommandSerializer.TryWrite(
                    sessionMismatch,
                    buffer,
                    0,
                    out _),
                Is.False);
        }

        [Test]
        public void Validator_AcceptsWrapBoundaryAndSanitizesMoveAndPitch()
        {
            var validator = new ServerCommandValidator(maximumPitchMagnitude: 12000);
            var command = new CharacterPhysicsCommand(
                new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    100U,
                    0U),
                CharacterId(),
                sbyte.MinValue,
                sbyte.MaxValue,
                short.MaxValue,
                short.MinValue,
                CharacterInputFlags.LeftGripHeld |
                CharacterInputFlags.LeftGripPressed,
                33U,
                0U,
                byte.MaxValue,
                CandidateId());
            var context = ValidationContext(
                serverTick: 100U,
                lastSequence: uint.MaxValue,
                hasSequence: true,
                lastClientTick: 99U,
                minimumSpacing: 1U);

            Assert.That(
                validator.TryValidate(
                    command,
                    context,
                    out var sanitized,
                    out var failure),
                Is.True);
            Assert.That(failure, Is.EqualTo(CommandValidationFailure.None));
            Assert.That(sanitized.MoveX, Is.EqualTo(-127));
            Assert.That(sanitized.MoveY, Is.EqualTo(sbyte.MaxValue));
            Assert.That(sanitized.LookPitch, Is.EqualTo(-12000));
            Assert.That(sanitized.Sequence, Is.Zero);
            Assert.That(sanitized.PressureTarget, Is.EqualTo(byte.MaxValue));
            Assert.That(sanitized.CandidateHintId, Is.EqualTo(CandidateId()));
        }

        [Test]
        public void Validator_RejectsProtocolSessionOwnerSequenceTickAndRateViolations()
        {
            var validator = new ServerCommandValidator();
            var baseline = CreateCommand(11U, 100U, false);

            AssertValidationFailure(
                validator,
                CreateCommand(
                    11U,
                    100U,
                    false,
                    protocolVersion: NetworkProtocol.CurrentVersion + 1),
                ValidationContext(100U),
                CommandValidationFailure.ProtocolMismatch);

            var otherSessionHeader = new NetworkPacketHeader(
                NetworkProtocol.CurrentVersion,
                SessionEpoch + 1UL,
                100U,
                11U);
            var otherSessionCommand = new CharacterPhysicsCommand(
                otherSessionHeader,
                new NetworkObjectId(SessionEpoch + 1UL, CharacterValue, 1U),
                0,
                0,
                0,
                0,
                CharacterInputFlags.None,
                0U,
                0U,
                0,
                default);
            AssertValidationFailure(
                validator,
                otherSessionCommand,
                ValidationContext(100U),
                CommandValidationFailure.SessionMismatch);

            AssertValidationFailure(
                validator,
                baseline,
                ValidationContext(100U, sourcePeerId: 3UL),
                CommandValidationFailure.OwnerMismatch);
            AssertValidationFailure(
                validator,
                baseline,
                ValidationContext(
                    100U,
                    expectedCharacter: new NetworkObjectId(
                        SessionEpoch,
                        CharacterValue + 1UL,
                        1U)),
                CommandValidationFailure.UnknownCharacter);
            AssertValidationFailure(
                validator,
                baseline,
                ValidationContext(100U, 11U, true, 99U),
                CommandValidationFailure.DuplicateSequence);
            AssertValidationFailure(
                validator,
                CreateCommand(10U, 100U, false),
                ValidationContext(100U, 11U, true, 99U),
                CommandValidationFailure.StaleSequence);
            AssertValidationFailure(
                validator,
                CreateCommand(12U, 103U, false),
                ValidationContext(100U, 11U, true, 99U),
                CommandValidationFailure.FutureTick);
            AssertValidationFailure(
                validator,
                CreateCommand(12U, 89U, false),
                ValidationContext(100U, 11U, true, 88U),
                CommandValidationFailure.ExpiredTick);
            AssertValidationFailure(
                validator,
                CreateCommand(12U, 100U, false),
                ValidationContext(
                    100U,
                    11U,
                    true,
                    99U,
                    minimumSpacing: 2U),
                CommandValidationFailure.RateExceeded);

            Assert.That(
                validator.TryValidate(
                    CreateCommand(12U, 101U, false),
                    ValidationContext(
                        101U,
                        11U,
                        true,
                        99U,
                        minimumSpacing: 2U),
                    out _,
                    out var acceptedFailure),
                Is.True);
            Assert.That(acceptedFailure, Is.EqualTo(CommandValidationFailure.None));
        }

        [Test]
        public void Validator_RejectsImpossibleGripEdgesAndMalformedCandidateHint()
        {
            var validator = new ServerCommandValidator();
            var invalidFlags = new[]
            {
                CharacterInputFlags.LeftGripPressed,
                CharacterInputFlags.LeftGripHeld | CharacterInputFlags.LeftGripReleased,
                CharacterInputFlags.LeftGripHeld |
                CharacterInputFlags.LeftGripPressed |
                CharacterInputFlags.LeftGripReleased,
                CharacterInputFlags.RightGripPressed |
                CharacterInputFlags.RightGripReleased,
            };

            for (var i = 0; i < invalidFlags.Length; i++)
            {
                var command = CommandWithFlags(invalidFlags[i]);
                AssertValidationFailure(
                    validator,
                    command,
                    ValidationContext(100U),
                    CommandValidationFailure.InvalidInput);
            }

            var malformedCandidate = new NetworkObjectId(SessionEpoch, 0UL, 1U);
            var malformedHintCommand = new CharacterPhysicsCommand(
                new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    100U,
                    1U),
                CharacterId(),
                0,
                0,
                0,
                0,
                CharacterInputFlags.None,
                0U,
                0U,
                0,
                malformedCandidate);
            AssertValidationFailure(
                validator,
                malformedHintCommand,
                ValidationContext(100U),
                CommandValidationFailure.CandidateHintInvalid);
        }

        [Test]
        public void QuaternionCompression_RandomizedRoundTripStaysWithinErrorBound()
        {
            var random = new System.Random(20260720);
            var buffer = new byte[RagdollSnapshotSerializer.CompressedQuaternionSize];
            for (var i = 0; i < 1000; i++)
            {
                var source = Quaternion.Euler(
                    NextRange(random, -180f, 180f),
                    NextRange(random, -180f, 180f),
                    NextRange(random, -180f, 180f));
                Assert.That(
                    RagdollSnapshotSerializer.TryCompressQuaternion(
                        source,
                        buffer,
                        0,
                        out var bytesWritten),
                    Is.True);
                Assert.That(
                    bytesWritten,
                    Is.EqualTo(RagdollSnapshotSerializer.CompressedQuaternionSize));
                Assert.That(
                    RagdollSnapshotSerializer.TryDecompressQuaternion(
                        buffer,
                        0,
                        bytesWritten,
                        out var roundTripped,
                        out var bytesRead),
                    Is.True);
                Assert.That(bytesRead, Is.EqualTo(bytesWritten));
                Assert.That(
                    Quaternion.Angle(source, roundTripped),
                    Is.LessThan(0.01f),
                    $"Quaternion sample {i} exceeded the error bound.");
            }

            Assert.That(
                RagdollSnapshotSerializer.TryCompressQuaternion(
                    new Quaternion(0f, 0f, 0f, 0f),
                    buffer,
                    0,
                    out _),
                Is.False);
            for (var length = 0;
                 length < RagdollSnapshotSerializer.CompressedQuaternionSize;
                 length++)
            {
                Assert.That(
                    RagdollSnapshotSerializer.TryDecompressQuaternion(
                        buffer,
                        0,
                        length,
                        out _,
                        out _),
                    Is.False);
            }

            buffer[0] = 4;
            Assert.That(
                RagdollSnapshotSerializer.TryDecompressQuaternion(
                    buffer,
                    0,
                    buffer.Length,
                    out _,
                    out _),
                Is.False);
        }

        [Test]
        public void RagdollMappingHash_RejectsDisconnectedParentCycle()
        {
            var bones = new[]
            {
                new RagdollBone(
                    1,
                    0,
                    -1,
                    null,
                    null,
                    null,
                    null,
                    Quaternion.identity,
                    default),
                new RagdollBone(
                    2,
                    1,
                    2,
                    null,
                    null,
                    null,
                    null,
                    Quaternion.identity,
                    default),
                new RagdollBone(
                    3,
                    2,
                    1,
                    null,
                    null,
                    null,
                    null,
                    Quaternion.identity,
                    default),
            };

            Assert.That(
                RagdollSnapshotSampler.CalculateRigMappingHash(bones, 1),
                Is.Zero,
                "A single root is insufficient when another component contains a parent cycle.");
        }

        [Test]
        public void RagdollSerializer_RoundTripsQuantizedAndEscapeVectorsWithExactBitBudget()
        {
            var profile = CreateProfile();
            try
            {
                var quantized = CreateSnapshot(
                    new Vector3(12.34f, -3.21f, 0.05f),
                    Quaternion.Euler(10f, 20f, 30f));
                var quantizedSize = RagdollSnapshotSerializer.GetSerializedSize(
                    quantized,
                    profile);
                var expectedQuantizedSize = 248 +
                                            (RagdollSnapshotSerializer.QuantizedVectorSize * 5) +
                                            (RagdollSnapshotSerializer.BoneSize *
                                             quantized.BoneCount);
                Assert.That(quantizedSize, Is.EqualTo(expectedQuantizedSize));
                AssertRagdollRoundTrip(quantized, profile, quantizedSize);

                var escaped = CreateSnapshot(
                    new Vector3(400f, -3.21f, 0.05f),
                    Quaternion.Euler(-15f, 120f, 7f));
                var escapedSize = RagdollSnapshotSerializer.GetSerializedSize(
                    escaped,
                    profile);
                Assert.That(
                    escapedSize,
                    Is.EqualTo(
                        expectedQuantizedSize +
                        RagdollSnapshotSerializer.EscapedVectorSize -
                        RagdollSnapshotSerializer.QuantizedVectorSize));
                AssertRagdollRoundTrip(escaped, profile, escapedSize);
                Assert.That(
                    RagdollSnapshotSerializer.GetMaximumSerializedSize(
                        escaped.BoneCount),
                    Is.GreaterThanOrEqualTo(escapedSize));
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void RagdollSerializer_RejectsEveryTruncationAndInvalidHeadersOrRigData()
        {
            var profile = CreateProfile();
            try
            {
                var snapshot = CreateSnapshot(
                    new Vector3(400f, 2f, -8f),
                    Quaternion.Euler(30f, 45f, 60f));
                var size = RagdollSnapshotSerializer.GetSerializedSize(snapshot, profile);
                var buffer = new byte[size + 1];
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        snapshot,
                        profile,
                        buffer,
                        0,
                        out var bytesWritten),
                    Is.True);

                var rotations = new Quaternion[NetworkProtocol.MaximumRagdollBones];
                var sleeping = new byte[NetworkProtocol.MaximumRagdollBones];
                for (var length = 0; length < bytesWritten; length++)
                {
                    Assert.That(
                        RagdollSnapshotSerializer.TryRead(
                            buffer,
                            0,
                            length,
                            profile,
                            rotations,
                            sleeping,
                            out _),
                        Is.False,
                        $"Truncated ragdoll length {length} was accepted.");
                }

                Assert.That(
                    RagdollSnapshotSerializer.TryRead(
                        buffer,
                        0,
                        bytesWritten + 1,
                        profile,
                        rotations,
                        sleeping,
                        out _),
                    Is.False);
                AssertMalformedRagdollByte(
                    buffer,
                    bytesWritten,
                    profile,
                    rotations,
                    sleeping,
                    0,
                    0xFF);
                AssertMalformedRagdollByte(
                    buffer,
                    bytesWritten,
                    profile,
                    rotations,
                    sleeping,
                    1,
                    0x02);
                AssertMalformedRagdollByte(
                    buffer,
                    bytesWritten,
                    profile,
                    rotations,
                    sleeping,
                    3,
                    (byte)(buffer[3] ^ 0x01));

                var zeroRigHash = SnapshotWith(
                    snapshot,
                    rigMappingHash: 0U);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        zeroRigHash,
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);
                var zeroRoot = SnapshotWith(
                    snapshot,
                    rootRotation: new Quaternion(0f, 0f, 0f, 0f));
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        zeroRoot,
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);

                var zeroBoneRotations = (Quaternion[])snapshot.BoneLocalRotations.Clone();
                zeroBoneRotations[1] = new Quaternion(0f, 0f, 0f, 0f);
                var zeroBone = SnapshotWith(
                    snapshot,
                    boneRotations: zeroBoneRotations);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        zeroBone,
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);

                var nestedHeader = new SnapshotHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    snapshot.Header.ServerTick,
                    snapshot.Header.Sequence + 1U);
                var mismatchedGrip = new GripSnapshot(
                    nestedHeader,
                    snapshot.CharacterId,
                    HandSide.Left,
                    GripNetworkRole.None,
                    GripState.Idle,
                    default,
                    Vector3.zero,
                    byte.MaxValue);
                var mismatchedNestedHeader = SnapshotWith(
                    snapshot,
                    leftGrip: mismatchedGrip);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        mismatchedNestedHeader,
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);

                var targetlessPrimary = new GripSnapshot(
                    snapshot.Header,
                    snapshot.CharacterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    default,
                    Vector3.zero,
                    byte.MaxValue);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        SnapshotWith(snapshot, leftGrip: targetlessPrimary),
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);

                var invalidHoseState = new HoseSnapshot(
                    snapshot.Header,
                    snapshot.Hose.HoseId,
                    snapshot.Hose.NozzleId,
                    snapshot.Hose.Pressure,
                    byte.MaxValue,
                    snapshot.Hose.WobbleSeed,
                    snapshot.Hose.WobbleTick);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        SnapshotWith(snapshot, hose: invalidHoseState),
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);

                var pressurizedDisconnectedHose = new HoseSnapshot(
                    snapshot.Header,
                    snapshot.Hose.HoseId,
                    snapshot.Hose.NozzleId,
                    1,
                    (byte)HoseConnectionState.Disconnected,
                    snapshot.Hose.WobbleSeed,
                    snapshot.Hose.WobbleTick);
                Assert.That(
                    RagdollSnapshotSerializer.TryWrite(
                        SnapshotWith(snapshot, hose: pressurizedDisconnectedHose),
                        profile,
                        buffer,
                        0,
                        out _),
                    Is.False);
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void GripPendingState_PreservesDeadlineAndPublishesSafeIdleOnTimeout()
        {
            var root = new GameObject("GripPendingDeadlineTest");
            var profile = CreateProfile();
            try
            {
                var replicator = root.AddComponent<GripSnapshotReplicator>();
                var characterId = CharacterId();
                Assert.That(replicator.Configure(characterId, profile, 4), Is.True);

                var targetId = new NetworkObjectId(SessionEpoch, 700UL, 1U);
                var first = new GripSnapshot(
                    Header(10U, 10U),
                    characterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    targetId,
                    Vector3.zero,
                    90);
                var newerSameTarget = new GripSnapshot(
                    Header(11U, 11U),
                    characterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    targetId,
                    Vector3.zero,
                    80);

                Assert.That(replicator.TryApplySnapshot(first), Is.True);
                replicator.TickPendingStates(profile.PendingStateTimeoutSeconds * 0.6f);
                Assert.That(replicator.TryApplySnapshot(newerSameTarget), Is.True);
                replicator.TickPendingStates(profile.PendingStateTimeoutSeconds * 0.41f);

                Assert.That(replicator.PendingStateCount, Is.Zero);
                Assert.That(replicator.PendingTimeoutCount, Is.EqualTo(1));
                Assert.That(
                    replicator.TryGetAppliedState(HandSide.Left, out var safeIdle),
                    Is.True);
                Assert.That(safeIdle.Role, Is.EqualTo(GripNetworkRole.None));
                Assert.That(safeIdle.State, Is.EqualTo(GripState.Idle));
                Assert.That(safeIdle.TargetId, Is.EqualTo(default(NetworkObjectId)));
                Assert.That(safeIdle.Header.Sequence, Is.EqualTo(11U));

                var nextGeneration = new NetworkObjectId(SessionEpoch, 700UL, 2U);
                var thirdGeneration = new NetworkObjectId(SessionEpoch, 700UL, 3U);
                Assert.That(
                    replicator.TryApplySnapshot(
                        new GripSnapshot(
                            Header(12U, 12U),
                            characterId,
                            HandSide.Left,
                            GripNetworkRole.Primary,
                            GripState.LatchedPrimary,
                            nextGeneration,
                            Vector3.zero,
                            70)),
                    Is.True);
                replicator.TickPendingStates(profile.PendingStateTimeoutSeconds * 0.6f);
                Assert.That(
                    replicator.TryApplySnapshot(
                        new GripSnapshot(
                            Header(13U, 13U),
                            characterId,
                            HandSide.Left,
                            GripNetworkRole.Primary,
                            GripState.LatchedPrimary,
                            thirdGeneration,
                            Vector3.zero,
                            60)),
                    Is.True);
                replicator.TickPendingStates(profile.PendingStateTimeoutSeconds * 0.41f);
                Assert.That(
                    replicator.PendingStateCount,
                    Is.EqualTo(1),
                    "Changing generation must start a new pending deadline.");
                Assert.That(replicator.PendingTimeoutCount, Is.EqualTo(1));
                replicator.TickPendingStates(profile.PendingStateTimeoutSeconds * 0.6f);
                Assert.That(replicator.PendingStateCount, Is.Zero);
                Assert.That(replicator.PendingTimeoutCount, Is.EqualTo(2));
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void HosePendingState_PreservesDeadlineAndUsesIdFreeDisconnectedCleanup()
        {
            var root = new GameObject("HosePendingDeadlineTest");
            var profile = CreateProfile();
            try
            {
                var replicator = root.AddComponent<HoseSnapshotReplicator>();
                var hoseId = new NetworkObjectId(SessionEpoch, 800UL, 1U);
                var nozzleId = new NetworkObjectId(SessionEpoch, 801UL, 1U);
                Assert.That(replicator.Configure(hoseId, nozzleId, profile), Is.True);

                var first = new HoseSnapshot(
                    Header(20U, 20U),
                    hoseId,
                    nozzleId,
                    200,
                    (byte)HoseConnectionState.Connected,
                    1234,
                    20U);
                var newer = new HoseSnapshot(
                    Header(21U, 21U),
                    hoseId,
                    nozzleId,
                    210,
                    (byte)HoseConnectionState.Connected,
                    1234,
                    21U);
                Assert.That(replicator.TryApplySnapshot(first), Is.True);
                replicator.TickPendingState(profile.PendingStateTimeoutSeconds * 0.6f);
                Assert.That(replicator.TryApplySnapshot(newer), Is.True);
                replicator.TickPendingState(profile.PendingStateTimeoutSeconds * 0.41f);

                Assert.That(replicator.HasPendingState, Is.False);
                Assert.That(replicator.PendingTimeoutCount, Is.EqualTo(1));
                Assert.That(replicator.TryGetAppliedState(out var cleanup), Is.True);
                Assert.That(cleanup.HoseId, Is.EqualTo(default(NetworkObjectId)));
                Assert.That(cleanup.NozzleId, Is.EqualTo(default(NetworkObjectId)));
                Assert.That(cleanup.Pressure, Is.Zero);
                Assert.That(
                    cleanup.NozzleState,
                    Is.EqualTo((byte)HoseConnectionState.Disconnected));
                Assert.That(cleanup.WobbleSeed, Is.Zero);
                Assert.That(cleanup.WobbleTick, Is.Zero);

                var malformedDisconnected = new HoseSnapshot(
                    Header(22U, 22U),
                    default,
                    default,
                    1,
                    (byte)HoseConnectionState.Disconnected,
                    0,
                    0U);
                Assert.That(
                    replicator.TryApplySnapshot(malformedDisconnected),
                    Is.False);
                var disconnected = new HoseSnapshot(
                    Header(22U, 22U),
                    default,
                    default,
                    0,
                    (byte)HoseConnectionState.Disconnected,
                    0,
                    0U);
                Assert.That(replicator.TryApplySnapshot(disconnected), Is.True);
                Assert.That(replicator.HasPendingState, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void SurfaceReplication_MergesPerClientDeltasRetriesAndGenerationSafePendingState()
        {
            using (var world = SurfaceReplicationFixture.Create())
            {
                var networkProfile = CreateProfile();
                try
                {
                    var surface = world.CreateSurface(51UL);
                    var replicator = world.Root.AddComponent<SurfaceStateReplicator>();
                    Assert.That(
                        replicator.Configure(
                            SessionEpoch,
                            networkProfile,
                            maximumSurfaces: 8,
                            maximumClients: 2,
                            periodicFullRefreshTicks: 1000U),
                        Is.True);
                    var surfaceId = new NetworkObjectId(SessionEpoch, 51UL, 1U);
                    Assert.That(replicator.RegisterSurface(surfaceId, surface), Is.True);
                    Assert.That(replicator.RegisterClient(2UL), Is.True);
                    Assert.That(replicator.RegisterClient(3UL), Is.True);

                    var initialHeader = Header(1U, 1U);
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            initialHeader,
                            out var clientTwoInitial),
                        Is.True);
                    Assert.That(clientTwoInitial.IsFullState, Is.True);
                    Assert.That(clientTwoInitial.State, Is.EqualTo(SurfaceState.Dry));
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            clientTwoInitial.Header,
                            delivered: false),
                        Is.True);
                    var retryHeader = Header(2U, 2U);
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            retryHeader,
                            out var clientTwoRetry),
                        Is.True);
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            clientTwoInitial.Header,
                            true),
                        Is.False,
                        "A stale callback must not confirm a newer pending snapshot for the same surface.");
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            Header(3U, 3U),
                            out var stillPendingRetry),
                        Is.True);
                    AssertSurfaceSnapshotsEqual(clientTwoRetry, stillPendingRetry);
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            clientTwoRetry.Header,
                            true),
                        Is.True);

                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            3UL,
                            initialHeader,
                            out var clientThreeInitial),
                        Is.True);
                    Assert.That(clientThreeInitial.IsFullState, Is.True);
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            3UL,
                            surfaceId,
                            clientThreeInitial.Header,
                            true),
                        Is.True);
                    Assert.That(replicator.CountBacklog(2UL, 2U), Is.Zero);
                    Assert.That(replicator.CountBacklog(3UL, 2U), Is.Zero);

                    var wetSnapshot = new SurfaceDeltaSnapshot(
                        Header(2U, 2U),
                        surfaceId,
                        40000,
                        SurfaceState.Wet,
                        false);
                    Assert.That(world.Coordinator.SetSimulationAuthority(false), Is.True);
                    Assert.That(replicator.TryApplySnapshot(wetSnapshot), Is.True);
                    Assert.That(surface.State, Is.EqualTo(SurfaceState.Wet));
                    Assert.That(
                        surface.Wetness01,
                        Is.EqualTo(40000f / ushort.MaxValue).Within(0.000001f));
                    Assert.That(world.Coordinator.SetSimulationAuthority(true), Is.True);
                    Assert.That(replicator.CountBacklog(2UL, 3U), Is.EqualTo(1));
                    Assert.That(replicator.CountBacklog(3UL, 3U), Is.EqualTo(1));

                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            Header(3U, 3U),
                            out var clientTwoDelta),
                        Is.True);
                    Assert.That(clientTwoDelta.IsFullState, Is.False);
                    Assert.That(clientTwoDelta.State, Is.EqualTo(SurfaceState.Wet));
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            clientTwoDelta.Header,
                            true),
                        Is.True);
                    Assert.That(replicator.CountBacklog(2UL, 3U), Is.Zero);
                    Assert.That(replicator.CountBacklog(3UL, 3U), Is.EqualTo(1));

                    Assert.That(replicator.RequestFullState(2UL), Is.True);
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            Header(4U, 4U),
                            out var requestedFullState),
                        Is.True);
                    Assert.That(requestedFullState.IsFullState, Is.True);
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            requestedFullState.Header,
                            true),
                        Is.True);

                    var belowThreshold = new SurfaceDeltaSnapshot(
                        Header(5U, 5U),
                        surfaceId,
                        40500,
                        SurfaceState.Wet,
                        false);
                    Assert.That(world.Coordinator.SetSimulationAuthority(false), Is.True);
                    Assert.That(replicator.TryApplySnapshot(belowThreshold), Is.True);
                    Assert.That(world.Coordinator.SetSimulationAuthority(true), Is.True);
                    Assert.That(replicator.CountBacklog(2UL, 6U), Is.Zero);
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            Header(6U, 6U),
                            out _),
                        Is.False,
                        "Wetness changes below the configured quantized threshold must be merged locally.");

                    var aboveThreshold = new SurfaceDeltaSnapshot(
                        Header(6U, 6U),
                        surfaceId,
                        42000,
                        SurfaceState.Wet,
                        false);
                    Assert.That(world.Coordinator.SetSimulationAuthority(false), Is.True);
                    Assert.That(replicator.TryApplySnapshot(aboveThreshold), Is.True);
                    Assert.That(world.Coordinator.SetSimulationAuthority(true), Is.True);
                    Assert.That(
                        replicator.TryBuildNextSnapshot(
                            2UL,
                            Header(7U, 7U),
                            out var thresholdDelta),
                        Is.True);
                    Assert.That(thresholdDelta.IsFullState, Is.False);
                    Assert.That(thresholdDelta.QuantizedWetness, Is.EqualTo(42000));
                    Assert.That(
                        replicator.ConfirmSnapshotDelivery(
                            2UL,
                            surfaceId,
                            thresholdDelta.Header,
                            true),
                        Is.True);

                    var staleSnapshot = new SurfaceDeltaSnapshot(
                        Header(1U, 1U),
                        surfaceId,
                        20000,
                        SurfaceState.Damp,
                        false);
                    Assert.That(world.Coordinator.SetSimulationAuthority(false), Is.True);
                    Assert.That(replicator.TryApplySnapshot(staleSnapshot), Is.False);
                    Assert.That(surface.State, Is.EqualTo(SurfaceState.Wet));

                    var pendingId = new NetworkObjectId(SessionEpoch, 77UL, 1U);
                    var pendingDamp = new SurfaceDeltaSnapshot(
                        Header(10U, 10U),
                        pendingId,
                        20000,
                        SurfaceState.Damp,
                        true);
                    var pendingWet = new SurfaceDeltaSnapshot(
                        Header(11U, 11U),
                        pendingId,
                        40000,
                        SurfaceState.Wet,
                        true);
                    Assert.That(replicator.TryApplySnapshot(pendingDamp), Is.True);
                    Assert.That(replicator.TryApplySnapshot(pendingWet), Is.True);
                    Assert.That(replicator.PendingStateCount, Is.EqualTo(1));
                    Assert.That(
                        replicator.TryApplySnapshot(
                            new SurfaceDeltaSnapshot(
                                Header(12U, 10U),
                                pendingId,
                                20000,
                                SurfaceState.Damp,
                                true)),
                        Is.False,
                        "A newer tick cannot make a stale sequence valid.");

                    var resolvedSurface = world.CreateSurface(77UL);
                    Assert.That(
                        replicator.RegisterSurface(pendingId, resolvedSurface),
                        Is.True);
                    Assert.That(replicator.PendingStateCount, Is.Zero);
                    Assert.That(resolvedSurface.State, Is.EqualTo(SurfaceState.Wet));
                    Assert.That(
                        resolvedSurface.Wetness01,
                        Is.EqualTo(40000f / ushort.MaxValue).Within(0.000001f));

                    Assert.That(replicator.UnregisterSurface(pendingId), Is.True);
                    Object.DestroyImmediate(resolvedSurface.gameObject);
                    var nextGenerationId = new NetworkObjectId(SessionEpoch, 77UL, 2U);
                    var reusedSurface = world.CreateSurface(77UL);
                    Assert.That(
                        replicator.RegisterSurface(nextGenerationId, reusedSurface),
                        Is.True);
                    Assert.That(
                        replicator.TryApplySnapshot(
                            new SurfaceDeltaSnapshot(
                                Header(20U, 20U),
                                pendingId,
                                40000,
                                SurfaceState.Wet,
                                true)),
                        Is.True,
                        "The retired generation may wait for its exact target but must not bind to the replacement.");
                    Assert.That(reusedSurface.State, Is.EqualTo(SurfaceState.Dry));
                    Assert.That(replicator.PendingStateCount, Is.EqualTo(1));
                    var resetCount = 0;
                    var resetSnapshot = default(SurfaceDeltaSnapshot);
                    replicator.ReplicatedStateReset += snapshot =>
                    {
                        resetCount++;
                        resetSnapshot = snapshot;
                    };
                    replicator.TickPendingStates(
                        networkProfile.PendingStateTimeoutSeconds * 0.6f);
                    Assert.That(
                        replicator.TryApplySnapshot(
                            new SurfaceDeltaSnapshot(
                                Header(21U, 21U),
                                pendingId,
                                45000,
                                SurfaceState.Wet,
                                true)),
                        Is.True);
                    replicator.TickPendingStates(
                        networkProfile.PendingStateTimeoutSeconds * 0.41f);
                    Assert.That(replicator.PendingStateCount, Is.Zero);
                    Assert.That(replicator.PendingTimeoutCount, Is.EqualTo(1));
                    Assert.That(resetCount, Is.EqualTo(1));
                    Assert.That(resetSnapshot.SurfaceId, Is.EqualTo(pendingId));
                    Assert.That(resetSnapshot.State, Is.EqualTo(SurfaceState.Dry));
                    Assert.That(resetSnapshot.QuantizedWetness, Is.Zero);
                    Assert.That(reusedSurface.State, Is.EqualTo(SurfaceState.Dry));
                }
                finally
                {
                    Object.DestroyImmediate(networkProfile);
                }
            }
        }

        [Test]
        public void NetworkSimulator_SameSeedProducesIdenticalLossDuplicationAndReorder()
        {
            var settings = new NetworkSimulationSettings(
                oneWayDelayTicks: 3,
                jitterTicks: 2,
                packetLossPermille: 170,
                duplicationPermille: 260,
                reorderPermille: 310);
            var first = new DeterministicNetworkSimulator(777, settings, 512, 64);
            var second = new DeterministicNetworkSimulator(777, settings, 512, 64);

            for (uint sequence = 1U; sequence <= 100U; sequence++)
            {
                var packet = CreatePacket(sequence, NetworkDelivery.UnreliableSequenced);
                Assert.That(first.TrySchedule(packet, sequence), Is.True);
                Assert.That(second.TrySchedule(packet, sequence), Is.True);
            }

            var firstSequences = DrainSequences(first, 1000U, ServerPeerId);
            var secondSequences = DrainSequences(second, 1000U, ServerPeerId);
            CollectionAssert.AreEqual(firstSequences, secondSequences);
            AssertSimulatorCountersEqual(first.Counters, second.Counters);
            Assert.That(first.Counters.Dropped, Is.GreaterThan(0UL));
            Assert.That(first.Counters.Duplicated, Is.GreaterThan(0UL));
            Assert.That(first.Counters.Reordered, Is.GreaterThan(0UL));
            Assert.That(first.PendingCount, Is.Zero);
            Assert.That(second.PendingCount, Is.Zero);
        }

        [Test]
        public void NetworkSimulator_ForcedImpairmentsPreserveReliableDeliveryAndOrdering()
        {
            var lossOnly = new NetworkSimulationSettings(0, 0, 1000, 0, 0);
            var simulator = new DeterministicNetworkSimulator(55, lossOnly, 16, 64);
            Assert.That(
                simulator.TrySchedule(
                    CreatePacket(1U, NetworkDelivery.Unreliable),
                    0U),
                Is.True);
            Assert.That(simulator.PendingCount, Is.Zero);
            Assert.That(simulator.Counters.Dropped, Is.EqualTo(1UL));

            Assert.That(
                simulator.TrySchedule(
                    CreatePacket(2U, NetworkDelivery.ReliableOrdered),
                    0U),
                Is.True);
            Assert.That(
                simulator.TrySchedule(
                    CreatePacket(3U, NetworkDelivery.ReliableOrdered),
                    0U),
                Is.True);
            Assert.That(simulator.Counters.ReliableRetries, Is.EqualTo(2UL));
            Assert.That(simulator.TryDequeue(10U, ServerPeerId, out var first), Is.True);
            Assert.That(first.Header.Sequence, Is.EqualTo(2U));
            Assert.That(simulator.TryRetryReliable(first, 10U), Is.True);
            Assert.That(simulator.Counters.ReliableRetries, Is.EqualTo(3UL));
            Assert.That(simulator.TryDequeue(10U, ServerPeerId, out _), Is.False);
            Assert.That(simulator.TryDequeue(11U, ServerPeerId, out var retried), Is.True);
            Assert.That(simulator.TryDequeue(12U, ServerPeerId, out var second), Is.True);
            Assert.That(retried.Header.Sequence, Is.EqualTo(2U));
            Assert.That(second.Header.Sequence, Is.EqualTo(3U));

            var duplicateAndReorder = new NetworkSimulationSettings(0, 0, 0, 1000, 1000);
            simulator.Configure(duplicateAndReorder);
            simulator.Reset(55);
            Assert.That(
                simulator.TrySchedule(
                    CreatePacket(9U, NetworkDelivery.UnreliableSequenced),
                    0U),
                Is.True);
            Assert.That(simulator.PendingCount, Is.EqualTo(2));
            Assert.That(simulator.Counters.Duplicated, Is.EqualTo(1UL));
            Assert.That(simulator.Counters.Reordered, Is.EqualTo(1UL));
            Assert.That(simulator.TryDequeue(10U, ServerPeerId, out _), Is.True);
            Assert.That(simulator.TryDequeue(10U, ServerPeerId, out _), Is.True);
            Assert.That(simulator.PendingCount, Is.Zero);

            AssertBridgeRetriesReliableTransportBackpressure();
        }

        [Test]
        public void LoopbackSession_UsesProductionCommandSerializerAndValidatorThenCleansHostLoss()
        {
            var hub = new LoopbackTransportHub(5, 16, 256);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            using (var hostSession = new NullSessionService(
                       hostTransport,
                       ServerPeerId,
                       SessionEpoch))
            using (var clientSession = new NullSessionService(
                       clientTransport,
                       ClientPeerId,
                       SessionEpoch))
            {
                Assert.That(hostSession.TryCreateSession(4), Is.True);
                Assert.That(hostSession.IsHost, Is.True);
                Assert.That(hostSession.SessionEpoch, Is.EqualTo(SessionEpoch));
                Assert.That(clientSession.TryJoinSession(SessionEpoch), Is.True);
                Assert.That(hub.ConnectedPeerCount, Is.EqualTo(2));

                var command = CreateCommand(1U, 100U, true);
                var payload = new byte[
                    CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate];
                Assert.That(
                    CharacterPhysicsCommandSerializer.TryWrite(
                        command,
                        payload,
                        0,
                        out var payloadLength),
                    Is.True);
                var packet = new NetworkPacket(
                    command.Header,
                    NetworkPacketKind.CharacterCommand,
                    NetworkDelivery.UnreliableSequenced,
                    ClientPeerId,
                    ServerPeerId,
                    payload,
                    0,
                    payloadLength);
                Assert.That(clientTransport.TrySend(packet), Is.True);
                Assert.That(hostTransport.TryReceive(out var receivedPacket), Is.True);
                Assert.That(
                    CharacterPhysicsCommandSerializer.TryRead(
                        receivedPacket.Buffer,
                        receivedPacket.Offset,
                        receivedPacket.Length,
                        out var receivedCommand),
                    Is.True);

                var validator = new ServerCommandValidator();
                Assert.That(
                    validator.TryValidate(
                        receivedCommand,
                        ValidationContext(100U),
                        out var sanitized,
                        out var failure),
                    Is.True);
                Assert.That(failure, Is.EqualTo(CommandValidationFailure.None));
                Assert.That(sanitized.Sequence, Is.EqualTo(command.Sequence));
                Assert.That(sanitized.CandidateHintId, Is.EqualTo(command.CandidateHintId));

                hostSession.LeaveSession(NetworkSessionEndReason.Requested);
                Assert.That(hostSession.State, Is.EqualTo(NetworkSessionState.Offline));
                Assert.That(clientTransport.IsRunning, Is.False);
                Assert.That(
                    clientTransport.LastEndReason,
                    Is.EqualTo(NetworkSessionEndReason.HostDisconnected));
                clientSession.PumpCallbacks();
                Assert.That(clientSession.State, Is.EqualTo(NetworkSessionState.Offline));
                Assert.That(
                    clientSession.LastEndReason,
                    Is.EqualTo(NetworkSessionEndReason.HostDisconnected));
                Assert.That(hub.ConnectedPeerCount, Is.Zero);
                Assert.That(hub.HasHost, Is.False);
            }
        }

        [Test]
        public void LoopbackBridge_DemuxesInterleavedSurfaceAndRagdollWithoutDroppingEither()
        {
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(5, 16, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            try
            {
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                var contextProvider = new TestValidationContextProvider(CharacterId());
                var diagnostics = new NetworkPhysicsDiagnostics();
                var hostBridge = new LoopbackNetworkPhysicsBridge(
                    hostTransport,
                    profile,
                    hasSimulationAuthority: true,
                    serverPeerId: ServerPeerId,
                    commandValidator: new ServerCommandValidator(profile),
                    validationContextProvider: contextProvider,
                    diagnostics: diagnostics);
                var clientBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    profile,
                    hasSimulationAuthority: false,
                    serverPeerId: ServerPeerId,
                    diagnostics: diagnostics);
                hostBridge.SetManualTick(100U);
                clientBridge.SetManualTick(100U);

                var command = CreateCommand(1U, 100U, true);
                Assert.That(clientBridge.TrySubmitCommand(command), Is.True);
                Assert.That(
                    hostBridge.TryConsumeCommand(
                        out var commandSourcePeerId,
                        out var consumedCommand),
                    Is.True);
                Assert.That(commandSourcePeerId, Is.EqualTo(ClientPeerId));
                Assert.That(consumedCommand.Sequence, Is.EqualTo(command.Sequence));
                Assert.That(contextProvider.AcceptedCount, Is.EqualTo(1));
                Assert.That(contextProvider.LastAcceptedSequence, Is.EqualTo(command.Sequence));

                var snapshot = CreateSnapshot(
                    new Vector3(1f, 2f, 3f),
                    Quaternion.Euler(4f, 5f, 6f));
                var surfaceSnapshot = new SurfaceDeltaSnapshot(
                    Header(121U, 81U),
                    new NetworkObjectId(SessionEpoch, 902UL, 1U),
                    45678,
                    SurfaceState.Saturated,
                    true);
                Assert.That(
                    hostBridge.TryPublishSurfaceDelta(surfaceSnapshot, ClientPeerId),
                    Is.True);
                Assert.That(
                    hostBridge.TryPublishSnapshotToPeer(snapshot, ClientPeerId),
                    Is.True);
                var rotations = new Quaternion[profile.MaximumRagdollBones];
                var sleeping = new byte[profile.MaximumRagdollBones];
                Assert.That(
                    clientBridge.TryConsumeSnapshot(
                        rotations,
                        sleeping,
                        out var consumedSnapshot),
                    Is.True);
                Assert.That(consumedSnapshot.Header.Sequence, Is.EqualTo(snapshot.Header.Sequence));
                Assert.That(consumedSnapshot.CharacterId, Is.EqualTo(snapshot.CharacterId));
                Assert.That(consumedSnapshot.BoneCount, Is.EqualTo(snapshot.BoneCount));
                Assert.That(
                    clientBridge.GetPendingPacketCount(NetworkPacketKind.SurfaceDelta),
                    Is.EqualTo(1));
                Assert.That(
                    clientBridge.TryConsumeSurfaceDelta(out var consumedSurface),
                    Is.True);
                AssertSurfaceSnapshotsEqual(surfaceSnapshot, consumedSurface);
                Assert.That(
                    clientBridge.GetPendingPacketCount(NetworkPacketKind.SurfaceDelta),
                    Is.Zero);
                Assert.That(
                    clientBridge.TryTakeDiagnosticSample(out _),
                    Is.False,
                    "A valid interleaved packet kind must not be reported as malformed.");

                Assert.That(
                    hostBridge.TryPublishSnapshotToPeer(snapshot, ClientPeerId),
                    Is.True);
                Assert.That(
                    clientBridge.TryConsumeSnapshot(rotations, sleeping, out _),
                    Is.False,
                    "A duplicate snapshot must be consumed and dropped by the bridge.");
                Assert.That(
                    clientBridge.TryTakeDiagnosticSample(out var diagnostic),
                    Is.True);
                Assert.That(
                    diagnostic.Code,
                    Is.EqualTo(NetworkDiagnosticCode.SnapshotDropped));

                var unsupportedPayload = new byte[] { 1 };
                for (uint sequence = 1U; sequence <= 16U; sequence++)
                {
                    var unsupportedHeader = new NetworkPacketHeader(
                        NetworkProtocol.CurrentVersion,
                        SessionEpoch,
                        100U,
                        sequence);
                    var unsupportedPacket = new NetworkPacket(
                        unsupportedHeader,
                        NetworkPacketKind.SessionControl,
                        NetworkDelivery.ReliableOrdered,
                        ClientPeerId,
                        ServerPeerId,
                        unsupportedPayload,
                        0,
                        unsupportedPayload.Length);
                    Assert.That(clientTransport.TrySend(unsupportedPacket), Is.True);
                }

                Assert.That(hostBridge.Pump(), Is.True);
                Assert.That(
                    hostBridge.GetPendingPacketCount(NetworkPacketKind.SessionControl),
                    Is.Zero);
                hostBridge.SetManualTick(101U);
                clientBridge.SetManualTick(101U);
                var commandAfterRejectedTraffic = CreateCommand(2U, 101U, false);
                Assert.That(
                    clientBridge.TrySubmitCommand(commandAfterRejectedTraffic),
                    Is.True);
                Assert.That(
                    hostBridge.TryConsumeCommand(out _, out var commandAfterRejection),
                    Is.True);
                Assert.That(commandAfterRejection.Sequence, Is.EqualTo(2U));

                var clientLossSimulator = new DeterministicNetworkSimulator(
                    109,
                    new NetworkSimulationSettings(120, 0, 0, 0, 0),
                    8,
                    2048);
                var clientLossBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    profile,
                    hasSimulationAuthority: false,
                    serverPeerId: ServerPeerId,
                    simulator: clientLossSimulator);
                clientLossBridge.SetManualTick(101U);
                Assert.That(
                    clientLossBridge.TrySubmitCommand(CreateCommand(3U, 101U, false)),
                    Is.True);
                Assert.That(clientLossSimulator.PendingCount, Is.EqualTo(1));

                Assert.That(
                    hostBridge.Disconnect(NetworkSessionEndReason.Requested),
                    Is.True);
                Assert.That(hostTransport.IsRunning, Is.False);
                Assert.That(clientTransport.IsRunning, Is.False);
                Assert.That(
                    clientTransport.LastEndReason,
                    Is.EqualTo(NetworkSessionEndReason.HostDisconnected));
                Assert.That(
                    clientLossBridge.Disconnect(NetworkSessionEndReason.HostDisconnected),
                    Is.True);
                Assert.That(clientLossSimulator.PendingCount, Is.Zero);
            }
            finally
            {
                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void PeerLifecycleRouter_ClientLeaveCleansOwnedAuthoritativeCharacter()
        {
            var root = new GameObject("NetworkPeerLifecycleRouterTest");
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(5, 16, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var disconnectSimulator = new DeterministicNetworkSimulator(
                73,
                new NetworkSimulationSettings(120, 0, 0, 0, 0),
                8,
                2048);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                Assert.That(coordinator.SetSimulationAuthority(true), Is.True);
                var serverAuthority = root.AddComponent<ServerPhysicsAuthority>();
                serverAuthority.Configure(
                    coordinator,
                    new ServerCommandValidator(profile),
                    null,
                    SessionEpoch,
                    true,
                    4);

                var characterObject = new GameObject("OwnedNetworkCharacter");
                characterObject.transform.SetParent(root.transform, false);
                var facade = characterObject.AddComponent<CharacterPhysicsFacade>();
                facade.Configure(
                    CharacterId(),
                    ClientPeerId,
                    serverAuthority,
                    null,
                    null,
                    null,
                    null,
                    null);
                Assert.That(serverAuthority.TryRegisterCharacter(facade), Is.True);
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);

                var router = new NetworkPeerLifecycleRouter(
                    hostTransport,
                    serverAuthority,
                    simulator: disconnectSimulator);
                Assert.That(router.Pump(), Is.True);
                Assert.That(router.ConnectedEventCount, Is.EqualTo(1));
                Assert.That(serverAuthority.CharacterCount, Is.EqualTo(1));
                Assert.That(
                    disconnectSimulator.TrySchedule(
                        CreatePacket(88U, NetworkDelivery.ReliableOrdered),
                        0U),
                    Is.True);
                Assert.That(disconnectSimulator.PendingCount, Is.EqualTo(1));

                clientTransport.Shutdown(NetworkSessionEndReason.Requested);

                Assert.That(router.Pump(), Is.True);
                Assert.That(router.DisconnectedEventCount, Is.EqualTo(1));
                Assert.That(router.CleanupFailureCount, Is.Zero);
                Assert.That(router.LastEvent.PeerId, Is.EqualTo(ClientPeerId));
                Assert.That(
                    router.LastEvent.EndReason,
                    Is.EqualTo(NetworkSessionEndReason.Requested));
                Assert.That(facade.DisconnectCleanupCount, Is.EqualTo(1));
                Assert.That(serverAuthority.CharacterCount, Is.Zero);
                Assert.That(disconnectSimulator.PendingCount, Is.Zero);
                Assert.That(hostTransport.DroppedPeerEventCount, Is.Zero);

                // Dispose deactivates the endpoint immediately, but its identity remains reserved
                // until the authoritative disconnect cleanup is consumed exactly once.
                var disposalTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
                var disposalSession = new NullSessionService(
                    disposalTransport,
                    2000UL,
                    SessionEpoch);
                Assert.That(
                    disposalSession.TryJoinSession(SessionEpoch),
                    Is.True);
                disposalSession.Dispose();
                Assert.That(disposalSession.State, Is.EqualTo(NetworkSessionState.Offline));
                Assert.That(disposalTransport.IsRunning, Is.False);
                Assert.That(hub.ConnectedPeerCount, Is.EqualTo(1));
                Assert.That(
                    disposalTransport.TryReleasePeerReservation(2000UL),
                    Is.False);
                var earlyReuseClient = new LoopbackTransportAdapter(hub, ServerPeerId);
                Assert.That(
                    earlyReuseClient.TryStartClient(SessionEpoch, 2000UL),
                    Is.False);
                Assert.That(
                    earlyReuseClient.TryReleasePeerReservation(2000UL),
                    Is.False);

                Assert.That(router.Pump(), Is.True);
                Assert.That(hostTransport.PendingPeerEventCount, Is.Zero);
                Assert.That(hostTransport.DroppedPeerEventCount, Is.Zero);
                Assert.That(disposalSession.TryJoinSession(SessionEpoch), Is.False);
                var releasedReuseClient = new LoopbackTransportAdapter(hub, ServerPeerId);
                Assert.That(
                    releasedReuseClient.TryStartClient(SessionEpoch, 2000UL),
                    Is.True);
                Assert.That(
                    releasedReuseClient.Shutdown(NetworkSessionEndReason.Requested),
                    Is.True);
                Assert.That(router.Pump(), Is.True);
                Assert.That(releasedReuseClient.IsRunning, Is.False);
            }
            finally
            {
                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PeerLifecycleRouter_CleanupFailureRetainsReservationUntilRetrySucceeds()
        {
            var root = new GameObject("NetworkPeerCleanupRetryTest");
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(4, 16, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                Assert.That(coordinator.SetSimulationAuthority(true), Is.True);
                var serverAuthority = root.AddComponent<ServerPhysicsAuthority>();
                serverAuthority.Configure(
                    coordinator,
                    new ServerCommandValidator(profile),
                    null,
                    SessionEpoch,
                    true,
                    4);

                var characterObject = new GameObject("RetryOwnedNetworkCharacter");
                characterObject.transform.SetParent(root.transform, false);
                var facade = characterObject.AddComponent<CharacterPhysicsFacade>();
                facade.Configure(
                    CharacterId(),
                    ClientPeerId,
                    serverAuthority,
                    null,
                    null,
                    null,
                    null,
                    null);
                var cleanupAttempts = 0;
                facade.OwnedTransientCleanupRequested += _ =>
                {
                    cleanupAttempts++;
                    if (cleanupAttempts == 1)
                    {
                        throw new InvalidOperationException("transient cleanup retry");
                    }
                };

                Assert.That(serverAuthority.TryRegisterCharacter(facade), Is.True);
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                var router = new NetworkPeerLifecycleRouter(
                    hostTransport,
                    serverAuthority);
                Assert.That(router.Pump(), Is.True);

                Assert.That(
                    clientTransport.Shutdown(NetworkSessionEndReason.Requested),
                    Is.True);
                UnityEngine.TestTools.LogAssert.Expect(
                    LogType.Exception,
                    new System.Text.RegularExpressions.Regex("transient cleanup retry"));
                Assert.That(router.Pump(), Is.False);
                Assert.That(router.HasPendingCleanup, Is.True);
                Assert.That(serverAuthority.CharacterCount, Is.EqualTo(1));
                Assert.That(cleanupAttempts, Is.EqualTo(1));

                var earlyReuseClient = new LoopbackTransportAdapter(hub, ServerPeerId);
                Assert.That(
                    earlyReuseClient.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.False);
                Assert.That(
                    clientTransport.TryReleasePeerReservation(ClientPeerId),
                    Is.False);

                Assert.That(router.Pump(), Is.True);
                Assert.That(router.HasPendingCleanup, Is.False);
                Assert.That(router.DisconnectedEventCount, Is.EqualTo(1));
                Assert.That(serverAuthority.CharacterCount, Is.Zero);
                Assert.That(cleanupAttempts, Is.EqualTo(2));

                var replacementClient = new LoopbackTransportAdapter(hub, ServerPeerId);
                Assert.That(
                    replacementClient.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                Assert.That(
                    replacementClient.Shutdown(NetworkSessionEndReason.Requested),
                    Is.True);
                Assert.That(router.Pump(), Is.True);
            }
            finally
            {
                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void PeerLifecycleRouter_HostShutdownSkipsStaleConnectedSynchronization()
        {
            var root = new GameObject("NetworkPeerStaleConnectTest");
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(4, 16, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                Assert.That(coordinator.SetSimulationAuthority(true), Is.True);
                var serverAuthority = root.AddComponent<ServerPhysicsAuthority>();
                serverAuthority.Configure(
                    coordinator,
                    new ServerCommandValidator(profile),
                    null,
                    SessionEpoch,
                    true,
                    4);
                var synchronizer = new CountingLateJoinSynchronizer();
                var router = new NetworkPeerLifecycleRouter(
                    hostTransport,
                    serverAuthority,
                    lateJoinSynchronizer: synchronizer);

                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                Assert.That(
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown),
                    Is.True);
                Assert.That(clientTransport.IsRunning, Is.False);
                Assert.That(
                    clientTransport.TryReleasePeerReservation(ClientPeerId),
                    Is.False);

                Assert.That(router.Pump(), Is.True);
                Assert.That(router.ConnectedEventCount, Is.EqualTo(1));
                Assert.That(router.DisconnectedEventCount, Is.EqualTo(1));
                Assert.That(router.SynchronizationFailureCount, Is.Zero);
                Assert.That(router.CleanupFailureCount, Is.Zero);
                Assert.That(synchronizer.SynchronizeCallCount, Is.Zero);
                Assert.That(synchronizer.ReleaseCallCount, Is.EqualTo(1));
                Assert.That(hub.ConnectedPeerCount, Is.Zero);
            }
            finally
            {
                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void BootstrapRuntimePump_WiresTransportBridgeCommandsAndLifecycleCleanup()
        {
            var root = new GameObject("NetworkBootstrapRuntimePumpTest");
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(5, 16, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var runtimeSimulator = new DeterministicNetworkSimulator(
                97,
                new NetworkSimulationSettings(120, 0, 0, 0, 0),
                8,
                2048);
            try
            {
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                var serverAuthority = root.AddComponent<ServerPhysicsAuthority>();
                var bootstrap = root.AddComponent<NetworkPhysicsHarnessBootstrap>();
                Assert.That(
                    bootstrap.Configure(
                        profile,
                        coordinator,
                        serverAuthority,
                        null,
                        SessionEpoch,
                        4,
                        true),
                    Is.True);
                Assert.That(
                    bootstrap.TryInitialize(),
                    Is.True,
                    bootstrap.InitializationError);
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                Assert.That(
                    bootstrap.TryBindRuntimeTransport(
                        hostTransport,
                        ServerPeerId,
                        simulator: runtimeSimulator),
                    Is.True);
                Assert.That(bootstrap.RuntimeBridge, Is.Not.Null);
                Assert.That(bootstrap.RuntimeLifecycleRouter, Is.Not.Null);

                var characterObject = new GameObject("BootstrapOwnedCharacter");
                characterObject.transform.SetParent(root.transform, false);
                var facade = characterObject.AddComponent<CharacterPhysicsFacade>();
                facade.Configure(
                    CharacterId(),
                    ClientPeerId,
                    serverAuthority,
                    null,
                    null,
                    null,
                    null,
                    null);
                Assert.That(serverAuthority.TryRegisterCharacter(facade), Is.True);

                var clientBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    profile,
                    false,
                    ServerPeerId);
                clientBridge.SetManualTick(0U);
                Assert.That(
                    clientBridge.TrySubmitCommand(CreateCommand(1U, 0U, false)),
                    Is.True);
                Assert.That(bootstrap.PumpRuntime(), Is.True);
                Assert.That(
                    bootstrap.RuntimeLifecycleRouter.ConnectedEventCount,
                    Is.EqualTo(1));
                Assert.That(serverAuthority.AcceptedCommandCount, Is.EqualTo(1));
                Assert.That(serverAuthority.PendingCommandCount, Is.EqualTo(1));

                coordinator.RunSingleTick(1f / profile.PhysicsRateHz);
                Assert.That(serverAuthority.AppliedCommandCount, Is.EqualTo(1));
                Assert.That(facade.LastAppliedSequence, Is.EqualTo(1U));
                Assert.That(
                    runtimeSimulator.TrySchedule(
                        CreatePacket(99U, NetworkDelivery.ReliableOrdered),
                        coordinator.SimulationTick),
                    Is.True);
                Assert.That(runtimeSimulator.PendingCount, Is.EqualTo(1));

                clientTransport.Shutdown(NetworkSessionEndReason.Requested);
                Assert.That(bootstrap.PumpRuntime(), Is.True);
                Assert.That(
                    bootstrap.RuntimeLifecycleRouter.DisconnectedEventCount,
                    Is.EqualTo(1));
                Assert.That(serverAuthority.CharacterCount, Is.Zero);
                Assert.That(facade.DisconnectCleanupCount, Is.EqualTo(1));
                Assert.That(runtimeSimulator.PendingCount, Is.Zero);
                Assert.That(runtimeSimulator.Counters.ReliableRetries, Is.Zero);

                var hostShutdownClient = new LoopbackTransportAdapter(hub, ServerPeerId);
                Assert.That(hostShutdownClient.TryStartClient(SessionEpoch, 3UL), Is.True);
                var secondCharacterObject = new GameObject("BootstrapHostShutdownCharacter");
                secondCharacterObject.transform.SetParent(root.transform, false);
                var secondFacade = secondCharacterObject.AddComponent<CharacterPhysicsFacade>();
                secondFacade.Configure(
                    new NetworkObjectId(SessionEpoch, CharacterValue + 1UL, 1U),
                    3UL,
                    serverAuthority,
                    null,
                    null,
                    null,
                    null,
                    null);
                Assert.That(serverAuthority.TryRegisterCharacter(secondFacade), Is.True);
                bootstrap.RuntimeBridge.SetManualTick(coordinator.SimulationTick);
                Assert.That(
                    bootstrap.RuntimeBridge.TryPublishSnapshot(CreateSnapshot(
                        new Vector3(2f, 3f, 4f),
                        Quaternion.Euler(7f, 8f, 9f))),
                    Is.True);
                Assert.That(runtimeSimulator.PendingCount, Is.EqualTo(1));
                Assert.That(
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown),
                    Is.True);
                Assert.That(hostShutdownClient.IsRunning, Is.False);
                Assert.That(runtimeSimulator.PendingCount, Is.EqualTo(1));
                var pendingShutdownEvents = hostTransport.PendingPeerEventCount;
                Assert.That(pendingShutdownEvents, Is.GreaterThan(0));
                Assert.That(
                    hostTransport.TryStartServer(SessionEpoch + 1UL, 4),
                    Is.False);
                Assert.That(
                    hostTransport.PendingPeerEventCount,
                    Is.EqualTo(pendingShutdownEvents));
                Assert.That(
                    hostTransport.TryStartClient(SessionEpoch, 9UL),
                    Is.False);
                Assert.That(
                    hostTransport.PendingPeerEventCount,
                    Is.EqualTo(pendingShutdownEvents));
                Assert.That(bootstrap.PumpRuntime(), Is.True);
                Assert.That(runtimeSimulator.PendingCount, Is.Zero);
                Assert.That(
                    bootstrap.RuntimeLifecycleRouter.ConnectedEventCount,
                    Is.EqualTo(2));
                Assert.That(
                    bootstrap.RuntimeLifecycleRouter.DisconnectedEventCount,
                    Is.EqualTo(2));
                Assert.That(secondFacade.DisconnectCleanupCount, Is.EqualTo(1));
                Assert.That(serverAuthority.CharacterCount, Is.Zero);
                Assert.That(hub.ConnectedPeerCount, Is.Zero);

                Assert.That(hostTransport.TryStartServer(SessionEpoch + 1UL, 4), Is.True);
                Assert.That(
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown),
                    Is.True);
            }
            finally
            {
                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void NullSessionWithoutBackendFailsExplicitlyAndCanBeDisposedIdempotently()
        {
            var session = new NullSessionService();
            Assert.That(session.IsBackendAvailable, Is.False);
            Assert.That(session.TryCreateSession(4), Is.False);
            Assert.That(session.State, Is.EqualTo(NetworkSessionState.Failed));
            Assert.That(
                session.LastEndReason,
                Is.EqualTo(NetworkSessionEndReason.TransportFailure));
            session.Dispose();
            session.Dispose();
            Assert.That(session.State, Is.EqualTo(NetworkSessionState.Offline));
            Assert.That(
                session.LastEndReason,
                Is.EqualTo(NetworkSessionEndReason.ApplicationShutdown));
        }

        [Test]
        public void Diagnostics_RateLimitsSamplesAndReportsPerPeerBandwidthAndPhysicsStats()
        {
            var diagnostics = new NetworkPhysicsDiagnostics(4, 4);
            diagnostics.RecordCommandAccepted(ClientPeerId, 2U);
            diagnostics.RecordCommandAccepted(ClientPeerId, 4U);
            diagnostics.RecordCommandDropped(ClientPeerId);
            diagnostics.RecordSnapshotSent(ClientPeerId, 100);
            diagnostics.RecordSnapshotSent(ClientPeerId, 300);
            diagnostics.RecordSnapshotReceived(ClientPeerId, 200);
            diagnostics.RecordAuthorityViolation(ClientPeerId);
            diagnostics.RecordGripValidationFailure(ClientPeerId);
            diagnostics.RecordInterpolationBuffer(ClientPeerId, 6f);
            diagnostics.RecordCorrection(ClientPeerId, 1.25f, 12f);
            diagnostics.RecordWetDeltaBacklog(ClientPeerId, 7);
            diagnostics.RecordServerPhysicsStep(0.5f);
            diagnostics.RecordServerPhysicsStep(1f);
            diagnostics.RecordServerPhysicsStep(2f);
            diagnostics.SetImpairmentSettings(100, 20, 2f);

            Assert.That(
                diagnostics.TryGetPeerMetrics(
                    ClientPeerId,
                    2.0,
                    out var peerMetrics),
                Is.True);
            Assert.That(peerMetrics.CommandsAccepted, Is.EqualTo(2UL));
            Assert.That(peerMetrics.CommandsDropped, Is.EqualTo(1UL));
            Assert.That(peerMetrics.MeanCommandAgeTicks, Is.EqualTo(3f));
            Assert.That(peerMetrics.SendBytesPerSecond, Is.EqualTo(200f));
            Assert.That(peerMetrics.ReceiveBytesPerSecond, Is.EqualTo(100f));
            Assert.That(peerMetrics.LatestInterpolationBufferTicks, Is.EqualTo(6f));
            Assert.That(peerMetrics.MaximumCorrectionDistance, Is.EqualTo(1.25f));
            Assert.That(peerMetrics.MaximumCorrectionAngle, Is.EqualTo(12f));
            Assert.That(peerMetrics.WetDeltaBacklog, Is.EqualTo(7));

            var aggregate = diagnostics.GetAggregateMetrics();
            Assert.That(aggregate.BytesSent, Is.EqualTo(400UL));
            Assert.That(aggregate.BytesReceived, Is.EqualTo(200UL));
            Assert.That(aggregate.AuthorityViolations, Is.EqualTo(1UL));
            Assert.That(aggregate.GripValidationFailures, Is.EqualTo(1UL));
            Assert.That(aggregate.RttMilliseconds, Is.EqualTo(100));
            Assert.That(aggregate.JitterMilliseconds, Is.EqualTo(20));
            Assert.That(aggregate.PacketLossPercent, Is.EqualTo(2f));
            Assert.That(aggregate.PhysicsStepMedianMilliseconds, Is.GreaterThan(0f));
            Assert.That(aggregate.PhysicsStepP95Milliseconds, Is.GreaterThan(0f));

            var objectId = CharacterId();
            var firstHeader = Header(serverTick: 10U, sequence: 1U);
            Assert.That(
                diagnostics.TryCreateRateLimitedSample(
                    firstHeader,
                    NetworkDiagnosticCode.CommandDropped,
                    ClientPeerId,
                    objectId,
                    3f,
                    57,
                    5U,
                    out var firstSample),
                Is.True);
            Assert.That(firstSample.ByteCount, Is.EqualTo(57));
            Assert.That(
                diagnostics.TryCreateRateLimitedSample(
                    Header(12U, 2U),
                    NetworkDiagnosticCode.CommandDropped,
                    ClientPeerId,
                    objectId,
                    4f,
                    57,
                    5U,
                    out _),
                Is.False);
            Assert.That(
                diagnostics.TryCreateRateLimitedSample(
                    Header(15U, 3U),
                    NetworkDiagnosticCode.CommandDropped,
                    ClientPeerId,
                    objectId,
                    5f,
                    57,
                    5U,
                    out _),
                Is.True);

            diagnostics.Reset();
            var resetAggregate = diagnostics.GetAggregateMetrics();
            Assert.That(resetAggregate.BytesSent, Is.Zero);
            Assert.That(resetAggregate.CommandsAccepted, Is.Zero);
            Assert.That(
                diagnostics.TryGetPeerMetrics(ClientPeerId, 1.0, out _),
                Is.False);
        }

        [Test]
        public void ScenarioRunner_IsDeterministicAndRequiresCleanTeardownAndZeroHardFailures()
        {
            var settings = new NetworkSimulationSettings(3, 1, 20, 10, 10);
            var definition = new PhysicsScenarioDefinition(
                seed: 20260720,
                sessionEpoch: SessionEpoch,
                playerCount: 4,
                totalTicks: 240,
                physicsTickRate: 60,
                networkSettings: settings,
                teardownReason: NetworkSessionEndReason.HostDisconnected);
            var runner = new PhysicsScenarioRunner();
            var firstSink = new RecordingScenarioSink(cleanEnd: true, injectFailure: false);
            var secondSink = new RecordingScenarioSink(cleanEnd: true, injectFailure: false);

            Assert.That(runner.Run(definition, firstSink, out var first), Is.True);
            Assert.That(runner.Run(definition, secondSink, out var second), Is.True);
            Assert.That(first.Passed, Is.True);
            Assert.That(first.CleanTeardown, Is.True);
            Assert.That(first.CompletedTicks, Is.EqualTo(240));
            Assert.That(first.FramesProcessed, Is.EqualTo(960UL));
            Assert.That(firstSink.FrameHash, Is.EqualTo(secondSink.FrameHash));
            Assert.That(first.BytesSent, Is.EqualTo(second.BytesSent));
            Assert.That(first.BytesReceived, Is.EqualTo(second.BytesReceived));
            Assert.That(
                firstSink.EndReason,
                Is.EqualTo(NetworkSessionEndReason.HostDisconnected));

            var failingSink = new RecordingScenarioSink(cleanEnd: false, injectFailure: true);
            Assert.That(runner.Run(definition, failingSink, out var failed), Is.False);
            Assert.That(failed.Passed, Is.False);
            Assert.That(failed.CleanTeardown, Is.False);
            Assert.That(failed.AuthorityViolations, Is.GreaterThan(0UL));
            Assert.That(failingSink.EndCalled, Is.True);
        }

        private static void AssertCommandRoundTrip(
            in CharacterPhysicsCommand command,
            int expectedSize)
        {
            Assert.That(
                CharacterPhysicsCommandSerializer.GetSerializedSize(command),
                Is.EqualTo(expectedSize));
            var buffer = new byte[expectedSize];
            Assert.That(
                CharacterPhysicsCommandSerializer.TryWrite(
                    command,
                    buffer,
                    0,
                    out var bytesWritten),
                Is.True);
            Assert.That(bytesWritten, Is.EqualTo(expectedSize));
            Assert.That(
                CharacterPhysicsCommandSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten,
                    out var result),
                Is.True);
            AssertCommandsEqual(command, result);
        }

        private static void AssertCommandsEqual(
            in CharacterPhysicsCommand expected,
            in CharacterPhysicsCommand actual)
        {
            Assert.That(actual.Header.ProtocolVersion, Is.EqualTo(expected.Header.ProtocolVersion));
            Assert.That(actual.Header.SessionEpoch, Is.EqualTo(expected.Header.SessionEpoch));
            Assert.That(actual.ClientTick, Is.EqualTo(expected.ClientTick));
            Assert.That(actual.Sequence, Is.EqualTo(expected.Sequence));
            Assert.That(actual.CharacterId, Is.EqualTo(expected.CharacterId));
            Assert.That(actual.MoveX, Is.EqualTo(expected.MoveX));
            Assert.That(actual.MoveY, Is.EqualTo(expected.MoveY));
            Assert.That(actual.LookYaw, Is.EqualTo(expected.LookYaw));
            Assert.That(actual.LookPitch, Is.EqualTo(expected.LookPitch));
            Assert.That(actual.InputFlags, Is.EqualTo(expected.InputFlags));
            Assert.That(
                actual.LeftGripEdgeSequence,
                Is.EqualTo(expected.LeftGripEdgeSequence));
            Assert.That(
                actual.RightGripEdgeSequence,
                Is.EqualTo(expected.RightGripEdgeSequence));
            Assert.That(actual.PressureTarget, Is.EqualTo(expected.PressureTarget));
            Assert.That(actual.CandidateHintId, Is.EqualTo(expected.CandidateHintId));
        }

        private static void AssertMalformedCommandByte(
            byte[] source,
            int length,
            int index,
            byte malformedValue)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(source, 0, copy, 0, length);
            copy[index] = malformedValue;
            Assert.That(
                CharacterPhysicsCommandSerializer.TryRead(
                    copy,
                    0,
                    copy.Length,
                    out _),
                Is.False,
                $"Malformed command byte at {index} was accepted.");
        }

        private static void AssertValidationFailure(
            ServerCommandValidator validator,
            in CharacterPhysicsCommand command,
            in CommandValidationContext context,
            CommandValidationFailure expectedFailure)
        {
            Assert.That(
                validator.TryValidate(
                    command,
                    context,
                    out _,
                    out var failure),
                Is.False);
            Assert.That(failure, Is.EqualTo(expectedFailure));
        }

        private static void AssertRagdollRoundTrip(
            in RagdollSnapshot source,
            NetworkPhysicsProfile profile,
            int expectedSize)
        {
            var buffer = new byte[expectedSize];
            Assert.That(
                RagdollSnapshotSerializer.TryWrite(
                    source,
                    profile,
                    buffer,
                    0,
                    out var bytesWritten),
                Is.True);
            Assert.That(bytesWritten, Is.EqualTo(expectedSize));
            var rotationBuffer = new Quaternion[profile.MaximumRagdollBones];
            var sleepingBuffer = new byte[profile.MaximumRagdollBones];
            Assert.That(
                RagdollSnapshotSerializer.TryRead(
                    buffer,
                    0,
                    bytesWritten,
                    profile,
                    rotationBuffer,
                    sleepingBuffer,
                    out var result),
                Is.True);

            Assert.That(result.Header.ProtocolVersion, Is.EqualTo(source.Header.ProtocolVersion));
            Assert.That(result.Header.SessionEpoch, Is.EqualTo(source.Header.SessionEpoch));
            Assert.That(result.Header.ServerTick, Is.EqualTo(source.Header.ServerTick));
            Assert.That(result.Header.Sequence, Is.EqualTo(source.Header.Sequence));
            Assert.That(result.CharacterId, Is.EqualTo(source.CharacterId));
            Assert.That(result.RigMappingHash, Is.EqualTo(source.RigMappingHash));
            Assert.That(result.RigMappingVersion, Is.EqualTo(source.RigMappingVersion));
            Assert.That(result.Mode, Is.EqualTo(source.Mode));
            Assert.That(result.BoneCount, Is.EqualTo(source.BoneCount));
            Assert.That(
                result.RootPosition.x,
                Is.EqualTo(source.RootPosition.x).Within(profile.RootPositionPrecision * 0.51f));
            Assert.That(
                result.RootPosition.y,
                Is.EqualTo(source.RootPosition.y).Within(profile.RootPositionPrecision * 0.51f));
            Assert.That(
                result.RootPosition.z,
                Is.EqualTo(source.RootPosition.z).Within(profile.RootPositionPrecision * 0.51f));
            Assert.That(
                Quaternion.Angle(result.RootRotation, source.RootRotation),
                Is.LessThan(0.01f));
            for (var i = 0; i < source.BoneCount; i++)
            {
                Assert.That(
                    Quaternion.Angle(
                        result.BoneLocalRotations[i],
                        source.BoneLocalRotations[i]),
                    Is.LessThan(0.01f));
                Assert.That(
                    result.BoneSleepingFlags[i],
                    Is.EqualTo(source.BoneSleepingFlags[i]));
            }
        }

        private static void AssertMalformedRagdollByte(
            byte[] source,
            int length,
            NetworkPhysicsProfile profile,
            Quaternion[] rotations,
            byte[] sleeping,
            int index,
            byte malformedValue)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(source, 0, copy, 0, length);
            copy[index] = malformedValue;
            Assert.That(
                RagdollSnapshotSerializer.TryRead(
                    copy,
                    0,
                    copy.Length,
                    profile,
                    rotations,
                    sleeping,
                    out _),
                Is.False,
                $"Malformed ragdoll byte at {index} was accepted.");
        }

        private static void AssertSurfaceSnapshotsEqual(
            in SurfaceDeltaSnapshot expected,
            in SurfaceDeltaSnapshot actual)
        {
            Assert.That(actual.Header.ProtocolVersion, Is.EqualTo(expected.Header.ProtocolVersion));
            Assert.That(actual.Header.SessionEpoch, Is.EqualTo(expected.Header.SessionEpoch));
            Assert.That(actual.Header.ServerTick, Is.EqualTo(expected.Header.ServerTick));
            Assert.That(actual.Header.Sequence, Is.EqualTo(expected.Header.Sequence));
            Assert.That(actual.SurfaceId, Is.EqualTo(expected.SurfaceId));
            Assert.That(actual.QuantizedWetness, Is.EqualTo(expected.QuantizedWetness));
            Assert.That(actual.State, Is.EqualTo(expected.State));
            Assert.That(actual.IsFullState, Is.EqualTo(expected.IsFullState));
        }

        private static CharacterPhysicsCommand CreateCommand(
            uint sequence,
            uint clientTick,
            bool includeCandidate,
            ushort protocolVersion = NetworkProtocol.CurrentVersion)
        {
            return new CharacterPhysicsCommand(
                new NetworkPacketHeader(
                    protocolVersion,
                    SessionEpoch,
                    clientTick,
                    sequence),
                CharacterId(),
                -91,
                73,
                14000,
                -8000,
                CharacterInputFlags.LeftGripHeld |
                CharacterInputFlags.RightGripHeld,
                77U,
                78U,
                211,
                includeCandidate ? CandidateId() : default);
        }

        private static CharacterPhysicsCommand CommandWithFlags(CharacterInputFlags flags)
        {
            return new CharacterPhysicsCommand(
                new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    100U,
                    1U),
                CharacterId(),
                0,
                0,
                0,
                0,
                flags,
                1U,
                1U,
                0,
                default);
        }

        private static CommandValidationContext ValidationContext(
            uint serverTick,
            uint lastSequence = 0U,
            bool hasSequence = false,
            uint lastClientTick = 0U,
            uint minimumSpacing = 0U,
            ulong sourcePeerId = ClientPeerId,
            NetworkObjectId expectedCharacter = default)
        {
            if (!expectedCharacter.IsValid)
            {
                expectedCharacter = CharacterId();
            }

            return new CommandValidationContext(
                SessionEpoch,
                sourcePeerId,
                ClientPeerId,
                expectedCharacter,
                serverTick,
                lastSequence,
                hasSequence,
                maximumCommandAgeTicks: 10U,
                maximumFutureTicks: 2U,
                minimumTicksBetweenCommands: minimumSpacing,
                lastAcceptedClientTick: lastClientTick);
        }

        private static SnapshotHeader Header(uint serverTick = 120U, uint sequence = 80U)
        {
            return new SnapshotHeader(
                NetworkProtocol.CurrentVersion,
                SessionEpoch,
                serverTick,
                sequence);
        }

        private static NetworkObjectId CharacterId()
        {
            return new NetworkObjectId(SessionEpoch, CharacterValue, 1U);
        }

        private static NetworkObjectId CandidateId()
        {
            return new NetworkObjectId(SessionEpoch, 700UL, 3U);
        }

        private static NetworkPhysicsProfile CreateProfile()
        {
            var profile = ScriptableObject.CreateInstance<NetworkPhysicsProfile>();
            profile.ConfigureForTests();
            Assert.That(profile.IsValid(out var diagnosticCode), Is.True, diagnosticCode);
            return profile;
        }

        private static RagdollSnapshot CreateSnapshot(
            Vector3 rootPosition,
            Quaternion rootRotation)
        {
            var header = Header();
            var characterId = CharacterId();
            var leftGrip = new GripSnapshot(
                header,
                characterId,
                HandSide.Left,
                GripNetworkRole.None,
                GripState.Idle,
                default,
                Vector3.zero,
                245);
            var rightGrip = new GripSnapshot(
                header,
                characterId,
                HandSide.Right,
                GripNetworkRole.None,
                GripState.Idle,
                default,
                Vector3.zero,
                244);
            var hose = new HoseSnapshot(
                header,
                new NetworkObjectId(SessionEpoch, 800UL, 1U),
                new NetworkObjectId(SessionEpoch, 801UL, 1U),
                200,
                (byte)HoseConnectionState.Connected,
                13879,
                header.ServerTick);
            var boneRotations = new[]
            {
                Quaternion.identity,
                Quaternion.Euler(2f, 15f, -4f),
                Quaternion.Euler(-8f, 3f, 21f),
            };
            var sleepingFlags = new byte[] { 0, 1, 0 };
            return new RagdollSnapshot(
                header,
                characterId,
                RagdollMode.Active,
                0xA17C93D1U,
                2,
                rootPosition,
                rootRotation,
                new Vector3(1.5f, -2f, 0.25f),
                new Vector3(0.5f, -0.25f, 1f),
                boneRotations,
                sleepingFlags,
                boneRotations.Length,
                leftGrip,
                rightGrip,
                243,
                hose,
                RagdollCorrectionFlags.FullState);
        }

        private static RagdollSnapshot SnapshotWith(
            in RagdollSnapshot source,
            uint? rigMappingHash = null,
            Quaternion? rootRotation = null,
            Quaternion[] boneRotations = null,
            GripSnapshot? leftGrip = null,
            HoseSnapshot? hose = null)
        {
            return new RagdollSnapshot(
                source.Header,
                source.CharacterId,
                source.Mode,
                rigMappingHash ?? source.RigMappingHash,
                source.RigMappingVersion,
                source.RootPosition,
                rootRotation ?? source.RootRotation,
                source.RootLinearVelocity,
                source.RootAngularVelocity,
                boneRotations ?? source.BoneLocalRotations,
                source.BoneSleepingFlags,
                source.BoneCount,
                leftGrip ?? source.LeftGrip,
                source.RightGrip,
                source.Stamina,
                hose ?? source.Hose,
                source.CorrectionFlags);
        }

        private static void AssertBridgeRetriesReliableTransportBackpressure()
        {
            var profile = CreateProfile();
            var hub = new LoopbackTransportHub(3, 1, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            try
            {
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 3), Is.True);
                Assert.That(
                    clientTransport.TryStartClient(SessionEpoch, ClientPeerId),
                    Is.True);
                var settings = new NetworkSimulationSettings(0, 0, 0, 0, 0);
                var simulator = new DeterministicNetworkSimulator(91, settings, 8, 2048);
                var hostBridge = new LoopbackNetworkPhysicsBridge(
                    hostTransport,
                    profile,
                    hasSimulationAuthority: true,
                    serverPeerId: ServerPeerId,
                    simulator: simulator);
                var clientBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    profile,
                    hasSimulationAuthority: false,
                    serverPeerId: ServerPeerId);
                hostBridge.SetManualTick(10U);
                clientBridge.SetManualTick(10U);

                var blockerBuffer = new byte[] { 1 };
                var blockerHeader = new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    SessionEpoch,
                    10U,
                    1U);
                var blocker = new NetworkPacket(
                    blockerHeader,
                    NetworkPacketKind.SessionControl,
                    NetworkDelivery.Unreliable,
                    ServerPeerId,
                    ClientPeerId,
                    blockerBuffer,
                    0,
                    blockerBuffer.Length);
                Assert.That(hostTransport.TrySend(blocker), Is.True);

                var snapshot = new SurfaceDeltaSnapshot(
                    Header(10U, 2U),
                    new NetworkObjectId(SessionEpoch, 990UL, 1U),
                    50000,
                    SurfaceState.Wet,
                    true);
                Assert.That(
                    hostBridge.TryPublishFullSurfaceState(snapshot, ClientPeerId),
                    Is.True);
                Assert.That(hostBridge.Pump(), Is.True);
                Assert.That(simulator.PendingCount, Is.EqualTo(1));
                Assert.That(simulator.Counters.ReliableRetries, Is.EqualTo(1UL));
                Assert.That(clientTransport.TryReceive(out var receivedBlocker), Is.True);
                Assert.That(receivedBlocker.Kind, Is.EqualTo(NetworkPacketKind.SessionControl));

                hostBridge.SetManualTick(11U);
                clientBridge.SetManualTick(11U);
                Assert.That(hostBridge.Pump(), Is.True);
                Assert.That(simulator.PendingCount, Is.Zero);
                Assert.That(
                    clientBridge.TryConsumeSurfaceDelta(out var receivedSnapshot),
                    Is.True);
                AssertSurfaceSnapshotsEqual(snapshot, receivedSnapshot);

                simulator.Configure(new NetworkSimulationSettings(2, 0, 0, 0, 0));
                var disconnectedSnapshot = new SurfaceDeltaSnapshot(
                    Header(11U, 3U),
                    new NetworkObjectId(SessionEpoch, 991UL, 1U),
                    40000,
                    SurfaceState.Damp,
                    true);
                Assert.That(
                    hostBridge.TryPublishFullSurfaceState(disconnectedSnapshot, ClientPeerId),
                    Is.True);
                Assert.That(simulator.PendingCount, Is.EqualTo(1));
                Assert.That(
                    clientTransport.Shutdown(NetworkSessionEndReason.Requested),
                    Is.True);
                hostBridge.SetManualTick(13U);
                Assert.That(hostBridge.Pump(), Is.False);
                Assert.That(simulator.PendingCount, Is.Zero);
                Assert.That(simulator.Counters.ReliableRetries, Is.EqualTo(1UL));
            }
            finally
            {
                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                Object.DestroyImmediate(profile);
            }
        }

        private static NetworkPacket CreatePacket(
            uint sequence,
            NetworkDelivery delivery)
        {
            var buffer = new byte[]
            {
                (byte)sequence,
                (byte)(sequence >> 8),
                (byte)(sequence >> 16),
                (byte)(sequence >> 24),
            };
            var header = new NetworkPacketHeader(
                NetworkProtocol.CurrentVersion,
                SessionEpoch,
                sequence,
                sequence);
            return new NetworkPacket(
                header,
                NetworkPacketKind.CharacterCommand,
                delivery,
                ClientPeerId,
                ServerPeerId,
                buffer,
                0,
                buffer.Length);
        }

        private static List<uint> DrainSequences(
            DeterministicNetworkSimulator simulator,
            uint currentTick,
            ulong destinationPeerId)
        {
            var sequences = new List<uint>();
            while (simulator.TryDequeue(currentTick, destinationPeerId, out var packet))
            {
                sequences.Add(packet.Header.Sequence);
            }

            return sequences;
        }

        private static void AssertSimulatorCountersEqual(
            in NetworkSimulatorCounters expected,
            in NetworkSimulatorCounters actual)
        {
            Assert.That(actual.Scheduled, Is.EqualTo(expected.Scheduled));
            Assert.That(actual.Delivered, Is.EqualTo(expected.Delivered));
            Assert.That(actual.Dropped, Is.EqualTo(expected.Dropped));
            Assert.That(actual.Duplicated, Is.EqualTo(expected.Duplicated));
            Assert.That(actual.Reordered, Is.EqualTo(expected.Reordered));
            Assert.That(actual.ReliableRetries, Is.EqualTo(expected.ReliableRetries));
            Assert.That(actual.QueueOverflows, Is.EqualTo(expected.QueueOverflows));
            Assert.That(actual.ScheduledBytes, Is.EqualTo(expected.ScheduledBytes));
            Assert.That(actual.DeliveredBytes, Is.EqualTo(expected.DeliveredBytes));
        }

        private static float NextRange(System.Random random, float minimum, float maximum)
        {
            return minimum + ((float)random.NextDouble() * (maximum - minimum));
        }

        private sealed class RecordingScenarioSink : IPhysicsScenarioSink
        {
            private readonly bool cleanEnd;
            private readonly bool injectFailure;
            private int frameCount;

            public ulong FrameHash { get; private set; } = 1469598103934665603UL;
            public bool EndCalled { get; private set; }
            public NetworkSessionEndReason EndReason { get; private set; }

            public RecordingScenarioSink(bool cleanEnd, bool injectFailure)
            {
                this.cleanEnd = cleanEnd;
                this.injectFailure = injectFailure;
            }

            public bool TryBegin(in PhysicsScenarioDefinition definition)
            {
                return definition.SessionEpoch != 0UL && definition.PlayerCount >= 2;
            }

            public bool TryExecute(
                in PhysicsScenarioFrame frame,
                out PhysicsScenarioTickResult result)
            {
                Hash(frame.Tick);
                Hash(unchecked((uint)frame.PlayerIndex));
                Hash(unchecked((uint)frame.GripTargetIndex));
                Hash(unchecked((uint)frame.WetTileIndex));
                Hash(frame.PressureTarget);
                Hash(frame.LeftGripHeld ? 1U : 0U);
                Hash(frame.RightGripHeld ? 1U : 0U);
                frameCount++;
                result = new PhysicsScenarioTickResult(
                    bytesSent: 57 + frame.PressureTarget,
                    bytesReceived: 24,
                    corrections: frame.TriggerRagdollDrop ? 1 : 0,
                    authorityViolations: injectFailure && frameCount == 1 ? 1 : 0,
                    danglingStableIds: 0,
                    nonFiniteValues: 0,
                    queueOverflows: 0,
                    managedAllocationBytes: 0L,
                    physicsStepMilliseconds: 0.5f);
                return true;
            }

            public bool TryEnd(NetworkSessionEndReason reason)
            {
                EndCalled = true;
                EndReason = reason;
                return cleanEnd;
            }

            private void Hash(uint value)
            {
                FrameHash ^= value;
                FrameHash *= 1099511628211UL;
            }
        }

        private sealed class TestValidationContextProvider : ICommandValidationContextProvider
        {
            private readonly NetworkObjectId characterId;
            private bool hasAcceptedSequence;
            private uint lastAcceptedClientTick;

            public int AcceptedCount { get; private set; }
            public uint LastAcceptedSequence { get; private set; }

            public TestValidationContextProvider(in NetworkObjectId characterId)
            {
                this.characterId = characterId;
            }

            public bool TryCreateContext(
                in CharacterPhysicsCommand command,
                ulong sourcePeerId,
                uint serverTick,
                out CommandValidationContext context)
            {
                context = new CommandValidationContext(
                    SessionEpoch,
                    sourcePeerId,
                    ClientPeerId,
                    characterId,
                    serverTick,
                    LastAcceptedSequence,
                    hasAcceptedSequence,
                    maximumCommandAgeTicks: 10U,
                    maximumFutureTicks: 2U,
                    minimumTicksBetweenCommands: 0U,
                    lastAcceptedClientTick: lastAcceptedClientTick);
                return command.CharacterId == characterId;
            }

            public void NotifyCommandAccepted(
                in CharacterPhysicsCommand command,
                ulong sourcePeerId)
            {
                Assert.That(sourcePeerId, Is.EqualTo(ClientPeerId));
                AcceptedCount++;
                LastAcceptedSequence = command.Sequence;
                lastAcceptedClientTick = command.ClientTick;
                hasAcceptedSequence = true;
            }
        }

        private sealed class CountingLateJoinSynchronizer : INetworkLateJoinSynchronizer
        {
            public int SynchronizeCallCount { get; private set; }
            public int ReleaseCallCount { get; private set; }

            public bool TrySynchronizePeer(ulong peerId)
            {
                SynchronizeCallCount++;
                return false;
            }

            public bool TryReleasePeer(ulong peerId)
            {
                ReleaseCallCount++;
                return peerId != 0UL;
            }
        }

        private sealed class SurfaceReplicationFixture : IDisposable
        {
            private SurfaceReplicationFixture()
            {
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public SurfaceUpdateScheduler Scheduler { get; private set; }
            public SurfaceProfile Profile { get; private set; }
            public SurfaceMaterialSet MaterialSet { get; private set; }
            public PhysicsMaterial OriginalMaterial { get; private set; }
            public PhysicsMaterial DryMaterial { get; private set; }
            public PhysicsMaterial DampMaterial { get; private set; }
            public PhysicsMaterial WetMaterial { get; private set; }
            public PhysicsMaterial SaturatedMaterial { get; private set; }

            public static SurfaceReplicationFixture Create()
            {
                var fixture = new SurfaceReplicationFixture
                {
                    Root = new GameObject("NetworkingSurfaceWorld"),
                    OriginalMaterial = CreateMaterial("NetworkSurfaceOriginal", 0.7f),
                    DryMaterial = CreateMaterial("NetworkSurfaceDry", 0.6f),
                    DampMaterial = CreateMaterial("NetworkSurfaceDamp", 0.18f),
                    WetMaterial = CreateMaterial("NetworkSurfaceWet", 0.04f),
                    SaturatedMaterial = CreateMaterial("NetworkSurfaceSaturated", 0.03f),
                    MaterialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>(),
                    Profile = ScriptableObject.CreateInstance<SurfaceProfile>(),
                };
                fixture.Root.SetActive(false);
                fixture.MaterialSet.ConfigureForTests(
                    fixture.DryMaterial,
                    fixture.DampMaterial,
                    fixture.WetMaterial,
                    fixture.SaturatedMaterial);
                fixture.Profile.ConfigureForTests(
                    fixture.MaterialSet,
                    evaporationRate: 0f,
                    drainRate: 0f,
                    tickDivisor: 1);
                fixture.Coordinator = fixture.Root.AddComponent<PhysicsTickCoordinator>();
                fixture.Scheduler = fixture.Root.AddComponent<SurfaceUpdateScheduler>();
                fixture.Root.SetActive(true);
                fixture.Scheduler.ConfigureForTests(fixture.Coordinator, null, 7950);
                return fixture;
            }

            public WettableSurface CreateSurface(ulong stableId)
            {
                var surfaceObject = new GameObject($"NetworkSurface_{stableId}");
                surfaceObject.SetActive(false);
                surfaceObject.transform.SetParent(Root.transform, false);
                var collider = surfaceObject.AddComponent<BoxCollider>();
                collider.sharedMaterial = OriginalMaterial;
                var surface = surfaceObject.AddComponent<WettableSurface>();
                surfaceObject.SetActive(true);
                Assert.That(
                    surface.ConfigureForTests(
                        stableId,
                        collider,
                        Profile,
                        Scheduler),
                    Is.True);
                Assert.That(surface.IsInitialized, Is.True);
                Assert.That(surface.IsSchedulerRegistered, Is.True);
                return surface;
            }

            public void Dispose()
            {
                if (Coordinator != null && !Coordinator.HasSimulationAuthority)
                {
                    Coordinator.SetSimulationAuthority(true);
                }

                Object.DestroyImmediate(Root);
                Object.DestroyImmediate(Profile);
                Object.DestroyImmediate(MaterialSet);
                Object.DestroyImmediate(OriginalMaterial);
                Object.DestroyImmediate(DryMaterial);
                Object.DestroyImmediate(DampMaterial);
                Object.DestroyImmediate(WetMaterial);
                Object.DestroyImmediate(SaturatedMaterial);
                Root = null;
            }

            private static PhysicsMaterial CreateMaterial(string name, float friction)
            {
                return new PhysicsMaterial(name)
                {
                    staticFriction = friction,
                    dynamicFriction = friction,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Multiply,
                    bounceCombine = PhysicsMaterialCombine.Multiply,
                };
            }
        }
    }
}
