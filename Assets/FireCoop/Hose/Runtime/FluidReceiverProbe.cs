using FireCoop.Core.Hose;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class FluidReceiverProbe : MonoBehaviour, IFluidReceiver
    {
        [SerializeField]
        private ulong stableId = 1UL;

        public ulong StableId => stableId;
        public int ContactCount { get; private set; }
        public float AccumulatedDose { get; private set; }
        public FluidContact LastContact { get; private set; }

        public void Configure(ulong receiverStableId)
        {
            stableId = receiverStableId != 0UL ? receiverStableId : 1UL;
            ResetMeasurements();
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            if (contact.ReceiverId != stableId ||
                !PhysicsMath.IsFinite(contact.NormalizedDose) ||
                contact.NormalizedDose <= 0f)
            {
                return;
            }

            LastContact = contact;
            ContactCount++;
            AccumulatedDose = Mathf.Clamp01(
                AccumulatedDose + Mathf.Clamp01(contact.NormalizedDose));
        }

        public void ResetMeasurements()
        {
            ContactCount = 0;
            AccumulatedDose = 0f;
            LastContact = default;
        }

        private void OnValidate()
        {
            if (stableId == 0UL)
            {
                stableId = 1UL;
            }
        }
    }
}
