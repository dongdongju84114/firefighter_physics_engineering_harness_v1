using System.Collections;
using FireCoop.Core.Hose;
using FireCoop.Core.Interaction;
using FireCoop.Core.Networking;
using FireCoop.Core.Ragdoll;
using FireCoop.Core.Surface;
using FireCoop.Interaction;
using FireCoop.Networking;
using FireCoop.Physics;
using FireCoop.Steam;
using FireCoop.Surface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace FireCoop.Tests.PlayMode
{
    public sealed class NetworkLateJoinPlayModeTests
    {
        private const ulong SessionEpoch = 0x5A17EUL;
        private const ulong ServerPeerId = 1UL;
        private const ulong ClientPeerId = 2UL;
        private const int LateJoinSurfaceCount = 200;

        [UnityTest]
        public IEnumerator ConnectedPeer_ReliableWireFullStateDeliversRagdollGripHoseAndWetSurface()
        {
            var world = LateJoinWorld.Create();
            var hub = new LoopbackTransportHub(4, 512, 2048);
            var hostTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            var clientTransport = new LoopbackTransportAdapter(hub, ServerPeerId);
            LoopbackNetworkPhysicsBridge hostBridge = null;
            LoopbackNetworkPhysicsBridge clientBridge = null;
            try
            {
                Assert.That(hostTransport.TryStartServer(SessionEpoch, 4), Is.True);
                var lossSettings = new NetworkSimulationSettings(
                    oneWayDelayTicks: 2,
                    jitterTicks: 1,
                    packetLossPermille: 1000,
                    duplicationPermille: 1000,
                    reorderPermille: 1000);
                var hostSimulator = new DeterministicNetworkSimulator(
                    20260720,
                    lossSettings,
                    512,
                    2048);
                hostBridge = new LoopbackNetworkPhysicsBridge(
                    hostTransport,
                    world.NetworkProfile,
                    hasSimulationAuthority: true,
                    serverPeerId: ServerPeerId,
                    commandValidator: new ServerCommandValidator(world.NetworkProfile),
                    validationContextProvider: world.Authority,
                    simulator: hostSimulator);
                clientBridge = new LoopbackNetworkPhysicsBridge(
                    clientTransport,
                    world.NetworkProfile,
                    hasSimulationAuthority: false,
                    serverPeerId: ServerPeerId);

                var stateSource = new LateJoinRagdollStateSource();
                var synchronizer = new NetworkLateJoinStateSynchronizer(
                    hostBridge,
                    world.SurfaceReplicator,
                    stateSource,
                    maximumCharacterSnapshots: 4,
                    maximumSurfaceSnapshots: LateJoinSurfaceCount);
                Assert.That(synchronizer.TryReleasePeer(ClientPeerId), Is.True);
                synchronizer.SetManualServerTick(10U);
                var router = new NetworkPeerLifecycleRouter(
                    hostTransport,
                    world.Authority,
                    maximumEventsPerPump: 8,
                    lateJoinSynchronizer: synchronizer,
                    simulator: hostSimulator);

                Assert.That(clientTransport.TryStartClient(SessionEpoch, ClientPeerId), Is.True);
                Assert.That(router.Pump(), Is.True);
                Assert.That(router.ConnectedEventCount, Is.EqualTo(1));
                Assert.That(router.SynchronizationFailureCount, Is.Zero);
                Assert.That(synchronizer.SynchronizedPeerCount, Is.EqualTo(1));
                Assert.That(synchronizer.PublishedRagdollSnapshotCount, Is.EqualTo(1));
                Assert.That(
                    synchronizer.PublishedSurfaceSnapshotCount,
                    Is.EqualTo(LateJoinSurfaceCount));

                for (uint tick = 10U; tick < 320U; tick++)
                {
                    hostBridge.SetManualTick(tick);
                    clientBridge.SetManualTick(tick);
                    Assert.That(hostBridge.Pump(), Is.True);
                    Assert.That(clientBridge.Pump(), Is.True);
                }

                var rotations = new Quaternion[world.NetworkProfile.MaximumRagdollBones];
                var sleeping = new byte[world.NetworkProfile.MaximumRagdollBones];
                Assert.That(
                    clientBridge.TryConsumeSnapshot(rotations, sleeping, out var ragdoll),
                    Is.True);
                Assert.That(
                    (ragdoll.CorrectionFlags & RagdollCorrectionFlags.FullState) != 0,
                    Is.True);
                Assert.That(ragdoll.CharacterId, Is.EqualTo(stateSource.CharacterId));
                Assert.That(ragdoll.Mode, Is.EqualTo(RagdollMode.Limp));
                Assert.That(ragdoll.RootPosition.x, Is.EqualTo(1f).Within(0.01f));
                Assert.That(ragdoll.RootPosition.y, Is.EqualTo(2f).Within(0.01f));
                Assert.That(ragdoll.RootPosition.z, Is.EqualTo(3f).Within(0.01f));
                Assert.That(ragdoll.BoneCount, Is.EqualTo(1));
                Assert.That(ragdoll.LeftGrip.Role, Is.EqualTo(GripNetworkRole.Primary));
                Assert.That(ragdoll.LeftGrip.State, Is.EqualTo(GripState.LatchedPrimary));
                Assert.That(ragdoll.LeftGrip.TargetId, Is.EqualTo(stateSource.GripTargetId));
                Assert.That(ragdoll.RightGrip.Role, Is.EqualTo(GripNetworkRole.None));
                Assert.That(ragdoll.Hose.HoseId, Is.EqualTo(stateSource.HoseId));
                Assert.That(ragdoll.Hose.NozzleId, Is.EqualTo(stateSource.NozzleId));
                Assert.That(ragdoll.Hose.Pressure, Is.EqualTo(219));
                Assert.That(
                    ragdoll.Hose.NozzleState,
                    Is.EqualTo((byte)HoseConnectionState.Connected));

                var receivedSurfaceCount = 0;
                var primarySurface = default(SurfaceDeltaSnapshot);
                while (clientBridge.TryConsumeSurfaceDelta(out var surface))
                {
                    Assert.That(surface.IsFullState, Is.True);
                    Assert.That(surface.State, Is.EqualTo(SurfaceState.Saturated));
                    Assert.That(surface.QuantizedWetness, Is.GreaterThan(60000));
                    if (surface.SurfaceId == world.SurfaceId)
                    {
                        primarySurface = surface;
                    }

                    receivedSurfaceCount++;
                }

                Assert.That(receivedSurfaceCount, Is.EqualTo(LateJoinSurfaceCount));
                Assert.That(primarySurface.SurfaceId, Is.EqualTo(world.SurfaceId));
                AssertClientGripAndHoseReplicators(ragdoll, world.NetworkProfile);
                Assert.That(hostSimulator.Counters.ReliableRetries, Is.GreaterThanOrEqualTo(2UL));
                Assert.That(hostSimulator.Counters.Dropped, Is.Zero);
                Assert.That(hostSimulator.Counters.Duplicated, Is.Zero);
                Assert.That(hostSimulator.Counters.Reordered, Is.Zero);
                Assert.That(hostSimulator.PendingCount, Is.Zero);

                clientTransport.Shutdown(NetworkSessionEndReason.Requested);
                Assert.That(router.Pump(), Is.True);
                Assert.That(router.DisconnectedEventCount, Is.EqualTo(1));
                Assert.That(router.CleanupFailureCount, Is.Zero);
                Assert.That(world.SurfaceReplicator.ClientCount, Is.Zero);
                Assert.That(synchronizer.TryReleasePeer(ClientPeerId), Is.True);
                Assert.That(world.ApplyClientSurfaceSnapshot(primarySurface), Is.True);

                Debug.Log(
                    "[HARNESS_STEP5_LATE_JOIN] reliableFullState=true lossPercent=100 " +
                    $"ragdoll=true grip=true hose=true wetSurfaces={LateJoinSurfaceCount} " +
                    "pending=0 disconnectedClientSlots=0");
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

                world.Dispose();
            }

            yield return null;
        }

        private static void AssertClientGripAndHoseReplicators(
            in RagdollSnapshot snapshot,
            NetworkPhysicsProfile profile)
        {
            var root = new GameObject("Step5LateJoinClientGameplayState");
            try
            {
                var gripReplicator = root.AddComponent<GripSnapshotReplicator>();
                Assert.That(gripReplicator.Configure(snapshot.CharacterId, profile, 4), Is.True);
                var targetObject = new GameObject("LateJoinGripTarget");
                targetObject.transform.SetParent(root.transform, false);
                var targetBody = targetObject.AddComponent<Rigidbody>();
                targetBody.useGravity = false;
                var targetCollider = targetObject.AddComponent<BoxCollider>();
                var target = targetObject.AddComponent<GrippableBody>();
                target.Configure(
                    snapshot.LeftGrip.TargetId.Value,
                    targetBody,
                    new Collider[] { targetCollider },
                    GripPolicy.Default);
                Assert.That(
                    gripReplicator.RegisterTarget(snapshot.LeftGrip.TargetId, target),
                    Is.True);
                Assert.That(gripReplicator.TryApplySnapshot(snapshot.LeftGrip), Is.True);
                Assert.That(gripReplicator.TryApplySnapshot(snapshot.RightGrip), Is.True);
                Assert.That(
                    gripReplicator.TryGetAppliedState(HandSide.Left, out var appliedGrip),
                    Is.True);
                Assert.That(appliedGrip.TargetId, Is.EqualTo(snapshot.LeftGrip.TargetId));
                Assert.That(appliedGrip.Role, Is.EqualTo(GripNetworkRole.Primary));

                var hoseReplicator = root.AddComponent<HoseSnapshotReplicator>();
                Assert.That(
                    hoseReplicator.Configure(
                        snapshot.Hose.HoseId,
                        snapshot.Hose.NozzleId,
                        profile),
                    Is.True);
                var nozzleObject = new GameObject("LateJoinNozzle");
                nozzleObject.transform.SetParent(root.transform, false);
                var nozzleBody = nozzleObject.AddComponent<Rigidbody>();
                nozzleBody.useGravity = false;
                var outlet = new GameObject("Outlet").transform;
                outlet.SetParent(nozzleObject.transform, false);
                var nozzle = nozzleObject.AddComponent<FireCoop.Hose.HoseNozzle>();
                nozzle.Configure(
                    snapshot.Hose.NozzleId.Value,
                    nozzleBody,
                    outlet,
                    null,
                    null,
                    null,
                    null,
                    null,
                    stablePhysicsBodyId: 7101,
                    stableRecoilSourceId: 7102,
                    registrationId: 7103);
                Assert.That(
                    hoseReplicator.RegisterNozzle(snapshot.Hose.NozzleId, nozzle),
                    Is.True);
                Assert.That(hoseReplicator.TryApplySnapshot(snapshot.Hose), Is.True);
                Assert.That(hoseReplicator.ReplicatedPressure, Is.EqualTo(219));
                Assert.That(
                    hoseReplicator.ReplicatedNozzleState,
                    Is.EqualTo((byte)HoseConnectionState.Connected));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private sealed class LateJoinRagdollStateSource : INetworkLateJoinRagdollStateSource
        {
            private readonly Quaternion[] rotations = { Quaternion.identity };
            private readonly byte[] sleeping = { 0 };

            public NetworkObjectId CharacterId { get; } =
                new NetworkObjectId(SessionEpoch, 100UL, 1U);
            public NetworkObjectId GripTargetId { get; } =
                new NetworkObjectId(SessionEpoch, 200UL, 1U);
            public NetworkObjectId HoseId { get; } =
                new NetworkObjectId(SessionEpoch, 300UL, 1U);
            public NetworkObjectId NozzleId { get; } =
                new NetworkObjectId(SessionEpoch, 301UL, 1U);
            public int CharacterCount => 1;

            public bool TryCreateFullStateSnapshot(
                int characterIndex,
                in SnapshotHeader header,
                out RagdollSnapshot snapshot)
            {
                snapshot = default;
                if (characterIndex != 0 ||
                    !header.IsValid ||
                    header.SessionEpoch != SessionEpoch)
                {
                    return false;
                }

                var leftGrip = new GripSnapshot(
                    header,
                    CharacterId,
                    HandSide.Left,
                    GripNetworkRole.Primary,
                    GripState.LatchedPrimary,
                    GripTargetId,
                    new Vector3(0.1f, 0f, 0f),
                    stamina: 211);
                var rightGrip = new GripSnapshot(
                    header,
                    CharacterId,
                    HandSide.Right,
                    GripNetworkRole.None,
                    GripState.Idle,
                    default,
                    Vector3.zero,
                    stamina: 211);
                var hose = new HoseSnapshot(
                    header,
                    HoseId,
                    NozzleId,
                    pressure: 219,
                    nozzleState: (byte)HoseConnectionState.Connected,
                    wobbleSeed: 13879,
                    wobbleTick: header.ServerTick);
                snapshot = new RagdollSnapshot(
                    header,
                    CharacterId,
                    RagdollMode.Limp,
                    rigMappingHash: 0xA11CE001U,
                    rigMappingVersion: 1,
                    rootPosition: new Vector3(1f, 2f, 3f),
                    rootRotation: Quaternion.identity,
                    rootLinearVelocity: new Vector3(0.25f, 0f, 0f),
                    rootAngularVelocity: new Vector3(0f, 0.5f, 0f),
                    rotations,
                    sleeping,
                    boneCount: 1,
                    leftGrip,
                    rightGrip,
                    stamina: 211,
                    hose,
                    RagdollCorrectionFlags.FullState);
                return true;
            }
        }

        private sealed class LateJoinWorld
        {
            private readonly PhysicsMaterial dryMaterial;
            private readonly PhysicsMaterial dampMaterial;
            private readonly PhysicsMaterial wetMaterial;
            private readonly PhysicsMaterial saturatedMaterial;
            private readonly SurfaceMaterialSet materialSet;
            private readonly SurfaceProfile surfaceProfile;

            private LateJoinWorld()
            {
                Root = new GameObject("Step5LateJoinServerWorld");
                Root.SetActive(false);
                dryMaterial = CreateMaterial("LateJoinDry", 0.6f);
                dampMaterial = CreateMaterial("LateJoinDamp", 0.2f);
                wetMaterial = CreateMaterial("LateJoinWet", 0.05f);
                saturatedMaterial = CreateMaterial("LateJoinSaturated", 0.03f);
                materialSet = ScriptableObject.CreateInstance<SurfaceMaterialSet>();
                surfaceProfile = ScriptableObject.CreateInstance<SurfaceProfile>();
                NetworkProfile = ScriptableObject.CreateInstance<NetworkPhysicsProfile>();
            }

            public GameObject Root { get; private set; }
            public NetworkPhysicsProfile NetworkProfile { get; }
            public ServerPhysicsAuthority Authority { get; private set; }
            public SurfaceStateReplicator SurfaceReplicator { get; private set; }
            public NetworkObjectId SurfaceId { get; private set; }
            public PhysicsTickCoordinator Coordinator { get; private set; }
            public WettableSurface Surface { get; private set; }
            public WettableSurface[] Surfaces { get; private set; }

            public static LateJoinWorld Create()
            {
                var world = new LateJoinWorld();
                try
                {
                    world.Build();
                    return world;
                }
                catch
                {
                    world.Dispose();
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
                Object.DestroyImmediate(NetworkProfile);
                Object.DestroyImmediate(surfaceProfile);
                Object.DestroyImmediate(materialSet);
                Object.DestroyImmediate(dryMaterial);
                Object.DestroyImmediate(dampMaterial);
                Object.DestroyImmediate(wetMaterial);
                Object.DestroyImmediate(saturatedMaterial);
                Root = null;
            }

            public bool ApplyClientSurfaceSnapshot(in SurfaceDeltaSnapshot snapshot)
            {
                if (!Coordinator.SetSimulationAuthority(false))
                {
                    return false;
                }

                return SurfaceReplicator.TryApplySnapshot(snapshot) &&
                       Surface.State == SurfaceState.Saturated &&
                       Surface.Wetness01 > 0.9f;
            }

            private void Build()
            {
                NetworkProfile.ConfigureForTests();
                materialSet.ConfigureForTests(
                    dryMaterial,
                    dampMaterial,
                    wetMaterial,
                    saturatedMaterial);
                surfaceProfile.ConfigureForTests(
                    materialSet,
                    evaporationRate: 0f,
                    drainRate: 0f,
                    startingWetness: 0.95f,
                    tickDivisor: 1);

                Coordinator = Root.AddComponent<PhysicsTickCoordinator>();
                Assert.That(Coordinator.SetSimulationAuthority(true), Is.True);
                Authority = Root.AddComponent<ServerPhysicsAuthority>();
                Authority.Configure(
                    Coordinator,
                    new ServerCommandValidator(NetworkProfile),
                    null,
                    SessionEpoch,
                    serverRole: true,
                    characterCapacity: 4,
                    registrationId: 9801);
                var scheduler = Root.AddComponent<SurfaceUpdateScheduler>();
                scheduler.ConfigureForTests(Coordinator, null, registrationId: 9802);

                SurfaceReplicator = Root.AddComponent<SurfaceStateReplicator>();
                Assert.That(
                    SurfaceReplicator.Configure(
                        SessionEpoch,
                        NetworkProfile,
                        maximumSurfaces: LateJoinSurfaceCount,
                        maximumClients: 4),
                    Is.True);
                Surfaces = new WettableSurface[LateJoinSurfaceCount];
                for (var i = 0; i < Surfaces.Length; i++)
                {
                    var stableId = unchecked((ulong)(400 + i));
                    var surfaceObject = new GameObject($"LateJoinWetSurface{i}");
                    surfaceObject.transform.SetParent(Root.transform, false);
                    var collider = surfaceObject.AddComponent<BoxCollider>();
                    collider.sharedMaterial = dryMaterial;
                    var surface = surfaceObject.AddComponent<WettableSurface>();
                    Assert.That(
                        surface.ConfigureForTests(
                            stableId,
                            collider,
                            surfaceProfile,
                            scheduler),
                        Is.True);
                    var surfaceId = new NetworkObjectId(SessionEpoch, stableId, 1U);
                    Assert.That(
                        SurfaceReplicator.RegisterSurface(surfaceId, surface),
                        Is.True);
                    Surfaces[i] = surface;
                    if (i == 0)
                    {
                        Surface = surface;
                        SurfaceId = surfaceId;
                    }
                }

                Root.SetActive(true);
                for (var i = 0; i < Surfaces.Length; i++)
                {
                    Assert.That(Surfaces[i].IsInitialized, Is.True);
                    Assert.That(Surfaces[i].State, Is.EqualTo(SurfaceState.Saturated));
                }

                Assert.That(scheduler.HasSimulationAuthority, Is.True);
            }

            private static PhysicsMaterial CreateMaterial(string name, float friction)
            {
                return new PhysicsMaterial(name)
                {
                    staticFriction = friction,
                    dynamicFriction = friction,
                    frictionCombine = PhysicsMaterialCombine.Multiply,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }
        }
    }
}
