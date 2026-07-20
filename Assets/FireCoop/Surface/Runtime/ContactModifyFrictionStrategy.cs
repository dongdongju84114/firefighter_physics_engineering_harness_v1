using System;
using FireCoop.Core.Physics;
using FireCoop.Core.Surface;
using UnityEngine;

namespace FireCoop.Surface
{
    /// <summary>
    /// Contact modification intentionally remains disabled for the collider-level MVP.
    /// A future implementation must read an immutable, thread-safe wetness snapshot.
    /// Contact callbacks may execute on worker threads and therefore must not perform
    /// GameObject lookup, GetComponent, managed allocation, ordinary Unity API calls,
    /// or lock-heavy synchronization.
    /// </summary>
    [Serializable]
    public sealed class ContactModifyFrictionStrategy : ISurfaceFrictionStrategy
    {
        [NonSerialized]
        private IPhysicsDiagnosticsSink diagnosticsSink;

        [NonSerialized]
        private int sourceId;

        public bool IsSupported => false;
        public bool IsInitialized => false;
        public bool FallbackRequired => true;
        public int MaterialAssignmentCount => 0;
        public int CurrentMaterialId => 0;

        public void Configure(
            IPhysicsDiagnosticsSink sink = null,
            int diagnosticSourceId = 0)
        {
            diagnosticsSink = sink;
            sourceId = diagnosticSourceId;
        }

        public void ConfigureForTests(
            IPhysicsDiagnosticsSink sink = null,
            int diagnosticSourceId = 0)
        {
            Configure(sink, diagnosticSourceId);
        }

        public void Initialize(Collider collider)
        {
            ReportNotSupported();
        }

        public void ApplyState(SurfaceState state, float wetness01)
        {
            ReportNotSupported();
        }

        public void RestoreOriginal()
        {
        }

        private void ReportNotSupported()
        {
            if (diagnosticsSink == null)
            {
                return;
            }

            var sample = new PhysicsDiagnosticSample(
                sourceId,
                0U,
                PhysicsDiagnosticSeverity.Warning,
                "SURFACE_CONTACT_MODIFICATION_NOT_SUPPORTED",
                0f);
            diagnosticsSink.Report(in sample);
        }
    }
}
