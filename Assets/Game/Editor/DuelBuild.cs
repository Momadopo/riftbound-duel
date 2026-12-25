using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Riftbound.Editor
{
    public static class DuelBuild
    {
        private const string ScenePath = "Assets/Scenes/GateOfTheRift.unity";
        private const string SettingsFolder = "Assets/Game/RenderSettings";
        private const string ResourceFolder = "Assets/Resources";
        private const string PlayerPath = "Builds/Windows/Riftbound Duel.exe";

        [MenuItem("Riftbound/Open Demo Scene")]
        public static void OpenDemo()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Prepare();
            EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Riftbound/Build Windows x64")]
        public static void BuildWindows()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                throw new BuildFailedException("Install Windows Build Support for the pinned Unity Editor.");

            if (!Application.isBatchMode && !File.Exists(ScenePath) &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            Prepare();
            Directory.CreateDirectory(Path.GetDirectoryName(PlayerPath));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = PlayerPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Windows build {report.summary.result}. Check the Unity Editor log.");
            Debug.Log($"Windows build saved to {Path.GetFullPath(PlayerPath)}.");
        }

        private static void Prepare()
        {
            EnsureFolder("Assets", "Scenes");
            EnsureFolder("Assets", "Resources");
            EnsureFolder("Assets/Game", "RenderSettings");
            // Linear colour space: HDR lighting, bloom and tonemapping are only physically meaningful in linear.
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                PlayerSettings.colorSpace = ColorSpace.Linear;
            PreparePipeline();
            PrepareScene();
            PlayerSettings.productName = "Riftbound Duel";
            PlayerSettings.bundleVersion = "0.10.0";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            AssetDatabase.SaveAssets();
        }

        private static void PrepareScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            {
                // Unity starts batch builds with an untitled scene that blocks additive creation.
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException($"Could not save {ScenePath}.");
            }

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void PreparePipeline()
        {
            const string pipelinePath = SettingsFolder + "/DuelLow.asset";
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipeline == null)
                pipeline = CreatePipeline(pipelinePath);

            // "High" graphics tier; DuelSettings scales msaa, shadows and SSAO down at runtime for Medium/Low.
            pipeline.renderScale = 1f;
            pipeline.msaaSampleCount = 4;
            PlayerSettings.enableFrameTimingStats = true;   // CPU/GPU split for the -benchmark report
            pipeline.supportsHDR = true;
            pipeline.hdrColorBufferPrecision = HDRColorBufferPrecision._32Bits;
            pipeline.colorGradingMode = ColorGradingMode.HighDynamicRange;
            pipeline.colorGradingLutSize = 32;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.shadowDistance = 62f;
            pipeline.shadowCascadeCount = 4;
            pipeline.cascade2Split = 0.22f;
            pipeline.cascade4Split = new Vector3(0.07f, 0.2f, 0.46f);
            pipeline.cascadeBorder = 0.12f;
            pipeline.shadowDepthBias = 0.6f;
            pipeline.shadowNormalBias = 0.45f;
            pipeline.mainLightShadowmapResolution = 2048;
            pipeline.maxAdditionalLightsCount = 8;
            var settings = new SerializedObject(pipeline);
            SetBool(settings, "m_MainLightShadowsSupported", true);
            SetBool(settings, "m_SoftShadowsSupported", true);
            SetInt(settings, "m_SoftShadowQuality", (int)SoftShadowQuality.Medium);
            SetInt(settings, "m_AdditionalLightsRenderingMode", (int)LightRenderingMode.PerPixel);
            SetBool(settings, "m_AdditionalLightShadowsSupported", false);
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = null;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            PrepareRenderer();
            PrepareFogStripping();

            PrepareMaterial("DuelLit", "Universal Render Pipeline/Lit");
            PrepareCutoutMaterial("DuelLitCutout");
            PrepareMaterial("DuelUnlit", "Universal Render Pipeline/Unlit");
            PrepareTemplates();
            PrepareTexture($"{ResourceFolder}/SummitSky.png");
            PrepareSky($"{ResourceFolder}/RiftHorizon.png");
            PrepareMask($"{ResourceFolder}/CourtInlayMetal.png", true);
            PrepareMask($"{ResourceFolder}/BasaltMetal.png", true);
            PrepareMask($"{ResourceFolder}/CourtInlayGlow.png", false);
            PrepareSurface("CourtInlay", 0.22f);
            PrepareSurface("Basalt", 0.14f);
        }

        /// <summary>Post-processing resources (missing before, so no bloom or tonemapping could run) and SSAO.</summary>
        private static void PrepareRenderer()
        {
            const string rendererPath = SettingsFolder + "/DuelRenderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
                return;
            if (renderer.postProcessData == null)
                renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            if (renderer.postProcessData == null)
                Debug.LogWarning("URP PostProcessData.asset was not found; bloom and tonemapping will be disabled.");
            renderer.renderingMode = RenderingMode.Forward;

            if (!renderer.TryGetRendererFeature<ScreenSpaceAmbientOcclusion>(out var ssao))
            {
                ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
                ssao.name = "ScreenSpaceAmbientOcclusion";
                ssao.hideFlags |= HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(ssao, renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(ssao, out string _, out long localId);
                var data = new SerializedObject(renderer);
                var features = data.FindProperty("m_RendererFeatures");
                var map = data.FindProperty("m_RendererFeatureMap");
                features.arraySize++;
                features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = ssao;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            // Half-resolution depth-only SSAO: grounds stone blocks and fighters for ~1 ms on a GTX 1650 Ti.
            var ao = new SerializedObject(ssao);
            SetInt(ao, "m_Settings.Source", 0);                 // Depth (reconstructed normals)
            SetInt(ao, "m_Settings.NormalSamples", 1);          // Medium
            SetBool(ao, "m_Settings.Downsample", true);
            SetBool(ao, "m_Settings.AfterOpaque", false);
            SetFloat(ao, "m_Settings.Intensity", 1.1f);
            SetFloat(ao, "m_Settings.DirectLightingStrength", 0.2f);
            SetFloat(ao, "m_Settings.Radius", 0.35f);
            SetFloat(ao, "m_Settings.Falloff", 60f);
            SetInt(ao, "m_Settings.Samples", 1);                // Medium
            SetInt(ao, "m_Settings.BlurQuality", 1);            // Medium (gaussian)
            ao.ApplyModifiedPropertiesWithoutUndo();
            ssao.SetActive(true);
            EditorUtility.SetDirty(ssao);
            EditorUtility.SetDirty(renderer);
        }

        /// <summary>
        /// The generated scene has no fog, so automatic stripping would remove the fog variants the runtime
        /// RenderSettings.fog needs. Keep linear fog only.
        /// </summary>
        private static void PrepareFogStripping()
        {
            var asset = GraphicsSettings.GetGraphicsSettings();
            if (asset == null) return;
            var graphics = new SerializedObject(asset);
            SetInt(graphics, "m_FogStripping", 1);
            SetBool(graphics, "m_FogKeepLinear", true);
            SetBool(graphics, "m_FogKeepExp", false);
            SetBool(graphics, "m_FogKeepExp2", false);
            graphics.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Template materials cloned by FighterRig and DuelArena.Palette. _EMISSION is enabled (black) so the
        /// hit-flash variant FighterRig switches on at runtime is guaranteed to be in the build.
        /// </summary>
        private static void PrepareTemplates()
        {
            foreach (var name in new[] { "DuelLit", "DuelLitCutout" })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>($"{ResourceFolder}/{name}.mat");
                if (material == null) continue;
                material.SetFloat("_Smoothness", 0.32f);
                material.SetFloat("_SpecularHighlights", 1f);
                material.SetFloat("_EnvironmentReflections", 1f);
                material.SetColor("_EmissionColor", Color.black);
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                material.enableInstancing = true;
                EditorUtility.SetDirty(material);
            }
            var unlit = AssetDatabase.LoadAssetAtPath<Material>($"{ResourceFolder}/DuelUnlit.mat");
            if (unlit != null)
            {
                unlit.enableInstancing = true;
                EditorUtility.SetDirty(unlit);
            }
        }

        private static void PrepareSky(string path)
        {
            var texture = (TextureImporter)AssetImporter.GetAtPath(path);
            if (texture == null) return;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.mipmapEnabled = true;                       // distant peaks and the cloud sea read blurred mips
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.wrapModeU = TextureWrapMode.Repeat;
            texture.wrapModeV = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 1;
            texture.maxTextureSize = 2048;
            texture.SaveAndReimport();
        }

        private static void PrepareMask(string path, bool linear)
        {
            var texture = (TextureImporter)AssetImporter.GetAtPath(path);
            if (texture == null) return;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.sRGBTexture = !linear;
            texture.alphaSource = TextureImporterAlphaSource.FromInput;
            texture.alphaIsTransparency = false;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 8;
            texture.SaveAndReimport();
        }

        private static void SetBool(SerializedObject target, string property, bool value)
        {
            var field = target.FindProperty(property);
            if (field != null) field.boolValue = value;
            else Debug.LogWarning($"{target.targetObject.GetType().Name} has no {property}.");
        }

        private static void SetInt(SerializedObject target, string property, int value)
        {
            var field = target.FindProperty(property);
            if (field == null) { Debug.LogWarning($"{target.targetObject.GetType().Name} has no {property}."); return; }
            field.intValue = value;                              // for enums this is the underlying value
        }

        private static void SetFloat(SerializedObject target, string property, float value)
        {
            var field = target.FindProperty(property);
            if (field != null) field.floatValue = value;
            else Debug.LogWarning($"{target.targetObject.GetType().Name} has no {property}.");
        }

        private static void PrepareTexture(string path)
        {
            var texture = (TextureImporter)AssetImporter.GetAtPath(path);
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            texture.filterMode = FilterMode.Trilinear;
            texture.anisoLevel = 16;
            texture.SaveAndReimport();
        }

        private static void PrepareSurface(string name, float sheen)
        {
            string colorPath = $"{ResourceFolder}/{name}.png";
            PrepareTexture(colorPath);
            string reliefPath = $"{SettingsFolder}/{name}Relief.png";
            if (!File.Exists(reliefPath) && !AssetDatabase.CopyAsset(colorPath, reliefPath))
                throw new IOException($"Could not create {reliefPath}");
            var relief = (TextureImporter)AssetImporter.GetAtPath(reliefPath);
            relief.textureType = TextureImporterType.NormalMap;
            relief.convertToNormalmap = true;
            relief.heightmapScale = 0.012f;
            relief.normalmapFilter = TextureImporterNormalFilter.Sobel;
            relief.npotScale = TextureImporterNPOTScale.None;
            relief.filterMode = FilterMode.Trilinear;
            relief.anisoLevel = 8;
            relief.SaveAndReimport();
            PrepareMaterial(name + "Surface", "Universal Render Pipeline/Lit");
            var material = AssetDatabase.LoadAssetAtPath<Material>($"{ResourceFolder}/{name}Surface.mat");
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(reliefPath));
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_BumpScale", name == "CourtInlay" ? 0.45f : 0.7f);
            material.SetFloat("_Smoothness", sheen);
            // Metallic (R) / smoothness (A) masks generated from the albedo: brass inlays read as polished metal,
            // stone keeps a low, varied gloss and rough mortar.
            var gloss = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ResourceFolder}/{name}Metal.png");
            if (gloss != null)
            {
                material.SetTexture("_MetallicGlossMap", gloss);
                material.EnableKeyword("_METALLICSPECGLOSSMAP");
                material.SetFloat("_Smoothness", name == "CourtInlay" ? 0.95f : 1f);
            }
            if (name == "CourtInlay")
            {
                var grain = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ResourceFolder}/Basalt.png");
                material.SetTexture("_DetailAlbedoMap", grain);
                material.SetTextureScale("_DetailAlbedoMap", Vector2.one * 9f);
                material.SetFloat("_DetailAlbedoMapScale", 0.24f);
                material.EnableKeyword("_DETAIL_SCALED");
                // Engraved channels glow faintly with rift light (CourtInlayGlow.png); Courtyard animates it.
                var glow = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ResourceFolder}/CourtInlayGlow.png");
                if (glow != null)
                {
                    material.SetTexture("_EmissionMap", glow);
                    // Intended linear (0.16, 0.95, 1.15); Color properties are stored gamma-encoded.
                    material.SetColor("_EmissionColor", new Color(0.16f, 0.95f, 1.15f).gamma);
                    material.EnableKeyword("_EMISSION");
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
            }
            EditorUtility.SetDirty(material);
        }

        private static void PrepareCutoutMaterial(string name)
        {
            string path = $"{ResourceFolder}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
                return;

            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("Could not find the shader Universal Render Pipeline/Lit.");
            var mat = new Material(shader);
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.42f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = (int)RenderQueue.AlphaTest;
            AssetDatabase.CreateAsset(mat, path);
        }

        private static UniversalRenderPipelineAsset CreatePipeline(string path)
        {
            const string rendererPath = SettingsFolder + "/DuelRenderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, rendererPath);
            }
            var pipeline = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(pipeline, path);
            return pipeline;
        }

        private static void PrepareMaterial(string name, string shaderName)
        {
            string path = $"{ResourceFolder}/{name}.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null)
                return;

            var shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException($"Could not find the shader {shaderName}.");
            AssetDatabase.CreateAsset(new Material(shader), path);
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{child}"))
                AssetDatabase.CreateFolder(parent, child);
        }
    }
}
