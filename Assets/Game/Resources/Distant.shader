// Far mountain peaks and spires that rise out of the cloud sea. Cheap unlit shading with a wrapped sun term,
// snow caps, a golden rim toward the sun, and atmospheric perspective that fades into the sky panorama colour
// behind each pixel, so the 3D silhouettes sit inside the painted horizon instead of on top of it.
Shader "Riftbound/Distant"
{
    Properties
    {
        _BaseColor ("Rock albedo (linear)", Vector) = (0.11, 0.115, 0.15, 1)
        _SnowColor ("Snow albedo (linear)", Vector) = (0.85, 0.84, 0.9, 1)
        _SnowLine ("Snow line (world Y)", Float) = 45
        _Haze ("Haze density", Float) = 0.0034
        _MistFloor ("Mist floor (world Y)", Float) = -28
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+20" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Distant"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _SnowColor;
                float _SnowLine;
                float _Haze;
                float _MistFloor;
            CBUFFER_END

            TEXTURE2D(_RiftSkyTex);
            SAMPLER(sampler_RiftSkyTex);
            float4 _RiftSkyParams;
            float4 _RiftSunDir;
            float4 _RiftSunColor;
            float4 _RiftLightDir;   // direction toward the key light

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float4 color : TEXCOORD2;
            };

            float3 SkyHaze(float3 d)
            {
                float u = atan2(d.x, d.z) * (0.5 * INV_PI) + _RiftSkyParams.x;
                float v = 0.5 + asin(clamp(d.y, -1.0, 1.0)) * INV_PI;
                return SAMPLE_TEXTURE2D_LOD(_RiftSkyTex, sampler_RiftSkyTex, float2(u, clamp(v, 0.01, 0.99)), 4).rgb * _RiftSkyParams.y;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 n = normalize(input.normalWS);
                float3 toPixel = input.positionWS - _WorldSpaceCameraPos;
                float dist = length(toPixel);
                float3 d = toPixel / max(dist, 0.001);
                float3 l = _RiftLightDir.xyz;

                // Vertex colour: r = cavity / ambient occlusion, g = snow bias.
                float snow = smoothstep(_SnowLine - 12.0, _SnowLine + 6.0, input.positionWS.y + input.color.g * 18.0) * smoothstep(0.25, 0.65, n.y);
                float3 albedo = lerp(_BaseColor.rgb, _SnowColor.rgb, snow);
                float ndl = saturate(dot(n, l));
                float wrapLight = saturate(dot(n, l) * 0.5 + 0.5);
                float3 skyFill = lerp(float3(0.18, 0.22, 0.34), float3(0.34, 0.4, 0.55), n.y * 0.5 + 0.5);
                float3 shaded = albedo * (_RiftSunColor.rgb * (ndl * 0.85 + wrapLight * 0.12) * 0.55 + skyFill * input.color.r);
                // Sun-facing rim: thin gold edge on ridges seen against the sunset.
                float rim = pow(1.0 - saturate(dot(n, -d)), 4.0) * pow(saturate(dot(d, _RiftSunDir.xyz) * 0.5 + 0.5), 3.0);
                shaded += _RiftSunColor.rgb * rim * 0.35;

                // Aerial perspective toward the sky colour behind the pixel, thicker toward the mist floor.
                float haze = 1.0 - exp(-dist * _Haze);
                haze = saturate(haze + saturate((_MistFloor + 30.0 - input.positionWS.y) / 45.0) * 0.55);
                float3 behind = SkyHaze(normalize(float3(d.x, max(d.y, -0.04), d.z)));
                float3 color = lerp(shaded, behind, haze);
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _SnowColor;
                float _SnowLine;
                float _Haze;
                float _MistFloor;
            CBUFFER_END
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
