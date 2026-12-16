Shader "HGD/Mansion/OldSilver"
{
 Properties { _Dirt("Patina",2D)="gray" {} _SilverView("View",2D)="black" {} _Ready("Active",Float)=0 }
 SubShader {
 Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass {
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 TEXTURE2D(_Dirt); SAMPLER(sampler_Dirt);
 TEXTURE2D(_SilverView); SAMPLER(sampler_SilverView);
 float4x4 _SilverVP;
 float _Ready;
 struct Out {float4 clip:SV_POSITION;float4 proj:TEXCOORD0;float3 p:TEXCOORD1;float3 n:TEXCOORD2;float3 ws:TEXCOORD3;};
 Out vert(float3 pos:POSITION,float3 normal:NORMAL){
 Out o;o.ws=TransformObjectToWorld(pos);o.clip=TransformWorldToHClip(o.ws);o.proj=mul(_SilverVP,float4(o.ws,1));o.p=pos;o.n=TransformObjectToWorldNormal(normal);return o;}
 half4 frag(Out i):SV_Target{
 float2 uv=i.proj.xy/max(.0001,i.proj.w)*.5+.5;
 float3 grain=SAMPLE_TEXTURE2D(_Dirt,sampler_Dirt,(i.p.xy+i.p.z*float2(.21,1.04))*.67).rgb;
 float grime=smoothstep(.38,.86,grain.r*.8+grain.g*.52);
 float3 view=GetWorldSpaceNormalizeViewDir(i.ws);
 float3 sky=GlossyEnvironmentReflection(reflect(-view,normalize(i.n)),.18,1);
 float3 c=SAMPLE_TEXTURE2D(_SilverView,sampler_SilverView,uv+(grain.gb-.5)*.002).rgb;
 float valid=_Ready*step(.001,i.proj.w)*step(0,min(uv.x,uv.y))*step(max(uv.x,uv.y),1);
 c=lerp(sky*.52+.019,c,valid)*float3(.68,.79,.86);
 c=lerp(c,float3(.071,.065,.055),.08+.6*grime)+.007*grain.b;
 return half4(c,1);}
 ENDHLSL
 }
 }
}
