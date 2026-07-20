using System;
using FireCoop.Core.Physics;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    [Serializable]
    public sealed class DiscreteMaterialFrictionStrategy : ISurfaceFrictionStrategy
    {
        [SerializeField]
        private SurfaceMaterialSet materialSet;

        [NonSerialized]
        private Collider targetCollider;

        [NonSerialized]
        private PhysicsMaterial originalMaterial;

        [NonSerialized]
        private IPhysicsDiagnosticsSink diagnosticsSink;

        [NonSerialized]
        private int sourceId;

        [NonSerialized]
        private SurfaceState lastAppliedState;

        [NonSerialized]
        private bool hasAppliedState;

        [NonSerialized]
        private bool initialized;

        [NonSerialized]
        private int dryBaselineHash;

        [NonSerialized]
        private int dampBaselineHash;

        [NonSerialized]
        private int wetBaselineHash;

        [NonSerialized]
        private int saturatedBaselineHash;

        [NonSerialized]
        private int agentBaselineHash;

        public bool IsSupported => true;
        public bool IsInitialized => initialized;
        public int MaterialAssignmentCount { get; private set; }
        public int CurrentMaterialId =>
            targetCollider != null && targetCollider.sharedMaterial != null
                ? targetCollider.sharedMaterial.GetInstanceID()
                : 0;
        public Collider TargetCollider => targetCollider;
        public PhysicsMaterial OriginalMaterial => originalMaterial;
        public SurfaceMaterialSet MaterialSet => materialSet;
        public bool HasAppliedState => hasAppliedState;
        public SurfaceState LastAppliedState => lastAppliedState;

        public void Configure(
            SurfaceMaterialSet materials,
            IPhysicsDiagnosticsSink sink = null,
            int diagnosticSourceId = 0)
        {
            RestoreOriginal();
            materialSet = materials;
            diagnosticsSink = sink;
            sourceId = diagnosticSourceId;
            MaterialAssignmentCount = 0;
        }

        public void ConfigureForTests(
            SurfaceMaterialSet materials,
            IPhysicsDiagnosticsSink sink = null,
            int diagnosticSourceId = 0)
        {
            Configure(materials, sink, diagnosticSourceId);
        }

        public void Initialize(Collider collider)
        {
            TryInitialize(collider);
        }

        public bool TryInitialize(Collider collider)
        {
            if (initialized && targetCollider == collider)
            {
                return true;
            }

            RestoreOriginal();
            if (collider == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_FRICTION_COLLIDER_MISSING",
                    0f);
                return false;
            }

            if (materialSet == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    "SURFACE_FRICTION_MATERIAL_SET_INVALID",
                    0f);
                return false;
            }

            if (!materialSet.IsValid(out var diagnosticCode))
            {
                Report(
                    PhysicsDiagnosticSeverity.HardFailure,
                    diagnosticCode,
                    0f);
                return false;
            }

            targetCollider = collider;
            originalMaterial = collider.sharedMaterial;
            CaptureMaterialBaselines();
            hasAppliedState = false;
            lastAppliedState = SurfaceState.Dry;
            initialized = true;
            return true;
        }

        public void ApplyState(SurfaceState state, float wetness01)
        {
            TryApplyState(state, wetness01);
        }

        public bool TryApplyState(SurfaceState state, float wetness01)
        {
            if (!initialized || targetCollider == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_FRICTION_NOT_INITIALIZED",
                    0f);
                return false;
            }

            if (!IsValidState(state) ||
                !IsFinite(wetness01) ||
                wetness01 < 0f ||
                wetness01 > 1f)
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_FRICTION_STATE_INVALID",
                    wetness01);
                return false;
            }

            if (hasAppliedState && lastAppliedState == state)
            {
                return true;
            }

            var targetMaterial = materialSet.GetMaterial(state);
            if (targetMaterial == null)
            {
                Report(
                    PhysicsDiagnosticSeverity.Error,
                    "SURFACE_FRICTION_TARGET_MATERIAL_MISSING",
                    (byte)state);
                return false;
            }

            if (targetCollider.sharedMaterial != targetMaterial)
            {
                targetCollider.sharedMaterial = targetMaterial;
                MaterialAssignmentCount++;
            }

            lastAppliedState = state;
            hasAppliedState = true;
            return true;
        }

        public void RestoreOriginal()
        {
            if (!initialized)
            {
                return;
            }

            if (targetCollider != null &&
                targetCollider.sharedMaterial != originalMaterial)
            {
                targetCollider.sharedMaterial = originalMaterial;
                MaterialAssignmentCount++;
            }

            initialized = false;
            hasAppliedState = false;
            targetCollider = null;
            originalMaterial = null;
        }

        public bool HasSharedAssetMutation()
        {
            if (materialSet == null)
            {
                return false;
            }

            return dryBaselineHash != ComputeMaterialHash(materialSet.DryMaterial) ||
                   dampBaselineHash != ComputeMaterialHash(materialSet.DampMaterial) ||
                   wetBaselineHash != ComputeMaterialHash(materialSet.WetMaterial) ||
                   saturatedBaselineHash !=
                   ComputeMaterialHash(materialSet.SaturatedMaterial) ||
                   agentBaselineHash != ComputeMaterialHash(materialSet.AgentMaterial);
        }

        public bool HasUnexpectedRuntimeMaterial()
        {
            if (!initialized || targetCollider == null)
            {
                return false;
            }

            var current = targetCollider.sharedMaterial;
            if (!hasAppliedState)
            {
                return current != originalMaterial;
            }

            var expected = materialSet != null
                ? materialSet.GetMaterial(lastAppliedState)
                : null;
            return current != expected;
        }

        private void CaptureMaterialBaselines()
        {
            dryBaselineHash = ComputeMaterialHash(materialSet.DryMaterial);
            dampBaselineHash = ComputeMaterialHash(materialSet.DampMaterial);
            wetBaselineHash = ComputeMaterialHash(materialSet.WetMaterial);
            saturatedBaselineHash = ComputeMaterialHash(materialSet.SaturatedMaterial);
            agentBaselineHash = ComputeMaterialHash(materialSet.AgentMaterial);
        }

        private static int ComputeMaterialHash(PhysicsMaterial material)
        {
            if (material == null)
            {
                return 0;
            }

            unchecked
            {
                var hash = material.GetInstanceID();
                hash = hash * 397 ^ material.staticFriction.GetHashCode();
                hash = hash * 397 ^ material.dynamicFriction.GetHashCode();
                hash = hash * 397 ^ material.bounciness.GetHashCode();
                hash = hash * 397 ^ (int)material.frictionCombine;
                hash = hash * 397 ^ (int)material.bounceCombine;
                return hash;
            }
        }

        private void Report(
            PhysicsDiagnosticSeverity severity,
            string code,
            float value)
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                sourceId,
                0U,
                severity,
                code,
                value);
            diagnosticsSink.Report(in sample);
        }

        private static bool IsValidState(SurfaceState value)
        {
            return value == SurfaceState.Dry ||
                   value == SurfaceState.Damp ||
                   value == SurfaceState.Wet ||
                   value == SurfaceState.Saturated;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
