using FireCoop.Core.Physics;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollBalanceController : MonoBehaviour, IPhysicsTickable
    {
        [SerializeField]
        private int tickOrder = 200;

        [SerializeField]
        private Rigidbody pelvis;

        [SerializeField]
        private Rigidbody chest;

        [SerializeField]
        private RagdollTuningProfile profile;

        private IGroundContactSource groundContact;
        private Vector3 desiredUp = Vector3.up;
        private PhysicsTickCoordinator coordinator;
        private bool registered;

        public int TickOrder => tickOrder;

        private void Awake()
        {
            coordinator ??= PhysicsTickCoordinator.Instance;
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
        }

        public void Configure(
            Rigidbody pelvisBody,
            Rigidbody chestBody,
            RagdollTuningProfile tuningProfile,
            IGroundContactSource groundContactSource,
            PhysicsTickCoordinator tickCoordinator = null)
        {
            pelvis = pelvisBody;
            chest = chestBody;
            profile = tuningProfile;
            groundContact = groundContactSource;
            coordinator = tickCoordinator ?? coordinator ?? PhysicsTickCoordinator.Instance;
            TryRegister();
        }

        public void SetDesiredUp(Vector3 value)
        {
            if (PhysicsMath.IsFinite(value) && value.sqrMagnitude > 0.000001f)
            {
                desiredUp = value.normalized;
            }
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority || pelvis == null || profile == null)
            {
                return;
            }

            var airborneMultiplier = groundContact != null && groundContact.IsGrounded ? 1f : 0.2f;
            ApplyBalanceTorque(pelvis, airborneMultiplier);
            if (chest != null)
            {
                ApplyBalanceTorque(chest, airborneMultiplier * 0.5f);
            }
        }

        private void ApplyBalanceTorque(Rigidbody body, float multiplier)
        {
            var currentUp = body.rotation * Vector3.up;
            var correctionAxis = Vector3.Cross(currentUp, desiredUp);
            var torque = correctionAxis * profile.BalanceStrength -
                         body.angularVelocity * profile.BalanceDamping;
            torque = Vector3.ClampMagnitude(torque, profile.MaximumBalanceTorque) * multiplier;
            body.AddTorque(torque, ForceMode.Acceleration);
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
