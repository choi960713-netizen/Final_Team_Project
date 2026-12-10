Shader "HGD/Mansion/Painted Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Painted UV texture", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _AmbientFloor("Minimum light", Range(0,1)) = 0.40
        _EmissionStrength("Texture glow", Range(0,4)) = 0
        _DetailMode("Surface aging", Float) = 0
        _WeatherProfile("Weathering profile (1 interior, 2 masonry, 3 trim)", Float) = 0
        _WeatherAmount("Weathering strength", Range(0,1)) = 0
        _LocalMapping("Project texture in model units", Float) = 0
        _TileMeters("Texture repeat in metres", Vector) = (1,1,1,0)
        _Underside("Use ceiling finish on lower face", Float) = 0
        _UnderMap("Ceiling underside texture", 2D) = "white" {}
        _UnderTint("Ceiling underside tint", Color) = (1,1,1,1)
        _UnderRepeat("Ceiling underside repeat", Vector) = (1.8,1.8,0,0)
        _UnderCutoff("Ceiling underside slope", Range(.1,.95)) = .67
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
            half _WeatherProfile;
            half _WeatherAmount;
            half _LocalMapping;
            half _Underside;
            float4 _TileMeters;
            float4 _UnderRepeat;
            half4 _UnderTint;
            half _UnderCutoff;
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "MappedSurfaces/MansionWindowProjection.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_UnderMap);
            SAMPLER(sampler_UnderMap);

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
                float3 positionMeters : TEXCOORD5;
                half3 mappingNormal : TEXCOORD6;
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
                float4x4 model = GetObjectToWorldMatrix();
                float3 metres = float3(length(float3(model._m00,model._m10,model._m20)),
                                       length(float3(model._m01,model._m11,model._m21)),
                                       length(float3(model._m02,model._m12,model._m22)));
                output.positionMeters = input.positionOS.xyz*metres;
                output.mappingNormal = input.normalOS/max(metres,float3(.0001,.0001,.0001));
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
                float h = abs(normal.x) > abs(normal.z) ? p.z : p.x;
                if (_DetailMode < 1.5)
                {
                    float2 coord = abs(normal.y) > .65 ? p.xz * .53 : float2(h * .49, p.y * .25);
                    return lerp(.70, 1.02, smoothstep(.22, .77, SurfaceNoise(coord)));
                }
                if (_DetailMode < 3.5)
                {
                    bool ashlar = _DetailMode < 2.5;
                    float2 plane = abs(normal.y) > .67 ? p.xz : float2(h, p.y);
                    float2 stone = plane / float2(ashlar ? 2.52 : 1.72, ashlar ? .91 : .90);
                    float wear = SurfaceNoise(plane * 12.7) - .5;
                    stone += float2(wear * .038, wear * .044);
                    float row = floor(stone.y);
                    stone.x += .5 * fmod(abs(row), 2);
                    float2 uv = frac(stone);
                    float edge = min(min(uv.x, 1 - uv.x), min(uv.y, 1 - uv.y));
                    half block = lerp(.78, 1.14, PatternHash(floor(stone)));
                    half lip = (1 - smoothstep(.04, .10, edge)) * smoothstep(.018, .039, edge);
                    return lerp(ashlar ? .60 : .54, block + lip * .08, smoothstep(.012, .041, edge));
                }
                return lerp(.69, 1.31, SurfaceNoise(p.xz * .19)) * lerp(.82, 1.08, SurfaceNoise(p.xz * 7.6));
            }

            half3 ApplyWeathering(half3 color, float3 p, half3 normal)
            {
                if (_WeatherProfile < .5 || _WeatherAmount <= .001)
                    return color;
                float2 q = abs(normal.y) > .65 ? p.xz :
                    float2(abs(normal.x) > abs(normal.z) ? p.z : p.x, p.y);
                float broad = SurfaceNoise(q * float2(.36,.43) + float2(8.3,3.7));
                float small = SurfaceNoise(q * float2(2.68,2.11) + 5.4);
                float pores = SurfaceNoise(q * 16.3);
                float seepage = SurfaceNoise(q * float2(2.9,.16) +
                    float2(SurfaceNoise(q * .27)*.34, 8.1));
                float streak = smoothstep(.54,.84,seepage) *
                    smoothstep(.30,.73,SurfaceNoise(q * float2(.26,.48) + 13.6));
                half3 worn;
                if (_WeatherProfile < 1.5)
                {
                    float grime = smoothstep(.36,.75,broad*.74 + small*.26);
                    float powder = smoothstep(.61,.85, small*.75 + pores*.25) * (1-grime);
                    worn = color * lerp(half3(1.04,1.00,.91),half3(.47,.42,.34),grime);
                    worn = lerp(worn, half3(.27,.21,.145), .17*powder);
                    worn *= 1 - .29*streak;
                }
                else
                {
                    float lichen = smoothstep(.48,.72, broad*.50 + small*.33 + pores*.17);
                    float carbon = smoothstep(.42,.81,broad*.82 + small*.18);
                    float grit = lerp(.89,1.12,pores);
                    bool masonry = _WeatherProfile < 2.5;
                    float sheet = smoothstep(.36,.72,SurfaceNoise(q * float2(.82,.098) + float2(5.9,13.0)));
                    float pockets = smoothstep(.29,.62,SurfaceNoise(q * float2(.23,.35) + float2(11.0,2.0)));
                    float runOff = max(streak, sheet * pockets * .82);
                    worn = color * grit * lerp(1.16,masonry ? .47 : .60,carbon);
                    worn = lerp(worn, worn*half3(.52,.62,.38) + half3(.018,.029,.012),
                                lichen * (masonry ? .85 : .51));
                    worn *= 1 - runOff * (masonry ? .66 : .34);
                }
                return lerp(color,worn,_WeatherAmount);
            }

            half3 MappedPaint(Varyings input)
            {
                if (_LocalMapping < .5)
                    return SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                float3 p = input.positionMeters / max(_TileMeters.xyz,float3(.02,.02,.02));
                half3 weight = pow(abs(normalize(input.mappingNormal)),5);
                weight /= max(dot(weight,half3(1,1,1)),.0001);
                return SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.zy).rgb*weight.x +
                       SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xz).rgb*weight.y +
                       SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,p.xy).rgb*weight.z;
            }

            half4 Fragment(Varyings input, FRONT_FACE_TYPE frontFace : FRONT_FACE_SEMANTIC) : SV_Target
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
                half3 painted = MappedPaint(input) * _BaseColor.rgb;
                half roughnessFinish = _Smoothness;
                half viewedNormal = inputData.normalWS.y*IS_FRONT_VFACE(frontFace,1.0,-1.0);
                if (_Underside > .5 && viewedNormal < -_UnderCutoff)
                {
                    float2 ceilingUV = input.positionMeters.xz/max(_UnderRepeat.xy,float2(.02,.02));
                    painted = SAMPLE_TEXTURE2D(_UnderMap,sampler_UnderMap,ceilingUV).rgb * _UnderTint.rgb;
                    painted *= lerp(.73,1.12,SurfaceNoise(input.positionWS.xz*.57));
                    roughnessFinish = .075;
                }
                else
                {
                    painted *= SurfaceDetail(input.positionWS, inputData.normalWS);
                    painted = ApplyWeathering(painted,input.positionWS,inputData.normalWS);
                }
                Light primary = GetMainLight(shadowCoord);
                half3 sight = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 halfway = SafeNormalize(sight + primary.direction);
                half gloss = pow(saturate(dot(inputData.normalWS, halfway)), lerp(8.0h, 48.0h, roughnessFinish))
                           * roughnessFinish * primary.shadowAttenuation * saturate(dot(inputData.normalWS, primary.direction));
                half3 shine = primary.color * gloss * lerp(.022h, .14h, _Metallic);
                half3 moonlight = MansionWindowIllumination(input.positionWS,inputData.normalWS);
                return half4(MixFog(painted * (illumination + _EmissionStrength + moonlight) + moonlight*.08 + shine,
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
