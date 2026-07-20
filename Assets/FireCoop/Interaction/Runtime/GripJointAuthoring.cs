using UnityEngine;

namespace FireCoop.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class GripJointAuthoring : MonoBehaviour
    {
        [SerializeField]
        private ConfigurableJoint dedicatedJoint;

        public ConfigurableJoint DedicatedJoint => dedicatedJoint;

        public bool Configure(ConfigurableJoint joint)
        {
            if (joint == null || joint.gameObject != gameObject)
            {
                dedicatedJoint = null;
                return false;
            }

            dedicatedJoint = joint;
            return true;
        }
    }
}
