using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Core.Hose
{
    public enum FluidType : byte
    {
        Unknown,
        Water,
        Foam,
        FireSuppressantAgent,
    }

    public enum HoseConnectionState : byte
    {
        Disconnected,
        Connecting,
        Connected,
        Invalid,
    }

    public readonly struct FluidContact
    {
        public uint Tick { get; }
        public ulong EmitterId { get; }
        public ulong ReceiverId { get; }
        public int ReceiverSubId { get; }
        public FluidType FluidType { get; }
        public float NormalizedDose { get; }
        public Vector3 WorldPoint { get; }
        public Vector3 Normal { get; }
        public float Pressure01 { get; }
        public float PhysicalImpulse01 { get; }

        public FluidContact(
            uint tick,
            ulong emitterId,
            ulong receiverId,
            int receiverSubId,
            FluidType fluidType,
            float normalizedDose,
            Vector3 worldPoint,
            Vector3 normal,
            float pressure01,
            float physicalImpulse01)
        {
            Tick = tick;
            EmitterId = emitterId;
            ReceiverId = receiverId;
            ReceiverSubId = receiverSubId;
            FluidType = fluidType;
            NormalizedDose = normalizedDose;
            WorldPoint = worldPoint;
            Normal = normal;
            Pressure01 = pressure01;
            PhysicalImpulse01 = physicalImpulse01;
        }
    }

    public readonly struct HoseTelemetry
    {
        public uint Tick { get; }
        public ulong SourceId { get; }
        public float Pressure01 { get; }
        public Vector3 RecoilVector { get; }
        public Vector3 RecoilApplicationPoint { get; }
        public HoseConnectionState ConnectionState { get; }
        public bool HasFiniteState { get; }

        public HoseTelemetry(
            uint tick,
            ulong sourceId,
            float pressure01,
            Vector3 recoilVector,
            Vector3 recoilApplicationPoint,
            HoseConnectionState connectionState)
        {
            Tick = tick;
            SourceId = sourceId;
            Pressure01 = pressure01;
            RecoilVector = recoilVector;
            RecoilApplicationPoint = recoilApplicationPoint;
            ConnectionState = connectionState;
            HasFiniteState = IsFinite(pressure01) &&
                             IsFinite(recoilVector) &&
                             IsFinite(recoilApplicationPoint);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        }
    }

    public readonly struct HoseSegmentState
    {
        public uint Tick { get; }
        public int SegmentIndex { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
        public Vector3 LinearVelocity { get; }
        public Vector3 AngularVelocity { get; }
        public bool IsKinematic { get; }
        public bool HasFiniteState { get; }

        public HoseSegmentState(
            uint tick,
            int segmentIndex,
            Vector3 position,
            Quaternion rotation,
            Vector3 linearVelocity,
            Vector3 angularVelocity,
            bool isKinematic)
        {
            Tick = tick;
            SegmentIndex = segmentIndex;
            Position = position;
            Rotation = rotation;
            LinearVelocity = linearVelocity;
            AngularVelocity = angularVelocity;
            IsKinematic = isKinematic;
            HasFiniteState = IsFinite(position) &&
                             IsFinite(rotation) &&
                             IsFinite(linearVelocity) &&
                             IsFinite(angularVelocity);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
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
    }

    public interface IFluidEmitter
    {
        void EmitGameplayFluid(in PhysicsTickContext context);
    }

    public interface IFluidReceiver
    {
        ulong StableId { get; }
        void ReceiveFluid(in FluidContact contact);
    }

    public interface IFluidForceReceiver : IExternalForceReceiver
    {
        int PhysicsBodyId { get; }
    }

    public interface IHosePressureSource
    {
        float CurrentPressure01 { get; }
        float TargetPressure01 { get; }
        HoseConnectionState ConnectionState { get; }

        void SetTargetPressure(float pressure01);
    }

    public interface IHoseNozzle
    {
        ulong StableId { get; }
        Rigidbody NozzleBody { get; }
        Transform Outlet { get; }
        float CurrentPressure01 { get; }
    }

    public interface IHoseChainStateSource
    {
        int SegmentCount { get; }
        bool TryCopySegmentStates(HoseSegmentState[] destination, out int count);
    }
}
