using FireCoop.Core.Networking;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Networking
{
    [DefaultExecutionOrder(-8000)]
    [DisallowMultipleComponent]
    public sealed class NetworkPhysicsHarnessBootstrap : MonoBehaviour
    {
        private const int MaximumCommandsPerPump = 256;

        [SerializeField]
        private NetworkPhysicsProfile profile;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private ServerPhysicsAuthority serverAuthority;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private ulong sessionEpoch = 20260720UL;

        [SerializeField, Range(2, 4)]
        private int maximumPlayers = 4;

        [SerializeField]
        private int authorityRegistrationId = 5500;

        [SerializeField]
        private bool serverRole = true;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private INetworkTransport runtimeTransport;
        private INetworkClock runtimeClock;
        private DeterministicNetworkSimulator runtimeSimulator;
        private NetworkPhysicsDiagnostics runtimeDiagnostics;
        private LoopbackNetworkPhysicsBridge runtimeBridge;
        private NetworkPeerLifecycleRouter runtimeLifecycleRouter;
        private INetworkLateJoinSynchronizer runtimeLateJoinSynchronizer;
        private ulong authoritativePeerId = 1UL;

        public NetworkPhysicsProfile Profile => profile;
        public ulong SessionEpoch => sessionEpoch;
        public int MaximumPlayers => maximumPlayers;
        public bool ServerRole => serverRole;
        public bool IsInitialized { get; private set; }
        public string InitializationError { get; private set; }
        public LoopbackNetworkPhysicsBridge RuntimeBridge => runtimeBridge;
        public NetworkPeerLifecycleRouter RuntimeLifecycleRouter => runtimeLifecycleRouter;

        private void Start()
        {
            TryInitialize();
        }

        private void Update()
        {
            if (runtimeBridge != null)
            {
                PumpRuntime();
            }
        }

        public bool TryBindRuntimeTransport(
            INetworkTransport transport,
            ulong serverPeerId = 1UL,
            INetworkClock clock = null,
            DeterministicNetworkSimulator simulator = null,
            NetworkPhysicsDiagnostics networkDiagnostics = null)
        {
            if (transport == null || serverPeerId == 0UL || runtimeBridge != null)
            {
                return false;
            }

            if (IsInitialized && !IsTransportStateValid(transport))
            {
                return false;
            }

            runtimeTransport = transport;
            runtimeClock = clock;
            runtimeSimulator = simulator;
            runtimeDiagnostics = networkDiagnostics;
            authoritativePeerId = serverPeerId;
            return !IsInitialized || TryCreateRuntimeIntegration(
                new ServerCommandValidator(profile));
        }

        public bool TryBindRuntimeLateJoinSynchronizer(
            INetworkLateJoinSynchronizer lateJoinSynchronizer)
        {
            if (!serverRole || lateJoinSynchronizer == null)
            {
                return false;
            }

            runtimeLateJoinSynchronizer = lateJoinSynchronizer;
            if (runtimeTransport != null && runtimeBridge != null)
            {
                runtimeLifecycleRouter = new NetworkPeerLifecycleRouter(
                    runtimeTransport,
                    serverAuthority,
                    MaximumCommandsPerPump,
                    runtimeLateJoinSynchronizer,
                    runtimeSimulator);
            }

            return true;
        }

        public bool Configure(
            NetworkPhysicsProfile networkProfile,
            PhysicsTickCoordinator coordinator,
            ServerPhysicsAuthority authority,
            IPhysicsDiagnosticsSink sink,
            ulong activeSessionEpoch,
            int playerCapacity,
            bool isServer,
            int registrationId = 5500,
            bool initializeImmediately = false)
        {
            profile = networkProfile;
            tickCoordinator = coordinator;
            serverAuthority = authority;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            sessionEpoch = activeSessionEpoch;
            maximumPlayers = Mathf.Clamp(playerCapacity, 2, 4);
            serverRole = isServer;
            authorityRegistrationId = registrationId;
            runtimeBridge = null;
            runtimeLifecycleRouter = null;
            runtimeLateJoinSynchronizer = null;
            IsInitialized = false;
            InitializationError = null;
            return !initializeImmediately || TryInitialize();
        }

        public bool TryInitialize()
        {
            if (IsInitialized)
            {
                return true;
            }

            diagnosticsSink ??= diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            if (profile == null)
            {
                return Fail("NETWORK_HARNESS_PROFILE_MISSING");
            }

            if (!profile.IsValid(out var profileError))
            {
                return Fail(profileError);
            }

            if (tickCoordinator == null || serverAuthority == null)
            {
                return Fail("NETWORK_HARNESS_AUTHORITY_ROUTE_MISSING");
            }

            if (sessionEpoch == 0UL || authorityRegistrationId == 0)
            {
                return Fail("NETWORK_HARNESS_IDENTITY_INVALID");
            }

            if (runtimeTransport != null && !IsTransportStateValid(runtimeTransport))
            {
                return Fail("NETWORK_HARNESS_TRANSPORT_STATE_INVALID");
            }

            if (!tickCoordinator.SetSimulationAuthority(serverRole))
            {
                return Fail("NETWORK_HARNESS_AUTHORITY_TRANSITION_FAILED");
            }

            var validator = new ServerCommandValidator(profile);
            serverAuthority.Configure(
                tickCoordinator,
                validator,
                diagnosticsSink,
                sessionEpoch,
                serverRole,
                maximumPlayers,
                profile.MaximumCommandAgeTicks,
                profile.MaximumFutureCommandTicks,
                profile.MinimumTicksBetweenCommands,
                authorityRegistrationId);

            if (runtimeTransport != null)
            {
                TryCreateRuntimeIntegration(validator);
            }

            IsInitialized = true;
            InitializationError = string.Empty;
            return true;
        }

        public bool PumpRuntime()
        {
            if (!IsInitialized || runtimeBridge == null)
            {
                return false;
            }

            if (!runtimeTransport.IsRunning)
            {
                var shutdownSucceeded = runtimeBridge.Disconnect(
                    NetworkSessionEndReason.TransportFailure);
                if (serverRole && runtimeLifecycleRouter != null)
                {
                    shutdownSucceeded &= runtimeLifecycleRouter.Pump();
                }

                return shutdownSucceeded;
            }

            runtimeBridge.SetManualTick(tickCoordinator.SimulationTick);
            var succeeded = runtimeBridge.Pump();
            if (!serverRole)
            {
                return succeeded;
            }

            succeeded &= runtimeLifecycleRouter.Pump();
            for (var i = 0; i < MaximumCommandsPerPump; i++)
            {
                if (!runtimeBridge.TryConsumeCommand(out var sourcePeerId, out var command))
                {
                    break;
                }

                if (!serverAuthority.TryEnqueueCommand(
                        sourcePeerId,
                        command,
                        out _))
                {
                    succeeded = false;
                }
            }

            return succeeded;
        }

        private bool TryCreateRuntimeIntegration(ServerCommandValidator validator)
        {
            if (runtimeTransport == null ||
                validator == null ||
                !IsTransportStateValid(runtimeTransport))
            {
                return false;
            }

            runtimeBridge = new LoopbackNetworkPhysicsBridge(
                runtimeTransport,
                profile,
                serverRole,
                authoritativePeerId,
                runtimeClock,
                validator,
                serverRole ? serverAuthority : null,
                runtimeSimulator,
                runtimeDiagnostics);
            runtimeLifecycleRouter = serverRole
                ? new NetworkPeerLifecycleRouter(
                    runtimeTransport,
                    serverAuthority,
                    MaximumCommandsPerPump,
                    runtimeLateJoinSynchronizer,
                    runtimeSimulator)
                : null;
            return true;
        }

        private bool IsTransportStateValid(INetworkTransport transport)
        {
            return transport != null &&
                   transport.IsRunning &&
                   transport.SessionEpoch == sessionEpoch &&
                   transport.IsServer == serverRole;
        }

        private bool Fail(string code)
        {
            IsInitialized = false;
            InitializationError = code;
            Debug.LogError($"[NetworkPhysicsHarnessBootstrap] {code}", this);
            return false;
        }
    }
}
