
Shader "HGD/MansionPlayer"
{
    Properties
    {
        // 기본 텍스처 및 색상
        [MainTexture] _BaseMap ("Base Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)

        // 툰 그림자 설정
        _ShadowColor ("Shadow Color", Color) = (0.45,0.45,0.55,1)
        _ShadowThreshold ("Shadow Threshold", Range(0,1)) = 0.5
        _ShadowSmoothness ("Shadow Smoothness", Range(0.001,0.5)) = 0.02
        _ShadowStrength ("Shadow Strength", Range(0,1)) = 1

        // 전체 밝기
        _Brightness ("Brightness", Range(0,2)) = 1
        _AmbientBrightness ("Minimum Ambient Light", Range(0,1)) = 0.22
        _AdditionalLightStrength ("Point and Spot Light Strength", Range(0,2)) = 0.75

        // 외곽선 설정
        [Toggle] _OutlineEnabled ("Outline Enabled", Float) = 1
        _OutlineColor ("Outline Color", Color) = (0.08,0.08,0.08,1)
        _OutlineWidth ("Outline Width", Range(0,0.1)) = 0.005

        // 림 라이트 설정
        [Toggle] _RimEnabled ("Rim Enabled", Float) = 1
        [HDR] _RimColor ("Rim Color", Color) = (1,1,1,1)
        _RimPower ("Rim Power", Range(0.1,10)) = 3
        _RimIntensity ("Rim Intensity", Range(0,2)) = 0.3

        // 폴리곤 아트 설정
        [Toggle] _FlatShading ("Flat Shading", Float) = 0

        [HideInInspector] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE

        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float4 _ShadowColor;
            float _ShadowThreshold;
            float _ShadowSmoothness;
            float _ShadowStrength;
            float _Brightness;
            float _AmbientBrightness;
            float _AdditionalLightStrength;
            float _OutlineEnabled;
            float4 _OutlineColor;
            float _OutlineWidth;
            float _RimEnabled;
            float4 _RimColor;
            float _RimPower;
            float _RimIntensity;
            float _FlatShading;
            float _Cull;
        CBUFFER_END

        float3 ToonNormal(float3 positionWS, float3 normalWS)
        {
            float3 normal = NormalizeNormalPerPixel(normalWS);
            if (_FlatShading < .5)
                return normal;
            float3 face = cross(ddy(positionWS), ddx(positionWS));
            float squareLength = dot(face, face);
            if (squareLength < 1e-16)
                return normal;
            face *= rsqrt(squareLength);
            return dot(face, normal) < 0 ? -face : face;
        }

        half3 ToonDirectLight(float3 normalWS, Light light)
        {
            half diffuse = saturate(dot(normalWS, light.direction));
            half band = smoothstep(_ShadowThreshold - _ShadowSmoothness,
                                   _ShadowThreshold + _ShadowSmoothness, diffuse);
            float3 energy = light.color * light.distanceAttenuation * light.shadowAttenuation;
            energy /= 1.0 + .44 * max(energy.r,max(energy.g,energy.b));
            return energy * lerp(.055,1.0,band*.68 + diffuse*.32);
        }

        ENDHLSL

        // 외곽선 렌더링
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM

            #pragma vertex OutlineVert
            #pragma fragment OutlineFrag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fogFactor : TEXCOORD0;
            };

            Varyings OutlineVert(Attributes input)
            {
                Varyings output;

                // 정점의 노멀 방향으로 메시 확장
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                positionWS += normalWS * _OutlineWidth * _OutlineEnabled;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

                return output;
            }

            half4 OutlineFrag(Varyings input) : SV_Target
            {
                // 외곽선 비활성화 시 렌더링 제외
                clip(_OutlineEnabled - 0.5);

                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), _OutlineColor.a);
            }

            ENDHLSL
        }

        // 메인 툰 셰이딩
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM

            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                float fogFactor : TEXCOORD4;
                half3 vertexLight : TEXCOORD5;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);

                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.shadowCoord = GetShadowCoord(positionInputs);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.vertexLight = VertexLighting(output.positionWS, output.normalWS);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 기본 텍스처 색상
                half4 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                float3 normalWS = ToonNormal(input.positionWS, input.normalWS);
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    inputData.shadowCoord = input.shadowCoord;
                #else
                    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif

                const half4 shadowMask = half4(1,1,1,1);
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, shadowMask);
                half3 direct = ToonDirectLight(normalWS, mainLight);
                half3 additional = 0;
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    additional = input.vertexLight;
                #endif
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    #if USE_CLUSTER_LIGHT_LOOP
                        UNITY_LOOP for (uint lightIndex = 0;
                            lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); ++lightIndex)
                        {
                            additional += ToonDirectLight(normalWS, GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask));
                        }
                    #endif
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        additional += ToonDirectLight(normalWS, GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask));
                    LIGHT_LOOP_END
                #endif
                half3 ambient = (max(0, SampleSH(normalWS))*.62 + _AmbientBrightness * lerp(.64,1.12,saturate(normalWS.y*.5+.5))) *
                                lerp(half3(1,1,1), _ShadowColor.rgb, _ShadowStrength);
                half3 illumination = ambient + direct + additional * _AdditionalLightStrength;
                half luminance = dot(baseColor.rgb,half3(.299,.587,.114));
                half3 finalColor = lerp(luminance.xxx,baseColor.rgb,.84) * illumination;

                // 카메라 방향 계산
                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // 캐릭터 가장자리 림 라이트 계산
                float rim = 1.0 - saturate(dot(normalWS, viewDir));

                rim = pow(rim, _RimPower);

                half rimLight = saturate(max(illumination.r, max(illumination.g, illumination.b)));
                finalColor += rim * _RimColor.rgb * _RimIntensity * _RimEnabled * rimLight;

                // 전체 밝기 적용
                finalColor *= _Brightness;

                // 씬 안개 적용
                finalColor = MixFog(finalColor, input.fogFactor);

                return half4(finalColor, 1);
            }

            ENDHLSL
        }

        // 다른 오브젝트에 그림자를 생성
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM

            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct ShadowAttributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct ShadowVaryings
            {
                float4 positionCS : SV_POSITION;
            };

            ShadowVaryings ShadowVert(ShadowAttributes input)
            {
                ShadowVaryings output;

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));

                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, output.positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, output.positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif

                return output;
            }

            half4 ShadowFrag(ShadowVaryings input) : SV_Target
            {
                return 0;
            }

            ENDHLSL
        }

        // 깊이 텍스처 지원
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM

            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            float4 DepthVert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 DepthFrag(float4 positionCS : SV_POSITION) : SV_Target
            {
                return positionCS.z;
            }

            ENDHLSL
        }
        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            DepthNormalsVaryings DepthNormalsVert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                DepthNormalsVaryings output;
                output.positionWS = TransformObjectToWorld(positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 DepthNormalsFrag(DepthNormalsVaryings input) : SV_Target
            {
                float3 normalWS = ToonNormal(input.positionWS, input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 oct = PackNormalOctQuadEncode(normalWS) * .5 + .5;
                    return half4(PackFloat2To888(saturate(oct)), 0);
                #else
                    return half4(normalWS, 0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack Off
}
