Shader "HGD/Mansion/SurfaceTrace" {
Properties { _MainTex("Density",2D)="black" {} _Tint("Absorption",Color)=(.78,.15,.09,1) }
SubShader { Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-20" "RenderType"="Transparent" }
Pass { Blend DstColor Zero ZWrite Off Cull Off Offset -1,-1
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
float4 _Tint;
struct V {float4 p:SV_POSITION;float2 uv:TEXCOORD0;float2 tile:TEXCOORD1;float4 tint:COLOR;};
V vert(float3 p:POSITION,float2 uv:TEXCOORD0,float2 tile:TEXCOORD1,float4 tint:COLOR){V o;o.tile=tile;o.tint=tint;o.p=TransformObjectToHClip(p);o.uv=uv;return o;}
half4 frag(V i):SV_Target{
float d=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,(i.tile+clamp(i.uv,.012,.988))*.25).r;
d*=saturate(24*(.49-max(abs(i.uv.x-.5),abs(i.uv.y-.5))));
return half4(lerp(1,i.tint.rgb,saturate(d*i.tint.a*1.32)),1);
}
ENDHLSL
} } }
