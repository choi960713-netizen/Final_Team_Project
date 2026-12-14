Shader "HGD/GhostMansion/ExteriorWeatheringURP"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.86, 0.85, 0.82, 1)
        [Normal] _BumpMap("Stone Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 1.5)) = 0.0
        _UseTriplanar("Use World Triplanar (0=UV0, 1=Triplanar)", Float) = 0.0
        _TriplanarScale("Triplanar Scale (per m)", Float) = 0.45
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 0.72
        _Smoothness("Smoothness", Range(0, 1)) = 0.16
        _Metallic("Metallic", Range(0, 1)) = 0.0
        _Desaturate("Age Desaturation", Range(0, 1)) = 0.28

        [Header(World Space Haunted Weathering)]
        _DampHeight("Rising Damp Height (m)", Float) = 3.8
        _DampStrength("Rising Damp Strength", Range(0, 1)) = 0.62
        _DampColor("Rising Damp / Moss Color", Color) = (0.11, 0.14, 0.10, 1)

        _StreakStrength("Rain & Soot Drip Streaks", Range(0, 1)) = 0.68
        _StreakColor("Soot / Rain Stain Color", Color) = (0.09, 0.09, 0.10, 1)

        _BlotchStrength("Large Grime & Age Blotches", Range(0, 1)) = 0.56
        _MossStrength("Creeping Lichen & Moss", Range(0, 1)) = 0.48
        _MossColor("Lichen Moss Color", Color) = (0.13, 0.20, 0.10, 1)

        _MoonAmbientBoost("Moonlit Shadow Readability", Range(0, 0.25)) = 0.038
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float4 color       : COLOR;
                float  fogFactor   : TEXCOORD3;
            };

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);      SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                float  _UseTriplanar;
                float  _TriplanarScale;
                half   _OcclusionStrength;
                half   _Smoothness;
                half   _Metallic;
                half   _Desaturate;
                float  _DampHeight;
                half   _DampStrength;
                half4  _DampColor;
                half   _StreakStrength;
                half4  _StreakColor;
                half   _BlotchStrength;
                half   _MossStrength;
                half4  _MossColor;
                half   _MoonAmbientBoost;
            CBUFFER_END

            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash31(i + float3(0,0,0));
                float n100 = hash31(i + float3(1,0,0));
                float n010 = hash31(i + float3(0,1,0));
                float n110 = hash31(i + float3(1,1,0));
                float n001 = hash31(i + float3(0,0,1));
                float n101 = hash31(i + float3(1,0,1));
                float n011 = hash31(i + float3(0,1,1));
                float n111 = hash31(i + float3(1,1,1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            float fbm3D(float3 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * noise3D(p); p *= 2.07; a *= 0.5;
                v += a * noise3D(p); p *= 2.03; a *= 0.5;
                v += a * noise3D(p); p *= 2.05; a *= 0.5;
                v += a * noise3D(p);
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 pWS = IN.positionWS;
                float3 nGeom = normalize(IN.normalWS);
                float3 nWS = nGeom;

                half4 baseSample;
                if (_UseTriplanar > 0.5)
                {
                    float3 blend = pow(abs(nGeom), 6.0);
                    blend /= max(0.0001, blend.x + blend.y + blend.z);
                    float2 uvX = float2(pWS.z, pWS.y) * _TriplanarScale;
                    float2 uvY = float2(pWS.x, pWS.z) * _TriplanarScale;
                    float2 uvZ = float2(pWS.x, pWS.y) * _TriplanarScale;
                    half3 cx = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                    half3 cy = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                    half3 cz = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                    baseSample = half4(cx * (half)blend.x + cy * (half)blend.y + cz * (half)blend.z, 1.0h);

                    if (_BumpScale > 0.001h)
                    {
                        half3 tnx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                        half3 tny = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                        half3 tnz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);
                        float3 nx = float3(nGeom.x, tnx.y + nGeom.y, tnx.x + nGeom.z);
                        float3 ny = float3(tny.x + nGeom.x, nGeom.y, tny.y + nGeom.z);
                        float3 nz = float3(tnz.x + nGeom.x, tnz.y + nGeom.y, nGeom.z);
                        nWS = normalize(nx * blend.x + ny * blend.y + nz * blend.z);
                    }
                }
                else
                {
                    baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                }
                half  aoTex = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, IN.uv).g;
                half  occ = lerp(1.0h, aoTex, _OcclusionStrength);

                half vAO = (IN.color.a > 0.5h && IN.color.r > 0.15h) ? IN.color.r : 1.0h;
                occ *= lerp(1.0h, vAO, 0.35h);

                // Slightly age-desaturate stone so it feels damp, cold & centuries old
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half luma = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                albedo = lerp(albedo, half3(luma, luma * 1.01h, luma * 1.03h), _Desaturate);

                // 1. Large non-repeating world-space grime, damp patches & bleached age variation
                float macroAge = fbm3D(pWS * 0.085 + float3(3.1, 1.7, 5.3));
                float midGrime = fbm3D(pWS * 0.38 + float3(11.4, 2.2, 7.8));
                float grimeMask = smoothstep(0.36, 0.72, macroAge * 0.65 + midGrime * 0.35);
                float darkPatch = smoothstep(0.56, 0.80, fbm3D(pWS * 0.14 + float3(21.7, 5.1, 13.4)));
                float bleachMask = smoothstep(0.64, 0.86, macroAge);

                albedo = lerp(albedo, albedo * half3(0.42h, 0.41h, 0.44h), (half)(grimeMask * _BlotchStrength));
                albedo = lerp(albedo, albedo * half3(0.32h, 0.33h, 0.36h), (half)(darkPatch * _BlotchStrength * 0.75));
                albedo = lerp(albedo, albedo * half3(1.10h, 1.09h, 1.06h), (half)(bleachMask * 0.18));

                // 2. Crisp vertical rain-water & soot drip streaks (under eaves, belt course, sills & gables)
                float warp = (macroAge - 0.5) * 1.8;
                float3 streakA = float3(pWS.x * 0.55 + warp, pWS.y * 0.065, pWS.z * 0.55 + warp);
                float3 streakB = float3(pWS.x * 1.65, pWS.y * 0.11, pWS.z * 1.65);
                float sA = fbm3D(streakA);
                float sB = fbm3D(streakB + float3(4.2, 0.0, 9.1));
                float streakRaw = smoothstep(0.48, 0.76, sA * 0.62 + sB * 0.38);
                // Stronger under roof eaves (Y~15-19), 2F belt course (Y~7.6), and window ledges
                float eaveDrip = saturate(1.0 - max(0.0, 16.5 - pWS.y) / 6.5) * 0.70;
                float beltDrip = saturate(1.0 - abs(pWS.y - 6.8) / 2.6) * 0.65;
                float sillDrip = saturate(1.0 - abs(pWS.y - 10.6) / 2.2) * 0.45;
                float streakMask = streakRaw * saturate(0.32 + eaveDrip + beltDrip + sillDrip);
                albedo = lerp(albedo, _StreakColor.rgb + albedo * 0.24h, (half)(streakMask * _StreakStrength));

                // 3. Rising damp / mud / wet algae creeping up from ground (Y = 0 .. _DampHeight)
                float dampNoise = fbm3D(pWS * 0.30 + float3(0, 2.5, 0));
                float dampH = _DampHeight * (0.45 + 1.05 * dampNoise);
                float dampMask = saturate(1.0 - (pWS.y / max(0.25, dampH)));
                dampMask = pow(dampMask, 1.65);
                albedo = lerp(albedo, _DampColor.rgb * (0.45h + 0.55h * baseSample.rgb), (half)(dampMask * _DampStrength));

                // 4. Creeping moss & weathered lichen (mortar joints, lower walls, damp zones & upward ledges)
                float mossN = fbm3D(pWS * 0.26 + float3(19.2, 4.1, 8.7));
                float creviceBoost = saturate((1.0 - aoTex) * 2.0) * 0.36;
                float upBoost = saturate(nWS.y) * 0.38;
                float mossMask = smoothstep(0.52, 0.76, mossN + creviceBoost + upBoost + dampMask * 0.30);
                albedo = lerp(albedo, _MossColor.rgb, (half)(mossMask * _MossStrength));

                // Subtle mortar crevice darkening
                albedo *= lerp(1.0h, aoTex, 0.28h);

                half smooth = saturate(_Smoothness + (half)(dampMask * 0.16 + streakMask * 0.08 - mossMask * 0.10));

                InputData inputData = (InputData)0;
                inputData.positionWS = pWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = nWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(pWS);
                inputData.fogCoord = InitializeInputDataFog(float4(pWS, 1.0), IN.fogFactor);
                inputData.bakedGI = SampleSH(nWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = smooth;
                surfaceData.occlusion = occ;
                surfaceData.emission = albedo * half3(0.45h, 0.58h, 0.85h) * _MoonAmbientBoost * occ;
                surfaceData.alpha = 1.0h;

                half4 col = UniversalFragmentPBR(inputData, surfaceData);
                col.rgb = MixFog(col.rgb, inputData.fogCoord);
                return col;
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
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowFrag(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
