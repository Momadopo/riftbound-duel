// Golden-hour summit sky: the RiftHorizon equirectangular panorama (bicubic, so its low resolution reads as
// soft painting rather than bilinear blocks), an HDR sun that feeds bloom, a drifting cloud-sea shimmer and an
// animated rift aurora over the Gate of the Rift. Globals are set by SkyDome.cs.
Shader "Riftbound/Summit"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RiftSkyTex);
            SAMPLER(sampler_RiftSkyTex);
            float4 _RiftSkySize;     // width, height, 1/width, 1/height
            float4 _RiftSkyParams;   // x: longitude offset (turns), y: exposure, z: aurora strength, w: sun disc strength
            float4 _RiftSunDir;      // direction of the visible sun disc
            float4 _RiftSunColor;    // linear HDR colour of the sun
            float4 _RiftGateDir;     // xyz: horizontal direction of the Rift Gate

            struct Varyings { float4 position : SV_POSITION; float3 ray : TEXCOORD0; };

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

            float2 SkyUV(float3 d)
            {
                float u = atan2(d.x, d.z) * (0.5 * INV_PI) + _RiftSkyParams.x;
                float v = 0.5 + asin(clamp(d.y, -1.0, 1.0)) * INV_PI;
                return float2(u, clamp(v, 0.003, 0.997));
            }

            float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_RiftSkyTex, sampler_RiftSkyTex, uv, 0).rgb; }

            // 9-tap Catmull-Rom built from bilinear taps.
            float3 SampleBicubic(float2 uv)
            {
                float2 samplePos = uv * _RiftSkySize.xy;
                float2 texPos1 = floor(samplePos - 0.5) + 0.5;
                float2 f = samplePos - texPos1;
                float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f));
                float2 w1 = 1.0 + f * f * (-2.5 + 1.5 * f);
                float2 w2 = f * (0.5 + f * (2.0 - 1.5 * f));
                float2 w3 = f * f * (-0.5 + 0.5 * f);
                float2 w12 = w1 + w2;
                float2 offset12 = w2 / w12;
                float2 p0 = (texPos1 - 1.0) * _RiftSkySize.zw;
                float2 p3 = (texPos1 + 2.0) * _RiftSkySize.zw;
                float2 p12 = (texPos1 + offset12) * _RiftSkySize.zw;
                float3 r = 0;
                r += Tap(float2(p0.x,  p0.y))  * w0.x  * w0.y;
                r += Tap(float2(p12.x, p0.y))  * w12.x * w0.y;
                r += Tap(float2(p3.x,  p0.y))  * w3.x  * w0.y;
                r += Tap(float2(p0.x,  p12.y)) * w0.x  * w12.y;
                r += Tap(float2(p12.x, p12.y)) * w12.x * w12.y;
                r += Tap(float2(p3.x,  p12.y)) * w3.x  * w12.y;
                r += Tap(float2(p0.x,  p3.y))  * w0.x  * w3.y;
                r += Tap(float2(p12.x, p3.y))  * w12.x * w3.y;
                r += Tap(float2(p3.x,  p3.y))  * w3.x  * w3.y;
                return max(r, 0.0);
            }

            Varyings Vert(float3 position : POSITION)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.ray = position;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.ray);
                float t = _Time.y;
                float3 sky = SampleBicubic(SkyUV(d)) * _RiftSkyParams.y;

                // Cloud sea: slow drifting shimmer below the horizon so the abyss is alive.
                if (d.y < 0.02)
                {
                    float2 p = d.xz / max(0.06, -d.y + 0.04);
                    float n = VNoise(p * 0.9 + float2(t * 0.035, t * 0.012)) * 0.6
                            + VNoise(p * 2.3 - float2(t * 0.02, -t * 0.03)) * 0.4;
                    sky *= lerp(1.0, 0.86 + 0.3 * n, saturate((0.02 - d.y) * 8.0));
                }

                // Golden hour sun: crisp HDR disc, warm corona and broad horizon glow.
                float cs = dot(d, _RiftSunDir.xyz);
                float disc = smoothstep(0.99955, 0.99975, cs);
                float corona = pow(saturate(cs), 220.0);
                float halo = pow(saturate(cs), 9.0);
                float horizonBand = exp(-abs(d.y - _RiftSunDir.y) * 9.0);
                sky += _RiftSunColor.rgb * (disc * _RiftSkyParams.w + corona * 1.4 + halo * 0.22 * (0.4 + horizonBand));

                // Rift aurora: luminous teal/violet curtains hanging above the gate, slowly rippling.
                float az = atan2(d.x, d.z) - atan2(_RiftGateDir.x, _RiftGateDir.z);
                az = az - TWO_PI * floor((az + PI) / TWO_PI);
                float mask = exp(-az * az * 1.25) * smoothstep(0.02, 0.16, d.y) * (1.0 - smoothstep(0.42, 0.85, d.y));
                float wave = d.y - 0.24 - 0.07 * sin(az * 3.1 + t * 0.21) - 0.035 * sin(az * 7.7 - t * 0.37);
                float curtain = exp(-wave * wave * 140.0);
                float veil = exp(-max(wave, 0.0) * 7.0) * smoothstep(-0.12, 0.0, wave);
                float rays = 0.45 + 0.55 * VNoise(float2(az * 34.0 + t * 0.15, t * 0.25));
                float3 teal = float3(0.15, 1.0, 0.86);
                float3 violet = float3(0.62, 0.3, 1.0);
                float3 aurora = lerp(teal, violet, saturate(wave * 5.0 + 0.45));
                sky += aurora * mask * (curtain * rays * 1.3 + veil * rays * 0.22) * _RiftSkyParams.z;
                // Cyan breath of light low on the horizon behind the gate.
                float gateGlow = exp(-az * az * 7.0) * exp(-abs(d.y - 0.05) * 11.0);
                sky += teal * gateGlow * 0.25 * _RiftSkyParams.z;

                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
