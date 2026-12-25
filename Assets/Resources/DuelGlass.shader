Shader "Riftbound/DuelGlass"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _Accent ("Accent", Color) = (0.1,0.94,0.81,1)
        _Fill ("Health", Range(0,1)) = 1
        _Trail ("Recent damage", Range(0,1)) = 1
        _Clock ("Clock", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _CameraOpaqueTexture;
            float4 _CameraOpaqueTexture_TexelSize;
            float4 _Accent;
            float _Fill, _Trail, _Clock;

            struct Vertex { float4 pos:POSITION; float2 uv:TEXCOORD0; };
            struct Pixel { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 screen:TEXCOORD1; };
            Pixel vert(Vertex v)
            {
                Pixel p;
                p.pos=UnityObjectToClipPos(v.pos);
                p.screen=ComputeScreenPos(p.pos);
                p.uv=float2(v.uv.x,1-v.uv.y);
                return p;
            }
            float box(float2 p,float2 halfSize,float r)
            {
                float2 d=abs(p)-halfSize+r;
                return min(max(d.x,d.y),0.0)+length(max(d,0.0))-r;
            }
            float cover(float d) { return saturate(0.5-d/max(fwidth(d),0.6)); }
            float3 frost(float2 uv)
            {
                float2 s=abs(_CameraOpaqueTexture_TexelSize.xy)*3.8;
                float3 sum=0;
                [unroll] for(int j=-1;j<=1;j++)
                [unroll] for(int i=-1;i<=1;i++)
                    sum+=tex2D(_CameraOpaqueTexture,uv+s*float2(i,j)).rgb;
                return sum/9;
            }
            float4 frag(Pixel input):SV_Target
            {
                float2 size=lerp(float2(352,76),float2(116,54),_Clock);
                float2 p=input.uv*(size+16)-8;
                float2 uv=p/size;
                float d=box(p-size*0.5,size*0.5,17);
                float mask=cover(d);
                float shadow=0.37*saturate(1-max(0,d)/7)*saturate(uv.y+0.2);
                float3 accent=_Accent.rgb;
                float edge=1-smoothstep(0,1.5,-d);
                float shine=pow(saturate(1-uv.y),4);
                float reflection=saturate(1-abs(uv.x+uv.y*0.19-0.34)*5);
                float2 screen=input.screen.xy/input.screen.w;
                screen+=(uv-0.5)*0.009*exp(-abs(d)*0.32);
                float3 scene=frost(screen);
                float3 glass=float3(0.012,0.027,0.055)+0.12*min(scene,0.75);
                glass+=accent*0.06*pow(saturate(1-uv.x),3);
                glass+=0.115*shine+0.042*reflection*reflection+0.02*uv.y;
                glass+=float3(0.09,0.13,0.17)*saturate(1-uv.y*2.6-uv.x*0.25);
                glass=lerp(glass,lerp(accent,1.0,0.7),edge*(0.32+0.52*shine));
                if(_Clock<0.5)
                {
                    float badge=box(p-float2(41,25),float2(24,11),7);
                    glass=lerp(glass,accent,cover(badge)*0.17);
                    glass+=accent*0.25*cover(abs(badge)-0.4);
                    float2 q=p-float2(176,54);
                    float track=box(q,float2(158,5),5);
                    float w=158*saturate(_Fill);
                    float bar=box(q+float2(158-w,0),float2(w,5),min(w,5));
                    float trailWidth=158*saturate(_Trail);
                    float trail=box(q+float2(158-trailWidth,0),float2(trailWidth,5),min(trailWidth,5));
                    glass+=accent*0.15*exp(-abs(bar)*0.29)*step(0.001,_Fill);
                    glass+=cover(abs(track-0.7)-0.5)*0.12;
                    glass=lerp(glass,float3(0.004,0.011,0.025),cover(track)*0.9);
                    glass=lerp(glass,float3(1,0.35,0.2),cover(trail)*step(0.001,_Trail)*0.82);
                    float3 liquid=accent*(0.55+0.51*uv.x);
                    liquid=lerp(liquid,1.0,0.30*smoothstep(0,5,-q.y)+0.18*exp(-abs(q.y+2.5)));
                    liquid+=0.35*exp(-abs(q.x+158-2*w)*0.36);
                    glass=lerp(glass,liquid,cover(bar)*step(0.001,_Fill));
                }
                return float4(glass*mask,lerp(shadow,0.85+edge*0.12,mask));
            }
            ENDHLSL
        }
    }
}
