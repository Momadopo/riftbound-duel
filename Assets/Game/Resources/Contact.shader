Shader "Riftbound/Contact"
{
    Properties { _Strength ("Contact opacity", Range(0,1)) = 0.58 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Strength;
            CBUFFER_END
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.position = TransformObjectToHClip(position);
                output.uv = uv * 2 - 1;
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float shade = saturate(1 - dot(input.uv, input.uv));
                return half4(0.025, 0.035, 0.07, shade * shade * _Strength);
            }
            ENDHLSL
        }
    }
}
