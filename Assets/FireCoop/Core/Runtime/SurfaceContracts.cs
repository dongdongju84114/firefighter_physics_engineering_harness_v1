using FireCoop.Core.Hose;
using UnityEngine;

namespace FireCoop.Core.Surface
{
    public enum SurfaceState : byte
    {
        Dry,
        Damp,
        Wet,
        Saturated,
    }

    public readonly struct WetnessDose
    {
        public uint Tick { get; }
        public ulong EmitterId { get; }
        public FluidType FluidType { get; }
        public float Amount { get; }

        public WetnessDose(FluidType fluidType, float amount)
            : this(0U, 0UL, fluidType, amount)
        {
        }

        public WetnessDose(
            uint tick,
            ulong emitterId,
            FluidType fluidType,
            float amount)
        {
            Tick = tick;
            EmitterId = emitterId;
            FluidType = fluidType;
            Amount = amount;
        }

        public static WetnessDose FromFluidContact(in FluidContact contact)
        {
            return new WetnessDose(
                contact.Tick,
                contact.EmitterId,
                contact.FluidType,
                contact.NormalizedDose);
        }
    }

    public readonly struct SurfaceWetnessState
    {
        public uint Tick { get; }
        public ulong StableId { get; }
        public float Wetness01 { get; }
        public SurfaceState State { get; }
        public bool StateChanged { get; }
        public bool ReplicationChanged { get; }
        public bool Accepted { get; }
        public bool HasFiniteState { get; }

        public SurfaceWetnessState(
            float wetness01,
            SurfaceState state,
            bool stateChanged,
            bool replicationChanged)
            : this(
                0U,
                0UL,
                wetness01,
                state,
                stateChanged,
                replicationChanged,
                true)
        {
        }

        public SurfaceWetnessState(
            uint tick,
            float wetness01,
            SurfaceState state,
            bool stateChanged,
            bool replicationChanged,
            bool accepted = true)
            : this(
                tick,
                0UL,
                wetness01,
                state,
                stateChanged,
                replicationChanged,
                accepted)
        {
        }

        public SurfaceWetnessState(
            uint tick,
            ulong stableId,
            float wetness01,
            SurfaceState state,
            bool stateChanged,
            bool replicationChanged,
            bool accepted = true)
        {
            Tick = tick;
            StableId = stableId;
            Wetness01 = wetness01;
            State = state;
            StateChanged = stateChanged;
            ReplicationChanged = replicationChanged;
            Accepted = accepted;
            HasFiniteState = IsFinite(wetness01) &&
                             wetness01 >= 0f &&
                             wetness01 <= 1f &&
                             IsValidState(state);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsValidState(SurfaceState value)
        {
            return value == SurfaceState.Dry ||
                   value == SurfaceState.Damp ||
                   value == SurfaceState.Wet ||
                   value == SurfaceState.Saturated;
        }
    }

    public readonly struct SurfaceTelemetry
    {
        public uint Tick { get; }
        public ulong StableId { get; }
        public float Wetness01 { get; }
        public SurfaceState State { get; }
        public int CurrentSharedMaterialId { get; }
        public int MaterialAssignmentCount { get; }
        public float DoseAccumulator { get; }
        public uint LastAuthorityMutationTick { get; }
        public bool ReplicationDirty { get; }
        public int StateTransitionCount { get; }
        public int RejectedDoseCount { get; }
        public int NonAuthorityMutationCount { get; }
        public bool HasFiniteState { get; }

        public SurfaceTelemetry(
            uint tick,
            ulong stableId,
            float wetness01,
            SurfaceState state,
            int currentSharedMaterialId,
            int materialAssignmentCount,
            float doseAccumulator,
            uint lastAuthorityMutationTick,
            bool replicationDirty,
            int stateTransitionCount,
            int rejectedDoseCount,
            int nonAuthorityMutationCount)
        {
            Tick = tick;
            StableId = stableId;
            Wetness01 = wetness01;
            State = state;
            CurrentSharedMaterialId = currentSharedMaterialId;
            MaterialAssignmentCount = materialAssignmentCount;
            DoseAccumulator = doseAccumulator;
            LastAuthorityMutationTick = lastAuthorityMutationTick;
            ReplicationDirty = replicationDirty;
            StateTransitionCount = stateTransitionCount;
            RejectedDoseCount = rejectedDoseCount;
            NonAuthorityMutationCount = nonAuthorityMutationCount;
            HasFiniteState = IsFinite(wetness01) &&
                             wetness01 >= 0f &&
                             wetness01 <= 1f &&
                             IsFinite(doseAccumulator) &&
                             doseAccumulator >= 0f &&
                             IsValidState(state);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsValidState(SurfaceState value)
        {
            return value == SurfaceState.Dry ||
                   value == SurfaceState.Damp ||
                   value == SurfaceState.Wet ||
                   value == SurfaceState.Saturated;
        }
    }

    public interface IWettableSurface : IFluidReceiver
    {
        ulong StableId { get; }
        float Wetness01 { get; }
        SurfaceState State { get; }
        SurfaceTelemetry Telemetry { get; }
        bool TryApplyReplicatedState(in SurfaceWetnessState state);
    }

    public interface ISurfaceFrictionStrategy
    {
        bool IsSupported { get; }
        bool IsInitialized { get; }
        int MaterialAssignmentCount { get; }
        int CurrentMaterialId { get; }

        void Initialize(Collider collider);
        void ApplyState(SurfaceState state, float wetness01);
        void RestoreOriginal();
    }
}
