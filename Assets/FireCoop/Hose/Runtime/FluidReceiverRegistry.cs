using System;
using System.Collections.Generic;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class FluidReceiverRegistry : MonoBehaviour
    {
        private readonly struct ColliderEntry
        {
            public FluidReceiverBinding Binding { get; }
            public int ColliderIndex { get; }
            public ulong ReceiverId { get; }

            public ColliderEntry(
                FluidReceiverBinding binding,
                int colliderIndex,
                ulong receiverId)
            {
                Binding = binding;
                ColliderIndex = colliderIndex;
                ReceiverId = receiverId;
            }
        }

        private static FluidReceiverRegistry instance;

        private readonly Dictionary<int, ColliderEntry> colliderEntries =
            new Dictionary<int, ColliderEntry>(128);
        private readonly Dictionary<ulong, FluidReceiverBinding> receiverEntries =
            new Dictionary<ulong, FluidReceiverBinding>(64);

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        private IPhysicsDiagnosticsSink diagnosticsSink;

        public static event Action<FluidReceiverRegistry> RegistryAvailable;

        public static FluidReceiverRegistry Instance => instance;
        public int ReceiverCount => receiverEntries.Count;
        public int ColliderCount => colliderEntries.Count;
        public int DuplicateReceiverRejectCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            RegistryAvailable = null;
        }

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            if (instance != null && instance != this)
            {
                Debug.LogError(
                    "[FluidReceiverRegistry] Only one registry may exist per world.",
                    this);
                enabled = false;
                return;
            }

            instance = this;
        }

        private void OnEnable()
        {
            if (instance != null && instance != this)
            {
                Debug.LogError(
                    "[FluidReceiverRegistry] Only one registry may exist per world.",
                    this);
                enabled = false;
                return;
            }

            instance = this;
            NotifyRegistryAvailable(this);
        }

        private void OnDisable()
        {
            foreach (var entry in receiverEntries)
            {
                if (entry.Value != null)
                {
                    entry.Value.NotifyRegistryShutdown(this);
                }
            }

            colliderEntries.Clear();
            receiverEntries.Clear();
            if (instance == this)
            {
                instance = null;
            }
        }

        public void ConfigureDiagnostics(IPhysicsDiagnosticsSink sink)
        {
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
        }

        public bool Register(FluidReceiverBinding binding)
        {
            if (!isActiveAndEnabled ||
                binding == null ||
                binding.Receiver == null ||
                binding.ReceiverSource == null ||
                !binding.ReceiverSource.isActiveAndEnabled ||
                (binding.IsRegistered &&
                 (binding.RegisteredRegistry != this ||
                  binding.RegisteredStableId != binding.Receiver.StableId)) ||
                binding.Receiver.StableId == 0UL)
            {
                return false;
            }

            var stableId = binding.Receiver.StableId;
            if (receiverEntries.TryGetValue(stableId, out var existing))
            {
                if (existing == binding)
                {
                    binding.NotifyRegistered(this, stableId);
                    return true;
                }

                DuplicateReceiverRejectCount++;
                Report(
                    binding.GetInstanceID(),
                    PhysicsDiagnosticSeverity.HardFailure,
                    "FLUID_RECEIVER_DUPLICATE_STABLE_ID",
                    stableId);
                return false;
            }

            var receiverColliders = binding.Colliders;
            if (receiverColliders == null || receiverColliders.Length == 0)
            {
                return false;
            }

            for (var i = 0; i < receiverColliders.Length; i++)
            {
                var receiverCollider = receiverColliders[i];
                if (receiverCollider == null)
                {
                    return false;
                }

                var colliderId = receiverCollider.GetInstanceID();
                if (colliderEntries.ContainsKey(colliderId))
                {
                    return false;
                }

                for (var previous = 0; previous < i; previous++)
                {
                    if (receiverColliders[previous] != null &&
                        receiverColliders[previous].GetInstanceID() == colliderId)
                    {
                        return false;
                    }
                }
            }

            receiverEntries[stableId] = binding;
            for (var i = 0; i < receiverColliders.Length; i++)
            {
                colliderEntries.Add(
                    receiverColliders[i].GetInstanceID(),
                    new ColliderEntry(binding, i, stableId));
            }

            binding.NotifyRegistered(this, stableId);
            return true;
        }

        public void Unregister(FluidReceiverBinding binding)
        {
            if (binding == null)
            {
                return;
            }

            var registeredStableId = binding.RegisteredStableId;
            if (registeredStableId != 0UL &&
                receiverEntries.TryGetValue(registeredStableId, out var existing) &&
                existing == binding)
            {
                receiverEntries.Remove(registeredStableId);
            }

            var receiverColliders = binding.Colliders;
            if (receiverColliders == null)
            {
                binding.NotifyUnregistered(this);
                return;
            }

            for (var i = 0; i < receiverColliders.Length; i++)
            {
                var receiverCollider = receiverColliders[i];
                if (receiverCollider != null)
                {
                    var colliderId = receiverCollider.GetInstanceID();
                    if (colliderEntries.TryGetValue(colliderId, out var entry) &&
                        entry.Binding == binding)
                    {
                        colliderEntries.Remove(colliderId);
                    }
                }
            }

            binding.NotifyUnregistered(this);
        }

        public bool TryResolve(
            Collider collider,
            out IFluidReceiver receiver,
            out ulong receiverId,
            out int receiverSubId)
        {
            receiver = null;
            receiverId = 0UL;
            receiverSubId = 0;
            if (collider == null)
            {
                return false;
            }

            var colliderId = collider.GetInstanceID();
            if (!colliderEntries.TryGetValue(colliderId, out var entry))
            {
                return false;
            }

            if (entry.Binding == null)
            {
                colliderEntries.Remove(colliderId);
                if (receiverEntries.TryGetValue(entry.ReceiverId, out var staleBinding) &&
                    staleBinding == null)
                {
                    receiverEntries.Remove(entry.ReceiverId);
                }

                return false;
            }

            if (entry.Binding.ReceiverSource == null)
            {
                Unregister(entry.Binding);
                return false;
            }

            if (!entry.Binding.ReceiverSource.isActiveAndEnabled)
            {
                return false;
            }

            receiver = entry.Binding.Receiver;
            if (receiver == null || receiver.StableId != entry.ReceiverId)
            {
                Unregister(entry.Binding);
                return false;
            }

            receiverId = entry.ReceiverId;
            receiverSubId = entry.Binding.GetSubId(entry.ColliderIndex);
            return true;
        }

        private static void NotifyRegistryAvailable(FluidReceiverRegistry availableRegistry)
        {
            var handlers = RegistryAvailable?.GetInvocationList();
            if (handlers == null)
            {
                return;
            }

            for (var i = 0; i < handlers.Length; i++)
            {
                try
                {
                    ((Action<FluidReceiverRegistry>)handlers[i])(availableRegistry);
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception, availableRegistry);
                }
            }
        }

        private void Report(
            int sourceId,
            PhysicsDiagnosticSeverity severity,
            string code,
            ulong value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                sourceId,
                0U,
                severity,
                code,
                value <= float.MaxValue ? (float)value : float.MaxValue);
            diagnosticsSink.Report(in sample);
        }
    }
}
