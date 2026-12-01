
Shader "HGD/ToonShader"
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings OutlineVert(Attributes input)
            {
                Varyings output;

                // 정점의 노멀 방향으로 메시 확장
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                positionWS += normalWS * _OutlineWidth * _OutlineEnabled;

                output.positionCS = TransformWorldToHClip(positionWS);

                return output;
            }

            half4 OutlineFrag(Varyings input) : SV_Target
            {
                // 외곽선 비활성화 시 렌더링 제외
                clip(_OutlineEnabled - 0.5);

                return _OutlineColor;
            }

            ENDHLSL
        }

        // 메인 툰 셰이딩
        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForwardOnly" }

            Cull Back
            ZWrite On

            HLSLPROGRAM

            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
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

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 기본 텍스처 색상
                half4 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;

                // 월드 공간 노멀
                float3 normalWS = normalize(input.normalWS);

                // 삼각형 면 단위 노멀 계산
                float3 flatNormal = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));

                // 노멀 방향 보정
                flatNormal *= dot(flatNormal, normalWS) < 0 ? -1 : 1;

                // 부드러운 노멀과 폴리곤 노멀 선택
                normalWS = normalize(lerp(normalWS, flatNormal, _FlatShading));

                // 메인 광원 및 실시간 그림자 정보
                float4 shadowCoord = input.shadowCoord;

                #if !defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif

                Light mainLight = GetMainLight(shadowCoord);

                // 노멀과 광원 방향의 내적
                float NdotL = saturate(dot(normalWS, mainLight.direction));

                // 툰 명암 경계 생성
                float toon = smoothstep(
                    _ShadowThreshold - _ShadowSmoothness,
                    _ShadowThreshold + _ShadowSmoothness,
                    NdotL
                );

                // 실시간 그림자 적용
                toon *= mainLight.shadowAttenuation;

                // 밝은 색과 그림자 색 혼합
                half3 shadowColor = baseColor.rgb * _ShadowColor.rgb;

                shadowColor = lerp(baseColor.rgb, shadowColor, _ShadowStrength);

                half3 finalColor = lerp(shadowColor, baseColor.rgb * mainLight.color, toon);

                // 카메라 방향 계산
                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);

                // 캐릭터 가장자리 림 라이트 계산
                float rim = 1.0 - saturate(dot(normalWS, viewDir));

                rim = pow(rim, _RimPower);

                finalColor += rim * _RimColor.rgb * _RimIntensity * _RimEnabled;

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

            Cull Back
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

            Cull Back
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
    }

    FallBack Off
}
