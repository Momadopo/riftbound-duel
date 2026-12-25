using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Riftbound
{
    /// <summary>
    /// Runtime global post-processing volume: neutral filmic tonemapping, bloom for the rift and VFX glow,
    /// a golden-hour grade (warm highlights, teal-leaning shadows), gentle vignette, and a brief chromatic
    /// punch on confirmed hits. No depth of field or motion blur, so gameplay stays crisp.
    /// </summary>
    internal sealed class DuelPostFX
    {
        private const float Exposure = 0.3f;
        private const float BaseVignette = 0.26f;
        private readonly GameObject holder;
        private readonly VolumeProfile profile;
        private readonly ColorAdjustments color;
        private readonly Vignette vignette;
        private readonly ChromaticAberration chroma;
        private readonly Bloom bloom;
        private float kick;

        public DuelPostFX(Transform parent)
        {
            holder = new GameObject("Post-processing volume", typeof(Volume));
            holder.transform.SetParent(parent, false);
            var volume = holder.GetComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;
            volume.weight = 1f;
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Gate of the Rift grade";

            var tonemap = profile.Add<Tonemapping>();
            tonemap.mode.Override(TonemappingMode.Neutral);

            bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.62f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1f, 0.93f, 0.86f));
            bloom.clamp.Override(40f);
            bloom.highQualityFiltering.Override(false);

            color = profile.Add<ColorAdjustments>();
            color.postExposure.Override(Exposure);
            color.contrast.Override(14f);
            color.saturation.Override(10f);
            color.colorFilter.Override(new Color(1f, 0.985f, 0.965f));

            var balance = profile.Add<WhiteBalance>();
            balance.temperature.Override(5f);
            balance.tint.Override(2f);

            var tones = profile.Add<ShadowsMidtonesHighlights>();
            tones.shadows.Override(new Vector4(0.93f, 0.99f, 1.07f, -0.02f));
            tones.midtones.Override(new Vector4(1.01f, 1f, 0.98f, 0f));
            tones.highlights.Override(new Vector4(1.06f, 1.0f, 0.92f, 0.02f));

            vignette = profile.Add<Vignette>();
            vignette.color.Override(new Color(0.03f, 0.04f, 0.09f));
            vignette.intensity.Override(BaseVignette);
            vignette.smoothness.Override(0.45f);
            vignette.rounded.Override(false);

            chroma = profile.Add<ChromaticAberration>();
            chroma.intensity.Override(0f);

            volume.sharedProfile = profile;
        }

        /// <summary>Brief impact punch; decays in <see cref="Tick"/>.</summary>
        public void Kick(float amount) => kick = Mathf.Clamp01(Mathf.Max(kick, amount));

        public void Tick(float dt)
        {
            if (kick <= 0f && chroma.intensity.value <= 0f)
                return;
            kick = Mathf.Max(0f, kick - dt * 3.2f);
            float k = kick * kick;
            chroma.intensity.Override(0.55f * k);
            vignette.intensity.Override(BaseVignette + 0.12f * k);
            color.postExposure.Override(Exposure + 0.18f * k);
            bloom.intensity.Override(0.62f + 0.5f * k);
        }

        public void Dispose()
        {
            if (holder != null) Object.Destroy(holder);
            if (profile != null) Object.Destroy(profile);
        }
    }
}
