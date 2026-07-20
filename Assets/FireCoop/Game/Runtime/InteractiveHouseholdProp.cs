using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Hose;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Game
{
    public enum HouseholdPropSize : byte
    {
        Small,
        Medium,
        Heavy,
    }

    [DisallowMultipleComponent]
    public sealed class InteractiveHouseholdProp : MonoBehaviour,
        IFluidReceiver
    {
        private const float SmallWaterImpulse = 0.19f;
        private const float MediumWaterImpulse = 2.2f;
        private const float HeavyWaterImpulse = 0.045f;
        private const float RecoveryHeight = -5f;

        private Rigidbody body;
        private Collider[] propColliders = System.Array.Empty<Collider>();
        private PhysicsForceQueue forceQueue;
        private FluidReceiverBinding receiverBinding;
        private Collider ignoredCarrierCollider;
        private Transform waterEmitterOutlet;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private bool bodyRegistered;
        private bool activated;

        public ulong StableId { get; private set; }
        public int PhysicsBodyId { get; private set; }
        public string DisplayName { get; private set; } = "HOUSEHOLD PROP";
        public HouseholdPropSize Size { get; private set; }
        public bool IsHeavy => Size == HouseholdPropSize.Heavy;
        public bool CanThrow => Size != HouseholdPropSize.Heavy;
        public bool IsCarried { get; private set; }
        public int WaterHitCount { get; private set; }
        public int AcceptedWaterImpulseCount { get; private set; }
        public int OccludedWaterRejectCount { get; private set; }
        public int ThrowCount { get; private set; }
        public float LastWaterImpulse { get; private set; }
        public Vector3 SpawnPosition => spawnPosition;
        public Quaternion SpawnRotation => spawnRotation;
        public float SpawnSupportHeight { get; private set; }
        public Rigidbody Body => body;
        public Vector3 InteractionPoint => body != null
            ? body.worldCenterOfMass
            : transform.position;
        public bool NeedsRecovery => !IsCarried &&
                                     (transform.position.y < RecoveryHeight ||
                                      !IsFinite(transform.position));

        public void ConfigureDefinition(
            ulong stableId,
            string displayName,
            HouseholdPropSize size,
            Rigidbody propBody,
            Collider[] colliders,
            float supportHeight)
        {
            StableId = stableId;
            PhysicsBodyId = unchecked(22000 + (int)(stableId % 10000UL));
            DisplayName = string.IsNullOrWhiteSpace(displayName)
                ? "HOUSEHOLD PROP"
                : displayName;
            Size = size;
            body = propBody;
            propColliders = colliders ?? System.Array.Empty<Collider>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            SpawnSupportHeight = supportHeight;
        }

        public bool Activate(
            FluidReceiverRegistry registry,
            PhysicsForceQueue queue,
            Transform emitterOutlet)
        {
            if (activated ||
                StableId == 0UL ||
                PhysicsBodyId == 0 ||
                body == null ||
                propColliders.Length == 0 ||
                registry == null ||
                queue == null ||
                emitterOutlet == null)
            {
                return false;
            }

            forceQueue = queue;
            waterEmitterOutlet = emitterOutlet;
            bodyRegistered = forceQueue.RegisterBody(PhysicsBodyId, body);
            if (!bodyRegistered)
            {
                forceQueue = null;
                return false;
            }

            receiverBinding = gameObject.AddComponent<FluidReceiverBinding>();
            var subIds = new int[propColliders.Length];
            for (var i = 0; i < subIds.Length; i++)
            {
                subIds[i] = i + 1;
            }

            receiverBinding.Configure(this, propColliders, subIds, registry);
            if (!receiverBinding.IsRegistered)
            {
                forceQueue.UnregisterBody(PhysicsBodyId, body);
                bodyRegistered = false;
                forceQueue = null;
                return false;
            }

            activated = true;
            return true;
        }

        public bool BeginCarry(Collider carrierCollider)
        {
            if (!activated || IsCarried || body == null)
            {
                return false;
            }

            ignoredCarrierCollider = carrierCollider;
            SetCarrierCollisionIgnored(true);
            IsCarried = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.useGravity = false;
            return true;
        }

        public void MoveCarried(Vector3 worldPosition, Quaternion worldRotation)
        {
            if (!IsCarried || body == null)
            {
                return;
            }

            body.MovePosition(worldPosition);
            body.MoveRotation(worldRotation);
        }

        public void Release(Vector3 velocity)
        {
            if (!IsCarried || body == null)
            {
                return;
            }

            IsCarried = false;
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = IsFinite(velocity) ? velocity : Vector3.zero;
            body.angularVelocity = CanThrow
                ? new Vector3(0.5f, 2.4f, -0.4f)
                : Vector3.zero;
            if (velocity.sqrMagnitude > 0.01f)
            {
                ThrowCount++;
            }

            SetCarrierCollisionIgnored(false);
            ignoredCarrierCollider = null;
            body.WakeUp();
        }

        public void ResetProp()
        {
            if (body == null)
            {
                return;
            }

            if (IsCarried)
            {
                Release(Vector3.zero);
            }

            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.isKinematic = true;
            body.useGravity = false;
            body.position = spawnPosition;
            body.rotation = spawnRotation;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            body.isKinematic = false;
            body.useGravity = true;
            body.Sleep();
            WaterHitCount = 0;
            AcceptedWaterImpulseCount = 0;
            OccludedWaterRejectCount = 0;
            ThrowCount = 0;
            LastWaterImpulse = 0f;
        }

        public void ReceiveFluid(in FluidContact contact)
        {
            WaterHitCount++;
            if (!activated || IsCarried || body == null || body.isKinematic)
            {
                return;
            }

            if (!HasClearWaterPath(contact.WorldPoint))
            {
                OccludedWaterRejectCount++;
                return;
            }

            var normal = contact.Normal.sqrMagnitude > 0.0001f
                ? contact.Normal.normalized
                : Vector3.back;
            var impulse = GetWaterImpulse() * Mathf.Clamp01(contact.Pressure01);
            LastWaterImpulse = impulse;
            if (impulse <= 0f)
            {
                return;
            }

            var request = new PhysicsForceRequest(
                PhysicsBodyId,
                unchecked((int)contact.EmitterId),
                contact.Tick,
                ForceMode.Impulse,
                PhysicsForceCategory.Impact,
                -normal * impulse,
                contact.WorldPoint,
                impulse,
                contact.ReceiverSubId);
            if (TryQueueForce(in request))
            {
                AcceptedWaterImpulseCount++;
            }
        }

        public bool TryQueueForce(in PhysicsForceRequest request)
        {
            return activated &&
                   !IsCarried &&
                   request.BodyId == PhysicsBodyId &&
                   forceQueue != null &&
                   forceQueue.TryQueueForce(in request);
        }

        private void OnDisable()
        {
            if (IsCarried)
            {
                Release(Vector3.zero);
            }

            if (bodyRegistered && forceQueue != null && body != null)
            {
                forceQueue.UnregisterBody(PhysicsBodyId, body);
            }

            bodyRegistered = false;
            activated = false;
            forceQueue = null;
            waterEmitterOutlet = null;
        }

        private float GetWaterImpulse()
        {
            return Size switch
            {
                HouseholdPropSize.Small => SmallWaterImpulse,
                HouseholdPropSize.Medium => MediumWaterImpulse,
                _ => HeavyWaterImpulse,
            };
        }

        private bool HasClearWaterPath(Vector3 contactPoint)
        {
            if (waterEmitterOutlet == null)
            {
                return false;
            }

            var origin = waterEmitterOutlet.position +
                         waterEmitterOutlet.forward * 0.025f;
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

            for (var i = 0; i < propColliders.Length; i++)
            {
                if (propColliders[i] == firstHit.collider)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetCarrierCollisionIgnored(bool ignored)
        {
            if (ignoredCarrierCollider == null)
            {
                return;
            }

            for (var i = 0; i < propColliders.Length; i++)
            {
                var propCollider = propColliders[i];
                if (propCollider != null)
                {
                    UnityEngine.Physics.IgnoreCollision(
                        propCollider,
                        ignoredCarrierCollider,
                        ignored);
                }
            }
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
}
