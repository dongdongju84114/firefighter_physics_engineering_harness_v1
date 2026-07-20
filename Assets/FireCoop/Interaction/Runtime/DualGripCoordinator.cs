using System.Collections.Generic;
using FireCoop.Core.Interaction;
using FireCoop.Core.Physics;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Interaction
{
    [DisallowMultipleComponent]
    public sealed class DualGripCoordinator : MonoBehaviour, IPhysicsTickable
    {
        public const ulong StaticWorldConstraintGroupId = ulong.MaxValue;

        private readonly HandGripController[] controllers = new HandGripController[2];
        private readonly List<Joint> jointBuffer = new List<Joint>(32);

        [SerializeField]
        private PhysicsTickCoordinator tickCoordinator;

        [SerializeField]
        private MonoBehaviour diagnosticsSinkSource;

        [SerializeField]
        private int stableRegistrationId;

        private IPhysicsDiagnosticsSink diagnosticsSink;
        private HandGripController pendingPromotion;
        private ulong pendingPromotionGroup;
        private uint pendingPromotionTick;
        private uint transactionEpoch;

        public int TickOrder => 490;
        public uint TransactionEpoch => transactionEpoch;
        public bool HasPendingPromotion => pendingPromotion != null;

        private void Awake()
        {
            diagnosticsSink = diagnosticsSinkSource as IPhysicsDiagnosticsSink;
        }

        private void OnEnable()
        {
            if (tickCoordinator == null)
            {
                tickCoordinator = PhysicsTickCoordinator.Instance;
            }

            RegisterWithTickCoordinator();
        }

        private void OnDisable()
        {
            if (tickCoordinator != null && tickCoordinator.HasSimulationAuthority)
            {
                for (var i = 0; i < controllers.Length; i++)
                {
                    controllers[i]?.TryExecuteLifecycleTeardown(GripReleaseReason.Disabled);
                }
            }

            tickCoordinator?.Unregister(this);
            pendingPromotion = null;
            pendingPromotionGroup = 0UL;
            pendingPromotionTick = 0U;
        }

        public void Configure(
            PhysicsTickCoordinator coordinator,
            IPhysicsDiagnosticsSink sink,
            int registrationId = 0)
        {
            if (isActiveAndEnabled)
            {
                tickCoordinator?.Unregister(this);
            }

            tickCoordinator = coordinator;
            diagnosticsSink = sink;
            diagnosticsSinkSource = sink as MonoBehaviour;
            stableRegistrationId = registrationId;
            if (isActiveAndEnabled)
            {
                RegisterWithTickCoordinator();
            }
        }

        public bool Register(HandGripController controller)
        {
            if (controller == null || !isActiveAndEnabled)
            {
                return false;
            }

            var index = (int)controller.Hand;
            if (index < 0 || index >= controllers.Length)
            {
                return false;
            }

            var existing = controllers[index];
            if (existing != null && existing != controller)
            {
                Report(
                    controller.GetInstanceID(),
                    0U,
                    PhysicsDiagnosticSeverity.Error,
                    "GRIP_DUPLICATE_HAND_CONTROLLER");
                return false;
            }

            controllers[index] = controller;
            return true;
        }

        public bool IsControllerRegistered(HandGripController controller)
        {
            if (controller == null)
            {
                return false;
            }

            var index = (int)controller.Hand;
            return isActiveAndEnabled &&
                   index >= 0 &&
                   index < controllers.Length &&
                   controllers[index] == controller;
        }

        public void Unregister(HandGripController controller)
        {
            if (controller == null)
            {
                return;
            }

            for (var i = 0; i < controllers.Length; i++)
            {
                if (controllers[i] == controller)
                {
                    controllers[i] = null;
                }
            }

            if (pendingPromotion == controller)
            {
                CancelPromotion();
            }
        }

        public GripState ResolveLatchRole(
            HandGripController requester,
            in GripCandidate candidate)
        {
            return ResolveLatchRole(requester, in candidate, out _);
        }

        public GripState ResolveLatchRole(
            HandGripController requester,
            in GripCandidate candidate,
            out ulong effectiveGroupId)
        {
            var groupId = ResolveGroupId(candidate);
            effectiveGroupId = groupId;
            for (var i = 0; i < controllers.Length; i++)
            {
                var other = controllers[i];
                if (other == null || other == requester || !other.IsLatched)
                {
                    continue;
                }

                if (other.ActiveConstraintGroupId == groupId ||
                    AreBodiesDirectlyConnected(
                        other.ActiveCandidate.ConnectedBody,
                        candidate.ConnectedBody))
                {
                    effectiveGroupId = other.ActiveConstraintGroupId;
                    return GripState.LatchedSecondary;
                }
            }

            return GripState.LatchedPrimary;
        }

        public void NotifyReleased(
            HandGripController released,
            GripState previousRole,
            ulong groupId,
            uint tick)
        {
            if (pendingPromotion == released)
            {
                CancelPromotion();
            }

            if (previousRole != GripState.LatchedPrimary || groupId == 0UL)
            {
                return;
            }

            var secondary = FindSecondary(released, groupId);
            if (secondary == null)
            {
                return;
            }

            pendingPromotion = secondary;
            pendingPromotionGroup = groupId;
            pendingPromotionTick = unchecked(tick + 1U);
        }

        public int CountHardPrimary(ulong groupId)
        {
            var count = 0;
            for (var i = 0; i < controllers.Length; i++)
            {
                var controller = controllers[i];
                if (controller != null &&
                    controller.State == GripState.LatchedPrimary &&
                    controller.ActiveConstraintGroupId == groupId)
                {
                    count++;
                }
            }

            return count;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority)
            {
                return;
            }

            if (pendingPromotion == null)
            {
                return;
            }

            if (!HasReached(context.Tick, pendingPromotionTick))
            {
                return;
            }

            var promotion = pendingPromotion;
            var groupId = pendingPromotionGroup;
            CancelPromotion();
            if (promotion == null ||
                !promotion.IsLatched ||
                promotion.State != GripState.LatchedSecondary ||
                promotion.ActiveConstraintGroupId != groupId ||
                !promotion.CanPromoteToPrimary)
            {
                return;
            }

            if (CountHardPrimary(groupId) != 0)
            {
                Report(
                    promotion.GetInstanceID(),
                    context.Tick,
                    PhysicsDiagnosticSeverity.Error,
                    "GRIP_PROMOTION_PRIMARY_EXISTS");
                return;
            }

            transactionEpoch = unchecked(transactionEpoch + 1U);
            if (transactionEpoch == 0U)
            {
                transactionEpoch = 1U;
            }

            promotion.TryPromoteToPrimary(in context, transactionEpoch);
        }

        public static ulong ResolveGroupId(in GripCandidate candidate)
        {
            if (candidate.IsStaticWorld)
            {
                return StaticWorldConstraintGroupId;
            }

            return candidate.ConstraintGroupId != 0UL
                ? candidate.ConstraintGroupId
                : candidate.StableTargetId;
        }

        private HandGripController FindSecondary(
            HandGripController released,
            ulong groupId)
        {
            for (var i = 0; i < controllers.Length; i++)
            {
                var controller = controllers[i];
                if (controller != null &&
                    controller != released &&
                    controller.State == GripState.LatchedSecondary &&
                    controller.ActiveConstraintGroupId == groupId)
                {
                    return controller;
                }
            }

            return null;
        }

        private void CancelPromotion()
        {
            pendingPromotion = null;
            pendingPromotionGroup = 0UL;
            pendingPromotionTick = 0U;
        }

        private bool AreBodiesDirectlyConnected(Rigidbody first, Rigidbody second)
        {
            if (first == null || second == null)
            {
                return false;
            }

            if (first == second)
            {
                return true;
            }

            return HasJointTo(first, second) || HasJointTo(second, first);
        }

        private bool HasJointTo(Rigidbody source, Rigidbody target)
        {
            jointBuffer.Clear();
            source.GetComponents(jointBuffer);
            for (var i = 0; i < jointBuffer.Count; i++)
            {
                var joint = jointBuffer[i];
                if (joint != null && joint.connectedBody == target)
                {
                    jointBuffer.Clear();
                    return true;
                }
            }

            jointBuffer.Clear();
            return false;
        }

        private void RegisterWithTickCoordinator()
        {
            if (tickCoordinator == null ||
                tickCoordinator.Register(this, ResolveRegistrationId()))
            {
                return;
            }

            Report(
                GetInstanceID(),
                tickCoordinator.SimulationTick,
                PhysicsDiagnosticSeverity.HardFailure,
                "GRIP_COORDINATOR_REGISTRATION_FAILED");
        }

        private int ResolveRegistrationId()
        {
            return stableRegistrationId != 0 ? stableRegistrationId : GetInstanceID();
        }

        private void Report(
            int sourceId,
            uint tick,
            PhysicsDiagnosticSeverity severity,
            string code)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(sourceId, tick, severity, code);
            diagnosticsSink.Report(in sample);
        }

        private static bool HasReached(uint current, uint target)
        {
            return unchecked((int)(current - target)) >= 0;
        }
    }
}
