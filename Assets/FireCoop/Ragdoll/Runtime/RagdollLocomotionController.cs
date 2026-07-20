using FireCoop.Core.Physics;
using FireCoop.Core.Ragdoll;
using FireCoop.Physics;
using UnityEngine;

namespace FireCoop.Ragdoll
{
    public sealed class RagdollLocomotionController : MonoBehaviour, IPhysicsTickable
    {
        [SerializeField]
        private int tickOrder = 300;

        [SerializeField]
        private Rigidbody pelvis;

        [SerializeField]
        private RagdollTuningProfile profile;

        [SerializeField, Min(0f)]
        private float maximumSpeed = 4f;

        private IGroundContactSource groundContact;
        private Vector3 moveIntent;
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
            RagdollTuningProfile tuningProfile,
            IGroundContactSource groundContactSource,
            PhysicsTickCoordinator tickCoordinator = null)
        {
            pelvis = pelvisBody;
            profile = tuningProfile;
            groundContact = groundContactSource;
            coordinator = tickCoordinator ?? coordinator ?? PhysicsTickCoordinator.Instance;
            TryRegister();
        }

        public void SetMoveIntent(Vector3 worldIntent)
        {
            moveIntent = PhysicsMath.IsFinite(worldIntent)
                ? Vector3.ClampMagnitude(Vector3.ProjectOnPlane(worldIntent, Vector3.up), 1f)
                : Vector3.zero;
        }

        public void PhysicsTick(in PhysicsTickContext context)
        {
            if (!context.HasSimulationAuthority || pelvis == null || profile == null)
            {
                return;
            }

            var horizontalVelocity = Vector3.ProjectOnPlane(pelvis.linearVelocity, Vector3.up);
            var targetVelocity = moveIntent * maximumSpeed;
            var force = (targetVelocity - horizontalVelocity) * profile.LocomotionGain;
            force = Vector3.ClampMagnitude(force, profile.MaximumLocomotionForce);
            if (groundContact == null || !groundContact.IsGrounded)
            {
                force *= profile.AirborneControlMultiplier;
            }

            pelvis.AddForce(force, ForceMode.Force);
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
