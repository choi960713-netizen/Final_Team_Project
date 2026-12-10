Shader "HGD/Mansion/Window Haze"
{
    Properties
    {
        _Cookie("Window tracery", 2D) = "white" {}
        _Tint("Scattered moonlight", Color) = (0.33,0.61,0.75,1)
        _Density("Scattering per metre", Float) = 0.008
        _Length("Beam length", Float) = 18
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-15" "RenderType"="Transparent" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest Always
            Blend One One
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D(_Cookie);
            SAMPLER(sampler_Cookie);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Density;
                float _Length;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 screenUV = input.positionCS.xy / _ScaledScreenParams.xy;
                float depth = SampleSceneDepth(screenUV);
                #if !UNITY_REVERSED_Z
                depth = lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 cameraWS = GetCameraPositionWS();
                float3 endWS = ComputeWorldSpacePosition(screenUV,depth,UNITY_MATRIX_I_VP);
                float3 rayWS = normalize(input.positionWS-cameraWS);
                float3 origin = TransformWorldToObject(cameraWS);
                float3 direction = mul((float3x3)GetWorldToObjectMatrix(),rayWS);
                float3 inverse = (2*step(0,direction)-1) / max(abs(direction),1e-6);
                float3 a = (float3(-1,-1,0)-origin)*inverse;
                float3 b = (float3( 1, 1,1)-origin)*inverse;
                float3 entry = min(a,b);
                float3 leave = max(a,b);
                float start = max(0,max(entry.z,max(entry.x,entry.y)));
                float end = min(dot(endWS-cameraWS,rayWS),min(leave.z,min(leave.x,leave.y)));
                if (end <= start) return 0;
                float stride = (end-start)/20;
                float haze = 0;
                [loop] for (int i=0;i<20;i++)
                {
                    float3 p = origin+direction*(start+(i+.5)*stride);
                    float2 aperture = p.xy/max(.001,p.z);
                    if (max(abs(aperture.x),abs(aperture.y)) < 1)
                    {
                        float stop = smoothstep(1.4/_Length,3.8/_Length,p.z)
                                     * (1-smoothstep(.55,1,p.z));
                        float panes = SAMPLE_TEXTURE2D_LOD(_Cookie,sampler_Cookie,aperture*.5+.5,1).r;
                        haze += panes*stop;
                    }
                }
                return half4(_Tint.rgb*min(.11,haze*stride*_Density),0);
            }
            ENDHLSL
        }
    }
}
