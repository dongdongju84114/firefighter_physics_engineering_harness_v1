using System;
using System.Globalization;
using System.Text;
using FireCoop.Core.Networking;

namespace FireCoop.Networking
{
    public readonly struct PhysicsScenarioDefinition
    {
        public const int MinimumPlayerCount = 2;
        public const int MaximumPlayerCount = 4;
        public const int ThirtyMinuteTicksAt60Hz = 108000;

        public int Seed { get; }
        public ulong SessionEpoch { get; }
        public int PlayerCount { get; }
        public int TotalTicks { get; }
        public int PhysicsTickRate { get; }
        public int HoseCount { get; }
        public int PropCount { get; }
        public int WetTileCount { get; }
        public NetworkSimulationSettings NetworkSettings { get; }
        public NetworkSessionEndReason TeardownReason { get; }

        public PhysicsScenarioDefinition(
            int seed,
            ulong sessionEpoch,
            int playerCount,
            int totalTicks,
            int physicsTickRate,
            in NetworkSimulationSettings networkSettings,
            int hoseCount = 4,
            int propCount = 30,
            int wetTileCount = 200,
            NetworkSessionEndReason teardownReason = NetworkSessionEndReason.HostDisconnected)
        {
            Seed = seed;
            SessionEpoch = sessionEpoch == 0UL ? 1UL : sessionEpoch;
            PlayerCount = Math.Max(MinimumPlayerCount, Math.Min(MaximumPlayerCount, playerCount));
            TotalTicks = Math.Max(1, totalTicks);
            PhysicsTickRate = Math.Max(1, physicsTickRate);
            NetworkSettings = networkSettings;
            HoseCount = Math.Max(1, hoseCount);
            PropCount = Math.Max(1, propCount);
            WetTileCount = Math.Max(1, wetTileCount);
            TeardownReason = teardownReason == NetworkSessionEndReason.None
                ? NetworkSessionEndReason.Requested
                : teardownReason;
        }
    }

    public readonly struct PhysicsScenarioFrame
    {
        public uint Tick { get; }
        public int PlayerIndex { get; }
        public ulong PeerId { get; }
        public NetworkObjectId CharacterId { get; }
        public int HoseIndex { get; }
        public int GripTargetIndex { get; }
        public int WetTileIndex { get; }
        public byte PressureTarget { get; }
        public bool LeftGripHeld { get; }
        public bool RightGripHeld { get; }
        public bool GripPressed { get; }
        public bool GripReleased { get; }
        public bool TriggerRagdollDrop { get; }
        public bool ApplyWetTileDelta { get; }

        public PhysicsScenarioFrame(
            uint tick,
            int playerIndex,
            ulong peerId,
            in NetworkObjectId characterId,
            int hoseIndex,
            int gripTargetIndex,
            int wetTileIndex,
            byte pressureTarget,
            bool leftGripHeld,
            bool rightGripHeld,
            bool gripPressed,
            bool gripReleased,
            bool triggerRagdollDrop,
            bool applyWetTileDelta)
        {
            Tick = tick;
            PlayerIndex = playerIndex;
            PeerId = peerId;
            CharacterId = characterId;
            HoseIndex = hoseIndex;
            GripTargetIndex = gripTargetIndex;
            WetTileIndex = wetTileIndex;
            PressureTarget = pressureTarget;
            LeftGripHeld = leftGripHeld;
            RightGripHeld = rightGripHeld;
            GripPressed = gripPressed;
            GripReleased = gripReleased;
            TriggerRagdollDrop = triggerRagdollDrop;
            ApplyWetTileDelta = applyWetTileDelta;
        }
    }

