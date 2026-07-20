using System;
using FireCoop.Core.Hose;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class FluidReceiverBinding : MonoBehaviour
    {
        [SerializeField]
        private MonoBehaviour receiverSource;

        [SerializeField]
        private Collider[] colliders = Array.Empty<Collider>();

        [SerializeField]
        private int[] colliderSubIds = Array.Empty<int>();

        [SerializeField]
        private FluidReceiverRegistry registry;

        private IFluidReceiver receiver;
        private bool registered;
        private ulong registeredStableId;

        public IFluidReceiver Receiver => receiver;
        public MonoBehaviour ReceiverSource => receiverSource;
        public Collider[] Colliders => colliders;
        public int[] ColliderSubIds => colliderSubIds;
        public bool IsRegistered => registered;
        internal ulong RegisteredStableId => registeredStableId;
        internal FluidReceiverRegistry RegisteredRegistry => registry;

        private void Awake()
        {
            receiver = receiverSource as IFluidReceiver;
        }

        private void OnEnable()
        {
            FluidReceiverRegistry.RegistryAvailable -= HandleRegistryAvailable;
            FluidReceiverRegistry.RegistryAvailable += HandleRegistryAvailable;
            receiver = receiverSource as IFluidReceiver;
            if (registry == null || !registry.isActiveAndEnabled)
            {
                registry = FluidReceiverRegistry.Instance;
            }

            Register();
        }

        private void OnDisable()
        {
            FluidReceiverRegistry.RegistryAvailable -= HandleRegistryAvailable;
            if (registered && registry != null)
            {
                registry.Unregister(this);
            }

            registered = false;
            registeredStableId = 0UL;
        }

        public void Configure(
            IFluidReceiver fluidReceiver,
            Collider[] receiverColliders,
            int[] subIds,
            FluidReceiverRegistry receiverRegistry)
        {
            if (registered && registry != null)
            {
                registry.Unregister(this);
            }

            registered = false;
            registeredStableId = 0UL;

            receiver = fluidReceiver;
            receiverSource = fluidReceiver as MonoBehaviour;
            colliders = receiverColliders ?? Array.Empty<Collider>();
            colliderSubIds = subIds ?? Array.Empty<int>();
            registry = receiverRegistry;
            if (isActiveAndEnabled)
            {
                Register();
            }
        }

        public int GetSubId(int colliderIndex)
        {
            return colliderSubIds != null &&
                   colliderIndex >= 0 &&
                   colliderIndex < colliderSubIds.Length
                ? colliderSubIds[colliderIndex]
                : colliderIndex + 1;
        }

        private void Register()
        {
            registered = registry != null &&
                         registry.isActiveAndEnabled &&
                         registry.Register(this);
            registeredStableId = registered && receiver != null
                ? receiver.StableId
                : 0UL;
        }

        private void HandleRegistryAvailable(FluidReceiverRegistry available)
        {
            if (!isActiveAndEnabled ||
                available == null ||
                !available.isActiveAndEnabled)
            {
                return;
            }

            if (available == registry)
            {
                if (!registered)
                {
                    Register();
                }

                return;
            }

            if (registered && registry != null)
            {
                registry.Unregister(this);
            }

            registry = available;
            Register();
        }

        internal void NotifyRegistryShutdown(FluidReceiverRegistry shuttingDownRegistry)
        {
            if (registry != shuttingDownRegistry)
            {
                return;
            }

            registered = false;
            registeredStableId = 0UL;
        }

        internal void NotifyRegistered(
            FluidReceiverRegistry sourceRegistry,
            ulong receiverStableId)
        {
            registry = sourceRegistry;
            registered = sourceRegistry != null && receiverStableId != 0UL;
            registeredStableId = registered ? receiverStableId : 0UL;
        }

        internal void NotifyUnregistered(FluidReceiverRegistry sourceRegistry)
        {
            if (registry != sourceRegistry)
            {
                return;
            }

            registered = false;
            registeredStableId = 0UL;
        }
    }
}
