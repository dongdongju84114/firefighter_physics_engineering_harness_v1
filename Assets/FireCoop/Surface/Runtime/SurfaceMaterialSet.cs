using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    [CreateAssetMenu(fileName = "SurfaceMaterialSet", menuName = "FireCoop/Surface Material Set")]
    public sealed class SurfaceMaterialSet : ScriptableObject
    {
        [SerializeField]
        private PhysicsMaterial dryMaterial;

        [SerializeField]
        private PhysicsMaterial dampMaterial;

        [SerializeField]
        private PhysicsMaterial wetMaterial;

        [SerializeField]
        private PhysicsMaterial saturatedMaterial;

        [SerializeField]
        private PhysicsMaterial agentMaterial;

        public PhysicsMaterial DryMaterial => dryMaterial;
        public PhysicsMaterial DampMaterial => dampMaterial;
        public PhysicsMaterial WetMaterial => wetMaterial;
        public PhysicsMaterial SaturatedMaterial => saturatedMaterial;
        public PhysicsMaterial AgentMaterial => agentMaterial;

        public void Configure(
            PhysicsMaterial dry,
            PhysicsMaterial damp,
            PhysicsMaterial wet,
            PhysicsMaterial saturated,
            PhysicsMaterial agent = null)
        {
            dryMaterial = dry;
            dampMaterial = damp;
            wetMaterial = wet;
            saturatedMaterial = saturated;
            agentMaterial = agent;
        }

        public void ConfigureForTests(
            PhysicsMaterial dry,
            PhysicsMaterial damp,
            PhysicsMaterial wet,
            PhysicsMaterial saturated,
            PhysicsMaterial agent = null)
        {
            Configure(dry, damp, wet, saturated, agent);
        }

        public PhysicsMaterial GetMaterial(SurfaceState state)
        {
            return state switch
            {
                SurfaceState.Dry => dryMaterial,
                SurfaceState.Damp => dampMaterial,
                SurfaceState.Wet => wetMaterial,
                SurfaceState.Saturated => saturatedMaterial,
                _ => null,
            };
        }

        public bool Contains(PhysicsMaterial material)
        {
            return material != null &&
                   (material == dryMaterial ||
                    material == dampMaterial ||
                    material == wetMaterial ||
                    material == saturatedMaterial ||
                    material == agentMaterial);
        }

        public bool IsValid(out string diagnosticCode)
        {
            if (dryMaterial == null)
            {
                diagnosticCode = "SURFACE_DRY_MATERIAL_MISSING";
                return false;
            }

            if (dampMaterial == null)
            {
                diagnosticCode = "SURFACE_DAMP_MATERIAL_MISSING";
                return false;
            }

            if (wetMaterial == null)
            {
                diagnosticCode = "SURFACE_WET_MATERIAL_MISSING";
                return false;
            }

            if (saturatedMaterial == null)
            {
                diagnosticCode = "SURFACE_SATURATED_MATERIAL_MISSING";
                return false;
            }

            diagnosticCode = string.Empty;
            return true;
        }
    }
}
