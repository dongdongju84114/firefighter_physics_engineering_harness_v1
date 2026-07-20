using FireCoop.Core.Hose;
using FireCoop.Surface;
using UnityEngine;

namespace FireCoop.Game
{
    [DisallowMultipleComponent]
    public sealed class OcclusionFilteredFluidReceiver : MonoBehaviour, IFluidReceiver
    {
        private WettableSurface targetSurface;
        private Collider targetCollider;
        private Transform emitterOutlet;

        public ulong StableId => targetSurface != null ? targetSurface.StableId : 0UL;
        public int OccludedContactRejectCount { get; private set; }

        public void Configure(
            WettableSurface surface,
            Collider receiverCollider,
            Transform waterEmitterOutlet)
        {
            targetSurface = surface;
            targetCollider = receiverCollider;
            emitterOutlet = waterEmitterOutlet;
            OccludedContactRejectCount = 0;
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            if (targetSurface == null || contact.ReceiverId != StableId)
            {
                return;
            }

            if (!FluidLineOfSight.HasClearPath(
                    emitterOutlet,
                    targetCollider,
                    contact.WorldPoint))
            {
                OccludedContactRejectCount++;
                return;
            }

            targetSurface.ReceiveFluid(in contact);
        }
    }

    internal static class FluidLineOfSight
    {
        public static bool HasClearPath(
            Transform emitterOutlet,
            Collider receiverCollider,
            Vector3 contactPoint)
        {
            if (emitterOutlet == null || receiverCollider == null)
            {
                return false;
            }

            var origin = emitterOutlet.position + emitterOutlet.forward * 0.025f;
            var direction = contactPoint - origin;
            var distance = direction.magnitude;
            if (distance <= 0.001f)
            {
                return true;
            }

            if (!UnityEngine.Physics.Raycast(
                    origin,
                    direction / distance,
                    out var firstHit,
                    distance + 0.08f,
                    ~0,
                    QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            return firstHit.collider == receiverCollider ||
                   firstHit.collider.transform.IsChildOf(receiverCollider.transform);
        }
    }
}
