using UnityEngine;

namespace FireCoop.Core.Physics
{
    public readonly struct PhysicsTickContext
    {
        public uint Tick { get; }
        public float DeltaTime { get; }
        public bool HasSimulationAuthority { get; }

        public PhysicsTickContext(uint tick, float deltaTime, bool hasSimulationAuthority)
        {
            Tick = tick;
            DeltaTime = deltaTime;
            HasSimulationAuthority = hasSimulationAuthority;
        }
    }

    public interface IPhysicsTickable
    {
        int TickOrder { get; }
        void PhysicsTick(in PhysicsTickContext context);
    }

    public interface IPhysicsAuthority
    {
        bool HasSimulationAuthority { get; }
        uint SimulationTick { get; }
    }

    public interface IPhysicsAuthorityTransitionListener
    {
        bool RequiresAuthorityLossTick { get; }
        bool IsAuthorityStateClean { get; }
        void QueueAuthorityLossCleanup();
        void ExecuteAuthorityLossCleanup(in PhysicsTickContext context);
        void CancelAuthorityLossCleanup();
    }

    public interface IExternalForceReceiver
    {
        bool TryQueueForce(in PhysicsForceRequest request);
    }

    public interface IPhysicsDiagnosticsSink
    {
        void Report(in PhysicsDiagnosticSample sample);
    }

    public enum PhysicsDiagnosticSeverity : byte
    {
        Info,
        Warning,
        Error,
        HardFailure,
    }

    public enum PhysicsForceCategory : byte
    {
        Unknown,
        Locomotion,
        Balance,
        Recoil,
        Impact,
        Scripted,
    }

    public readonly struct PhysicsForceRequest
    {
        public int BodyId { get; }
        public int SourceId { get; }
        public uint Tick { get; }
        public ForceMode ForceMode { get; }
        public PhysicsForceCategory Category { get; }
        public Vector3 Force { get; }
        public Vector3 WorldPoint { get; }
        public bool HasWorldPoint { get; }
        public float MagnitudeCap { get; }
        public int DeduplicationKey { get; }

        public PhysicsForceRequest(
            int bodyId,
            int sourceId,
            uint tick,
            ForceMode forceMode,
            PhysicsForceCategory category,
            Vector3 force,
            float magnitudeCap,
            int deduplicationKey = 0)
            : this(
                bodyId,
                sourceId,
                tick,
                forceMode,
                category,
                force,
                Vector3.zero,
                false,
                magnitudeCap,
                deduplicationKey)
        {
        }

        public PhysicsForceRequest(
            int bodyId,
            int sourceId,
            uint tick,
            ForceMode forceMode,
            PhysicsForceCategory category,
            Vector3 force,
            Vector3 worldPoint,
            float magnitudeCap,
            int deduplicationKey = 0)
            : this(
                bodyId,
                sourceId,
                tick,
                forceMode,
                category,
                force,
                worldPoint,
                true,
                magnitudeCap,
                deduplicationKey)
        {
        }

        private PhysicsForceRequest(
            int bodyId,
            int sourceId,
            uint tick,
            ForceMode forceMode,
            PhysicsForceCategory category,
            Vector3 force,
            Vector3 worldPoint,
            bool hasWorldPoint,
            float magnitudeCap,
            int deduplicationKey)
        {
            BodyId = bodyId;
            SourceId = sourceId;
            Tick = tick;
            ForceMode = forceMode;
            Category = category;
            Force = force;
            WorldPoint = worldPoint;
            HasWorldPoint = hasWorldPoint;
            MagnitudeCap = magnitudeCap;
            DeduplicationKey = deduplicationKey;
        }
    }

    public readonly struct PhysicsDiagnosticSample
    {
        public int SourceId { get; }
        public uint Tick { get; }
        public PhysicsDiagnosticSeverity Severity { get; }
        public string Code { get; }
        public float Value { get; }

        public PhysicsDiagnosticSample(
            int sourceId,
            uint tick,
            PhysicsDiagnosticSeverity severity,
            string code,
            float value = 0f)
        {
            SourceId = sourceId;
            Tick = tick;
            Severity = severity;
            Code = code;
            Value = value;
        }
    }
}
