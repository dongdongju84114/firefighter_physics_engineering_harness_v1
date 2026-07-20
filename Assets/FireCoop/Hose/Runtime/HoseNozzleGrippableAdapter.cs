using FireCoop.Interaction;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseNozzleGrippableAdapter : MonoBehaviour
    {
        [SerializeField]
        private HoseNozzle nozzle;

        [SerializeField]
        private GrippableBody grippableBody;

        public GrippableBody GrippableBody => grippableBody;

        public void Configure(HoseNozzle hoseNozzle, GrippableBody grippable)
        {
            nozzle = hoseNozzle;
            grippableBody = grippable;
        }

        public bool ValidateConfiguration(out string errorCode)
        {
            errorCode = string.Empty;
            if (nozzle == null)
            {
                errorCode = "HOSE_GRIPPABLE_NOZZLE_MISSING";
            }
            else if (grippableBody == null || nozzle.GrippableBody != grippableBody)
            {
                errorCode = "HOSE_GRIPPABLE_BODY_MISSING";
            }
            else if (grippableBody.StableId == 0UL ||
                     grippableBody.StableId != nozzle.StableId)
            {
                errorCode = "HOSE_GRIPPABLE_STABLE_ID_MISMATCH";
            }
            else if (grippableBody.Body != nozzle.NozzleBody)
            {
                errorCode = "HOSE_GRIPPABLE_RIGIDBODY_MISMATCH";
            }
            else if (grippableBody.Colliders == null || grippableBody.Colliders.Count == 0)
            {
                errorCode = "HOSE_GRIPPABLE_COLLIDER_MISSING";
            }

            return errorCode.Length == 0;
        }
    }
}