    public readonly struct PhysicsScenarioTickResult
    {
        public int BytesSent { get; }
        public int BytesReceived { get; }
        public int Corrections { get; }
        public int AuthorityViolations { get; }
        public int DanglingStableIds { get; }
        public int NonFiniteValues { get; }
        public int QueueOverflows { get; }
        public long ManagedAllocationBytes { get; }
        public float PhysicsStepMilliseconds { get; }

        public PhysicsScenarioTickResult(
            int bytesSent,
            int bytesReceived,
            int corrections,
            int authorityViolations,
            int danglingStableIds,
            int nonFiniteValues,
            int queueOverflows,
            long managedAllocationBytes,
            float physicsStepMilliseconds)
        {
            BytesSent = Math.Max(0, bytesSent);
            BytesReceived = Math.Max(0, bytesReceived);
            Corrections = Math.Max(0, corrections);
            AuthorityViolations = Math.Max(0, authorityViolations);
            DanglingStableIds = Math.Max(0, danglingStableIds);
            var physicsStepIsFinite = IsFinite(physicsStepMilliseconds);
            NonFiniteValues = Math.Max(0, nonFiniteValues) + (physicsStepIsFinite ? 0 : 1);
            QueueOverflows = Math.Max(0, queueOverflows);
            ManagedAllocationBytes = Math.Max(0L, managedAllocationBytes);
            PhysicsStepMilliseconds = physicsStepIsFinite
                ? Math.Max(0f, physicsStepMilliseconds)
                : 0f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    public interface IPhysicsScenarioSink
    {
        bool TryBegin(in PhysicsScenarioDefinition definition);
        bool TryExecute(in PhysicsScenarioFrame frame, out PhysicsScenarioTickResult result);
        bool TryEnd(NetworkSessionEndReason reason);
    }

    public readonly struct PhysicsScenarioTelemetry
    {
        public int Seed { get; }
        public int PlayerCount { get; }
        public int RequestedTicks { get; }
        public int CompletedTicks { get; }
        public ulong FramesProcessed { get; }
        public ulong BytesSent { get; }
        public ulong BytesReceived { get; }
        public ulong Corrections { get; }
        public ulong AuthorityViolations { get; }
        public ulong DanglingStableIds { get; }
        public ulong NonFiniteValues { get; }
        public ulong QueueOverflows { get; }
        public ulong ManagedAllocationBytes { get; }
        public float PhysicsStepMaximumMilliseconds { get; }
        public bool CleanTeardown { get; }
        public bool Passed { get; }

        public PhysicsScenarioTelemetry(
            int seed,
            int playerCount,
            int requestedTicks,
            int completedTicks,
            ulong framesProcessed,
            ulong bytesSent,
            ulong bytesReceived,
            ulong corrections,
            ulong authorityViolations,
            ulong danglingStableIds,
            ulong nonFiniteValues,
            ulong queueOverflows,
            ulong managedAllocationBytes,
            float physicsStepMaximumMilliseconds,
            bool cleanTeardown,
            bool passed)
        {
            Seed = seed;
            PlayerCount = playerCount;
            RequestedTicks = requestedTicks;
            CompletedTicks = completedTicks;
            FramesProcessed = framesProcessed;
            BytesSent = bytesSent;
            BytesReceived = bytesReceived;
            Corrections = corrections;
            AuthorityViolations = authorityViolations;
            DanglingStableIds = danglingStableIds;
            NonFiniteValues = nonFiniteValues;
            QueueOverflows = queueOverflows;
            ManagedAllocationBytes = managedAllocationBytes;
            PhysicsStepMaximumMilliseconds = physicsStepMaximumMilliseconds;
            CleanTeardown = cleanTeardown;
            Passed = passed;
        }

        public string ToJson()
        {
            var builder = new StringBuilder(512);
            builder.Append('{');
            AppendNumber(builder, "seed", Seed);
            AppendNumber(builder, "playerCount", PlayerCount);
            AppendNumber(builder, "requestedTicks", RequestedTicks);
            AppendNumber(builder, "completedTicks", CompletedTicks);
            AppendNumber(builder, "framesProcessed", FramesProcessed);
            AppendNumber(builder, "bytesSent", BytesSent);
            AppendNumber(builder, "bytesReceived", BytesReceived);
            AppendNumber(builder, "corrections", Corrections);
            AppendNumber(builder, "authorityViolations", AuthorityViolations);
            AppendNumber(builder, "danglingStableIds", DanglingStableIds);
            AppendNumber(builder, "nonFiniteValues", NonFiniteValues);
            AppendNumber(builder, "queueOverflows", QueueOverflows);
            AppendNumber(builder, "managedAllocationBytes", ManagedAllocationBytes);
            builder.Append("\"physicsStepMaximumMilliseconds\":");
            builder.Append(PhysicsStepMaximumMilliseconds.ToString("0.####", CultureInfo.InvariantCulture));
            builder.Append(',');
            builder.Append("\"cleanTeardown\":");
            builder.Append(CleanTeardown ? "true" : "false");
            builder.Append(',');
            builder.Append("\"passed\":");
            builder.Append(Passed ? "true" : "false");
            builder.Append('}');
            return builder.ToString();
        }

        private static void AppendNumber(StringBuilder builder, string name, long value)
        {
            builder.Append('\"');
            builder.Append(name);
            builder.Append("\":");
            builder.Append(value.ToString(CultureInfo.InvariantCulture));
            builder.Append(',');
        }

        private static void AppendNumber(StringBuilder builder, string name, ulong value)
        {
            builder.Append('\"');
            builder.Append(name);
            builder.Append("\":");
            builder.Append(value.ToString(CultureInfo.InvariantCulture));
            builder.Append(',');
        }
    }

    /// <summary>
    /// Deterministically schedules the same 2-4 player stress mix for unit, integration and soak runs.
    /// The supplied sink owns the production bridge/feature execution; this runner never bypasses it.
    /// </summary>
    public sealed class PhysicsScenarioRunner
    {
        public bool Run(
            in PhysicsScenarioDefinition definition,
            IPhysicsScenarioSink sink,
            out PhysicsScenarioTelemetry telemetry)
        {
            if (sink == null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            var completedTicks = 0;
            var framesProcessed = 0UL;
            var bytesSent = 0UL;
            var bytesReceived = 0UL;
            var corrections = 0UL;
            var authorityViolations = 0UL;
            var danglingStableIds = 0UL;
            var nonFiniteValues = 0UL;
            var queueOverflows = 0UL;
            var managedAllocationBytes = 0UL;
            var maximumPhysicsStep = 0f;
            var cleanTeardown = false;
            var began = sink.TryBegin(definition);
            var executionSucceeded = began;

            if (!began)
            {
                telemetry = new PhysicsScenarioTelemetry(
                    definition.Seed,
                    definition.PlayerCount,
                    definition.TotalTicks,
                    0,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0UL,
                    0f,
                    false,
                    false);
                return false;
            }

            try
            {
                for (var tick = 0; tick < definition.TotalTicks && executionSucceeded; tick++)
                {
                    for (var playerIndex = 0; playerIndex < definition.PlayerCount; playerIndex++)
                    {
                        var frame = BuildFrame(definition, unchecked((uint)tick), playerIndex);
                        if (!sink.TryExecute(frame, out var result))
                        {
                            executionSucceeded = false;
                            break;
                        }

                        framesProcessed++;
                        bytesSent += unchecked((ulong)result.BytesSent);
                        bytesReceived += unchecked((ulong)result.BytesReceived);
                        corrections += unchecked((ulong)result.Corrections);
                        authorityViolations += unchecked((ulong)result.AuthorityViolations);
                        danglingStableIds += unchecked((ulong)result.DanglingStableIds);
                        nonFiniteValues += unchecked((ulong)result.NonFiniteValues);
                        queueOverflows += unchecked((ulong)result.QueueOverflows);
                        managedAllocationBytes += unchecked((ulong)result.ManagedAllocationBytes);
                        maximumPhysicsStep = Math.Max(maximumPhysicsStep, result.PhysicsStepMilliseconds);
                    }

                    if (executionSucceeded)
                    {
                        completedTicks++;
                    }
                }
            }
            finally
            {
                if (began)
                {
                    cleanTeardown = sink.TryEnd(executionSucceeded
                        ? definition.TeardownReason
                        : NetworkSessionEndReason.TransportFailure);
                }
            }

            var passed =
                executionSucceeded &&
                completedTicks == definition.TotalTicks &&
                authorityViolations == 0UL &&
                danglingStableIds == 0UL &&
                nonFiniteValues == 0UL &&
                queueOverflows == 0UL &&
                managedAllocationBytes == 0UL &&
                cleanTeardown;
            telemetry = new PhysicsScenarioTelemetry(
                definition.Seed,
                definition.PlayerCount,
                definition.TotalTicks,
                completedTicks,
                framesProcessed,
                bytesSent,
                bytesReceived,
                corrections,
                authorityViolations,
                danglingStableIds,
                nonFiniteValues,
                queueOverflows,
                managedAllocationBytes,
                maximumPhysicsStep,
                cleanTeardown,
                passed);
            return passed;
        }

        public bool RunThirtyMinuteSoak(
            int seed,
            ulong sessionEpoch,
            int playerCount,
            in NetworkSimulationSettings networkSettings,
            IPhysicsScenarioSink sink,
            out PhysicsScenarioTelemetry telemetry)
        {
            var definition = new PhysicsScenarioDefinition(
                seed,
                sessionEpoch,
                playerCount,
                PhysicsScenarioDefinition.ThirtyMinuteTicksAt60Hz,
                60,
                networkSettings);
            return Run(definition, sink, out telemetry);
        }

        private static PhysicsScenarioFrame BuildFrame(
            in PhysicsScenarioDefinition definition,
            uint tick,
            int playerIndex)
        {
            var peerId = unchecked((ulong)(playerIndex + 2));
            var characterId = new NetworkObjectId(
                definition.SessionEpoch,
                unchecked((ulong)(playerIndex + 1)),
                1U);
            var gripCycle = unchecked(tick + (uint)(playerIndex * 19)) % 240U;
            var leftGripHeld = gripCycle >= 20U && gripCycle < 180U;
            var rightGripHeld = gripCycle >= 60U && gripCycle < 180U;
            var pressureCycle = unchecked(tick + (uint)(playerIndex * 37)) % 360U;
            var pressure = pressureCycle < 60U
                ? (byte)((pressureCycle * 255U) / 59U)
                : pressureCycle < 300U
                    ? byte.MaxValue
                    : (byte)(((359U - pressureCycle) * 255U) / 59U);
            var hash = Mix(unchecked((uint)definition.Seed) ^ tick ^ unchecked((uint)(playerIndex * 0x9E37)));
            var gripTargetIndex = (int)(hash % unchecked((uint)definition.PropCount));
            var wetTileIndex = (int)((tick / 6U + unchecked((uint)(playerIndex * 53))) %
                unchecked((uint)definition.WetTileCount));
            return new PhysicsScenarioFrame(
                tick,
                playerIndex,
                peerId,
                characterId,
                playerIndex % definition.HoseCount,
                gripTargetIndex,
                wetTileIndex,
                pressure,
                leftGripHeld,
                rightGripHeld,
                gripCycle == 20U || gripCycle == 60U,
                gripCycle == 180U,
                unchecked(tick + (uint)(playerIndex * 73)) % 600U == 0U,
                tick % 6U == 0U);
        }

        private static uint Mix(uint value)
        {
            value ^= value >> 16;
            value *= 0x7FEB352DU;
            value ^= value >> 15;
            value *= 0x846CA68BU;
            value ^= value >> 16;
            return value;
        }
    }
}
