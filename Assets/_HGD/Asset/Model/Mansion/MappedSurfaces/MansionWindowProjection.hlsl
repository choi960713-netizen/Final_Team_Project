#ifndef HGD_MANSION_WINDOW_PROJECTION
#define HGD_MANSION_WINDOW_PROJECTION

TEXTURE2D(_MansionWindowAperture);
SAMPLER(sampler_MansionWindowAperture);
TEXTURE2D(_MansionWindowBlockers0);
SAMPLER(sampler_MansionWindowBlockers0);
TEXTURE2D(_MansionWindowBlockers1);
SAMPLER(sampler_MansionWindowBlockers1);
float _MansionWindowProjectionEnabled;
float4x4 _MansionWindowWorldToLocal0;
float4x4 _MansionWindowWorldToLocal1;
float4 _MansionWindowShear0;
float4 _MansionWindowShear1;
float4 _MansionWindowDirection0;
float4 _MansionWindowDirection1;

half WindowProjection(float3 world, half3 normal, float4x4 worldToWindow, float2 shear, float4 direction,
    TEXTURE2D_PARAM(blockers,blockersSampler))
{
    float3 p=mul(worldToWindow,float4(world,1)).xyz;
    if (p.x<=.0001 || p.x>=1) return 0;
    float2 uv=(p.yz-shear*p.x).yx*.5+.5;
    if (any(uv<=0) || any(uv>=1)) return 0;
    float2 packed=SAMPLE_TEXTURE2D_LOD(blockers,blockersSampler,uv,0).rg;
    float stop=dot(packed,float2(65280,255))/65535;
    if(p.x>stop+.004) return 0;
    half pane=SAMPLE_TEXTURE2D_LOD(_MansionWindowAperture,sampler_MansionWindowAperture,uv,0).r;
    return pane*saturate(dot(normal,-direction.xyz))*direction.w*(1-.29*p.x);
}

half3 MansionWindowIllumination(float3 p, half3 normal)
{
    if (_MansionWindowProjectionEnabled<.5) return 0;
    half value=WindowProjection(p,normal,_MansionWindowWorldToLocal0,_MansionWindowShear0.xy,
        _MansionWindowDirection0,TEXTURE2D_ARGS(_MansionWindowBlockers0,sampler_MansionWindowBlockers0));
    value+=WindowProjection(p,normal,_MansionWindowWorldToLocal1,_MansionWindowShear1.xy,
        _MansionWindowDirection1,TEXTURE2D_ARGS(_MansionWindowBlockers1,sampler_MansionWindowBlockers1));
    return value*half3(.31,.67,.79);
}

#endif
