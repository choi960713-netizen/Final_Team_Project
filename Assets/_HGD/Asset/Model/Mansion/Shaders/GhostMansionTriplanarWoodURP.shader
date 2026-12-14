Shader "HGD/GhostMansion/TriplanarWoodURP"
{
    Properties
    {
        [MainTexture] _BaseMap("Walnut Wood Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Wood Tint", Color) = (1.12, 1.04, 0.96, 1)
        [Normal] _BumpMap("Wood Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 1.5)) = 0.34
        _TileScale("World Tile Scale (per m)", Float) = 0.65
        _HorizontalGrain("Grain Direction (0=Vertical, 1=Horizontal)", Range(0, 1)) = 0.0
        _AgeVariation("Subtle Age Variation", Range(0, 1)) = 0.22
        _Smoothness("Smoothness", Range(0, 1)) = 0.24
        _Metallic("Metallic", Range(0, 1)) = 0.05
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
                float2 lightmapUV  : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
                DECLARE_LIGHTMAP_OR_SH(lightmapUV, vertexSH, 3);
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                float  _TileScale;
                float  _HorizontalGrain;
                half   _AgeVariation;
                half   _Smoothness;
                half   _Metallic;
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
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                OUTPUT_LIGHTMAP_UV(IN.lightmapUV, unity_LightmapST, OUT.lightmapUV);
                OUTPUT_SH(OUT.normalWS, OUT.vertexSH);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 pWS = IN.positionWS;
                float3 nGeom = normalize(IN.normalWS);

                // Sharp triplanar blend weights
                float3 blend = pow(abs(nGeom), 6.0);
                blend /= max(0.0001, blend.x + blend.y + blend.z);

                // World-space triplanar UVs:
                // Texture wood grain runs along U.
                // _HorizontalGrain < 0.5 -> Vertical grain on vertical faces (stiles, jambs, balusters)
                // _HorizontalGrain >= 0.5 -> Horizontal grain on horizontal rails (baseboards, dado rails, crown moldings, beams)
                float2 uvX = (_HorizontalGrain < 0.5) ? float2(pWS.y, pWS.z) * _TileScale : float2(pWS.z, pWS.y) * _TileScale;
                float2 uvY = float2(pWS.x, pWS.z) * _TileScale;
                float2 uvZ = (_HorizontalGrain < 0.5) ? float2(pWS.y, pWS.x) * _TileScale : float2(pWS.x, pWS.y) * _TileScale;

                // 1. Crisp hand-painted walnut albedo
                half3 cx = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 cy = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 cz = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 texCol = cx * (half)blend.x + cy * (half)blend.y + cz * (half)blend.z;

                // 2. Real Triplanar Whiteout Normal Mapping (aligned with vertical U = pWS.y!)
                half3 tnx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), _BumpScale);
                half3 tny = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), _BumpScale);
                half3 tnz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), _BumpScale);

                float3 nx = float3(nGeom.x, tnx.x + nGeom.y, tnx.y + nGeom.z);
                float3 ny = float3(tny.x + nGeom.x, nGeom.y, tny.y + nGeom.z);
                float3 nz = float3(tnz.y + nGeom.x, tnz.x + nGeom.y, nGeom.z);
                float3 nWS = normalize(nx * blend.x + ny * blend.y + nz * blend.z);

                // Haunted aged wood weathering: non-repeating damp grime, dusty patina & worn pale highlights
                float ageMacro = noise3D(pWS * 0.28 + float3(3.7, 1.9, 8.2));
                float ageFine  = noise3D(pWS * 1.65 + float3(11.3, 4.5, 2.7));
                float grimeMask = smoothstep(0.42, 0.78, ageMacro * 0.65 + ageFine * 0.35);
                float scuffMask = smoothstep(0.68, 0.86, ageFine * 0.7 + ageMacro * 0.3);

                half3 albedo = texCol * _BaseColor.rgb;
                // Dark aged damp/soot grime patches
                albedo = lerp(albedo, albedo * half3(0.58h, 0.55h, 0.52h), (half)(grimeMask * _AgeVariation));
                // Subtle worn/scuffed pale wood patina along edges & age spots
                albedo = lerp(albedo, albedo * half3(1.22h, 1.15h, 1.05h), (half)(scuffMask * _AgeVariation * 0.65));
                // Gentle worn polish & dust along upward-facing handrails & trim ledges
                albedo = lerp(albedo, albedo * half3(1.14h, 1.10h, 1.04h), (half)(saturate(nGeom.y) * 0.20));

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
                surfaceData.metallic = _Metallic;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = saturate(_Smoothness + (half)(saturate(nGeom.y) * 0.14 - grimeMask * 0.06));
                surfaceData.occlusion = 1.0h;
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
