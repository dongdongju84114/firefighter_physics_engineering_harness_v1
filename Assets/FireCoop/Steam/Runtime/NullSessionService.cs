using System;
using FireCoop.Core.Networking;

namespace FireCoop.Steam
{
    /// <summary>
    /// Session lifecycle fallback for projects without a Steam SDK. With no transport it fails
    /// explicitly; with a loopback transport it supports deterministic local integration tests.
    /// </summary>
    public sealed class NullSessionService : ISessionService, IDisposable
    {
        private readonly INetworkTransport transport;
        private readonly ulong configuredLocalPeerId;
        private ulong nextSessionEpoch;
        private bool disposed;
        private bool disposeRequested;

        public NetworkSessionState State { get; private set; }
        public bool IsHost { get; private set; }
        public ulong SessionEpoch { get; private set; }
        public ulong LocalPeerId { get; private set; }
        public NetworkSessionEndReason LastEndReason { get; private set; }
        public bool IsBackendAvailable => transport != null;

        public NullSessionService()
            : this(null, 2UL, 1UL)
        {
        }

        public NullSessionService(
            INetworkTransport transport,
            ulong localPeerId,
            ulong firstSessionEpoch = 1UL)
        {
            if (localPeerId == 0UL)
            {
                throw new ArgumentOutOfRangeException(nameof(localPeerId));
            }

            this.transport = transport;
            configuredLocalPeerId = localPeerId;
            nextSessionEpoch = firstSessionEpoch == 0UL ? 1UL : firstSessionEpoch;
            State = NetworkSessionState.Offline;
        }

        public bool TryCreateSession(int maximumPlayers)
        {
            if (disposed || disposeRequested || maximumPlayers < 2 || !CanStart())
            {
                return false;
            }

            if (transport == null)
            {
                return Fail(NetworkSessionEndReason.TransportFailure);
            }

            State = NetworkSessionState.Creating;
            var epoch = nextSessionEpoch;
            nextSessionEpoch++;
            if (nextSessionEpoch == 0UL)
            {
                nextSessionEpoch = 1UL;
            }

            if (!transport.TryStartServer(epoch, maximumPlayers))
            {
                return Fail(NetworkSessionEndReason.TransportFailure);
            }

            State = NetworkSessionState.Connected;
            IsHost = true;
            SessionEpoch = epoch;
            LocalPeerId = transport.LocalPeerId;
            LastEndReason = NetworkSessionEndReason.None;
            return true;
        }

        public bool TryJoinSession(ulong sessionEpoch)
        {
            if (disposed || disposeRequested || sessionEpoch == 0UL || !CanStart())
            {
                return false;
            }

            if (transport == null)
            {
                return Fail(NetworkSessionEndReason.TransportFailure);
            }

            State = NetworkSessionState.Joining;
            if (!transport.TryStartClient(sessionEpoch, configuredLocalPeerId))
            {
                return Fail(NetworkSessionEndReason.TransportFailure);
            }

            State = NetworkSessionState.Connected;
            IsHost = false;
            SessionEpoch = sessionEpoch;
            LocalPeerId = transport.LocalPeerId;
            LastEndReason = NetworkSessionEndReason.None;
            return true;
        }

        public void LeaveSession(NetworkSessionEndReason reason)
        {
            if (State == NetworkSessionState.Offline)
            {
                LastEndReason = reason;
                return;
            }

            State = NetworkSessionState.Leaving;
            if (transport != null && transport.IsRunning)
            {
                LastEndReason = reason;
                if (!transport.Shutdown(reason))
                {
                    return;
                }
            }

            ResetOffline(reason);
        }

        public void PumpCallbacks()
        {
            if (disposed || State == NetworkSessionState.Offline)
            {
                return;
            }

            if (State == NetworkSessionState.Leaving)
            {
                if (transport == null ||
                    !transport.IsRunning ||
                    transport.Shutdown(LastEndReason))
                {
                    ResetOffline(LastEndReason);
                }

                return;
            }

            if (State != NetworkSessionState.Connected)
            {
                return;
            }

            if (transport != null && transport.IsRunning)
            {
                return;
            }

            var reason = transport is LoopbackTransportAdapter loopback &&
                         loopback.LastEndReason != NetworkSessionEndReason.None
                ? loopback.LastEndReason
                : NetworkSessionEndReason.TransportFailure;
            ResetOffline(reason);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposeRequested = true;
            LeaveSession(NetworkSessionEndReason.ApplicationShutdown);
            if (State == NetworkSessionState.Offline)
            {
                disposed = true;
            }
        }

        private bool CanStart()
        {
            return State == NetworkSessionState.Offline || State == NetworkSessionState.Failed;
        }

        private bool Fail(NetworkSessionEndReason reason)
        {
            State = NetworkSessionState.Failed;
            IsHost = false;
            SessionEpoch = 0UL;
            LocalPeerId = 0UL;
            LastEndReason = reason;
            return false;
        }

        private void ResetOffline(NetworkSessionEndReason reason)
        {
            State = NetworkSessionState.Offline;
            IsHost = false;
            SessionEpoch = 0UL;
            LocalPeerId = 0UL;
            LastEndReason = reason;
            if (disposeRequested)
            {
                disposed = true;
            }
        }
    }
}
