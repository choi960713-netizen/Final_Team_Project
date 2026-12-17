Shader "HGD/Mansion/Residue" {
Properties { _MainTex("Density",2D)="black" {} _Tint("Absorption",Color)=(.78,.15,.09,1) }
SubShader { Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
Pass { Blend DstColor Zero ZWrite Off Cull Off Offset -1,-1
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
float4 _Tint;
struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;};
V vert(float3 p:POSITION,float2 uv:TEXCOORD0){V o;o.p=TransformObjectToHClip(p);o.uv=uv;return o;}
half4 frag(V i):SV_Target{
float d=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).r;
return half4(lerp(1,_Tint.rgb,saturate(d*_Tint.a)),1);
}
ENDHLSL
} } }
