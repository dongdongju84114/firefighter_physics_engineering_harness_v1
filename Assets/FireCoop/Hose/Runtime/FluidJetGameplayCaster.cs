using System;
using FireCoop.Core.Hose;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Hose
{
    public readonly struct FluidJetPresentationSample
    {
        public uint Tick { get; }
        public ulong EmitterId { get; }
        public Vector3 Origin { get; }
        public Vector3 Direction { get; }
        public float Range { get; }
        public float Pressure01 { get; }
        public int ReceiverCount { get; }

        public FluidJetPresentationSample(
            uint tick,
            ulong emitterId,
            Vector3 origin,
            Vector3 direction,
            float range,
            float pressure01,
            int receiverCount)
        {
            Tick = tick;
            EmitterId = emitterId;
            Origin = origin;
            Direction = direction;
            Range = range;
            Pressure01 = pressure01;
            ReceiverCount = receiverCount;
        }
    }

    [DisallowMultipleComponent]
    public sealed class FluidJetGameplayCaster : MonoBehaviour,
        IFluidEmitter,
        IPhysicsTickable,
        IPhysicsAuthorityTransitionListener
    {
        private struct ReceiverHit
        {
            public IFluidReceiver Receiver;
            public MonoBehaviour ReceiverObject;
            public ulong ReceiverId;
            public int ReceiverSubId;
            public float Distance;
            public Vector3 Point;
            public Vector3 Normal;
        }

        [SerializeField]
        private HoseNozzle nozzle;

        [SerializeField]
        private HoseProfile profile;

        [SerializeField]
        private FluidReceiverRegistry receiverRegistry;

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private FluidType fluidType = FluidType.Water;

        [SerializeField]
        private int stableRegistrationId;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private RaycastHit[] castHits = Array.Empty<RaycastHit>();
        private ReceiverHit[] receiverHits = Array.Empty<ReceiverHit>();
        private bool registered;
        private bool presentationActive;
        private bool authorityLossQueued;
        private int receiverHitCount;

        public event Action<FluidJetPresentationSample> PresentationSampleProduced;

        public int TickOrder => 620;
        public int CastCount { get; private set; }
        public int DispatchCount { get; private set; }
        public int OverflowCount { get; private set; }
        public int PresentationEventCount { get; private set; }
        public int LastReceiverCount { get; private set; }
        public bool RequiresAuthorityLossTick => presentationActive;
        public bool IsAuthorityStateClean => !presentationActive;

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            receiverRegistry ??= FluidReceiverRegistry.Instance;
            EnsureBuffers();
        }

        private void OnEnable()
        {
            tickCoordinator ??= PhysicsTickCoordinator.Instance;
            receiverRegistry ??= FluidReceiverRegistry.Instance;
            EnsureBuffers();
            RegisterWithCoordinator();
        }

        private void OnDisable()
        {
            PublishInactivePresentation(
                tickCoordinator != null ? tickCoordinator.SimulationTick : 0U);
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
            }

            registered = false;
            authorityLossQueued = false;
            ClearReceiverHits();
        }

        public void Configure(
            HoseNozzle hoseNozzle,
            HoseProfile hoseProfile,
            FluidReceiverRegistry registry,
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            FluidType emittedFluidType,
            int registrationId)
        {
            PublishInactivePresentation(
                tickCoordinator != null ? tickCoordinator.SimulationTick : 0U);
            if (registered && tickCoordinator != null)
            {
                tickCoordinator.Unregister(this);
                registered = false;
            }

            nozzle = hoseNozzle;
            profile = hoseProfile;
            receiverRegistry = registry;
            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            fluidType = emittedFluidType;
            stableRegistrationId = registrationId;
            authorityLossQueued = false;
            EnsureBuffers();
            if (isActiveAndEnabled)
            {
                RegisterWithCoordinator();
            }
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority)
            {
                PublishInactivePresentation(context.Tick);
                return;
            }

            EmitGameplayFluid(in context);
        }

        public void QueueAuthorityLossCleanup()
        {
            authorityLossQueued = true;
        }

        public void ExecuteAuthorityLossCleanup(in PhysicsTickContext context)
        {
            if (!authorityLossQueued || !context.HasSimulationAuthority)
            {
                return;
            }

            PublishInactivePresentation(context.Tick);
            authorityLossQueued = false;
        }

        public void CancelAuthorityLossCleanup()
        {
            authorityLossQueued = false;
        }

        public void EmitGameplayFluid(in PhysicsTickContext context)
        {
            LastReceiverCount = 0;
            if (!context.HasSimulationAuthority ||
                profile == null ||
                receiverRegistry == null ||
                nozzle == null ||
                !nozzle.ValidateDynamicState(true))
            {
                PublishInactivePresentation(context.Tick);
                return;
            }

            var pressure = nozzle.CurrentPressure01;
            if (!PhysicsMath.IsFinite(pressure) || pressure <= 0f)
            {
                PublishInactivePresentation(context.Tick);
                return;
            }

            pressure = Mathf.Clamp01(pressure);
            var outlet = nozzle.Outlet;
            var direction = DeterministicHoseWobble.ApplyToDirection(
                outlet.forward,
                outlet.up,
                context.Tick,
                nozzle.StableId,
                profile.WobbleSeed,
                context.DeltaTime,
                profile.WobbleFrequencyHz,
                profile.WobbleAmplitudeDegrees);
            var origin = outlet.position;
            if (!PhysicsMath.IsFinite(origin) ||
                !PhysicsMath.IsFinite(direction) ||
                direction.sqrMagnitude < 0.999f)
            {
                Report(
                    context.Tick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "FLUID_JET_DIRECTION_NON_FINITE",
                    0f);
                PublishInactivePresentation(context.Tick);
                return;
            }

            EnsureBuffers();
            receiverHitCount = 0;
            var substeps = profile.CastSubstepCount;
            var segmentLength = profile.CastRange / substeps;
            for (var substep = 0; substep < substeps; substep++)
            {
                var segmentOrigin = origin + direction * (segmentLength * substep);
                var hitCount = UnityEngine.Physics.SphereCastNonAlloc(
                    segmentOrigin,
                    profile.CastRadius,
                    direction,
                    castHits,
                    segmentLength,
                    profile.QueryLayerMask,
                    QueryTriggerInteraction.Ignore);
                CastCount++;
                if (hitCount >= castHits.Length)
                {
                    OverflowCount++;
                    ClearReceiverHits();
                    Report(
                        context.Tick,
                        PhysicsDiagnosticSeverity.Error,
                        "FLUID_JET_CAST_BUFFER_OVERFLOW",
                        hitCount);
                    PublishInactivePresentation(context.Tick);
                    return;
                }

                for (var hitIndex = 0; hitIndex < hitCount; hitIndex++)
                {
                    var hit = castHits[hitIndex];
                    if (!receiverRegistry.TryResolve(
                            hit.collider,
                            out var receiver,
                            out var receiverId,
                            out var receiverSubId))
                    {
                        continue;
                    }

                    var totalDistance = segmentLength * substep + hit.distance;
                    if (!AddOrMergeReceiver(
                            receiver,
                            receiverId,
                            receiverSubId,
                            totalDistance,
                            hit.point,
                            hit.normal))
                    {
                        OverflowCount++;
                        ClearReceiverHits();
                        Report(
                            context.Tick,
                            PhysicsDiagnosticSeverity.Error,
                            "FLUID_JET_RECEIVER_BUFFER_OVERFLOW",
                            receiverHitCount);
                        PublishInactivePresentation(context.Tick);
                        return;
                    }
                }
            }

            SortReceiverHits();
            var dispatchLimit = Mathf.Min(
                receiverHitCount,
                profile.MaximumReceiversPerTick);
            var normalizedDose = Mathf.Clamp01(
                profile.DosePerSecond *
                profile.MaximumFlow *
                pressure *
                context.DeltaTime);
            var impulseMagnitude = Mathf.Max(0f, profile.PhysicalHitImpulse * pressure);
            var deliveredReceiverCount = 0;
            for (var i = 0; i < dispatchLimit; i++)
            {
                ref var receiverHit = ref receiverHits[i];
                if (receiverHit.ReceiverObject == null ||
                    !receiverHit.ReceiverObject.isActiveAndEnabled)
                {
                    continue;
                }

                var contact = new FluidContact(
                    context.Tick,
                    nozzle.StableId,
                    receiverHit.ReceiverId,
                    receiverHit.ReceiverSubId,
                    fluidType,
                    normalizedDose,
                    receiverHit.Point,
                    receiverHit.Normal,
                    pressure,
                    profile.PhysicalHitImpulse > 0f
                        ? Mathf.Clamp01(impulseMagnitude / profile.PhysicalHitImpulse)
                        : 0f);
                try
                {
                    receiverHit.Receiver.ReceiveFluid(in contact);
                    DispatchCount++;
                    deliveredReceiverCount++;
                }
                catch (Exception)
                {
                    Report(
                        context.Tick,
                        PhysicsDiagnosticSeverity.Error,
                        "FLUID_RECEIVER_DISPATCH_EXCEPTION",
                        receiverHit.ReceiverId <= float.MaxValue
                            ? (float)receiverHit.ReceiverId
                            : float.MaxValue);
                    continue;
                }

                if (receiverHit.ReceiverObject == null ||
                    !receiverHit.ReceiverObject.isActiveAndEnabled)
                {
                    continue;
                }

                QueueOptionalPhysicalImpulse(
                    receiverHit.Receiver,
                    in contact,
                    direction,
                    impulseMagnitude);
            }

            LastReceiverCount = deliveredReceiverCount;
            presentationActive = true;
            PublishPresentationSample(
                new FluidJetPresentationSample(
                    context.Tick,
                    nozzle.StableId,
                    origin,
                    direction,
                    profile.CastRange,
                    pressure,
                    deliveredReceiverCount));
            ClearReceiverHits();
        }

        private void PublishInactivePresentation(uint tick)
        {
            if (!presentationActive)
            {
                return;
            }

            presentationActive = false;
            var outlet = nozzle != null ? nozzle.Outlet : null;
            var origin = outlet != null && PhysicsMath.IsFinite(outlet.position)
                ? outlet.position
                : Vector3.zero;
            var direction = outlet != null && PhysicsMath.IsFinite(outlet.forward)
                ? outlet.forward
                : Vector3.forward;
            PublishPresentationSample(
                new FluidJetPresentationSample(
                    tick,
                    nozzle != null ? nozzle.StableId : 0UL,
                    origin,
                    direction,
                    profile != null ? profile.CastRange : 0f,
                    0f,
                    0));
        }

        private bool AddOrMergeReceiver(
            IFluidReceiver receiver,
            ulong receiverId,
            int receiverSubId,
            float distance,
            Vector3 point,
            Vector3 normal)
        {
            for (var i = 0; i < receiverHitCount; i++)
            {
                if (receiverHits[i].ReceiverId != receiverId)
                {
                    continue;
                }

                if (distance < receiverHits[i].Distance ||
                    (Mathf.Approximately(distance, receiverHits[i].Distance) &&
                     receiverSubId < receiverHits[i].ReceiverSubId))
                {
                    receiverHits[i].ReceiverSubId = receiverSubId;
                    receiverHits[i].Distance = distance;
                    receiverHits[i].Point = point;
                    receiverHits[i].Normal = normal;
                }

                return true;
            }

            if (receiverHitCount >= receiverHits.Length)
            {
                return false;
            }

            receiverHits[receiverHitCount++] = new ReceiverHit
            {
                Receiver = receiver,
                ReceiverObject = receiver as MonoBehaviour,
                ReceiverId = receiverId,
                ReceiverSubId = receiverSubId,
                Distance = distance,
                Point = point,
                Normal = normal,
            };
            return true;
        }

        private void SortReceiverHits()
        {
            for (var i = 1; i < receiverHitCount; i++)
            {
                var value = receiverHits[i];
                var destination = i - 1;
                while (destination >= 0 && ComesBefore(in value, in receiverHits[destination]))
                {
                    receiverHits[destination + 1] = receiverHits[destination];
                    destination--;
                }

                receiverHits[destination + 1] = value;
            }
        }

        private static bool ComesBefore(in ReceiverHit candidate, in ReceiverHit existing)
        {
            var distance = candidate.Distance.CompareTo(existing.Distance);
            if (distance != 0)
            {
                return distance < 0;
            }

            var receiver = candidate.ReceiverId.CompareTo(existing.ReceiverId);
            return receiver != 0
                ? receiver < 0
                : candidate.ReceiverSubId < existing.ReceiverSubId;
        }

        private void QueueOptionalPhysicalImpulse(
            IFluidReceiver receiver,
            in FluidContact contact,
            Vector3 direction,
            float impulseMagnitude)
        {
            if (impulseMagnitude <= 0f || receiver is not IFluidForceReceiver forceReceiver)
            {
                return;
            }

            try
            {
                var request = new PhysicsForceRequest(
                    forceReceiver.PhysicsBodyId,
                    nozzle.RecoilSourceId,
                    contact.Tick,
                    ForceMode.Impulse,
                    PhysicsForceCategory.Impact,
                    direction * impulseMagnitude,
                    contact.WorldPoint,
                    impulseMagnitude,
                    contact.ReceiverSubId);
                forceReceiver.TryQueueForce(in request);
            }
            catch (Exception)
            {
                Report(
                    contact.Tick,
                    PhysicsDiagnosticSeverity.Error,
                    "FLUID_RECEIVER_IMPULSE_EXCEPTION",
                    contact.ReceiverId <= float.MaxValue
                        ? (float)contact.ReceiverId
                        : float.MaxValue);
            }
        }

        private void PublishPresentationSample(in FluidJetPresentationSample sample)
        {
            var handlers = PresentationSampleProduced;
            if (handlers == null)
            {
                return;
            }

            try
            {
                handlers.Invoke(sample);
                PresentationEventCount++;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
        }

        private void EnsureBuffers()
        {
            if (profile == null)
            {
                return;
            }

            if (castHits == null || castHits.Length != profile.CastBufferCapacity)
            {
                castHits = new RaycastHit[profile.CastBufferCapacity];
            }

            var receiverCapacity = profile.CastBufferCapacity * profile.CastSubstepCount;
            if (receiverHits == null || receiverHits.Length != receiverCapacity)
            {
                receiverHits = new ReceiverHit[receiverCapacity];
            }
        }

        private void ClearReceiverHits()
        {
            for (var i = 0; i < receiverHitCount; i++)
            {
                receiverHits[i] = default;
            }

            receiverHitCount = 0;
        }

        private void RegisterWithCoordinator()
        {
            if (registered || tickCoordinator == null)
            {
                return;
            }

            var registrationId = stableRegistrationId != 0
                ? stableRegistrationId
                : GetInstanceID();
            registered = tickCoordinator.Register(this, registrationId);
            if (!registered)
            {
                Report(
                    tickCoordinator.SimulationTick,
                    PhysicsDiagnosticSeverity.HardFailure,
                    "FLUID_JET_REGISTRATION_FAILED",
                    registrationId);
            }
        }

        private void Report(
            uint tick,
            PhysicsDiagnosticSeverity severity,
            string code,
            float value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                GetInstanceID(),
                tick,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }
    }
}
