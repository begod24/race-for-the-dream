using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PitLaneDreams.Render
{
    /// <summary>
    /// The game's look: light pixelation (3D rendered at a lower scale and upscaled nearest-neighbour; the UI stays
    /// sharp) plus a gentle post stack (tonemapping, contrast, bloom on lights, vignette). Picked in Settings.
    /// </summary>
    public static class RenderStyle
    {
        public static readonly string[] PixelNames = { "OFF", "LIGHT", "RETRO" };
        static readonly float[] Scales = { 1f, 0.5f, 0.34f };

        public static int PixelLevel
        {
            get => PlayerPrefs.GetInt("pld.pixel", 1);
            set => PlayerPrefs.SetInt("pld.pixel", Mathf.Clamp(value, 0, 2));
        }

        static Volume _volume;

        public static void Apply(Camera cam)
        {
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.renderScale = Scales[PixelLevel];
                urp.upscalingFilter = PixelLevel == 0 ? UpscalingFilterSelection.Auto : UpscalingFilterSelection.Point;
                urp.msaaSampleCount = PixelLevel == 0 ? 4 : 1;
            }
            if (cam)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                data.renderPostProcessing = true;
                data.antialiasing = PixelLevel == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.None;
            }
            EnsureVolume();
        }

        static void EnsureVolume()
        {
            if (_volume) return;
            var go = new GameObject("PLD_PostFX");
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tone = profile.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.Neutral);
            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.Override(14f);
            color.saturation.Override(6f);
            color.postExposure.Override(0.15f);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.6f);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.22f);
            vignette.smoothness.Override(0.45f);
            _volume.sharedProfile = profile;
        }

        /// <summary>Darker, foggier, desaturated sky light while it rains.</summary>
        public static void SetWeather(float rain, Light sun, Color baseFog, float baseSun)
        {
            if (sun) sun.intensity = Mathf.Lerp(baseSun, baseSun * 0.45f, rain);
            RenderSettings.fogColor = Color.Lerp(baseFog, new Color(0.42f, 0.45f, 0.5f), rain);
            RenderSettings.fogEndDistance = Mathf.Lerp(1800f, 650f, rain);
            RenderSettings.ambientIntensity = Mathf.Lerp(1f, 0.75f, rain);
        }
    }
}
