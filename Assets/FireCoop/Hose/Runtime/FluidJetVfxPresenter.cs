using UnityEngine;

namespace FireCoop.Hose
{
    [DisallowMultipleComponent]
    public sealed class FluidJetVfxPresenter : MonoBehaviour
    {
        [SerializeField]
        private FluidJetGameplayCaster gameplayCaster;

        [SerializeField]
        private LineRenderer lineRenderer;

        public int PresentationCount { get; private set; }
        public FluidJetPresentationSample LastSample { get; private set; }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            if (gameplayCaster != null)
            {
                gameplayCaster.PresentationSampleProduced -= HandlePresentationSample;
            }

            if (lineRenderer != null)
            {
                lineRenderer.enabled = false;
            }
        }

        public void Configure(FluidJetGameplayCaster caster, LineRenderer renderer = null)
        {
            if (gameplayCaster != null)
            {
                gameplayCaster.PresentationSampleProduced -= HandlePresentationSample;
            }

            gameplayCaster = caster;
            lineRenderer = renderer;
            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void Subscribe()
        {
            if (gameplayCaster == null)
            {
                return;
            }

            gameplayCaster.PresentationSampleProduced -= HandlePresentationSample;
            gameplayCaster.PresentationSampleProduced += HandlePresentationSample;
        }

        private void HandlePresentationSample(FluidJetPresentationSample sample)
        {
            LastSample = sample;
            PresentationCount++;
            if (lineRenderer == null)
            {
                return;
            }

            lineRenderer.enabled = sample.Pressure01 > 0f;
            lineRenderer.positionCount = 2;
            lineRenderer.SetPosition(0, sample.Origin);
            lineRenderer.SetPosition(1, sample.Origin + sample.Direction * sample.Range);
        }
    }
}
