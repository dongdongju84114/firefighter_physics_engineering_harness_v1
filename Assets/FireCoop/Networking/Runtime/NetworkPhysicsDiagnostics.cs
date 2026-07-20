using System;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    public readonly struct NetworkPeerMetrics
    {
        public ulong PeerId { get; }
        public ulong CommandsAccepted { get; }
        public ulong CommandsDropped { get; }
        public ulong SnapshotsSent { get; }
        public ulong SnapshotsReceived { get; }
        public ulong BytesSent { get; }
        public ulong BytesReceived { get; }
        public ulong AuthorityViolations { get; }
        public ulong GripValidationFailures { get; }
        public float MeanCommandAgeTicks { get; }
        public float LatestInterpolationBufferTicks { get; }
        public float MaximumCorrectionDistance { get; }
        public float MaximumCorrectionAngle { get; }
        public int WetDeltaBacklog { get; }
        public float SendBytesPerSecond { get; }
        public float ReceiveBytesPerSecond { get; }

        public NetworkPeerMetrics(
            ulong peerId,
            ulong commandsAccepted,
            ulong commandsDropped,
            ulong snapshotsSent,
            ulong snapshotsReceived,
            ulong bytesSent,
            ulong bytesReceived,
            ulong authorityViolations,
            ulong gripValidationFailures,
            float meanCommandAgeTicks,
            float latestInterpolationBufferTicks,
            float maximumCorrectionDistance,
            float maximumCorrectionAngle,
            int wetDeltaBacklog,
            float sendBytesPerSecond,
            float receiveBytesPerSecond)
        {
            PeerId = peerId;
            CommandsAccepted = commandsAccepted;
            CommandsDropped = commandsDropped;
            SnapshotsSent = snapshotsSent;
            SnapshotsReceived = snapshotsReceived;
            BytesSent = bytesSent;
            BytesReceived = bytesReceived;
            AuthorityViolations = authorityViolations;
            GripValidationFailures = gripValidationFailures;
            MeanCommandAgeTicks = meanCommandAgeTicks;
            LatestInterpolationBufferTicks = latestInterpolationBufferTicks;
            MaximumCorrectionDistance = maximumCorrectionDistance;
            MaximumCorrectionAngle = maximumCorrectionAngle;
            WetDeltaBacklog = wetDeltaBacklog;
            SendBytesPerSecond = sendBytesPerSecond;
            ReceiveBytesPerSecond = receiveBytesPerSecond;
        }
    }

    public readonly struct NetworkAggregateMetrics
    {
        public ulong CommandsAccepted { get; }
        public ulong CommandsDropped { get; }
        public ulong SnapshotsSent { get; }
        public ulong SnapshotsReceived { get; }
        public ulong BytesSent { get; }
        public ulong BytesReceived { get; }
        public ulong AuthorityViolations { get; }
        public ulong GripValidationFailures { get; }
        public int WetDeltaBacklog { get; }
        public float PhysicsStepMedianMilliseconds { get; }
        public float PhysicsStepP95Milliseconds { get; }
        public int RttMilliseconds { get; }
        public int JitterMilliseconds { get; }
        public float PacketLossPercent { get; }

        public NetworkAggregateMetrics(
            ulong commandsAccepted,
            ulong commandsDropped,
            ulong snapshotsSent,
            ulong snapshotsReceived,
            ulong bytesSent,
            ulong bytesReceived,
            ulong authorityViolations,
            ulong gripValidationFailures,
            int wetDeltaBacklog,
            float physicsStepMedianMilliseconds,
            float physicsStepP95Milliseconds,
            int rttMilliseconds,
            int jitterMilliseconds,
            float packetLossPercent)
        {
            CommandsAccepted = commandsAccepted;
            CommandsDropped = commandsDropped;
            SnapshotsSent = snapshotsSent;
            SnapshotsReceived = snapshotsReceived;
            BytesSent = bytesSent;
            BytesReceived = bytesReceived;
            AuthorityViolations = authorityViolations;
            GripValidationFailures = gripValidationFailures;
            WetDeltaBacklog = wetDeltaBacklog;
            PhysicsStepMedianMilliseconds = physicsStepMedianMilliseconds;
            PhysicsStepP95Milliseconds = physicsStepP95Milliseconds;
            RttMilliseconds = rttMilliseconds;
            JitterMilliseconds = jitterMilliseconds;
            PacketLossPercent = packetLossPercent;
        }
    }

    /// <summary>
    /// Allocation-free counters and diagnostic rate limiting for a small co-op session.
    /// </summary>
    public sealed class NetworkPhysicsDiagnostics
    {
        private const int PhysicsHistogramBinCount = 64;
        private const float PhysicsHistogramBinMilliseconds = 0.25f;

        private struct PeerSlot
        {
            public bool Occupied;
            public ulong PeerId;
            public ulong CommandsAccepted;
            public ulong CommandsDropped;
            public ulong SnapshotsSent;
            public ulong SnapshotsReceived;
            public ulong BytesSent;
            public ulong BytesReceived;
            public ulong AuthorityViolations;
            public ulong GripValidationFailures;
            public double CommandAgeTickSum;
            public ulong CommandAgeSamples;
            public float LatestInterpolationBufferTicks;
            public float MaximumCorrectionDistance;
            public float MaximumCorrectionAngle;
            public int WetDeltaBacklog;
        }

        private struct RateLimitSlot
        {
            public bool Occupied;
            public NetworkDiagnosticCode Code;
            public ulong PeerId;
            public NetworkObjectId ObjectId;
            public uint LastEmissionTick;
        }

        private readonly PeerSlot[] peers;
        private readonly RateLimitSlot[] rateLimits;
        private readonly ulong[] physicsStepHistogram;
        private int rateLimitReplacementIndex;
        private ulong commandsAccepted;
        private ulong commandsDropped;
        private ulong snapshotsSent;
        private ulong snapshotsReceived;
        private ulong bytesSent;
        private ulong bytesReceived;
        private ulong authorityViolations;
        private ulong gripValidationFailures;
        private int wetDeltaBacklog;
        private ulong physicsStepSamples;
        private int rttMilliseconds;
        private int jitterMilliseconds;
        private float packetLossPercent;

        public NetworkPhysicsDiagnostics(int maximumPeerCount = 8, int rateLimitCapacity = 64)
        {
            if (maximumPeerCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumPeerCount));
            }

            if (rateLimitCapacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rateLimitCapacity));
            }

            peers = new PeerSlot[maximumPeerCount];
            rateLimits = new RateLimitSlot[rateLimitCapacity];
            physicsStepHistogram = new ulong[PhysicsHistogramBinCount];
        }

        public void RecordCommandAccepted(ulong peerId, uint ageTicks)
        {
            commandsAccepted++;
            if (!TryGetOrCreatePeer(peerId, out var index))
            {
                return;
            }

            peers[index].CommandsAccepted++;
            peers[index].CommandAgeTickSum += ageTicks;
            peers[index].CommandAgeSamples++;
        }

        public void RecordCommandDropped(ulong peerId)
        {
            commandsDropped++;
            if (TryGetOrCreatePeer(peerId, out var index))
            {
                peers[index].CommandsDropped++;
            }
        }

        public void RecordSnapshotSent(ulong peerId, int byteCount)
        {
            snapshotsSent++;
            var safeBytes = Math.Max(0, byteCount);
            bytesSent += unchecked((ulong)safeBytes);
            if (!TryGetOrCreatePeer(peerId, out var index))
            {
                return;
            }

            peers[index].SnapshotsSent++;
            peers[index].BytesSent += unchecked((ulong)safeBytes);
        }

        public void RecordSnapshotReceived(ulong peerId, int byteCount)
        {
            snapshotsReceived++;
            var safeBytes = Math.Max(0, byteCount);
            bytesReceived += unchecked((ulong)safeBytes);
            if (!TryGetOrCreatePeer(peerId, out var index))
            {
                return;
            }

            peers[index].SnapshotsReceived++;
            peers[index].BytesReceived += unchecked((ulong)safeBytes);
        }

        public void RecordInterpolationBuffer(ulong peerId, float ageTicks)
        {
            if (TryGetOrCreatePeer(peerId, out var index) && IsFinite(ageTicks))
            {
                peers[index].LatestInterpolationBufferTicks = Math.Max(0f, ageTicks);
            }
        }

        public void RecordCorrection(ulong peerId, float distance, float angleDegrees)
        {
            if (!TryGetOrCreatePeer(peerId, out var index))
            {
                return;
            }

            if (IsFinite(distance))
            {
                peers[index].MaximumCorrectionDistance = Math.Max(
                    peers[index].MaximumCorrectionDistance,
                    Math.Max(0f, distance));
            }

            if (IsFinite(angleDegrees))
            {
                peers[index].MaximumCorrectionAngle = Math.Max(
                    peers[index].MaximumCorrectionAngle,
                    Math.Max(0f, angleDegrees));
            }
        }

        public void RecordAuthorityViolation(ulong peerId)
        {
            authorityViolations++;
            if (TryGetOrCreatePeer(peerId, out var index))
            {
                peers[index].AuthorityViolations++;
            }
        }

        public void RecordGripValidationFailure(ulong peerId)
        {
            gripValidationFailures++;
            if (TryGetOrCreatePeer(peerId, out var index))
            {
                peers[index].GripValidationFailures++;
            }
        }

        public void RecordWetDeltaBacklog(ulong peerId, int backlog)
        {
            var safeBacklog = Math.Max(0, backlog);
            wetDeltaBacklog = Math.Max(wetDeltaBacklog, safeBacklog);
            if (TryGetOrCreatePeer(peerId, out var index))
            {
                peers[index].WetDeltaBacklog = safeBacklog;
            }
        }

        public void RecordServerPhysicsStep(float milliseconds)
        {
            if (!IsFinite(milliseconds) || milliseconds < 0f)
            {
                return;
            }

            var index = (int)(milliseconds / PhysicsHistogramBinMilliseconds);
            if (index >= physicsStepHistogram.Length)
            {
                index = physicsStepHistogram.Length - 1;
            }

            physicsStepHistogram[index]++;
            physicsStepSamples++;
        }

        public void SetImpairmentSettings(int rttMs, int jitterMs, float lossPercent)
        {
            rttMilliseconds = Math.Max(0, rttMs);
            jitterMilliseconds = Math.Max(0, jitterMs);
            packetLossPercent = IsFinite(lossPercent)
                ? Math.Max(0f, Math.Min(100f, lossPercent))
                : 0f;
        }

        public bool TryGetPeerMetrics(ulong peerId, double elapsedSeconds, out NetworkPeerMetrics metrics)
        {
            for (var i = 0; i < peers.Length; i++)
            {
                if (!peers[i].Occupied || peers[i].PeerId != peerId)
                {
                    continue;
                }

                var peer = peers[i];
                var seconds = elapsedSeconds > 0.0 ? elapsedSeconds : 0.0;
                metrics = new NetworkPeerMetrics(
                    peer.PeerId,
                    peer.CommandsAccepted,
                    peer.CommandsDropped,
                    peer.SnapshotsSent,
                    peer.SnapshotsReceived,
                    peer.BytesSent,
                    peer.BytesReceived,
                    peer.AuthorityViolations,
                    peer.GripValidationFailures,
                    peer.CommandAgeSamples == 0UL
                        ? 0f
                        : (float)(peer.CommandAgeTickSum / peer.CommandAgeSamples),
                    peer.LatestInterpolationBufferTicks,
                    peer.MaximumCorrectionDistance,
                    peer.MaximumCorrectionAngle,
                    peer.WetDeltaBacklog,
                    seconds <= 0.0 ? 0f : (float)(peer.BytesSent / seconds),
                    seconds <= 0.0 ? 0f : (float)(peer.BytesReceived / seconds));
                return true;
            }

            metrics = default;
            return false;
        }

        public NetworkAggregateMetrics GetAggregateMetrics()
        {
            return new NetworkAggregateMetrics(
                commandsAccepted,
                commandsDropped,
                snapshotsSent,
                snapshotsReceived,
                bytesSent,
                bytesReceived,
                authorityViolations,
                gripValidationFailures,
                wetDeltaBacklog,
                GetPhysicsPercentile(0.5f),
                GetPhysicsPercentile(0.95f),
                rttMilliseconds,
                jitterMilliseconds,
                packetLossPercent);
        }

        public bool TryCreateRateLimitedSample(
            in SnapshotHeader header,
            NetworkDiagnosticCode code,
            ulong peerId,
            in NetworkObjectId objectId,
            float value,
            int byteCount,
            uint minimumIntervalTicks,
            out NetworkDiagnosticSample sample)
        {
            var freeIndex = -1;
            for (var i = 0; i < rateLimits.Length; i++)
            {
                ref var slot = ref rateLimits[i];
                if (!slot.Occupied)
                {
                    if (freeIndex < 0)
                    {
                        freeIndex = i;
                    }

                    continue;
                }

                if (slot.Code != code || slot.PeerId != peerId || slot.ObjectId != objectId)
                {
                    continue;
                }

                if (minimumIntervalTicks != 0U &&
                    unchecked(header.ServerTick - slot.LastEmissionTick) < minimumIntervalTicks)
                {
                    sample = default;
                    return false;
                }

                slot.LastEmissionTick = header.ServerTick;
                sample = new NetworkDiagnosticSample(
                    header,
                    code,
                    peerId,
                    objectId,
                    IsFinite(value) ? value : 0f,
                    Math.Max(0, byteCount));
                return true;
            }

            var targetIndex = freeIndex >= 0 ? freeIndex : rateLimitReplacementIndex;
            ref var target = ref rateLimits[targetIndex];
            target.Occupied = true;
            target.Code = code;
            target.PeerId = peerId;
            target.ObjectId = objectId;
            target.LastEmissionTick = header.ServerTick;
            if (freeIndex < 0)
            {
                rateLimitReplacementIndex++;
                if (rateLimitReplacementIndex == rateLimits.Length)
                {
                    rateLimitReplacementIndex = 0;
                }
            }

            sample = new NetworkDiagnosticSample(
                header,
                code,
                peerId,
                objectId,
                IsFinite(value) ? value : 0f,
                Math.Max(0, byteCount));
            return true;
        }

        public void Reset()
        {
            Array.Clear(peers, 0, peers.Length);
            Array.Clear(rateLimits, 0, rateLimits.Length);
            Array.Clear(physicsStepHistogram, 0, physicsStepHistogram.Length);
            rateLimitReplacementIndex = 0;
            commandsAccepted = 0UL;
            commandsDropped = 0UL;
            snapshotsSent = 0UL;
            snapshotsReceived = 0UL;
            bytesSent = 0UL;
            bytesReceived = 0UL;
            authorityViolations = 0UL;
            gripValidationFailures = 0UL;
            wetDeltaBacklog = 0;
            physicsStepSamples = 0UL;
            rttMilliseconds = 0;
            jitterMilliseconds = 0;
            packetLossPercent = 0f;
        }

        private float GetPhysicsPercentile(float percentile)
        {
            if (physicsStepSamples == 0UL)
            {
                return 0f;
            }

            var target = (ulong)Math.Ceiling(physicsStepSamples * percentile);
            var cumulative = 0UL;
            for (var i = 0; i < physicsStepHistogram.Length; i++)
            {
                cumulative += physicsStepHistogram[i];
                if (cumulative >= target)
                {
                    return (i + 1) * PhysicsHistogramBinMilliseconds;
                }
            }

            return physicsStepHistogram.Length * PhysicsHistogramBinMilliseconds;
        }

        private bool TryGetOrCreatePeer(ulong peerId, out int index)
        {
            if (peerId == 0UL)
            {
                index = -1;
                return false;
            }

            var freeIndex = -1;
            for (var i = 0; i < peers.Length; i++)
            {
                if (peers[i].Occupied)
                {
                    if (peers[i].PeerId == peerId)
                    {
                        index = i;
                        return true;
                    }

                    continue;
                }

                if (freeIndex < 0)
                {
                    freeIndex = i;
                }
            }

            if (freeIndex < 0)
            {
                index = -1;
                return false;
            }

            peers[freeIndex].Occupied = true;
            peers[freeIndex].PeerId = peerId;
            index = freeIndex;
            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
