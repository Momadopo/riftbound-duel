// Sea of clouds below the summit. A horizontal layer whose base colour is the sky panorama in the same view
// direction (so it melts into the horizon), broken up by slowly drifting value-noise billows that catch the
// sunset on the sun side. Two layers at different heights give the abyss parallax depth.
Shader "Riftbound/Mist"
{
    Properties
    {
        _Density ("Coverage", Range(0, 1)) = 0.8
        _Scale ("Billow scale", Float) = 0.014
        _Drift ("Drift (xy) and speed (z)", Vector) = (1, 0.35, 0.012, 0)
        _Tint ("Tint (linear)", Vector) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-60" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Density;
                float _Scale;
                float4 _Drift;
                float4 _Tint;
            CBUFFER_END

            TEXTURE2D(_RiftSkyTex);
            SAMPLER(sampler_RiftSkyTex);
            float4 _RiftSkyParams;
            float4 _RiftSunDir;
            float4 _RiftSunColor;

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float VNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash21(i), Hash21(i + float2(1, 0)), u.x),
                            lerp(Hash21(i + float2(0, 1)), Hash21(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float s = 0.0;
                float a = 0.5;
                for (int k = 0; k < 4; k++)
                {
                    s += a * VNoise(p);
                    p = p * 2.07 + float2(17.1, 3.7);
                    a *= 0.5;
                }
                return s;
            }

            float3 SkyAt(float3 d, float lod)
            {
                float u = atan2(d.x, d.z) * (0.5 * INV_PI) + _RiftSkyParams.x;
                float v = 0.5 + asin(clamp(d.y, -1.0, 1.0)) * INV_PI;
                return SAMPLE_TEXTURE2D_LOD(_RiftSkyTex, sampler_RiftSkyTex, float2(u, clamp(v, 0.01, 0.99)), lod).rgb * _RiftSkyParams.y;
            }

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 toPixel = input.positionWS - _WorldSpaceCameraPos;
                float dist = length(toPixel);
                float3 d = toPixel / max(dist, 0.001);
                float t = _Time.y * _Drift.z;
                float2 p = input.positionWS.xz * _Scale;
                float billow = Fbm(p + _Drift.xy * t);
                float detail = Fbm(p * 2.9 - _Drift.yx * t * 1.7 + 11.0);
                float cloud = smoothstep(0.3, 0.78, billow * 0.75 + detail * 0.35);

                float3 behind = SkyAt(normalize(float3(d.x, min(d.y, -0.02), d.z)), 3);
                float sunSide = pow(saturate(dot(normalize(float3(d.x, 0, d.z)), normalize(float3(_RiftSunDir.x, 0, _RiftSunDir.z))) * 0.5 + 0.5), 4.0);
                float3 tops = behind * 1.18 + _RiftSunColor.rgb * sunSide * 0.12 * cloud;
                float3 color = lerp(behind * 0.8, tops, cloud) * _Tint.rgb;

                float alpha = _Density * (0.45 + 0.55 * cloud);
                alpha *= smoothstep(6.0, 40.0, dist);                // never a wall of fog in the camera's face
                alpha *= 1.0 - smoothstep(380.0, 620.0, dist);        // hand over to the panorama at the horizon
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
