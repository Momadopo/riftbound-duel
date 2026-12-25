using UnityEngine;
using UnityEngine.Rendering;

namespace Riftbound
{
    /// <summary>
    /// Golden-hour sky over the Gate of the Rift. Owns the panorama globals shared by the sky, distant peak and
    /// cloud-sea shaders, the sun/gate directions every other light keys from, and a small HDR reflection cubemap
    /// built from the panorama so brass and polished stone reflect the actual sky instead of a grey default.
    /// </summary>
    internal sealed class SkyDome
    {
        // Sun sits south-west (azimuth 215 degrees clockwise from +Z): both spawn views get side light, the
        // west-facing seat sees the sunset just off the edge of frame, the east-facing seat sees the gate.
        private const float SunAzimuth = 215f;
        private const float KeyElevation = 31f;
        private const float DiscElevation = 3.2f;
        // Painted sun in RiftHorizon.png lies at u = 0.2745; this offset lines it up with SunAzimuth.
        private const float PanoramaSunU = 0.2745f;
        public const float Exposure = 1.12f;

        public static readonly Vector3 GateDirection = Vector3.right;
        public static Vector3 TowardKeyLight => Direction(SunAzimuth, KeyElevation);
        public static Vector3 TowardSunDisc => Direction(SunAzimuth, DiscElevation);
        public static readonly Color SunColor = new Color(1f, 0.66f, 0.38f);

        /// <summary>
        /// Encodes an intended linear (possibly HDR) colour for a Color material property. In linear colour space
        /// Unity gamma-decodes Color properties, so HDR glow values would otherwise be raised to the 2.2 power.
        /// </summary>
        public static Color MaterialColor(Color linear) =>
            QualitySettings.activeColorSpace == ColorSpace.Linear ? linear.gamma : linear;

        private readonly Material material;
        private readonly Cubemap reflection;

        public SkyDome()
        {
            var panorama = Resources.Load<Texture2D>("RiftHorizon") ?? Resources.Load<Texture2D>("SummitSky");
            float offset = PanoramaSunU - Mathf.Repeat(SunAzimuth, 360f) / 360f;
            offset = Mathf.Repeat(offset, 1f);
            if (panorama != null)
            {
                panorama.wrapModeU = TextureWrapMode.Repeat;
                panorama.wrapModeV = TextureWrapMode.Clamp;
                Shader.SetGlobalTexture("_RiftSkyTex", panorama);
                Shader.SetGlobalVector("_RiftSkySize",
                    new Vector4(panorama.width, panorama.height, 1f / panorama.width, 1f / panorama.height));
            }
            Shader.SetGlobalVector("_RiftSkyParams", new Vector4(offset, Exposure, 1f, 16f));
            Shader.SetGlobalVector("_RiftSunDir", TowardSunDisc);
            Shader.SetGlobalVector("_RiftLightDir", TowardKeyLight);
            Shader.SetGlobalVector("_RiftSunColor", SunColor * 1.6f);
            Shader.SetGlobalVector("_RiftGateDir", GateDirection);

            var shader = Resources.Load<Shader>("Summit");
            if (shader != null)
            {
                material = new Material(shader) { name = "Summit sky" };
                RenderSettings.skybox = material;
            }

            if (panorama != null)
                reflection = BuildReflection(panorama, offset);
            if (reflection != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = reflection;
                RenderSettings.reflectionIntensity = 0.9f;
            }
        }

        public void SetAurora(float strength)
        {
            var parameters = Shader.GetGlobalVector("_RiftSkyParams");
            parameters.z = strength;
            Shader.SetGlobalVector("_RiftSkyParams", parameters);
        }

        public void Dispose()
        {
            if (RenderSettings.skybox == material)
                RenderSettings.skybox = null;
            if (reflection != null && RenderSettings.customReflectionTexture == reflection)
                RenderSettings.customReflectionTexture = null;
            if (material != null) Object.Destroy(material);
            if (reflection != null) Object.Destroy(reflection);
        }

        private static Vector3 Direction(float azimuth, float elevation)
        {
            float a = azimuth * Mathf.Deg2Rad;
            float e = elevation * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * Mathf.Cos(e), Mathf.Sin(e), Mathf.Cos(a) * Mathf.Cos(e));
        }

        /// <summary>Reads a small copy of the panorama back from the GPU and projects it onto a 64 px HDR cubemap.</summary>
        private static Cubemap BuildReflection(Texture2D panorama, float offset)
        {
            const int width = 256, height = 128, face = 64;
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Color[] pixels;
            try
            {
                Graphics.Blit(panorama, target);
                RenderTexture.active = target;
                var readback = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                readback.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                readback.Apply(false);
                pixels = readback.GetPixels();
                Object.Destroy(readback);
            }
            catch (System.Exception error)
            {
                Debug.LogWarning($"Sky reflection skipped: {error.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }

            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            var cube = new Cubemap(face, TextureFormat.RGBAHalf, true) { name = "Rift horizon reflection" };
            var facePixels = new Color[face * face];
            Vector3 sun = TowardSunDisc;
            for (int f = 0; f < 6; f++)
            {
                for (int y = 0; y < face; y++)
                {
                    for (int x = 0; x < face; x++)
                    {
                        float u = 2f * (x + 0.5f) / face - 1f;
                        float v = 2f * (y + 0.5f) / face - 1f;
                        Vector3 dir = FaceDirection((CubemapFace)f, u, v).normalized;
                        float lon = Mathf.Atan2(dir.x, dir.z) / (2f * Mathf.PI) + offset;
                        float lat = 0.5f + Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) / Mathf.PI;
                        int px = (int)(Mathf.Repeat(lon, 1f) * width) % width;
                        int py = Mathf.Clamp((int)(lat * height), 0, height - 1);
                        Color c = pixels[py * width + px];
                        if (linear) c = c.linear;
                        c *= Exposure;
                        float toward = Mathf.Max(0f, Vector3.Dot(dir, sun));
                        c += SunColor * (Mathf.Pow(toward, 48f) * 2.5f);
                        c.a = 1f;
                        facePixels[y * face + x] = c;
                    }
                }
                cube.SetPixels(facePixels, (CubemapFace)f, 0);
            }
            cube.Apply(true, true);
            return cube;
        }

        // Standard cube face orientation with v running down the face (Unity cubemap faces start at the top row).
        private static Vector3 FaceDirection(CubemapFace face, float u, float v) => face switch
        {
            CubemapFace.PositiveX => new Vector3(1f, -v, -u),
            CubemapFace.NegativeX => new Vector3(-1f, -v, u),
            CubemapFace.PositiveY => new Vector3(u, 1f, v),
            CubemapFace.NegativeY => new Vector3(u, -1f, -v),
            CubemapFace.PositiveZ => new Vector3(u, -v, 1f),
            _ => new Vector3(-u, -v, -1f)
        };
    }
}
