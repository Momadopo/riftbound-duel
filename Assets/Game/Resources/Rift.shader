// The tear inside the Gate of the Rift: a swirling teal/violet energy disc with a blinding vertical seam and a
// bright inner rim. Additive HDR so bloom turns it into the scene's signature light source.
Shader "Riftbound/Rift"
{
    Properties
    {
        _Inner ("Seam colour (linear HDR)", Vector) = (2.2, 5.5, 6.0, 1)
        _Swirl ("Swirl colour (linear HDR)", Vector) = (0.12, 0.9, 1.0, 1)
        _Outer ("Outer colour (linear HDR)", Vector) = (0.55, 0.22, 1.1, 1)
        _Intensity ("Intensity", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Inner;
                float4 _Swirl;
                float4 _Outer;
                float _Intensity;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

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

            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.uv = uv * 2.0 - 1.0;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float2 p = input.uv;
                float r = length(p);
                float a = atan2(p.y, p.x);
                // Twisted swirl: noise sampled in a frame rotated by radius and time, so the energy spirals inward
                // without the seam a polar (atan2) lookup would leave.
                float twistA = t * 0.45 + (1.0 - r) * 3.2;
                float twistB = -t * 0.7 + (1.0 - r) * 5.5;
                float2 qa = float2(p.x * cos(twistA) - p.y * sin(twistA), p.x * sin(twistA) + p.y * cos(twistA));
                float2 qb = float2(p.x * cos(twistB) - p.y * sin(twistB), p.x * sin(twistB) + p.y * cos(twistB));
                float swirlA = VNoise(qa * 3.2 + 7.3);
                float swirlB = VNoise(qb * 6.5 - 2.1 + r * 2.0);
                float swirl = swirlA * 0.65 + swirlB * 0.35;
                float disc = 1.0 - smoothstep(0.86, 1.0, r);
                float3 color = lerp(_Outer.rgb, _Swirl.rgb, smoothstep(0.25, 0.85, swirl)) * (0.18 + 0.9 * swirl * swirl) * disc;
                color *= 0.55 + 0.45 * smoothstep(1.0, 0.2, r);

                // Vertical tear: thin, flickering, brightest at its centre.
                float flicker = 0.85 + 0.15 * sin(t * 13.0 + VNoise(float2(p.y * 6.0, t * 3.0)) * 6.0);
                float width = 0.018 + 0.012 * VNoise(float2(p.y * 9.0 - t * 2.0, 1.7));
                float seam = exp(-abs(p.x) / width) * (1.0 - smoothstep(0.55, 0.92, abs(p.y)));
                color += _Inner.rgb * seam * flicker;
                color += _Swirl.rgb * exp(-abs(p.x) * 7.0) * (1.0 - smoothstep(0.3, 0.95, abs(p.y))) * 0.35;

                // Inner rim where the energy meets the stone ring.
                float rimOffset = (r - 0.9) * 16.0;
                float rim = exp(-rimOffset * rimOffset);            // no pow() of a negative base (NaN on GPU)
                color += lerp(_Swirl.rgb, _Outer.rgb, 0.5 + 0.5 * sin(a * 3.0 + t)) * rim * (0.6 + 0.6 * swirlB);
                return half4(color * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
