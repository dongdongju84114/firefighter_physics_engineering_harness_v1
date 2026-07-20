using FireCoop.Core.Hose;
using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class HoseChainSplinePresenter : MonoBehaviour
    {
        [SerializeField]
        private HoseChainController stateSource;

        [SerializeField]
        private LineRenderer lineRenderer;

        [SerializeField]
        [Range(2, 8)]
        private int samplesPerSegment = 4;

        private readonly HoseSegmentState[] stateBuffer =
            new HoseSegmentState[HoseProfile.MaximumHoseSegmentCount];

        public HoseChainController StateSource => stateSource;
        public LineRenderer LineRenderer => lineRenderer;

        private void OnEnable()
        {
            RenderNow();
        }

        private void OnDisable()
        {
            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }
        }

        private void LateUpdate()
        {
            RenderNow();
        }

        private void OnValidate()
        {
            samplesPerSegment = Mathf.Clamp(samplesPerSegment, 2, 8);
        }

        public void Configure(
            HoseChainController source,
            LineRenderer renderer,
            int samplesPerPhysicsSegment = 4)
        {
            stateSource = source;
            lineRenderer = renderer;
            samplesPerSegment = Mathf.Clamp(samplesPerPhysicsSegment, 2, 8);
            if (isActiveAndEnabled)
            {
                RenderNow();
            }
        }

        public bool RenderNow()
        {
            if (lineRenderer == null ||
                stateSource == null ||
                !stateSource.TryCopySegmentStates(stateBuffer, out var count) ||
                count < 2)
            {
                if (lineRenderer != null)
                {
                    lineRenderer.enabled = false;
                }

                return false;
            }

            var outputCount = (count - 1) * samplesPerSegment + 1;
            lineRenderer.positionCount = outputCount;
            var outputIndex = 0;
            for (var segmentIndex = 0; segmentIndex < count - 1; segmentIndex++)
            {
                var p0 = stateBuffer[Mathf.Max(0, segmentIndex - 1)].Position;
                var p1 = stateBuffer[segmentIndex].Position;
                var p2 = stateBuffer[segmentIndex + 1].Position;
                var p3 = stateBuffer[Mathf.Min(count - 1, segmentIndex + 2)].Position;
                for (var sampleIndex = 0;
                     sampleIndex < samplesPerSegment;
                     sampleIndex++)
                {
                    var t = sampleIndex / (float)samplesPerSegment;
                    lineRenderer.SetPosition(
                        outputIndex++,
                        EvaluateCatmullRom(p0, p1, p2, p3, t));
                }
            }

            lineRenderer.SetPosition(outputIndex, stateBuffer[count - 1].Position);
            lineRenderer.enabled = true;
            return true;
        }

        private static Vector3 EvaluateCatmullRom(
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Vector3 p3,
            float t)
        {
            var t2 = t * t;
            var t3 = t2 * t;
            return 0.5f * (
                2f * p1 +
                (-p0 + p2) * t +
                (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }
    }
}
