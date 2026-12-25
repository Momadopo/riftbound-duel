// Soft HDR glow for flames, halos, rift motes and light shafts. Texture x colour x vertex colour, additive by
// default (premultiplied alpha blend when _SrcBlend = One and _DstBlend = OneMinusSrcAlpha, for dark smoke). Fades out close
// to the camera so particles never smear across the lens, and dims with fog so distant glows sit in the haze.
Shader "Riftbound/Glow"
{
    Properties
    {
        _MainTex ("Shape", 2D) = "white" {}
        _Color ("Linear HDR colour", Vector) = (1, 1, 1, 1)
        _NearFade ("Near fade distance", Float) = 1.2
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst blend", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _NearFade;
                float _SrcBlend;
                float _DstBlend;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                float fog : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(world);
                output.uv = input.uv * _MainTex_ST.xy + _MainTex_ST.zw;
                float near = saturate((distance(world, _WorldSpaceCameraPos) - _NearFade * 0.4) / max(_NearFade, 0.01));
                output.color = input.color * _Color;
                output.color.a *= near;
                output.fog = 1.0;
            #if defined(FOG_LINEAR)
                output.fog = saturate(distance(world, _WorldSpaceCameraPos) * unity_FogParams.z + unity_FogParams.w);
            #elif defined(FOG_EXP) || defined(FOG_EXP2)
                output.fog = saturate(exp2(-distance(world, _WorldSpaceCameraPos) * unity_FogParams.y));
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half4 color = shape * input.color;
                color.rgb *= color.a;                       // premultiplied: works for additive and alpha blend
                color.rgb *= input.fog;                      // glows sink into the haze instead of tinting it
                return color;
            }
            ENDHLSL
        }
    }
}
