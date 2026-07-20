using System;
using System.Collections.Generic;
using FireCoop.Core.Physics;
using UnityEngine;

namespace FireCoop.Physics
{
    public sealed class PhysicsForceQueue : MonoBehaviour, IExternalForceReceiver, IPhysicsTickable
    {
        private readonly struct DeduplicationToken : IEquatable<DeduplicationToken>
        {
            private readonly int sourceId;
            private readonly int bodyId;
            private readonly uint tick;
            private readonly int key;

            public DeduplicationToken(in PhysicsForceRequest request)
            {
                sourceId = request.SourceId;
                bodyId = request.BodyId;
                tick = request.Tick;
                key = request.DeduplicationKey;
            }

            public bool Equals(DeduplicationToken other)
            {
                return sourceId == other.sourceId &&
                       bodyId == other.bodyId &&
                       tick == other.tick &&
                       key == other.key;
            }

            public override bool Equals(object obj)
            {
                return obj is DeduplicationToken other && Equals(other);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    var hash = sourceId;
                    hash = (hash * 397) ^ bodyId;
                    hash = (hash * 397) ^ (int)tick;
                    hash = (hash * 397) ^ key;
                    return hash;
                }
            }
        }

        private const uint MaximumRequestAgeTicks = 2;
        private const int DefaultCapacity = 128;
        private static PhysicsForceQueue instance;

        [SerializeField]
        private int tickOrder = 10000;

        [SerializeField]
        private int capacity = DefaultCapacity;

        private readonly Dictionary<int, Rigidbody> bodies = new Dictionary<int, Rigidbody>(32);
        private readonly HashSet<DeduplicationToken> deduplicationTokens = new HashSet<DeduplicationToken>();
        private PhysicsForceRequest[] requests;
        private IPhysicsAuthority authority;
        private PhysicsTickCoordinator coordinator;
        private int requestCount;
        private bool registered;

        public static PhysicsForceQueue Instance => instance;
        public int TickOrder => tickOrder;
        public int PendingCount => requestCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Debug.LogError("[PhysicsForceQueue] Only one force queue may exist per world.", this);
                enabled = false;
                return;
            }

            instance = this;
            EnsureCapacity();
            authority ??= PhysicsTickCoordinator.Instance;
            coordinator ??= authority as PhysicsTickCoordinator;
        }

        private void OnEnable()
        {
            TryRegister();
        }

        private void OnDisable()
        {
            if (registered && coordinator != null)
            {
                coordinator.Unregister(this);
            }

            registered = false;
            requestCount = 0;
            deduplicationTokens.Clear();
        }

        private void OnDestroy()
        {
            bodies.Clear();
            if (instance == this)
            {
                instance = null;
            }
        }

        public void Initialize(IPhysicsAuthority physicsAuthority, int requestedCapacity = DefaultCapacity)
        {
            authority = physicsAuthority ?? throw new ArgumentNullException(nameof(physicsAuthority));
            coordinator = physicsAuthority as PhysicsTickCoordinator;
            capacity = Mathf.Max(1, requestedCapacity);
            requests = new PhysicsForceRequest[capacity];
            requestCount = 0;
            deduplicationTokens.Clear();
            TryRegister();
        }

        public bool RegisterBody(int stableBodyId, Rigidbody body)
        {
            if (stableBodyId == 0 || body == null || bodies.ContainsKey(stableBodyId))
            {
                return false;
            }

            bodies.Add(stableBodyId, body);
            return true;
        }

        public bool UnregisterBody(int stableBodyId, Rigidbody body)
        {
            if (!bodies.TryGetValue(stableBodyId, out var registered) || registered != body)
            {
                return false;
            }

            return bodies.Remove(stableBodyId);
        }

        public bool TryQueueForce(in PhysicsForceRequest request)
        {
            EnsureCapacity();

            if (authority == null || !authority.HasSimulationAuthority)
            {
                return false;
            }

            if (!bodies.TryGetValue(request.BodyId, out var body) || body == null)
            {
                return false;
            }

            if (!PhysicsMath.IsFinite(request.Force) ||
                !PhysicsMath.IsFinite(request.MagnitudeCap) ||
                request.MagnitudeCap <= 0f ||
                request.Force.sqrMagnitude > request.MagnitudeCap * request.MagnitudeCap)
            {
                return false;
            }

            if (request.HasWorldPoint && !PhysicsMath.IsFinite(request.WorldPoint))
            {
                return false;
            }

            var currentTick = authority.SimulationTick;
            if (request.Tick > currentTick + 1 || currentTick - request.Tick > MaximumRequestAgeTicks)
            {
                return false;
            }

            if (request.DeduplicationKey != 0)
            {
                var token = new DeduplicationToken(in request);
                if (!deduplicationTokens.Add(token))
                {
                    return false;
                }
            }

            if (requestCount >= requests.Length)
            {
                return false;
            }

            requests[requestCount++] = request;
            return true;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority)
            {
                ClearPending();
                return;
            }

            for (var i = 0; i < requestCount; i++)
            {
                var request = requests[i];
                if (!bodies.TryGetValue(request.BodyId, out var body) || body == null)
                {
                    continue;
                }

                if (request.HasWorldPoint)
                {
                    body.AddForceAtPosition(request.Force, request.WorldPoint, request.ForceMode);
                }
                else
                {
                    body.AddForce(request.Force, request.ForceMode);
                }
            }

            ClearPending();
        }

        private void EnsureCapacity()
        {
            if (requests == null || requests.Length != Mathf.Max(1, capacity))
            {
                requests = new PhysicsForceRequest[Mathf.Max(1, capacity)];
            }
        }

        private void ClearPending()
        {
            requestCount = 0;
            deduplicationTokens.Clear();
        }

        private void TryRegister()
        {
            if (registered || coordinator == null)
            {
                return;
            }

            registered = coordinator.Register(this, GetInstanceID());
        }
    }
}
