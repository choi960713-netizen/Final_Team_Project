Shader "HGD/Mansion/Painted Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Painted UV texture", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _AmbientFloor("Minimum light", Range(0,1)) = 0.40
        _EmissionStrength("Texture glow", Range(0,4)) = 0
        _DetailMode("Surface aging", Float) = 0
        _Smoothness("Smoothness", Range(0,1)) = .18
        _Metallic("Metallic", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull]
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _AmbientFloor;
            half _EmissionStrength;
            half _DetailMode;
            half _Smoothness;
            half _Metallic;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "PaintedForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half4 vertexLightAndFog : TEXCOORD3;
                float4 screenPos : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.vertexLightAndFog = half4(VertexLighting(output.positionWS, output.normalWS),
                                                ComputeFogFactor(output.positionCS.z));
                return output;
            }

            half3 Diffuse(half3 normalWS, Light light)
            {
                return light.color * (saturate(dot(normalWS, light.direction))
                     * light.distanceAttenuation * light.shadowAttenuation);
            }

            float PatternHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }

            float SurfaceNoise(float2 p)
            {
                float2 tile = floor(p);
                float2 f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(PatternHash(tile), PatternHash(tile + float2(1, 0)), f.x),
                            lerp(PatternHash(tile + float2(0, 1)), PatternHash(tile + 1), f.x), f.y);
            }

            half SurfaceDetail(float3 p, half3 normal)
            {
                if (_DetailMode < .5)
                    return 1;
                float h = p.x + p.z;
                if (_DetailMode < 1.5)
                {
                    float2 coord = abs(normal.y) > .65 ? p.xz * .53 : float2(h * .67, p.y * .19);
                    return lerp(.48, .99, smoothstep(.22, .77, SurfaceNoise(coord)));
                }
                if (_DetailMode < 3.5)
                {
                    bool ashlar = _DetailMode < 2.5;
                    float2 stone = float2(h / (ashlar ? 2.52 : 1.72), p.y / (ashlar ? .91 : .90));
                    float row = floor(stone.y);
                    stone.x += .5 * fmod(abs(row), 2);
                    float2 uv = frac(stone);
                    float edge = min(min(uv.x, 1 - uv.x), min(uv.y, 1 - uv.y));
                    half block = lerp(.67, 1.13, PatternHash(floor(stone)));
                    return lerp(ashlar ? .56 : .49, block, smoothstep(.018, .055, edge));
                }
                return lerp(.69, 1.31, SurfaceNoise(p.xz * .19)) * lerp(.82, 1.08, SurfaceNoise(p.xz * 7.6));
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = NormalizeNormalPerPixel(input.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = input.screenPos;
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                half3 illumination = max(SampleSH(inputData.normalWS), _AmbientFloor)
                                   + Diffuse(inputData.normalWS, GetMainLight(shadowCoord));
                #if defined(_ADDITIONAL_LIGHTS_VERTEX)
                    illumination += input.vertexLightAndFog.xyz;
                #endif
                #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
                    const half4 shadowMask = half4(1,1,1,1);
                    #if USE_CLUSTER_LIGHT_LOOP
                    UNITY_LOOP for (uint lightIndex = 0;
                                    lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS);
                                    ++lightIndex)
                    {
                        illumination += Diffuse(inputData.normalWS,
                                        GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask));
                    }
                    #endif
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        illumination += Diffuse(inputData.normalWS,
                                        GetAdditionalLight(lightIndex, inputData.positionWS, shadowMask));
                    LIGHT_LOOP_END
                #endif
                half3 painted = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                painted *= SurfaceDetail(input.positionWS, inputData.normalWS);
                Light primary = GetMainLight(shadowCoord);
                half3 sight = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfway = SafeNormalize(sight + primary.direction);
                half gloss = pow(saturate(dot(inputData.normalWS, halfway)), lerp(8.0h, 48.0h, _Smoothness))
                           * _Smoothness * primary.shadowAttenuation * saturate(dot(inputData.normalWS, primary.direction));
                half3 shine = primary.color * gloss * lerp(.022h, .14h, _Metallic);
                return half4(MixFog(painted * (illumination + _EmissionStrength) + shine,
                                  input.vertexLightAndFog.w), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct ShadowAttributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            float4 ShadowVertex(ShadowAttributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 p = TransformObjectToWorld(input.positionOS);
                float3 n = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 direction = normalize(_LightPosition - p);
                #else
                    float3 direction = _LightDirection;
                #endif
                float4 clip = TransformWorldToHClip(ApplyShadowBias(p, n, direction));
                #if UNITY_REVERSED_Z
                    clip.z = min(clip.z, clip.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    clip.z = max(clip.z, clip.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return clip;
            }
            half4 ShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            struct DepthAttributes
            {
                float3 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct DepthVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            DepthVaryings DepthVertex(DepthAttributes input)
            {
                DepthVaryings output = (DepthVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS);
                return output;
            }
            half DepthFragment(DepthVaryings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }
    }
    FallBack Off
}
