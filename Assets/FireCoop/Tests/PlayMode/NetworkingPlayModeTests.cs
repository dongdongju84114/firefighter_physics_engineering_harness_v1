using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Physics;
using FireCoop.Core.Ragdoll;
using FireCoop.Core.Surface;
using FireCoop.Hose;
using FireCoop.Interaction;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Ragdoll;
using FireCoop.Steam;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace FireCoop.Tests.PlayMode
{
    public sealed class NetworkingPlayModeTests
    {
        private const float FixedStep = 1f / 60f;
        private const int TestSeed = 20260720;
        private const ulong SessionEpoch = 0x5A17EUL;
        private const ulong ServerPeerId = 1UL;
        private const byte TerminalPressure = 233;

        [UnityTest]
        public IEnumerator HostAuthority_LogicalOneTwoThreeClients_UsesStableOrderRejectsOwnerAndCleansDisconnect()
        {
            for (var clientCount = 1; clientCount <= 3; clientCount++)
            {
                using var fixture = HostAuthorityFixture.Create(clientCount);
                Assert.That(fixture.Authority.HasSimulationAuthority, Is.True);
                Assert.That(fixture.Authority.CharacterCount, Is.EqualTo(clientCount));
                AssertStableCharacterOrder(fixture.Authority, clientCount);

                for (var i = 0; i < clientCount; i++)
                {
                    var facade = fixture.Facades[i];
                    var command = CreateCommand(
                        facade.CharacterId,
                        sequence: 1U,
                        clientTick: fixture.Coordinator.SimulationTick,
                        pressure: (byte)(80 + i),
                        flags: CharacterInputFlags.LeftGripHeld,
                        leftEdgeSequence: 1U);
                    Assert.That(
                        fixture.Authority.TryEnqueueCommand(
                            facade.OwnerPeerId,
                            command,
                            out var failure),
                        Is.True,
                        $"clients={clientCount} player={i} failure={failure}");
                }

                var ownerMismatchCommand = CreateCommand(
                    fixture.Facades[0].CharacterId,
                    sequence: 2U,
                    clientTick: fixture.Coordinator.SimulationTick,
                    pressure: 255);
                Assert.That(
                    fixture.Authority.TryEnqueueCommand(
                        sourcePeerId: 999UL,
                        ownerMismatchCommand,
                        out var ownerFailure),
                    Is.False);
                Assert.That(ownerFailure, Is.EqualTo(CommandValidationFailure.OwnerMismatch));

                fixture.Coordinator.RunSingleTick(FixedStep);
                Assert.That(fixture.Authority.AppliedCommandCount, Is.EqualTo(clientCount));
                for (var i = 0; i < clientCount; i++)
                {
                    Assert.That(fixture.Facades[i].LastAppliedSequence, Is.EqualTo(1U));
                }

                var disconnected = fixture.Facades[clientCount - 1];
                Assert.That(fixture.Authority.DisconnectPeer(disconnected.OwnerPeerId), Is.True);
                Assert.That(disconnected.DisconnectCleanupCount, Is.EqualTo(1));
                Assert.That(fixture.CleanupEventCounts[clientCount - 1], Is.EqualTo(1));
                Assert.That(fixture.Authority.CharacterCount, Is.EqualTo(clientCount - 1));
                Assert.That(fixture.Authority.PendingCommandCount, Is.Zero);
            }

            AssertLostPressRecoveredByHeldCommand();
            Debug.Log(
                $"[HARNESS_STEP5_AUTHORITY] seed={TestSeed} logicalClients=1,2,3 " +
                "stableCharacterOrder=true ownerReject=true disconnectCleanup=true " +
                "lostPressHeldRecovery=true");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NonAuthority_GameplayMutationCountRemainsZero()
        {
            var root = new GameObject("Step5NonAuthorityWorld");
            var hoseProfile = ScriptableObject.CreateInstance<HoseProfile>();
            try
            {
                hoseProfile.ConfigureForTests();
                var coordinator = root.AddComponent<PhysicsTickCoordinator>();
                Assert.That(coordinator.SetSimulationAuthority(false), Is.True);
                var authority = root.AddComponent<ServerPhysicsAuthority>();
                authority.Configure(
                    coordinator,
                    new ServerCommandValidator(),
                    null,
                    SessionEpoch,
                    serverRole: true,
                    registrationId: 9100);

                var character = new GameObject("NonAuthorityCharacter");
                character.transform.SetParent(root.transform);
                var pressure = character.AddComponent<HosePressureController>();
                pressure.Configure(
                    hoseProfile,
                    coordinator,
                    null,
                    HoseConnectionState.Connected,
                    registrationId: 9101);
                var facade = character.AddComponent<CharacterPhysicsFacade>();
                var characterId = new NetworkObjectId(SessionEpoch, 91UL, 1U);
                facade.Configure(
                    characterId,
                    ownerPeerId: 2UL,
                    authority,
                    null,
                    null,
                    null,
                    null,
                    pressure);
                Assert.That(authority.TryRegisterCharacter(facade), Is.True);

                var command = CreateCommand(
                    characterId,
                    sequence: 1U,
                    clientTick: 0U,
                    pressure: 255,
                    flags: CharacterInputFlags.LeftGripHeld);
                LogAssert.Expect(LogType.Assert, "NETWORK_SERVER_AUTHORITY_VIOLATION");
                Assert.That(
                    authority.TryEnqueueCommand(2UL, command, out var failure),
                    Is.False);
                Assert.That(failure, Is.EqualTo(CommandValidationFailure.OwnerMismatch));

                LogAssert.Expect(LogType.Assert, "NETWORK_CHARACTER_COMMAND_WITHOUT_AUTHORITY");
                Assert.That(facade.TryApplyCommand(command), Is.False);
                coordinator.RunSingleTick(FixedStep);

                Assert.That(authority.AppliedCommandCount, Is.Zero);
                Assert.That(authority.PendingCommandCount, Is.Zero);
                Assert.That(facade.LastAppliedSequence, Is.Zero);
                Assert.That(pressure.MutationCount, Is.Zero);
                Assert.That(pressure.CurrentPressure01, Is.Zero);
                Assert.That(facade.AuthorityViolationCount, Is.EqualTo(1));
                Assert.That(authority.AuthorityViolationCount, Is.EqualTo(1));
                Debug.Log(
                    $"[HARNESS_STEP5_AUTHORITY] seed={TestSeed} role=client " +
                    "gameplayMutations=0 pressureMutations=0");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(hoseProfile);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator RemoteRagdollProxy_TwoBoneRuntime_IsKinematicInterpolatesAndRejectsInvalidOrder()
        {
            using var fixture = ProxyRigFixture.Create();
            Assert.That(fixture.Proxy.IsConfigured, Is.True);
            Assert.That(fixture.RootBody.isKinematic, Is.True);
            Assert.That(fixture.ChildBody.isKinematic, Is.True);
            Assert.That(fixture.RootBody.interpolation, Is.EqualTo(RigidbodyInterpolation.None));
            Assert.That(fixture.ChildBody.interpolation, Is.EqualTo(RigidbodyInterpolation.None));

            var first = fixture.CreateSnapshot(10U, 10U, Vector3.zero);
            var second = fixture.CreateSnapshot(20U, 20U, Vector3.right * 10f);
            Assert.That(fixture.Proxy.TryAcceptSnapshot(first), Is.True);
            Assert.That(fixture.Proxy.TryAcceptSnapshot(second), Is.True);

            var presentationTick = unchecked((uint)(15 + fixture.Profile.InterpolationDelayTicks));
            Assert.That(fixture.Proxy.ApplyPresentation(presentationTick), Is.True);
            Assert.That(fixture.RootBody.position.x, Is.EqualTo(5f).Within(0.001f));

            Assert.That(fixture.Proxy.TryAcceptSnapshot(second), Is.False, "duplicate");
            var outOfOrder = fixture.CreateSnapshot(19U, 19U, Vector3.right * 9f);
            Assert.That(fixture.Proxy.TryAcceptSnapshot(outOfOrder), Is.False, "out-of-order");
            var mismatch = fixture.CreateSnapshot(
                21U,
                21U,
                Vector3.right * 11f,
                rigMappingHash: fixture.Proxy.RigMappingHash + 1U);
            Assert.That(fixture.Proxy.TryAcceptSnapshot(mismatch), Is.False, "mapping mismatch");
            Assert.That(fixture.Proxy.MappingMismatchCount, Is.EqualTo(1));

            var teleport = fixture.CreateSnapshot(
                30U,
                30U,
                Vector3.right * 100f,
                correctionFlags: RagdollCorrectionFlags.Teleport);
            Assert.That(fixture.Proxy.TryAcceptSnapshot(teleport), Is.True);
            Assert.That(fixture.Proxy.TeleportResetCount, Is.EqualTo(1));
            Assert.That(fixture.Proxy.BufferedSnapshotCount, Is.EqualTo(1));
            Assert.That(fixture.RootBody.position.x, Is.EqualTo(100f).Within(0.001f));
            Assert.That(fixture.Proxy.DroppedSnapshotCount, Is.EqualTo(3));
            Assert.That(fixture.Proxy.AuthorityViolationCount, Is.Zero);
            Debug.Log(
                $"[HARNESS_STEP5_PROXY] seed={TestSeed} bones=2 kinematic=true " +
                "rigidbodyInterpolation=None duplicateDrops=1 outOfOrderDrops=1 " +
                "mappingMismatch=1 teleportResets=1");
            yield return null;
        }

        [UnityTest]
        public IEnumerator GripAndHoseReplication_PendingResolvesStaleDropsAndDespawnPublishesCleanup()
        {
            var root = new GameObject("Step5ReplicationWorld");
            var profile = CreateNetworkProfile();
            GameObject gripTargetObject = null;
            GameObject nozzleObject = null;
            try
            {
                var characterId = new NetworkObjectId(SessionEpoch, 10UL, 1U);
                var targetId = new NetworkObjectId(SessionEpoch, 20UL, 1U);
                var hoseId = new NetworkObjectId(SessionEpoch, 30UL, 1U);
                var nozzleId = new NetworkObjectId(SessionEpoch, 31UL, 1U);
                var grip = root.AddComponent<GripSnapshotReplicator>();
                var hose = root.AddComponent<HoseSnapshotReplicator>();
                Assert.That(grip.Configure(characterId, profile, 4), Is.True);
                Assert.That(hose.Configure(hoseId, nozzleId, profile), Is.True);

                var gripEventCount = 0;
                var hoseEventCount = 0;
                var lastGripEvent = default(GripSnapshot);
                var lastHoseEvent = default(HoseSnapshot);
                grip.ReplicatedStateChanged += snapshot =>
                {
                    gripEventCount++;
                    lastGripEvent = snapshot;
                };
                hose.ReplicatedStateChanged += snapshot =>
                {
                    hoseEventCount++;
                    lastHoseEvent = snapshot;
                };

                var gripHeader = Header(10U, 10U);
                var gripSnapshot = new GripSnapshot(
                    gripHeader,
                    characterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    targetId,
                    new Vector3(0.1f, 0f, 0f),
                    stamina: 200);
                Assert.That(grip.TryApplySnapshot(gripSnapshot), Is.True);
                Assert.That(grip.PendingStateCount, Is.EqualTo(1));
                Assert.That(grip.TryGetAppliedState(HandSide.Left, out _), Is.False);
                var staleGrip = new GripSnapshot(
                    Header(9U, 9U),
                    characterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    targetId,
                    Vector3.zero,
                    stamina: 199);
                Assert.That(grip.TryApplySnapshot(staleGrip), Is.False);

                gripTargetObject = new GameObject("NetworkGripTarget");
                gripTargetObject.SetActive(false);
                gripTargetObject.transform.SetParent(root.transform);
                var targetBody = gripTargetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = gripTargetObject.AddComponent<BoxCollider>();
                var grippable = gripTargetObject.AddComponent<GrippableBody>();
                grippable.Configure(
                    targetId.Value,
                    targetBody,
                    new Collider[] { targetCollider },
                    GripPolicy.Default);
                gripTargetObject.SetActive(true);
                Assert.That(grip.RegisterTarget(targetId, grippable), Is.True);
                Assert.That(grip.PendingStateCount, Is.Zero);
                Assert.That(grip.TryGetAppliedState(HandSide.Left, out var appliedGrip), Is.True);
                Assert.That(appliedGrip.TargetId, Is.EqualTo(targetId));
                Assert.That(gripEventCount, Is.EqualTo(1));

                Object.DestroyImmediate(gripTargetObject);
                gripTargetObject = null;
                grip.TickPendingStates(FixedStep);
                Assert.That(grip.TargetDespawnCleanupCount, Is.EqualTo(1));
                Assert.That(gripEventCount, Is.EqualTo(2));
                Assert.That(lastGripEvent.Role, Is.EqualTo(GripNetworkRole.None));
                Assert.That(lastGripEvent.State, Is.EqualTo(GripState.Idle));

                var hoseSnapshot = new HoseSnapshot(
                    Header(20U, 20U),
                    hoseId,
                    nozzleId,
                    pressure: 220,
                    nozzleState: (byte)HoseConnectionState.Connected,
                    wobbleSeed: 13879,
                    wobbleTick: 20U);
                Assert.That(hose.TryApplySnapshot(hoseSnapshot), Is.True);
                Assert.That(hose.HasPendingState, Is.True);
                var staleHose = new HoseSnapshot(
                    Header(19U, 19U),
                    hoseId,
                    nozzleId,
                    pressure: 1,
                    nozzleState: (byte)HoseConnectionState.Disconnected,
                    wobbleSeed: 1,
                    wobbleTick: 19U);
                Assert.That(hose.TryApplySnapshot(staleHose), Is.False);

                nozzleObject = new GameObject("NetworkNozzle");
                nozzleObject.SetActive(false);
                nozzleObject.transform.SetParent(root.transform);
                var nozzleBody = nozzleObject.AddComponent<Rigidbody>();
                nozzleBody.useGravity = false;
                var outlet = new GameObject("Outlet").transform;
                outlet.SetParent(nozzleObject.transform, false);
                var nozzle = nozzleObject.AddComponent<HoseNozzle>();
                nozzle.Configure(
                    nozzleId.Value,
                    nozzleBody,
                    outlet,
                    null,
                    null,
                    null,
                    null,
                    null,
                    stablePhysicsBodyId: 9301,
                    stableRecoilSourceId: 9302,
                    registrationId: 9303);
                Assert.That(hose.RegisterNozzle(nozzleId, nozzle), Is.True);
                Assert.That(hose.HasPendingState, Is.False);
                Assert.That(hose.ReplicatedPressure, Is.EqualTo(220));
                Assert.That(hoseEventCount, Is.EqualTo(1));

                Object.DestroyImmediate(nozzleObject);
                nozzleObject = null;
                hose.TickPendingState(FixedStep);
                Assert.That(hose.TargetDespawnCleanupCount, Is.EqualTo(1));
                Assert.That(hoseEventCount, Is.EqualTo(2));
                Assert.That(lastHoseEvent.Pressure, Is.Zero);
                Assert.That(
                    lastHoseEvent.NozzleState,
                    Is.EqualTo((byte)HoseConnectionState.Disconnected));
                Assert.That(grip.DroppedSnapshotCount, Is.EqualTo(1));
                Assert.That(hose.DroppedSnapshotCount, Is.EqualTo(1));
                Debug.Log(
                    $"[HARNESS_STEP5_REPLICATION] seed={TestSeed} " +
                    "gripPendingResolved=true hosePendingResolved=true staleSeqTickDrops=2 " +
                    "targetDespawnCleanupEvents=2");
            }
            finally
            {
                if (gripTargetObject != null)
                {
                    Object.DestroyImmediate(gripTargetObject);
                }

                if (nozzleObject != null)
                {
                    Object.DestroyImmediate(nozzleObject);
                }

                Object.DestroyImmediate(root);
                Object.DestroyImmediate(profile);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator LoopbackProductionPath_RttLossJitterMatrix_EventuallyConverges()
        {
            var rttValues = new[] { 0, 50, 100, 150 };
            var lossValues = new[] { 0, 2, 5 };
            var jitterValues = new[] { 0, 20, 50 };
            var profile = CreateNetworkProfile();
            var caseCount = 0;
            var maximumConvergenceTicks = 0;
            try
            {
                for (var rttIndex = 0; rttIndex < rttValues.Length; rttIndex++)
                {
                    for (var lossIndex = 0; lossIndex < lossValues.Length; lossIndex++)
                    {
                        for (var jitterIndex = 0; jitterIndex < jitterValues.Length; jitterIndex++)
                        {
                            var result = RunMatrixCase(
                                profile,
                                rttValues[rttIndex],
                                lossValues[lossIndex],
                                jitterValues[jitterIndex],
                                TestSeed + caseCount);
                            Assert.That(
                                result.Converged,
                                Is.True,
                                result.Description);
                            Assert.That(result.ServerPressure, Is.EqualTo(TerminalPressure), result.Description);
                            Assert.That(result.ClientPressure, Is.EqualTo(TerminalPressure), result.Description);
                            Assert.That(result.ClientGripHeld, Is.True, result.Description);
                            Assert.That(result.QueueOverflows, Is.Zero, result.Description);
                            Assert.That(result.PendingPackets, Is.Zero, result.Description);
                            maximumConvergenceTicks = Math.Max(
                                maximumConvergenceTicks,
                                result.ConvergenceTicks);
                            caseCount++;
                        }
                    }
                }

                Assert.That(caseCount, Is.EqualTo(36));
                Debug.Log(
                    $"[HARNESS_STEP5_MATRIX] seedBase={TestSeed} cases={caseCount} " +
                    "rttMs=0,50,100,150 lossPercent=0,2,5 jitterMs=0,20,50 " +
                    $"duplicationPermille=20 reorderPermille=50 maxConvergenceTicks={maximumConvergenceTicks} " +
                    "productionCommandSerializer=true productionSnapshotSerializer=true " +
                    "productionValidator=true productionGripPhysicsQuery=true " +
                    "untrustedCandidateHintNotPublished=true transport=loopback steamSdk=false");
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }

            yield return null;
        }

        [UnityTest]
        [Timeout(180000)]
        public IEnumerator ProductionSerializerValidatorSimulatorStateMachineSoak_ThirtyMinutesVirtualTicks_WritesMetrics()
        {
            var profile = CreateNetworkProfile();
            try
            {
                var runner = new PhysicsScenarioRunner();
                var settings = new NetworkSimulationSettings(
                    oneWayDelayTicks: 3,
                    jitterTicks: 2,
                    packetLossPermille: 20,
                    duplicationPermille: 10,
                    reorderPermille: 20);
                var sink = new ProductionStateMachineSoakSink(profile);

                var warmup = new PhysicsScenarioDefinition(
                    TestSeed,
                    SessionEpoch,
                    playerCount: 4,
                    totalTicks: 120,
                    physicsTickRate: 60,
                    networkSettings: settings,
                    hoseCount: 4,
                    propCount: 30,
                    wetTileCount: 200,
                    teardownReason: NetworkSessionEndReason.Requested);
                Assert.That(runner.Run(warmup, sink, out var warmupTelemetry), Is.True);
                Assert.That(warmupTelemetry.Passed, Is.True);

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var allocationBefore = GC.GetAllocatedBytesForCurrentThread();
                var ran = runner.RunThirtyMinuteSoak(
                    TestSeed,
                    SessionEpoch,
                    playerCount: 4,
                    networkSettings: settings,
                    sink,
                    out var telemetry);
                var allocationAfter = GC.GetAllocatedBytesForCurrentThread();
                var steadyManagedAllocationBytes = allocationAfter - allocationBefore;

                Assert.That(ran, Is.True);
                Assert.That(telemetry.Passed, Is.True);
                Assert.That(
                    telemetry.RequestedTicks,
                    Is.EqualTo(PhysicsScenarioDefinition.ThirtyMinuteTicksAt60Hz));
                Assert.That(telemetry.CompletedTicks, Is.EqualTo(108000));
                Assert.That(telemetry.FramesProcessed, Is.EqualTo(432000UL));
                Assert.That(telemetry.NonFiniteValues, Is.Zero);
                Assert.That(telemetry.AuthorityViolations, Is.Zero);
                Assert.That(telemetry.DanglingStableIds, Is.Zero);
                Assert.That(telemetry.QueueOverflows, Is.Zero);
                Assert.That(telemetry.ManagedAllocationBytes, Is.Zero);
                Assert.That(steadyManagedAllocationBytes, Is.Zero);
                Assert.That(sink.LeakCount, Is.Zero);
                Assert.That(sink.PendingPacketCount, Is.Zero);
                Assert.That(sink.PlayerCount, Is.EqualTo(4));
                Assert.That(sink.HoseCount, Is.EqualTo(4));
                Assert.That(sink.PropCount, Is.EqualTo(30));
                Assert.That(sink.WetTileCount, Is.EqualTo(200));
                Assert.That(sink.CommandSerializerPassCount, Is.GreaterThan(0UL));
                Assert.That(sink.CommandValidatorPassCount, Is.GreaterThan(0UL));
                Assert.That(sink.RagdollSerializerPassCount, Is.GreaterThan(0UL));
                Assert.That(sink.SurfaceDeltaPassCount, Is.GreaterThan(0UL));
                Assert.That(sink.RagdollDropTransitionCount, Is.GreaterThan(0UL));
                Assert.That(sink.LimpRagdollSnapshotPassCount, Is.GreaterThan(0UL));
                Assert.That(sink.LogicalCleanupCount, Is.EqualTo(238));

                var aggregate = sink.Diagnostics.GetAggregateMetrics();
                var virtualSeconds = telemetry.CompletedTicks / 60.0;
                var bandwidthPerPlayer =
                    (telemetry.BytesSent + telemetry.BytesReceived) /
                    virtualSeconds /
                    telemetry.PlayerCount;
                Assert.That(bandwidthPerPlayer, Is.LessThanOrEqualTo(80.0 * 1024.0));
                Assert.That(aggregate.PhysicsStepMedianMilliseconds, Is.LessThan(4f));
                Assert.That(aggregate.PhysicsStepP95Milliseconds, Is.LessThan(8f));

                var metricsPath = WriteMetrics(
                    telemetry,
                    aggregate,
                    sink,
                    steadyManagedAllocationBytes,
                    bandwidthPerPlayer);
                Assert.That(File.Exists(metricsPath), Is.True);
                Debug.Log(
                    $"[HARNESS_STEP5_SOAK] seed={TestSeed} " +
                    "scenario=production_serializer_validator_simulator_state_machine_soak " +
                    $"ticks={telemetry.CompletedTicks} virtualSeconds={virtualSeconds:F0} " +
                    "players=4 hoses=4 props=30 wetTiles=200 vfx=disabled headlessPath=true " +
                    $"nonFinite={telemetry.NonFiniteValues} authorityViolations={telemetry.AuthorityViolations} " +
                    $"danglingStableIds={telemetry.DanglingStableIds} queueOverflows={telemetry.QueueOverflows} " +
                    $"leaks={sink.LeakCount} steadyManagedAllocationBytes={steadyManagedAllocationBytes} " +
                    $"bandwidthPerPlayerBytesPerSecond={bandwidthPerPlayer:F2} " +
                    $"physicsMedianMs={aggregate.PhysicsStepMedianMilliseconds:F3} " +
                    $"physicsP95Ms={aggregate.PhysicsStepP95Milliseconds:F3}");
                Debug.Log($"[HARNESS_STEP5_METRICS] path={metricsPath}");
            }
            finally
            {
                Object.DestroyImmediate(profile);
            }

            yield return null;
        }

        private static NetworkPhysicsProfile CreateNetworkProfile()
        {
            var profile = ScriptableObject.CreateInstance<NetworkPhysicsProfile>();
            profile.ConfigureForTests(
                physicsRate: 60,
                commandRate: 60,
                snapshotRate: 20,
                surfaceRate: 10,
                interpolationDelay: 0.1f,
                commandAge: 0.3f,
                futureCommandTicks: 2,
                bufferCapacity: 32,
                teleportDistance: 100f,
                teleportAngle: 180f,
                pendingTimeout: 0.25f,
                ragdollBones: 64);
            Assert.That(profile.IsValid(out var diagnostic), Is.True, diagnostic);
            return profile;
        }

        private static SnapshotHeader Header(uint serverTick, uint sequence)
        {
            return new SnapshotHeader(
                NetworkProtocol.CurrentVersion,
                SessionEpoch,
                serverTick,
                sequence);
        }

        private static CharacterPhysicsCommand CreateCommand(
            in NetworkObjectId characterId,
            uint sequence,
            uint clientTick,
            byte pressure,
            CharacterInputFlags flags = CharacterInputFlags.None,
            uint leftEdgeSequence = 0U,
            uint rightEdgeSequence = 0U,
            NetworkObjectId candidateHint = default)
        {
            var header = new NetworkPacketHeader(
                NetworkProtocol.CurrentVersion,
                characterId.SessionEpoch,
                clientTick,
                sequence);
            return new CharacterPhysicsCommand(
                header,
                characterId,
                moveX: 64,
                moveY: -32,
                lookYaw: 1024,
                lookPitch: -512,
                flags,
                leftEdgeSequence,
                rightEdgeSequence,
                pressure,
                candidateHint);
        }

        private static void AssertStableCharacterOrder(
            ServerPhysicsAuthority authority,
            int expectedCount)
        {
            var slotsField = typeof(ServerPhysicsAuthority).GetField(
                "characterSlots",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(slotsField, Is.Not.Null);
            var slots = slotsField.GetValue(authority) as Array;
            Assert.That(slots, Is.Not.Null);
            Assert.That(authority.CharacterCount, Is.EqualTo(expectedCount));

            ulong previousValue = 0UL;
            for (var i = 0; i < expectedCount; i++)
            {
                var slot = slots.GetValue(i);
                Assert.That(slot, Is.Not.Null);
                var facadeField = slot.GetType().GetField(
                    "Facade",
                    BindingFlags.Instance | BindingFlags.Public);
                Assert.That(facadeField, Is.Not.Null);
                var facade = facadeField.GetValue(slot) as CharacterPhysicsFacade;
                Assert.That(facade, Is.Not.Null);
                Assert.That(facade.CharacterId.Value, Is.GreaterThan(previousValue));
                previousValue = facade.CharacterId.Value;
            }
        }

        private static void AssertLostPressRecoveredByHeldCommand()
        {
            using var fixture = GripCommandRecoveryFixture.Create();
            var firstPress = CreateCommand(
                fixture.Facade.CharacterId,
                sequence: 1U,
                clientTick: fixture.Coordinator.SimulationTick,
                pressure: 0,
                flags: CharacterInputFlags.LeftGripHeld |
                       CharacterInputFlags.LeftGripPressed,
                leftEdgeSequence: 1U,
                candidateHint: fixture.TargetId);
            Assert.That(
                fixture.Authority.TryEnqueueCommand(
                    fixture.Facade.OwnerPeerId,
                    firstPress,
                    out var firstFailure),
                Is.True,
                firstFailure.ToString());
            fixture.Coordinator.RunSingleTick(FixedStep);
            Assert.That(fixture.LeftGrip.IsLatched, Is.True);

            var firstRelease = CreateCommand(
                fixture.Facade.CharacterId,
                sequence: 2U,
                clientTick: fixture.Coordinator.SimulationTick,
                pressure: 0,
                flags: CharacterInputFlags.LeftGripReleased,
                leftEdgeSequence: 2U,
                candidateHint: default);
            Assert.That(
                fixture.Authority.TryEnqueueCommand(
                    fixture.Facade.OwnerPeerId,
                    firstRelease,
                    out var releaseFailure),
                Is.True,
                releaseFailure.ToString());
            fixture.Coordinator.RunSingleTick(FixedStep);
            Assert.That(fixture.LeftGrip.IsLatched, Is.False);
            for (var i = 0; i < 20; i++)
            {
                fixture.Coordinator.RunSingleTick(FixedStep);
            }

            var droppedPress = CreateCommand(
                fixture.Facade.CharacterId,
                sequence: 3U,
                clientTick: fixture.Coordinator.SimulationTick,
                pressure: 0,
                flags: CharacterInputFlags.LeftGripHeld |
                       CharacterInputFlags.LeftGripPressed,
                leftEdgeSequence: 3U,
                candidateHint: fixture.TargetId);
            Assert.That(
                (droppedPress.InputFlags & CharacterInputFlags.LeftGripPressed) != 0,
                Is.True);

            // The edge-bearing packet is deliberately not submitted. A later held-state command
            // carries the same new edge sequence so CharacterPhysicsFacade can reconstruct Pressed.
            var heldRecovery = CreateCommand(
                fixture.Facade.CharacterId,
                sequence: 4U,
                clientTick: fixture.Coordinator.SimulationTick,
                pressure: 0,
                flags: CharacterInputFlags.LeftGripHeld,
                leftEdgeSequence: 3U,
                candidateHint: fixture.TargetId);
            Assert.That(
                fixture.Authority.TryEnqueueCommand(
                    fixture.Facade.OwnerPeerId,
                    heldRecovery,
                    out var failure),
                Is.True,
                failure.ToString());
            fixture.Coordinator.RunSingleTick(FixedStep);
            Assert.That(fixture.LeftGrip.IsLatched, Is.True);
            Assert.That(fixture.LeftGrip.ActiveTargetId, Is.EqualTo(fixture.TargetId.Value));
            Assert.That(fixture.LeftGrip.LatchCount, Is.EqualTo(2));
            Assert.That(fixture.Authority.DisconnectPeer(fixture.Facade.OwnerPeerId), Is.True);
            Assert.That(fixture.LeftGrip.IsAuthorityStateClean, Is.True);
        }

        private static MatrixCaseResult RunMatrixCase(
            NetworkPhysicsProfile profile,
            int rttMilliseconds,
            int lossPercent,
            int jitterMilliseconds,
            int seed)
        {
            const int terminalStartTick = 180;
            const int sendTicks = 420;
            const int drainTicks = 120;
            var oneWayDelayTicks = MillisecondsToTicksCeiling(rttMilliseconds * 0.5f);
            var jitterTicks = MillisecondsToTicksCeiling(jitterMilliseconds);
            var settings = new NetworkSimulationSettings(
                oneWayDelayTicks,
                jitterTicks,
                packetLossPermille: (ushort)(lossPercent * 10),
                duplicationPermille: 20,
                reorderPermille: 50);
            using var featureFixture = GripCommandRecoveryFixture.Create();
            var hub = new LoopbackTransportHub(3, 1024, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var characterId = featureFixture.Facade.CharacterId;
            var untrustedCandidateHint = new NetworkObjectId(SessionEpoch, 300UL, 1U);
            var validation = new MatrixValidationContextProvider(characterId, ownerPeerId: 2UL);
            var clientSimulator = new DeterministicNetworkSimulator(seed, settings, 256, 2048);
            var hostSimulator = new DeterministicNetworkSimulator(seed ^ 0x5A5A5A5A, settings, 256, 2048);
            LoopbackNetworkPhysicsBridge hostBridge = null;
            LoopbackNetworkPhysicsBridge clientBridge = null;
            var serverPressure = (byte)0;
            var clientPressure = (byte)0;
            var clientGripHeld = false;
            var convergenceTick = -1;
            var snapshotSequence = 0U;
            var commandSequence = 0U;
            var sourceRotations = new[] { Quaternion.identity };
            var sourceSleeping = new byte[] { 0 };
            var decodeRotations = new Quaternion[profile.MaximumRagdollBones];
            var decodeSleeping = new byte[profile.MaximumRagdollBones];
            try
            {
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 3), Is.True);
                Assert.That(clientTransport.TryStartClient(SessionEpoch, 2UL), Is.True);
                hostBridge = new LoopbackNetworkPhysicsBridge(
                    hostTransport,
                    profile,
                    hasSimulationAuthority: true,
                    serverPeerId: ServerPeerId,
                    commandValidator: new ServerCommandValidator(profile),
                    validationContextProvider: validation,
                    simulator: hostSimulator);
                clientBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    profile,
                    hasSimulationAuthority: false,
                    serverPeerId: ServerPeerId,
                    simulator: clientSimulator);

                var totalTicks = sendTicks + drainTicks;
                for (var tick = 0; tick < totalTicks; tick++)
                {
                    var networkTick = unchecked((uint)tick);
                    hostBridge.SetManualTick(networkTick);
                    clientBridge.SetManualTick(networkTick);
                    if (tick < sendTicks)
                    {
                        commandSequence++;
                        var terminal = tick >= terminalStartTick;
                        var pressure = terminal
                            ? TerminalPressure
                            : (byte)((tick * 13) & 0xFF);
                        var flags = terminal
                            ? CharacterInputFlags.LeftGripHeld
                            : CharacterInputFlags.None;
                        if (tick == terminalStartTick)
                        {
                            flags |= CharacterInputFlags.LeftGripPressed;
                        }

                        var edgeSequence = terminal ? 9U : 0U;
                        var target = terminal ? untrustedCandidateHint : default;
                        var command = CreateCommand(
                            characterId,
                            commandSequence,
                            networkTick,
                            pressure,
                            flags,
                            edgeSequence,
                            candidateHint: target);
                        Assert.That(clientBridge.TrySubmitCommand(command), Is.True);
                    }

                    Assert.That(clientBridge.Pump(), Is.True);
                    var hasAcceptedCommand = false;
                    var latestAcceptedCommand = default(CharacterPhysicsCommand);
                    while (hostBridge.TryConsumeCommand(
                               out var sourcePeerId,
                               out var accepted))
                    {
                        Assert.That(
                            featureFixture.Authority.TryEnqueueCommand(
                                sourcePeerId,
                                accepted,
                                out var featureFailure),
                            Is.True,
                            $"featureFailure={featureFailure} tick={tick}");
                        serverPressure = accepted.PressureTarget;
                        latestAcceptedCommand = accepted;
                        hasAcceptedCommand = true;
                    }

                    featureFixture.Coordinator.RunSingleTick(FixedStep);
                    if (hasAcceptedCommand)
                    {
                        snapshotSequence++;
                        var authoritativeGripHeld = featureFixture.LeftGrip.IsLatched;
                        var authoritativeGripTarget = authoritativeGripHeld
                            ? featureFixture.TargetId
                            : default;
                        var snapshot = CreateWireSnapshot(
                            characterId,
                            latestAcceptedCommand,
                            networkTick,
                            snapshotSequence,
                            sourceRotations,
                            sourceSleeping,
                            authoritativeGripHeld,
                            authoritativeGripTarget);
                        Assert.That(
                            hostBridge.TryPublishSnapshotToPeer(snapshot, 2UL),
                            Is.True);
                    }

                    Assert.That(hostBridge.Pump(), Is.True);
                    while (clientBridge.TryConsumeSnapshot(
                               decodeRotations,
                               decodeSleeping,
                               out var received))
                    {
                        clientPressure = received.Hose.Pressure;
                        clientGripHeld = received.LeftGrip.Role != GripNetworkRole.None;
                        if (clientGripHeld)
                        {
                            Assert.That(
                                received.LeftGrip.TargetId,
                                Is.EqualTo(featureFixture.TargetId),
                                "The server must publish its physics-resolved target, not the client hint.");
                            Assert.That(
                                received.LeftGrip.TargetId,
                                Is.Not.EqualTo(untrustedCandidateHint));
                        }
                        if (tick >= terminalStartTick &&
                            clientPressure == TerminalPressure &&
                            clientGripHeld &&
                            convergenceTick < 0)
                        {
                            convergenceTick = tick;
                        }
                    }
                }

                var clientCounters = clientSimulator.Counters;
                var hostCounters = hostSimulator.Counters;
                return new MatrixCaseResult(
                    convergenceTick >= 0,
                    serverPressure,
                    clientPressure,
                    clientGripHeld,
                    convergenceTick < 0 ? int.MaxValue : convergenceTick - terminalStartTick,
                    clientCounters.QueueOverflows + hostCounters.QueueOverflows,
                    clientSimulator.PendingCount + hostSimulator.PendingCount,
                    $"rtt={rttMilliseconds} loss={lossPercent} jitter={jitterMilliseconds} " +
                    $"accepted={validation.AcceptedCount} convergenceTick={convergenceTick}");
            }
            finally
            {
                if (hostBridge != null)
                {
                    hostBridge.Disconnect(NetworkSessionEndReason.Requested);
                }
                else if (hostTransport.IsRunning)
                {
                    hostTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }

                if (clientTransport.IsRunning)
                {
                    clientTransport.Shutdown(NetworkSessionEndReason.ApplicationShutdown);
                }
            }
        }

        private static int MillisecondsToTicksCeiling(float milliseconds)
        {
            return Math.Max(0, Mathf.CeilToInt(milliseconds * 60f / 1000f));
        }

        private static RagdollSnapshot CreateWireSnapshot(
            in NetworkObjectId characterId,
            in CharacterPhysicsCommand command,
            uint serverTick,
            uint snapshotSequence,
            Quaternion[] rotations,
            byte[] sleeping,
            bool authoritativeLeftGripHeld,
            in NetworkObjectId authoritativeLeftGripTarget)
        {
            var header = new SnapshotHeader(
                NetworkProtocol.CurrentVersion,
                characterId.SessionEpoch,
                serverTick,
                snapshotSequence);
            var leftHeld = authoritativeLeftGripHeld;
            var rightHeld = false;
            var leftTarget = leftHeld ? authoritativeLeftGripTarget : default;
            var rightTarget = default(NetworkObjectId);
            var left = new GripSnapshot(
                header,
                characterId,
                HandSide.Left,
                leftHeld ? GripNetworkRole.Primary : GripNetworkRole.None,
                leftHeld ? GripState.LatchedPrimary : GripState.Idle,
                leftTarget,
                Vector3.zero,
                stamina: 255);
            var right = new GripSnapshot(
                header,
                characterId,
                HandSide.Right,
                rightHeld ? GripNetworkRole.Secondary : GripNetworkRole.None,
                rightHeld ? GripState.LatchedSecondary : GripState.Idle,
                rightTarget,
                Vector3.zero,
                stamina: 255);
            var hoseId = new NetworkObjectId(characterId.SessionEpoch, 400UL, 1U);
            var nozzleId = new NetworkObjectId(characterId.SessionEpoch, 401UL, 1U);
            var hose = new HoseSnapshot(
                header,
                hoseId,
                nozzleId,
                command.PressureTarget,
                (byte)HoseConnectionState.Connected,
                wobbleSeed: 13879,
                wobbleTick: serverTick);
            return new RagdollSnapshot(
                header,
                characterId,
                RagdollMode.Active,
                rigMappingHash: 0xC0FFEEU,
                rigMappingVersion: 1,
                rootPosition: Vector3.zero,
                rootRotation: Quaternion.identity,
                rootLinearVelocity: Vector3.zero,
                rootAngularVelocity: Vector3.zero,
                rotations,
                sleeping,
                boneCount: 1,
                left,
                right,
                stamina: 255,
                hose,
                RagdollCorrectionFlags.None);
        }

        private static string WriteMetrics(
            in PhysicsScenarioTelemetry telemetry,
            in NetworkAggregateMetrics aggregate,
            ProductionStateMachineSoakSink sink,
            long steadyManagedAllocationBytes,
            double bandwidthPerPlayer)
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var resultDirectory = Path.Combine(projectRoot, "TestResults");
            Directory.CreateDirectory(resultDirectory);
            var path = Path.Combine(resultDirectory, "network-step5-metrics.json");
            var builder = new StringBuilder(1024);
            builder.AppendLine("{");
            builder.AppendLine("  \"schemaVersion\": 1,");
            builder.AppendLine("  \"scenario\": \"production_serializer_validator_simulator_state_machine_soak\",");
            builder.AppendLine("  \"actualPhysXSoak\": false,");
            builder.AppendLine("  \"vfxDisabled\": true,");
            builder.AppendLine("  \"headlessPath\": true,");
            builder.AppendLine($"  \"seed\": {TestSeed},");
            builder.AppendLine($"  \"ticks\": {telemetry.CompletedTicks},");
            builder.AppendLine("  \"virtualDurationSeconds\": 1800,");
            builder.AppendLine("  \"players\": 4,");
            builder.AppendLine("  \"hoses\": 4,");
            builder.AppendLine("  \"props\": 30,");
            builder.AppendLine("  \"wetTiles\": 200,");
            builder.AppendLine("  \"network\": { \"rttMs\": 100, \"lossPercent\": 2, \"jitterMs\": 20 },");
            builder.AppendLine($"  \"commandSerializerPasses\": {sink.CommandSerializerPassCount},");
            builder.AppendLine($"  \"commandValidatorPasses\": {sink.CommandValidatorPassCount},");
            builder.AppendLine($"  \"ragdollSerializerPasses\": {sink.RagdollSerializerPassCount},");
            builder.AppendLine($"  \"surfaceDeltaSerializerPasses\": {sink.SurfaceDeltaPassCount},");
            builder.AppendLine($"  \"ragdollDropTransitions\": {sink.RagdollDropTransitionCount},");
            builder.AppendLine($"  \"limpRagdollSnapshotPasses\": {sink.LimpRagdollSnapshotPassCount},");
            builder.AppendLine($"  \"logicalCleanupCount\": {sink.LogicalCleanupCount},");
            builder.AppendLine($"  \"nonFiniteValues\": {telemetry.NonFiniteValues},");
            builder.AppendLine($"  \"authorityViolations\": {telemetry.AuthorityViolations},");
            builder.AppendLine($"  \"danglingStableIds\": {telemetry.DanglingStableIds},");
            builder.AppendLine($"  \"queueOverflows\": {telemetry.QueueOverflows},");
            builder.AppendLine($"  \"leaks\": {sink.LeakCount},");
            builder.AppendLine($"  \"steadyManagedAllocationBytes\": {steadyManagedAllocationBytes},");
            builder.AppendLine(
                $"  \"bandwidthPerPlayerBytesPerSecond\": {bandwidthPerPlayer.ToString("0.00", CultureInfo.InvariantCulture)},");
            builder.AppendLine(
                $"  \"physicsStepMedianMilliseconds\": {aggregate.PhysicsStepMedianMilliseconds.ToString("0.000", CultureInfo.InvariantCulture)},");
            builder.AppendLine(
                $"  \"physicsStepP95Milliseconds\": {aggregate.PhysicsStepP95Milliseconds.ToString("0.000", CultureInfo.InvariantCulture)}");
            builder.AppendLine("}");
            File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
            return path;
        }

        private readonly struct MatrixCaseResult
        {
            public bool Converged { get; }
            public byte ServerPressure { get; }
            public byte ClientPressure { get; }
            public bool ClientGripHeld { get; }
            public int ConvergenceTicks { get; }
            public ulong QueueOverflows { get; }
            public int PendingPackets { get; }
            public string Description { get; }

            public MatrixCaseResult(
                bool converged,
                byte serverPressure,
                byte clientPressure,
                bool clientGripHeld,
                int convergenceTicks,
                ulong queueOverflows,
                int pendingPackets,
                string description)
            {
                Converged = converged;
                ServerPressure = serverPressure;
                ClientPressure = clientPressure;
                ClientGripHeld = clientGripHeld;
                ConvergenceTicks = convergenceTicks;
                QueueOverflows = queueOverflows;
                PendingPackets = pendingPackets;
                Description = description;
            }
        }

        private sealed class MatrixValidationContextProvider : ICommandValidationContextProvider
        {
            private readonly NetworkObjectId characterId;
            private readonly ulong ownerPeerId;
            private bool hasAccepted;
            private uint lastAcceptedSequence;
            private uint lastAcceptedClientTick;

            public int AcceptedCount { get; private set; }

            public MatrixValidationContextProvider(
                in NetworkObjectId expectedCharacterId,
                ulong ownerPeerId)
            {
                characterId = expectedCharacterId;
                this.ownerPeerId = ownerPeerId;
            }

            public bool TryCreateContext(
                in CharacterPhysicsCommand command,
                ulong sourcePeerId,
                uint serverTick,
                out CommandValidationContext context)
            {
                context = new CommandValidationContext(
                    characterId.SessionEpoch,
                    sourcePeerId,
                    ownerPeerId,
                    characterId,
                    serverTick,
                    lastAcceptedSequence,
                    hasAccepted,
                    maximumCommandAgeTicks: 18U,
                    maximumFutureTicks: 2U,
                    minimumTicksBetweenCommands: 0U,
                    lastAcceptedClientTick);
                return command.CharacterId == characterId;
            }

            public void NotifyCommandAccepted(
                in CharacterPhysicsCommand command,
                ulong sourcePeerId)
            {
                if (sourcePeerId != ownerPeerId)
                {
                    return;
                }

                hasAccepted = true;
                lastAcceptedSequence = command.Sequence;
                lastAcceptedClientTick = command.ClientTick;
                AcceptedCount++;
            }
        }

        private sealed class HostAuthorityFixture : IDisposable
        {
            private HostAuthorityFixture()
            {
            }

            public GameObject Root { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public ServerPhysicsAuthority Authority { get; private set; }
            public CharacterPhysicsFacade[] Facades { get; private set; }
            public int[] CleanupEventCounts { get; private set; }

            public static HostAuthorityFixture Create(int clientCount)
            {
                var fixture = new HostAuthorityFixture
                {
                    Root = new GameObject($"Step5HostWith{clientCount}Clients"),
                    Facades = new CharacterPhysicsFacade[clientCount],
                    CleanupEventCounts = new int[clientCount],
                };
                try
                {
                    fixture.Coordinator = fixture.Root.AddComponent<PhysicsTickCoordinator>();
                    fixture.Coordinator.SetSimulationAuthority(true);
                    fixture.Authority = fixture.Root.AddComponent<ServerPhysicsAuthority>();
                    fixture.Authority.Configure(
                        fixture.Coordinator,
                        new ServerCommandValidator(),
                        null,
                        SessionEpoch,
                        serverRole: true,
                        characterCapacity: 4,
                        commandAgeTicks: 18U,
                        futureTicks: 2U,
                        commandSpacingTicks: 0U,
                        registrationId: 9200 + clientCount);

                    // Register in descending ID order; ServerPhysicsAuthority must store ascending.
                    for (var index = clientCount - 1; index >= 0; index--)
                    {
                        var character = new GameObject($"LogicalClient{index + 1}");
                        character.transform.SetParent(fixture.Root.transform);
                        var facade = character.AddComponent<CharacterPhysicsFacade>();
                        var characterId = new NetworkObjectId(
                            SessionEpoch,
                            unchecked((ulong)(100 + index)),
                            1U);
                        facade.Configure(
                            characterId,
                            ownerPeerId: unchecked((ulong)(index + 2)),
                            fixture.Authority,
                            null,
                            null,
                            null,
                            null,
                            null);
                        var capturedIndex = index;
                        facade.OwnedTransientCleanupRequested += _ =>
                            fixture.CleanupEventCounts[capturedIndex]++;
                        fixture.Facades[index] = facade;
                        Assert.That(fixture.Authority.TryRegisterCharacter(facade), Is.True);
                    }

                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                if (Root == null)
                {
                    return;
                }

                Object.DestroyImmediate(Root);
                Root = null;
            }
        }

        private sealed class ProxyRigFixture : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;
            private GameObject character;
            private BoneDriveProfile driveProfile;
            private RagdollTuningProfile tuningProfile;

            private ProxyRigFixture(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
            }

            public NetworkPhysicsProfile Profile { get; private set; }
            public RagdollRigRuntime Runtime { get; private set; }
            public NetworkRagdollProxy Proxy { get; private set; }
            public Rigidbody RootBody { get; private set; }
            public Rigidbody ChildBody { get; private set; }
            public NetworkObjectId CharacterId { get; private set; }

            public static ProxyRigFixture Create()
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var fixture = new ProxyRigFixture(previousMode);
                try
                {
                    fixture.Profile = CreateNetworkProfile();
                    fixture.driveProfile = ScriptableObject.CreateInstance<BoneDriveProfile>();
                    fixture.driveProfile.Configure(5f, 1f, 1500f);
                    fixture.tuningProfile = ScriptableObject.CreateInstance<RagdollTuningProfile>();
                    fixture.character = new GameObject("Step5RemoteProxyRig");
                    fixture.character.SetActive(false);

                    var targetRoot = new GameObject("TargetRig").transform;
                    targetRoot.SetParent(fixture.character.transform, false);
                    var targetPelvis = new GameObject("TargetPelvis").transform;
                    targetPelvis.SetParent(targetRoot, false);
                    var targetChest = new GameObject("TargetChest").transform;
                    targetChest.SetParent(targetPelvis, false);
                    targetChest.localPosition = Vector3.up;

                    var physicsRoot = new GameObject("PhysicsRig").transform;
                    physicsRoot.SetParent(fixture.character.transform, false);
                    fixture.RootBody = CreateProxyBody("Pelvis", physicsRoot, Vector3.zero);
                    fixture.ChildBody = CreateProxyBody("Chest", physicsRoot, Vector3.up);
                    var joint = fixture.ChildBody.gameObject.AddComponent<ConfigurableJoint>();
                    joint.connectedBody = fixture.RootBody;
                    joint.autoConfigureConnectedAnchor = false;
                    joint.anchor = new Vector3(0f, -0.5f, 0f);
                    joint.connectedAnchor = new Vector3(0f, 0.5f, 0f);
                    joint.axis = Vector3.right;
                    joint.secondaryAxis = Vector3.up;

                    var rootEntry = new RagdollBoneAuthoring();
                    rootEntry.Configure(
                        1,
                        -1,
                        targetPelvis,
                        fixture.RootBody,
                        null,
                        fixture.driveProfile);
                    var childEntry = new RagdollBoneAuthoring();
                    childEntry.Configure(
                        2,
                        0,
                        targetChest,
                        fixture.ChildBody,
                        joint,
                        fixture.driveProfile);
                    var authoring = fixture.character.AddComponent<RagdollRigAuthoring>();
                    authoring.Configure(
                        targetRoot,
                        physicsRoot,
                        null,
                        fixture.tuningProfile,
                        new[] { rootEntry, childEntry });
                    fixture.Runtime = fixture.character.AddComponent<RagdollRigRuntime>();
                    fixture.Runtime.SetAuthoring(authoring);
                    fixture.character.SetActive(true);
                    Assert.That(
                        fixture.Runtime.IsInitialized,
                        Is.True,
                        fixture.Runtime.InitializationError);

                    fixture.CharacterId = new NetworkObjectId(SessionEpoch, 500UL, 1U);
                    fixture.Proxy = fixture.character.AddComponent<NetworkRagdollProxy>();
                    Assert.That(
                        fixture.Proxy.Configure(
                            fixture.CharacterId,
                            fixture.Runtime,
                            fixture.Profile,
                            clock: null,
                            mappingVersion: 1),
                        Is.True);
                    UnityEngine.Physics.SyncTransforms();
                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public RagdollSnapshot CreateSnapshot(
                uint serverTick,
                uint sequence,
                Vector3 rootPosition,
                uint? rigMappingHash = null,
                RagdollCorrectionFlags correctionFlags = RagdollCorrectionFlags.None)
            {
                var header = new SnapshotHeader(
                    NetworkProtocol.CurrentVersion,
                    CharacterId.SessionEpoch,
                    serverTick,
                    sequence);
                var rotations = new[]
                {
                    Quaternion.identity,
                    Quaternion.Euler(0f, serverTick, 0f),
                };
                var sleeping = new byte[] { 0, 0 };
                var left = new GripSnapshot(
                    header,
                    CharacterId,
                    HandSide.Left,
                    GripNetworkRole.None,
                    GripState.Idle,
                    default,
                    Vector3.zero,
                    255);
                var right = new GripSnapshot(
                    header,
                    CharacterId,
                    HandSide.Right,
                    GripNetworkRole.None,
                    GripState.Idle,
                    default,
                    Vector3.zero,
                    255);
                var hose = new HoseSnapshot(
                    header,
                    default,
                    default,
                    0,
                    (byte)HoseConnectionState.Disconnected,
                    0,
                    serverTick);
                return new RagdollSnapshot(
                    header,
                    CharacterId,
                    RagdollMode.Active,
                    rigMappingHash ?? Proxy.RigMappingHash,
                    Proxy.RigMappingVersion,
                    rootPosition,
                    Quaternion.identity,
                    Vector3.zero,
                    Vector3.zero,
                    rotations,
                    sleeping,
                    2,
                    left,
                    right,
                    255,
                    hose,
                    correctionFlags);
            }

            public void Dispose()
            {
                try
                {
                    if (character != null)
                    {
                        Object.DestroyImmediate(character);
                    }

                    if (Profile != null)
                    {
                        Object.DestroyImmediate(Profile);
                    }

                    if (driveProfile != null)
                    {
                        Object.DestroyImmediate(driveProfile);
                    }

                    if (tuningProfile != null)
                    {
                        Object.DestroyImmediate(tuningProfile);
                    }
                }
                finally
                {
                    UnityEngine.Physics.simulationMode = previousSimulationMode;
                    character = null;
                }
            }

            private static Rigidbody CreateProxyBody(
                string name,
                Transform parent,
                Vector3 position)
            {
                var bodyObject = new GameObject(name);
                bodyObject.transform.SetParent(parent, false);
                bodyObject.transform.localPosition = position;
                var body = bodyObject.AddComponent<Rigidbody>();
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                return body;
            }
        }

        private sealed class GripCommandRecoveryFixture : IDisposable
        {
            private readonly SimulationMode previousSimulationMode;
            private GameObject root;
            private GripProfile profile;

            private GripCommandRecoveryFixture(SimulationMode previousMode)
            {
                previousSimulationMode = previousMode;
            }

            public PhysicsTickCoordinator Coordinator { get; private set; }
            public ServerPhysicsAuthority Authority { get; private set; }
            public CharacterPhysicsFacade Facade { get; private set; }
            public HandGripController LeftGrip { get; private set; }
            public NetworkObjectId TargetId { get; private set; }

            public static GripCommandRecoveryFixture Create()
            {
                var previousMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                var fixture = new GripCommandRecoveryFixture(previousMode);
                try
                {
                    fixture.profile = ScriptableObject.CreateInstance<GripProfile>();
                    fixture.profile.ConfigureForTests(
                        scanRadius: 0.3f,
                        maximumGripDistance: 0.5f,
                        // This fixture advances the production grip state machine without
                        // stepping PhysX. Treat the unsolved 0.15 m joint offset as an allowed
                        // anchor error so the matrix measures network convergence, not synthetic
                        // stamina drain caused by an intentionally paused physics world.
                        allowedAnchorError: 0.5f,
                        cooldownSeconds: 0f,
                        severeAnchorError: 1f,
                        loadFilterFrequencyHz: 1000f,
                        ignoreTargetCollision: false);
                    fixture.root = new GameObject("Step5GripCommandRecovery");
                    fixture.root.SetActive(false);
                    fixture.Coordinator = fixture.root.AddComponent<PhysicsTickCoordinator>();
                    fixture.Coordinator.SetSimulationAuthority(true);
                    var registry = fixture.root.AddComponent<GripTargetRegistry>();
                    var ignoreRegistry = fixture.root.AddComponent<CollisionIgnoreRegistry>();
                    var dual = fixture.root.AddComponent<DualGripCoordinator>();
                    dual.Configure(fixture.Coordinator, null, registrationId: 9400);
                    fixture.Authority = fixture.root.AddComponent<ServerPhysicsAuthority>();
                    fixture.Authority.Configure(
                        fixture.Coordinator,
                        new ServerCommandValidator(),
                        null,
                        SessionEpoch,
                        serverRole: true,
                        characterCapacity: 1,
                        commandAgeTicks: 18U,
                        futureTicks: 2U,
                        commandSpacingTicks: 0U,
                        registrationId: 9401);

                    var handObject = new GameObject("LeftHand");
                    handObject.transform.SetParent(fixture.root.transform, false);
                    handObject.transform.position = Vector3.up;
                    var handBody = handObject.AddComponent<Rigidbody>();
                    handBody.useGravity = false;
                    var handCollider = handObject.AddComponent<SphereCollider>();
                    handCollider.radius = 0.04f;
                    var joint = handObject.AddComponent<ConfigurableJoint>();
                    var jointAuthoring = handObject.AddComponent<GripJointAuthoring>();
                    Assert.That(jointAuthoring.Configure(joint), Is.True);
                    var constraint = handObject.AddComponent<GripConstraintAdapter>();
                    constraint.Configure(handBody, joint, handObject.transform, fixture.Coordinator);
                    var scanner = handObject.AddComponent<GripTargetScanner>();
                    scanner.Configure(registry, fixture.profile);
                    var validator = handObject.AddComponent<GripAuthorityValidator>();
                    validator.Configure(
                        registry,
                        fixture.profile,
                        fixture.Coordinator,
                        new[] { handBody });
                    fixture.LeftGrip = handObject.AddComponent<HandGripController>();
                    fixture.LeftGrip.Configure(
                        HandSide.Left,
                        handBody,
                        handObject.transform,
                        new Collider[] { handCollider },
                        fixture.profile,
                        scanner,
                        validator,
                        constraint,
                        registry,
                        ignoreRegistry,
                        dual,
                        fixture.Coordinator,
                        null,
                        registrationId: 9402);

                    var targetObject = new GameObject("RecoveryTarget");
                    targetObject.transform.SetParent(fixture.root.transform, false);
                    targetObject.transform.position = new Vector3(0f, 1f, 0.15f);
                    var targetBody = targetObject.AddComponent<Rigidbody>();
                    targetBody.useGravity = false;
                    var targetCollider = targetObject.AddComponent<BoxCollider>();
                    targetCollider.size = Vector3.one * 0.1f;
                    var target = targetObject.AddComponent<GrippableBody>();
                    fixture.TargetId = new NetworkObjectId(SessionEpoch, 9500UL, 1U);
                    target.Configure(
                        fixture.TargetId.Value,
                        targetBody,
                        new Collider[] { targetCollider },
                        GripPolicy.Default,
                        targetRegistry: registry);

                    fixture.Facade = handObject.AddComponent<CharacterPhysicsFacade>();
                    var characterId = new NetworkObjectId(SessionEpoch, 9600UL, 1U);
                    fixture.Facade.Configure(
                        characterId,
                        ownerPeerId: 2UL,
                        fixture.Authority,
                        null,
                        null,
                        fixture.LeftGrip,
                        null,
                        null);
                    Assert.That(fixture.Authority.TryRegisterCharacter(fixture.Facade), Is.True);
                    fixture.root.SetActive(true);
                    UnityEngine.Physics.SyncTransforms();
                    return fixture;
                }
                catch
                {
                    fixture.Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                try
                {
                    if (Authority != null &&
                        Facade != null &&
                        Authority.CharacterCount > 0 &&
                        Authority.HasSimulationAuthority)
                    {
                        Authority.DisconnectPeer(Facade.OwnerPeerId);
                    }

                    if (root != null)
                    {
                        Object.DestroyImmediate(root);
                    }

                    if (profile != null)
                    {
                        Object.DestroyImmediate(profile);
                    }
                }
                finally
                {
                    UnityEngine.Physics.simulationMode = previousSimulationMode;
                    root = null;
                }
            }
        }

        /// <summary>
        /// This is intentionally a production serializer/validator/simulator state-machine soak,
        /// not a claim that 108000 expensive PhysX steps were executed. Steps 1-4 own PhysX
        /// regressions; Step 5 exercises the network hot path at the exact 30-minute tick count.
        /// </summary>
        private sealed class ProductionStateMachineSoakSink : IPhysicsScenarioSink
        {
            private const int MaximumPlayers = 4;
            private const int MaximumHoses = 4;
            private const int MaximumProps = 30;
            private const int MaximumWetTiles = 200;

            private readonly NetworkPhysicsProfile profile;
            private readonly ServerCommandValidator validator;
            private readonly DeterministicNetworkSimulator simulator;
            private readonly byte[] commandBuffer;
            private readonly byte[] snapshotBuffer;
            private readonly byte[] surfaceDeltaBuffer;
            private readonly Quaternion[] sourceRotations = new Quaternion[1];
            private readonly byte[] sourceSleeping = new byte[1];
            private readonly Quaternion[] decodedRotations;
            private readonly byte[] decodedSleeping;
            private readonly uint[] nextCommandSequences = new uint[MaximumPlayers];
            private readonly uint[] lastAcceptedSequences = new uint[MaximumPlayers];
            private readonly uint[] lastAcceptedClientTicks = new uint[MaximumPlayers];
            private readonly uint[] leftEdgeSequences = new uint[MaximumPlayers];
            private readonly uint[] rightEdgeSequences = new uint[MaximumPlayers];
            private readonly bool[] hasAcceptedSequence = new bool[MaximumPlayers];
            private readonly bool[] previousLeftHeld = new bool[MaximumPlayers];
            private readonly bool[] previousRightHeld = new bool[MaximumPlayers];
            private readonly byte[] playerPressures = new byte[MaximumPlayers];
            private readonly int[] playerGripTargets = new int[MaximumPlayers];
            private readonly byte[] hosePressures = new byte[MaximumHoses];
            private readonly uint[] propGenerations = new uint[MaximumProps];
            private readonly ushort[] wetTileStates = new ushort[MaximumWetTiles];
            private readonly bool[] activePlayers = new bool[MaximumPlayers];
            private readonly bool[] activeHoses = new bool[MaximumHoses];
            private readonly bool[] activeProps = new bool[MaximumProps];
            private readonly bool[] activeWetTiles = new bool[MaximumWetTiles];
            private readonly RagdollMode[] playerRagdollModes = new RagdollMode[MaximumPlayers];
            private readonly uint[] ragdollRecoveryTicks = new uint[MaximumPlayers];
            private uint nextSnapshotSequence;
            private uint lastTick;
            private ulong sessionEpoch;
            private int activeLogicalObjects;
            private bool executionFailed;

            public NetworkPhysicsDiagnostics Diagnostics { get; }
            public int PlayerCount { get; private set; }
            public int HoseCount { get; private set; }
            public int PropCount { get; private set; }
            public int WetTileCount { get; private set; }
            public int LeakCount { get; private set; }
            public int PendingPacketCount => simulator.PendingCount;
            public ulong CommandSerializerPassCount { get; private set; }
            public ulong CommandValidatorPassCount { get; private set; }
            public ulong RagdollSerializerPassCount { get; private set; }
            public ulong SurfaceDeltaPassCount { get; private set; }
            public ulong RagdollDropTransitionCount { get; private set; }
            public ulong LimpRagdollSnapshotPassCount { get; private set; }
            public int LogicalCleanupCount { get; private set; }

            public ProductionStateMachineSoakSink(NetworkPhysicsProfile networkProfile)
            {
                profile = networkProfile;
                validator = new ServerCommandValidator(networkProfile);
                var emptySettings = new NetworkSimulationSettings(0, 0, 0, 0, 0);
                simulator = new DeterministicNetworkSimulator(
                    TestSeed,
                    emptySettings,
                    capacity: 64,
                    maximumPacketBytes: CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate);
                Diagnostics = new NetworkPhysicsDiagnostics(8, 64);
                commandBuffer = new byte[CharacterPhysicsCommandSerializer.SerializedSizeWithCandidate];
                snapshotBuffer = new byte[
                    RagdollSnapshotSerializer.GetMaximumSerializedSize(
                        networkProfile.MaximumRagdollBones)];
                surfaceDeltaBuffer = new byte[SurfaceDeltaSnapshotSerializer.SerializedSize];
                decodedRotations = new Quaternion[networkProfile.MaximumRagdollBones];
                decodedSleeping = new byte[networkProfile.MaximumRagdollBones];
                sourceRotations[0] = Quaternion.identity;
            }

            public bool TryBegin(in PhysicsScenarioDefinition definition)
            {
                if (definition.SessionEpoch == 0UL ||
                    definition.PlayerCount != MaximumPlayers ||
                    definition.HoseCount != MaximumHoses ||
                    definition.PropCount != MaximumProps ||
                    definition.WetTileCount != MaximumWetTiles ||
                    definition.PhysicsTickRate != 60)
                {
                    return false;
                }

                sessionEpoch = definition.SessionEpoch;
                PlayerCount = definition.PlayerCount;
                HoseCount = definition.HoseCount;
                PropCount = definition.PropCount;
                WetTileCount = definition.WetTileCount;
                Array.Clear(nextCommandSequences, 0, nextCommandSequences.Length);
                Array.Clear(lastAcceptedSequences, 0, lastAcceptedSequences.Length);
                Array.Clear(lastAcceptedClientTicks, 0, lastAcceptedClientTicks.Length);
                Array.Clear(leftEdgeSequences, 0, leftEdgeSequences.Length);
                Array.Clear(rightEdgeSequences, 0, rightEdgeSequences.Length);
                Array.Clear(hasAcceptedSequence, 0, hasAcceptedSequence.Length);
                Array.Clear(previousLeftHeld, 0, previousLeftHeld.Length);
                Array.Clear(previousRightHeld, 0, previousRightHeld.Length);
                Array.Clear(playerPressures, 0, playerPressures.Length);
                Array.Clear(hosePressures, 0, hosePressures.Length);
                Array.Clear(wetTileStates, 0, wetTileStates.Length);
                Array.Clear(activePlayers, 0, activePlayers.Length);
                Array.Clear(activeHoses, 0, activeHoses.Length);
                Array.Clear(activeProps, 0, activeProps.Length);
                Array.Clear(activeWetTiles, 0, activeWetTiles.Length);
                Array.Clear(ragdollRecoveryTicks, 0, ragdollRecoveryTicks.Length);
                for (var i = 0; i < playerGripTargets.Length; i++)
                {
                    playerGripTargets[i] = -1;
                }

                for (var i = 0; i < propGenerations.Length; i++)
                {
                    propGenerations[i] = 1U;
                }

                simulator.Configure(definition.NetworkSettings);
                simulator.Reset(definition.Seed);
                Diagnostics.Reset();
                Diagnostics.SetImpairmentSettings(
                    definition.NetworkSettings.OneWayDelayTicks * 2 * 1000 /
                    definition.PhysicsTickRate,
                    definition.NetworkSettings.JitterTicks * 1000 /
                    definition.PhysicsTickRate,
                    definition.NetworkSettings.PacketLossPermille / 10f);
                nextSnapshotSequence = 0U;
                lastTick = 0U;
                activeLogicalObjects = 0;
                ActivateLogicalObjects(activePlayers, definition.PlayerCount);
                ActivateLogicalObjects(activeHoses, definition.HoseCount);
                ActivateLogicalObjects(activeProps, definition.PropCount);
                ActivateLogicalObjects(activeWetTiles, definition.WetTileCount);
                for (var i = 0; i < playerRagdollModes.Length; i++)
                {
                    playerRagdollModes[i] = RagdollMode.Active;
                }

                executionFailed = false;
                LeakCount = 0;
                CommandSerializerPassCount = 0UL;
                CommandValidatorPassCount = 0UL;
                RagdollSerializerPassCount = 0UL;
                SurfaceDeltaPassCount = 0UL;
                RagdollDropTransitionCount = 0UL;
                LimpRagdollSnapshotPassCount = 0UL;
                LogicalCleanupCount = 0;
                return true;
            }

            public bool TryExecute(
                in PhysicsScenarioFrame frame,
                out PhysicsScenarioTickResult result)
            {
                var startTimestamp = Stopwatch.GetTimestamp();
                var bytesSent = 0;
                var bytesReceived = 0;
                var snapshotBytes = 0;
                var nonFiniteValues = 0;
                var danglingStableIds = 0;
                var queueOverflowsBefore = simulator.Counters.QueueOverflows;

                if (frame.PlayerIndex < 0 || frame.PlayerIndex >= PlayerCount ||
                    frame.HoseIndex < 0 || frame.HoseIndex >= HoseCount ||
                    frame.GripTargetIndex < 0 || frame.GripTargetIndex >= PropCount ||
                    frame.WetTileIndex < 0 || frame.WetTileIndex >= WetTileCount ||
                    frame.CharacterId.SessionEpoch != sessionEpoch ||
                    frame.PeerId != unchecked((ulong)(frame.PlayerIndex + 2)) ||
                    !activePlayers[frame.PlayerIndex] ||
                    !activeHoses[frame.HoseIndex] ||
                    !activeProps[frame.GripTargetIndex] ||
                    !activeWetTiles[frame.WetTileIndex])
                {
                    danglingStableIds = 1;
                    executionFailed = true;
                }
                else
                {
                    UpdateRagdollState(in frame);
                    var command = BuildCommand(in frame);
                    if (!CharacterPhysicsCommandSerializer.TryWrite(
                            command,
                            commandBuffer,
                            0,
                            out var commandBytes))
                    {
                        executionFailed = true;
                    }
                    else
                    {
                        bytesSent += commandBytes;
                        var packet = new NetworkPacket(
                            command.Header,
                            NetworkPacketKind.CharacterCommand,
                            NetworkDelivery.UnreliableSequenced,
                            frame.PeerId,
                            ServerPeerId,
                            commandBuffer,
                            0,
                            commandBytes);
                        if (!simulator.TrySchedule(packet, frame.Tick))
                        {
                            executionFailed = true;
                        }
                    }

                    if (!DrainDuePackets(
                            frame.Tick,
                            ref bytesReceived,
                            ref snapshotBytes))
                    {
                        executionFailed = true;
                    }

                    bytesSent += snapshotBytes;
                    if (frame.ApplyWetTileDelta &&
                        !ApplySurfaceDelta(in frame, ref bytesSent, ref bytesReceived))
                    {
                        executionFailed = true;
                    }
                }

                lastTick = frame.Tick;
                var elapsedMilliseconds = (float)(
                    (Stopwatch.GetTimestamp() - startTimestamp) *
                    1000.0 /
                    Stopwatch.Frequency);
                if (float.IsNaN(elapsedMilliseconds) || float.IsInfinity(elapsedMilliseconds))
                {
                    nonFiniteValues++;
                    elapsedMilliseconds = 0f;
                }

                Diagnostics.RecordServerPhysicsStep(elapsedMilliseconds);
                var queueOverflowsAfter = simulator.Counters.QueueOverflows;
                var overflowDelta = unchecked((int)(queueOverflowsAfter - queueOverflowsBefore));
                result = new PhysicsScenarioTickResult(
                    bytesSent,
                    bytesReceived,
                    corrections: frame.TriggerRagdollDrop ? 1 : 0,
                    authorityViolations: 0,
                    danglingStableIds,
                    nonFiniteValues,
                    queueOverflows: overflowDelta,
                    managedAllocationBytes: 0L,
                    physicsStepMilliseconds: elapsedMilliseconds);
                return !executionFailed;
            }

            public bool TryEnd(NetworkSessionEndReason reason)
            {
                var bytesReceived = 0;
                var snapshotBytes = 0;
                var drainTick = lastTick;
                for (var i = 0; i < 256 && simulator.PendingCount > 0; i++)
                {
                    drainTick++;
                    if (!DrainDuePackets(drainTick, ref bytesReceived, ref snapshotBytes))
                    {
                        executionFailed = true;
                        break;
                    }
                }

                if (!ReleaseAllLogicalObjects())
                {
                    executionFailed = true;
                }

                LeakCount = CountActiveLogicalObjects();
                var counters = simulator.Counters;
                return !executionFailed &&
                       reason != NetworkSessionEndReason.None &&
                       simulator.PendingCount == 0 &&
                       counters.QueueOverflows == 0UL &&
                       LeakCount == 0;
            }

            private void ActivateLogicalObjects(bool[] slots, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    slots[i] = true;
                    activeLogicalObjects++;
                }
            }

            private bool ReleaseAllLogicalObjects()
            {
                var expected = PlayerCount + HoseCount + PropCount + WetTileCount;
                if (activeLogicalObjects != expected)
                {
                    return false;
                }

                ReleaseLogicalObjects(activePlayers, PlayerCount);
                ReleaseLogicalObjects(activeHoses, HoseCount);
                ReleaseLogicalObjects(activeProps, PropCount);
                ReleaseLogicalObjects(activeWetTiles, WetTileCount);
                return activeLogicalObjects == 0 && LogicalCleanupCount == expected;
            }

            private void ReleaseLogicalObjects(bool[] slots, int count)
            {
                for (var i = 0; i < count; i++)
                {
                    if (!slots[i])
                    {
                        executionFailed = true;
                        continue;
                    }

                    slots[i] = false;
                    activeLogicalObjects--;
                    LogicalCleanupCount++;
                }
            }

            private int CountActiveLogicalObjects()
            {
                var count = 0;
                count += CountActiveLogicalObjects(activePlayers, PlayerCount);
                count += CountActiveLogicalObjects(activeHoses, HoseCount);
                count += CountActiveLogicalObjects(activeProps, PropCount);
                count += CountActiveLogicalObjects(activeWetTiles, WetTileCount);
                return count;
            }

            private static int CountActiveLogicalObjects(bool[] slots, int count)
            {
                var activeCount = 0;
                for (var i = 0; i < count; i++)
                {
                    activeCount += slots[i] ? 1 : 0;
                }

                return activeCount;
            }

            private void UpdateRagdollState(in PhysicsScenarioFrame frame)
            {
                var playerIndex = frame.PlayerIndex;
                if (frame.TriggerRagdollDrop)
                {
                    playerRagdollModes[playerIndex] = RagdollMode.Limp;
                    ragdollRecoveryTicks[playerIndex] = unchecked(frame.Tick + 90U);
                    RagdollDropTransitionCount++;
                    return;
                }

                if (playerRagdollModes[playerIndex] == RagdollMode.Limp &&
                    HasReached(frame.Tick, ragdollRecoveryTicks[playerIndex]))
                {
                    playerRagdollModes[playerIndex] = RagdollMode.Active;
                }
            }

            private static bool HasReached(uint current, uint target)
            {
                return current == target || NetworkProtocol.IsNewerSequence(current, target);
            }

            private CharacterPhysicsCommand BuildCommand(in PhysicsScenarioFrame frame)
            {
                var playerIndex = frame.PlayerIndex;
                var flags = CharacterInputFlags.None;
                if (frame.LeftGripHeld)
                {
                    flags |= CharacterInputFlags.LeftGripHeld;
                }

                if (frame.RightGripHeld)
                {
                    flags |= CharacterInputFlags.RightGripHeld;
                }

                if (frame.LeftGripHeld != previousLeftHeld[playerIndex])
                {
                    leftEdgeSequences[playerIndex]++;
                    flags |= frame.LeftGripHeld
                        ? CharacterInputFlags.LeftGripPressed
                        : CharacterInputFlags.LeftGripReleased;
                }

                if (frame.RightGripHeld != previousRightHeld[playerIndex])
                {
                    rightEdgeSequences[playerIndex]++;
                    flags |= frame.RightGripHeld
                        ? CharacterInputFlags.RightGripPressed
                        : CharacterInputFlags.RightGripReleased;
                }

                previousLeftHeld[playerIndex] = frame.LeftGripHeld;
                previousRightHeld[playerIndex] = frame.RightGripHeld;
                var candidate = frame.LeftGripHeld || frame.RightGripHeld
                    ? new NetworkObjectId(
                        sessionEpoch,
                        unchecked((ulong)(10000 + frame.GripTargetIndex)),
                        propGenerations[frame.GripTargetIndex])
                    : default;
                var sequence = ++nextCommandSequences[playerIndex];
                var header = new NetworkPacketHeader(
                    NetworkProtocol.CurrentVersion,
                    sessionEpoch,
                    frame.Tick,
                    sequence);
                return new CharacterPhysicsCommand(
                    header,
                    frame.CharacterId,
                    moveX: (sbyte)((frame.Tick + (uint)playerIndex) % 127U),
                    moveY: (sbyte)-32,
                    lookYaw: (short)(frame.Tick & 0x3FFFU),
                    lookPitch: -256,
                    flags,
                    leftEdgeSequences[playerIndex],
                    rightEdgeSequences[playerIndex],
                    frame.PressureTarget,
                    candidate);
            }

            private bool DrainDuePackets(
                uint currentTick,
                ref int bytesReceived,
                ref int snapshotBytes)
            {
                while (simulator.TryDequeue(currentTick, ServerPeerId, out var packet))
                {
                    bytesReceived += packet.Length;
                    if (!CharacterPhysicsCommandSerializer.TryRead(
                            packet.Buffer,
                            packet.Offset,
                            packet.Length,
                            out var command))
                    {
                        return false;
                    }

                    CommandSerializerPassCount++;
                    var playerIndex = unchecked((int)packet.SourcePeerId - 2);
                    if (playerIndex < 0 || playerIndex >= PlayerCount ||
                        command.CharacterId.Value != unchecked((ulong)(playerIndex + 1)))
                    {
                        return false;
                    }

                    var context = new CommandValidationContext(
                        sessionEpoch,
                        packet.SourcePeerId,
                        unchecked((ulong)(playerIndex + 2)),
                        command.CharacterId,
                        currentTick,
                        lastAcceptedSequences[playerIndex],
                        hasAcceptedSequence[playerIndex],
                        profile.MaximumCommandAgeTicks,
                        profile.MaximumFutureCommandTicks,
                        minimumTicksBetweenCommands: 0U,
                        lastAcceptedClientTicks[playerIndex]);
                    if (!validator.TryValidate(
                            command,
                            context,
                            out var sanitized,
                            out _))
                    {
                        Diagnostics.RecordCommandDropped(packet.SourcePeerId);
                        continue;
                    }

                    hasAcceptedSequence[playerIndex] = true;
                    lastAcceptedSequences[playerIndex] = sanitized.Sequence;
                    lastAcceptedClientTicks[playerIndex] = sanitized.ClientTick;
                    playerPressures[playerIndex] = sanitized.PressureTarget;
                    hosePressures[playerIndex % HoseCount] = sanitized.PressureTarget;
                    playerGripTargets[playerIndex] =
                        (sanitized.InputFlags &
                         (CharacterInputFlags.LeftGripHeld |
                          CharacterInputFlags.RightGripHeld)) != 0
                            ? unchecked((int)(sanitized.CandidateHintId.Value - 10000UL))
                            : -1;
                    CommandValidatorPassCount++;
                    var age = NetworkProtocol.IsNewerSequence(
                        sanitized.ClientTick,
                        currentTick)
                        ? 0U
                        : unchecked(currentTick - sanitized.ClientTick);
                    Diagnostics.RecordCommandAccepted(packet.SourcePeerId, age);

                    if (sanitized.ClientTick % 3U == 0U &&
                        !SerializeRagdollState(
                            playerIndex,
                            packet.SourcePeerId,
                            currentTick,
                            ref snapshotBytes))
                    {
                        return false;
                    }
                }

                return true;
            }

            private bool SerializeRagdollState(
                int playerIndex,
                ulong peerId,
                uint serverTick,
                ref int snapshotBytes)
            {
                var characterId = new NetworkObjectId(
                    sessionEpoch,
                    unchecked((ulong)(playerIndex + 1)),
                    1U);
                var header = new SnapshotHeader(
                    NetworkProtocol.CurrentVersion,
                    sessionEpoch,
                    serverTick,
                    ++nextSnapshotSequence);
                var gripTargetIndex = playerGripTargets[playerIndex];
                var hasGrip = gripTargetIndex >= 0 && gripTargetIndex < PropCount;
                var targetId = hasGrip
                    ? new NetworkObjectId(
                        sessionEpoch,
                        unchecked((ulong)(10000 + gripTargetIndex)),
                        propGenerations[gripTargetIndex])
                    : default;
                var left = new GripSnapshot(
                    header,
                    characterId,
                    HandSide.Left,
                    hasGrip ? GripNetworkRole.Primary : GripNetworkRole.None,
                    hasGrip ? GripState.LatchedPrimary : GripState.Idle,
                    targetId,
                    Vector3.zero,
                    255);
                var right = new GripSnapshot(
                    header,
                    characterId,
                    HandSide.Right,
                    hasGrip ? GripNetworkRole.Secondary : GripNetworkRole.None,
                    hasGrip ? GripState.LatchedSecondary : GripState.Idle,
                    targetId,
                    Vector3.zero,
                    255);
                var hoseId = new NetworkObjectId(
                    sessionEpoch,
                    unchecked((ulong)(20000 + playerIndex)),
                    1U);
                var nozzleId = new NetworkObjectId(
                    sessionEpoch,
                    unchecked((ulong)(21000 + playerIndex)),
                    1U);
                var hose = new HoseSnapshot(
                    header,
                    hoseId,
                    nozzleId,
                    hosePressures[playerIndex % HoseCount],
                    (byte)HoseConnectionState.Connected,
                    wobbleSeed: TestSeed + playerIndex,
                    wobbleTick: serverTick);
                var snapshot = new RagdollSnapshot(
                    header,
                    characterId,
                    playerRagdollModes[playerIndex],
                    rigMappingHash: 0x5EED0001U,
                    rigMappingVersion: 1,
                    rootPosition: new Vector3(playerIndex, 0f, 0f),
                    rootRotation: Quaternion.identity,
                    rootLinearVelocity: Vector3.zero,
                    rootAngularVelocity: Vector3.zero,
                    sourceRotations,
                    sourceSleeping,
                    boneCount: 1,
                    left,
                    right,
                    stamina: 255,
                    hose,
                    RagdollCorrectionFlags.None);
                if (!RagdollSnapshotSerializer.TryWrite(
                        snapshot,
                        profile,
                        snapshotBuffer,
                        0,
                        out var bytesWritten) ||
                    !RagdollSnapshotSerializer.TryRead(
                        snapshotBuffer,
                        0,
                        bytesWritten,
                        profile,
                        decodedRotations,
                        decodedSleeping,
                        out var decoded) ||
                    decoded.CharacterId != characterId ||
                    decoded.Hose.Pressure != playerPressures[playerIndex])
                {
                    return false;
                }

                snapshotBytes += bytesWritten;
                RagdollSerializerPassCount++;
                if (decoded.Mode == RagdollMode.Limp)
                {
                    LimpRagdollSnapshotPassCount++;
                }
                Diagnostics.RecordSnapshotSent(peerId, bytesWritten);
                Diagnostics.RecordSnapshotReceived(peerId, bytesWritten);
                return true;
            }

            private bool ApplySurfaceDelta(
                in PhysicsScenarioFrame frame,
                ref int bytesSent,
                ref int bytesReceived)
            {
                var nextWetness = (ushort)Math.Min(
                    ushort.MaxValue,
                    wetTileStates[frame.WetTileIndex] + 257);
                var header = new SnapshotHeader(
                    NetworkProtocol.CurrentVersion,
                    sessionEpoch,
                    frame.Tick,
                    unchecked(frame.Tick + (uint)frame.PlayerIndex + 1U));
                var surfaceId = new NetworkObjectId(
                    sessionEpoch,
                    unchecked((ulong)(30000 + frame.WetTileIndex)),
                    1U);
                var delta = new SurfaceDeltaSnapshot(
                    header,
                    surfaceId,
                    nextWetness,
                    nextWetness > 49151
                        ? SurfaceState.Saturated
                        : nextWetness > 32767
                            ? SurfaceState.Wet
                            : nextWetness > 0
                                ? SurfaceState.Damp
                                : SurfaceState.Dry,
                    isFullState: false);
                if (!SurfaceDeltaSnapshotSerializer.TryWrite(
                        delta,
                        surfaceDeltaBuffer,
                        0,
                        out var bytesWritten) ||
                    !SurfaceDeltaSnapshotSerializer.TryRead(
                        surfaceDeltaBuffer,
                        0,
                        bytesWritten,
                        out var decoded) ||
                    decoded.Header.ProtocolVersion != delta.Header.ProtocolVersion ||
                    decoded.Header.SessionEpoch != delta.Header.SessionEpoch ||
                    decoded.Header.ServerTick != delta.Header.ServerTick ||
                    decoded.Header.Sequence != delta.Header.Sequence ||
                    decoded.SurfaceId != delta.SurfaceId ||
                    decoded.QuantizedWetness != delta.QuantizedWetness ||
                    decoded.State != delta.State ||
                    decoded.IsFullState != delta.IsFullState)
                {
                    return false;
                }

                bytesSent += bytesWritten;
                bytesReceived += bytesWritten;
                wetTileStates[frame.WetTileIndex] = decoded.QuantizedWetness;
                SurfaceDeltaPassCount++;
                return true;
            }
        }
    }
}
