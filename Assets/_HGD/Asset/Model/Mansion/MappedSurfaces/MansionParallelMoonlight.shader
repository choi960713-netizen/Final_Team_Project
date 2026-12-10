Shader "HGD/Mansion/Parallel Window Moonlight"
{
    Properties
    {
        _Aperture("Window shape and tracery", 2D) = "black" {}
        _Blockers("Distance to first opaque surface", 2D) = "white" {}
        _Tint("Moonlight tint", Color) = (0.43,0.68,0.82,1)
        _Shear("Downward and sideways direction", Vector) = (0,0,0,0)
        _Reach("Maximum beam distance in metres", Float) = 30
        _Scatter("Dust scatter per metre", Float) = 0.012
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-15" "RenderType"="Transparent" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One One
            ColorMask RGB

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Aperture);
            SAMPLER(sampler_Aperture);
            TEXTURE2D(_Blockers);
            SAMPLER(sampler_Blockers);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float4 _Shear;
                float _Reach;
                float _Scatter;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float4 p : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(p.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            float3 WindowSpace(float3 p)
            {
                return float3(p.x,p.yz-_Shear.xy*p.x);
            }

            float2 WindowUV(float3 windowPosition)
            {
                return windowPosition.zy*.5+.5;
            }

            float Aperture(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_Aperture,sampler_Aperture,uv,0).r;
            }

            float Blocker(float2 uv)
            {
                float2 packed = SAMPLE_TEXTURE2D_LOD(_Blockers,sampler_Blockers,uv,0).rg;
                return (packed.r*255*256+packed.g*255)/65535;
            }

            float RawDepth(float2 uv)
            {
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                return depth;
            }

            struct MoonlightOutput
            {
                half4 color : SV_Target;
                float depth : SV_Depth;
            };

            MoonlightOutput Frag(Varyings input)
            {
                float2 screenUV = input.positionCS.xy/_ScaledScreenParams.xy;
                float depth = RawDepth(screenUV);
                #if UNITY_REVERSED_Z
                bool hasSurface = depth > .000001;
                #else
                bool hasSurface = depth < .999999;
                #endif
                float3 surfaceWS = ComputeWorldSpacePosition(screenUV,depth,UNITY_MATRIX_I_VP);
                float3 cameraWS = GetCameraPositionWS();
                float3 rayWS = normalize(input.positionWS-cameraWS);
                float3 origin = WindowSpace(TransformWorldToObject(cameraWS));
                // The interior light volume is never drawn from the outside of this exterior wall.
                clip(origin.x+.0001);
                float3 dir = WindowSpace(mul((float3x3)GetWorldToObjectMatrix(),rayWS));
                float3 inverse = (2*step(0,dir)-1) / max(abs(dir),.000001);
                float3 a = (float3(0,-1,-1)-origin)*inverse;
                float3 b = (float3(1,1,1)-origin)*inverse;
                float3 low = min(a,b);
                float3 high = max(a,b);
                float first = max(0,max(low.x,max(low.y,low.z)));
                float last = min(high.x,min(high.y,high.z));
                if (hasSurface) last = min(last,dot(surfaceWS-cameraWS,rayWS));

                float stride = max(0,last-first)/24;
                float haze = 0;
                [loop] for (int i=0;i<24 && stride>0;i++)
                {
                    float3 p = origin+dir*(first+(i+.5)*stride);
                    float2 rayUV = WindowUV(p);
                    if (p.x <= Blocker(rayUV))
                        haze += Aperture(rayUV)*(1-.68*p.x)*(1+.28*exp(-13*p.x));
                }
                MoonlightOutput output;
                output.color = half4(_Tint.rgb*min(.13,haze*stride*_Scatter),0);
                // Test the first visible point of the volume against the actual opaque depth buffer.
                float4 nearCS = TransformWorldToHClip(cameraWS+rayWS*max(first,.025));
                output.depth = saturate(nearCS.z/nearCS.w);
                return output;
            }
            ENDHLSL
        }
    }
}
