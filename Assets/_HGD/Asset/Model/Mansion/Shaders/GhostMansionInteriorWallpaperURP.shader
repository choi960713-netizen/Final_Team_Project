Shader "HGD/GhostMansion/HauntedWallpaperURP"
{
    Properties
    {
        [MainTexture] _BaseMap("Wallpaper Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.86, 0.84, 0.79, 1)
        _OcclusionMap("Occlusion Map", 2D) = "white" {}
        _OcclusionStrength("Occlusion Strength", Range(0, 1)) = 0.65
        _Smoothness("Smoothness", Range(0, 1)) = 0.10

        [Header(Haunted Interior Wallpaper Decay)]
        _AgeYellow("Age Yellowing & Fade", Range(0, 1)) = 0.38
        _GrimeStrength("Mildew & Grime Blotches", Range(0, 1)) = 0.58
        _WaterStainStrength("Ceiling Water-Leak Streaks", Range(0, 1)) = 0.65
        _PeelStrength("Peeling Plaster Patches", Range(0, 1)) = 0.55
        _PlasterColor("Exposed Damp Plaster Color", Color) = (0.28, 0.25, 0.22, 1)
        _MoldColor("Damp Mold / Water Stain Color", Color) = (0.14, 0.15, 0.11, 1)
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS  : POSITION;
                float3 normalOS    : NORMAL;
                float2 uv          : TEXCOORD0;
                float2 lightmapUV  : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 positionWS  : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
                float  fogFactor   : TEXCOORD3;
                DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 4);
            };

            TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _OcclusionStrength;
                half   _Smoothness;
                half   _AgeYellow;
                half   _GrimeStrength;
                half   _WaterStainStrength;
                half   _PeelStrength;
                half4  _PlasterColor;
                half4  _MoldColor;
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
                return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
            }

            float fbm3D(float3 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * noise3D(p); p *= 2.05; a *= 0.5;
                v += a * noise3D(p); p *= 2.03; a *= 0.5;
                v += a * noise3D(p); p *= 2.04; a *= 0.5;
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
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                OUTPUT_LIGHTMAP_UV(IN.lightmapUV, unity_LightmapST, OUT.lightmapUV);
                OUTPUT_SH(OUT.normalWS, OUT.vertexSH);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 pWS = IN.positionWS;
                float3 nWS = normalize(IN.normalWS);

                half3 baseTex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb;
                half  aoTex = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, IN.uv).g;
                half  occ = lerp(1.0h, aoTex, _OcclusionStrength);

                half3 albedo = baseTex * _BaseColor.rgb;

                // 1. Non-repeating age yellowing & faded discoloration across rooms
                float macro = fbm3D(pWS * 0.13 + float3(2.4, 1.1, 6.8));
                float midN  = fbm3D(pWS * 0.52 + float3(9.7, 3.3, 4.2));
                float fineN = noise3D(pWS * 2.4 + float3(5.1, 7.2, 1.9));
                half luma = dot(albedo, half3(0.299h, 0.587h, 0.114h));
                half3 agedTone = half3(luma * 1.05h, luma * 0.98h, luma * 0.84h);
                albedo = lerp(albedo, agedTone, (half)(smoothstep(0.32, 0.72, macro) * _AgeYellow));

                // 2. Damp mildew & grime blotches (breaks all wallpaper repetition!)
                float grimeMask = smoothstep(0.42, 0.76, macro * 0.62 + midN * 0.38);
                albedo = lerp(albedo, albedo * half3(0.46h, 0.45h, 0.40h), (half)(grimeMask * _GrimeStrength));

                // 3. Ceiling water-leak streaks & damp brown rings (near 1F ceiling Y~7.4, 2F ceiling Y~18.0, and wainscot Y~1.8 / 9.8)
                float streakN = fbm3D(float3(pWS.x * 0.65, pWS.y * 0.11, pWS.z * 0.65) + float3(macro * 1.4, 0, macro * 1.4));
                float ceil1F = saturate(1.0 - max(0.0, 7.6 - pWS.y) / 3.2);
                float ceil2F = saturate(1.0 - max(0.0, 18.4 - pWS.y) / 4.2);
                float dado1F = saturate(1.0 - abs(pWS.y - 1.7) / 1.4) * 0.65;
                float dado2F = saturate(1.0 - abs(pWS.y - 9.8) / 1.4) * 0.65;
                float leakBand = saturate(ceil1F + ceil2F + dado1F + dado2F + 0.18);
                float leakMask = smoothstep(0.48, 0.76, streakN) * leakBand;
                albedo = lerp(albedo, _MoldColor.rgb + albedo * 0.25h, (half)(leakMask * _WaterStainStrength));

                // 4. Peeling / torn wallpaper patches exposing rough dark plaster beneath!
                float peelField = fbm3D(pWS * 0.24 + float3(15.3, 4.7, 11.2)) * 0.70 + midN * 0.30;
                float peelMask = smoothstep(0.65, 0.71, peelField) * _PeelStrength;
                // Dark curled-paper shadow edge right around the peeling patch
                float peelRim = smoothstep(0.61, 0.66, peelField) * (1.0 - smoothstep(0.66, 0.71, peelField)) * _PeelStrength;
                half3 plaster = _PlasterColor.rgb * (0.78h + 0.42h * (half)fineN);
                albedo = lerp(albedo, albedo * 0.42h, (half)(peelRim * 0.85));
                albedo = lerp(albedo, plaster, (half)peelMask);

                InputData inputData = (InputData)0;
                inputData.positionWS = pWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = nWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(pWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(pWS);
                inputData.fogCoord = InitializeInputDataFog(float4(pWS, 1.0), IN.fogFactor);
                inputData.bakedGI = SAMPLE_GI(IN.lightmapUV, IN.vertexSH, nWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = SAMPLE_SHADOWMASK(IN.lightmapUV);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = 0.0h;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = saturate(_Smoothness + (half)(leakMask * 0.12));
                surfaceData.occlusion = occ;
                surfaceData.alpha = 1.0h;

                half4 col = UniversalFragmentPBR(inputData, surfaceData);
                // 근접 조명에서도 벽지의 명암과 문양이 유지되도록 입사광을 압축한다.
                float3 flux = col.rgb / max(albedo, 0.065h);
                float peak = max(flux.r, max(flux.g, flux.b));
                col.rgb /= 1.0 + 0.58 * max(0.0, peak - 0.32);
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
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(IN.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lDir = normalize(_LightPosition - posWS);
                #else
                    float3 lDir = _LightDirection;
                #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, lDir));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = cs;
                return OUT;
            }
            half4 ShadowFrag(Varyings IN) : SV_Target { return 0; }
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
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings DepthVert(Attributes IN) { Varyings OUT; OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz); return OUT; }
            half4 DepthFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Varyings DNVert(Attributes IN) { Varyings OUT; OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz); OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS); return OUT; }
            half4 DNFrag(Varyings IN) : SV_Target { return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0h); }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
