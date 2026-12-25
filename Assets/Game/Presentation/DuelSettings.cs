using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Riftbound
{
    internal static class DuelSettings
    {
        private const string Prefix = "Riftbound.";
        public static bool Fullscreen { get; private set; }
        public static bool InvertY { get; private set; }
        public static bool Vibration { get; private set; } = true;
        public static int Sensitivity { get; private set; }
        public static int Volume { get; private set; }
        public static float LookScale => Sensitivity / 100f;
        /// <summary>0 = Low, 1 = Medium, 2 = High (default; tuned for 60 FPS at 1080p on a GTX 1650 Ti class GPU).</summary>
        public static int Graphics { get; private set; } = 2;
        public static string GraphicsName => Graphics switch { 2 => "High", 1 => "Medium", _ => "Low" };

        public static void Load()
        {
            Fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", 0) == 1;
            Sensitivity = PlayerPrefs.GetInt(Prefix + "Look", 100);
            InvertY = PlayerPrefs.GetInt(Prefix + "Invert", 0) == 1;
            Vibration = PlayerPrefs.GetInt(Prefix + "Vibration", 1) == 1;
            Volume = PlayerPrefs.GetInt(Prefix + "Volume", 100);
            // First run on an integrated GPU (or one with little VRAM) starts at Medium.
            Graphics = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Graphics", IntegratedGpu ? 1 : 2), 0, 2);
            ApplyGraphics();
            Application.targetFrameRate = PlayerPrefs.GetInt(Prefix + "FPS", 60);
            AudioListener.volume = Volume / 100f;
            if (Fullscreen != Screen.fullScreen) ApplyDisplay();
        }

        public static void ToggleScreen()
        {
            Fullscreen = !Fullscreen;
            ApplyDisplay();
            Save("Fullscreen", Fullscreen ? 1 : 0);
        }

        private static void ApplyDisplay()
        {
            if (Fullscreen)
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
            else
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
        }

        public static void CycleVolume()
        {
            Volume = Volume == 0 ? 100 : Volume - 25;
            AudioListener.volume = Volume / 100f;
            Save("Volume", Volume);
        }

        public static void ToggleInvert()
        {
            InvertY = !InvertY;
            Save("Invert", InvertY ? 1 : 0);
        }

        public static void ToggleVibration()
        {
            Vibration = !Vibration;
            Save("Vibration", Vibration ? 1 : 0);
        }

        public static void CycleLook()
        {
            Sensitivity = Sensitivity >= 175 ? 50 : Sensitivity + 25;
            Save("Look", Sensitivity);
        }

        public static void CycleCap()
        {
            Application.targetFrameRate = Application.targetFrameRate switch { 30 => 60, 60 => 120, _ => 30 };
            Save("FPS", Application.targetFrameRate);
        }

        /// <summary>Applies a graphics tier without saving it (benchmark runs).</summary>
        public static void UseGraphicsForSession(int tier)
        {
            Graphics = Mathf.Clamp(tier, 0, 2);
            ApplyGraphics();
        }

        public static void CycleGraphics()
        {
            Graphics = Graphics == 0 ? 2 : Graphics - 1;
            ApplyGraphics();
            Save("Graphics", Graphics);
        }

        /// <summary>
        /// Scales the costly parts of the URP asset. Shadow cascades stay at 2+ and soft-shadow quality is
        /// unchanged so every tier uses shader variants that the build keeps.
        /// </summary>
        private static void ApplyGraphics()
        {
            QualitySettings.anisotropicFiltering = Graphics == 0 ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline))
                return;
            // Measured on a GTX 1650 Ti / UHD laptop at 1080p: 4x MSAA, 4 cascades and 8 per-object lights
            // cost ~15 ms on the integrated GPU for little visible gain over these settings.
            pipeline.msaaSampleCount = Graphics == 2 ? 2 : 1;
            pipeline.shadowDistance = Graphics == 2 ? 48f : Graphics == 1 ? 38f : 28f;
            pipeline.shadowCascadeCount = 2;
            pipeline.mainLightShadowmapResolution = Graphics == 0 ? 1024 : 2048;
            pipeline.maxAdditionalLightsCount = Graphics == 2 ? 4 : Graphics == 1 ? 2 : 1;
            pipeline.upscalingFilter = UpscalingFilterSelection.FSR;
            pipeline.fsrOverrideSharpness = true;
            pipeline.fsrSharpness = 0.85f;
            minScale = Graphics == 2 ? 0.78f : Graphics == 1 ? 0.7f : 0.6f;
            scale = Graphics == 0 ? 0.8f : 1f;
            pipeline.renderScale = scale;
            frameAverage = 0f;
            nextDecision = 0f;
            foreach (var data in pipeline.rendererDataList)
            {
                if (data == null) continue;
                foreach (var feature in data.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion)
                        feature.SetActive(Graphics == 2);
            }
        }

        private static float scale = 1f, minScale = 0.7f, frameAverage, nextDecision, lastRaise;
        private static readonly FrameTiming[] timing = new FrameTiming[1];

        /// <summary>Current dynamic render scale (1 = native).</summary>
        public static float RenderScale => scale;

        public static bool IntegratedGpu
        {
            get
            {
                string name = SystemInfo.graphicsDeviceName ?? "";
                return name.Contains("Intel") || name.Contains("Radeon(TM) Graphics") || name.Contains("Radeon Graphics")
                       || SystemInfo.graphicsMemorySize < 1800;
            }
        }

        /// <summary>
        /// Dynamic resolution, called once per rendered frame: drops the 3D render scale (FSR-upscaled, UI stays
        /// native) as soon as the GPU misses the frame budget, and creeps back up when there is headroom, so a
        /// duel holds its frame rate on an integrated GPU or when the laptop throttles.
        /// </summary>
        public static void Govern()
        {
            if (Application.isEditor || !(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline))
                return;
            float budget = 1000f / Mathf.Max(30, Application.targetFrameRate > 0 ? Application.targetFrameRate : 60);
            FrameTimingManager.CaptureFrameTimings();
            float sample = FrameTimingManager.GetLatestTimings(1, timing) == 1 && timing[0].gpuFrameTime > 0.0
                ? (float)timing[0].gpuFrameTime
                : Time.unscaledDeltaTime * 1000f * 0.92f;
            if (sample <= 0f || sample > 250f)
                return;                                                     // loading hitch, not a trend
            frameAverage = frameAverage <= 0f ? sample : Mathf.Lerp(frameAverage, sample, 0.08f);
            float now = Time.unscaledTime;
            if (now < nextDecision)
                return;
            nextDecision = now + 0.4f;
            float target = scale;
            if (frameAverage > budget * 0.97f)
                target = scale * Mathf.Clamp(Mathf.Sqrt(budget * 0.9f / frameAverage), 0.85f, 0.97f);
            else if (frameAverage < budget * 0.72f && now - lastRaise > 2f)
            {
                target = scale + 0.05f;
                lastRaise = now;
            }
            target = Mathf.Clamp(target, minScale, 1f);
            if (Mathf.Abs(target - scale) < 0.01f)
                return;
            scale = target;
            pipeline.renderScale = scale;
        }

        private static void Save(string key, int setting)
        {
            PlayerPrefs.SetInt(Prefix + key, setting);
            PlayerPrefs.Save();
        }
    }
}
