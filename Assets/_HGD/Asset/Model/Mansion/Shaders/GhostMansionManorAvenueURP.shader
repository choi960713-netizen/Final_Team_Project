Shader "HGD/GhostMansion/GrandManorAvenueURP"
{
    Properties
    {
        [MainTexture] _StoneTex("Chiseled Stone Detail", 2D) = "white" {}
        [Normal] _StoneNrm("Chiseled Stone Normal", 2D) = "bump" {}
        _BumpScale("Stone Relief Strength", Range(0, 1.5)) = 0.48
        _BaseColor("Stone Base Tint", Color) = (0.78, 0.76, 0.72, 1)
        _MortarColor("Damp Mortar & Soil Color", Color) = (0.11, 0.11, 0.09, 1)
        _MossColor("Creeping Edge Moss Color", Color) = (0.13, 0.21, 0.09, 1)
        _PuddleStrength("Rain Puddle Wetness", Range(0, 1)) = 0.72
        _AvenueCenterZ("Avenue Center Z", Float) = 0.0
        _AvenueHalfWidth("Avenue Half Width", Float) = 3.25
        _MoonAmbientBoost("Moonlit Readability", Range(0, 0.2)) = 0.035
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
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            TEXTURE2D(_StoneTex); SAMPLER(sampler_StoneTex);
            TEXTURE2D(_StoneNrm); SAMPLER(sampler_StoneNrm);

            CBUFFER_START(UnityPerMaterial)
                half   _BumpScale;
                half4  _BaseColor;
                half4  _MortarColor;
                half4  _MossColor;
                half   _PuddleStrength;
                float  _AvenueCenterZ;
                float  _AvenueHalfWidth;
                half   _MoonAmbientBoost;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
            }

            float2 hash22(float2 p)
            {
                return float2(hash21(p), hash21(p + float2(19.7, 43.1)));
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(hash21(i), hash21(i + float2(1,0)), f.x),
                    lerp(hash21(i + float2(0,1)), hash21(i + float2(1,1)), f.x),
                    f.y
                );
            }

            float fbm2D(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * noise2D(p); p *= 2.04; a *= 0.5;
                v += a * noise2D(p); p *= 2.03; a *= 0.5;
                v += a * noise2D(p); p *= 2.05; a *= 0.5;
                v += a * noise2D(p);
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
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 pWS = IN.positionWS;
                float3 nGeom = normalize(IN.normalWS);

                // Distance from center of the front avenue
                float zRel = pWS.z - _AvenueCenterZ;
                float absZ = abs(zRel);
                bool isFrontAvenue = (pWS.x > 21.0 && pWS.x < 52.0 && absZ < _AvenueHalfWidth + 0.6);

                // Organic jitter so mortar lines look hand-laid & weathered (never rigid grid!)
                float2 warp = float2(fbm2D(pWS.xz * 1.4) - 0.5, fbm2D(pWS.xz * 1.4 + 7.3) - 0.5) * 0.075;
                float2 wp = pWS.xz + warp;

                // Running-bond large irregular European manor flagstones (unique size/offset per row & slab!)
                float2 cellID;
                float2 cellUV;
                float mortarDist;

                if (isFrontAvenue && absZ > _AvenueHalfWidth - 0.68)
                {
                    // Heavy dressed stone curbing framing both edges of the grand entrance avenue!
                    float curbRow = floor(wp.x / 1.35);
                    cellID = float2(curbRow, sign(zRel) * 99.0);
                    float fx = frac(wp.x / 1.35);
                    float fz = saturate((absZ - (_AvenueHalfWidth - 0.68)) / 0.68);
                    cellUV = float2(fx, fz);
                    mortarDist = min(min(fx, 1.0 - fx) * 1.35, min(fz, 1.0 - fz) * 0.68);
                }
                else
                {
                    // Irregular staggered grand European granite flagstones (~1.15m x 0.88m)
                    float rowH = 0.88;
                    float rowIdx = floor(wp.y / rowH);
                    float rowRand = hash21(float2(rowIdx, 3.1));
                    float slabW = lerp(0.95, 1.48, rowRand);
                    float rowShift = hash21(float2(rowIdx, 11.7)) * slabW;
                    float colIdx = floor((wp.x + rowShift) / slabW);

                    cellID = float2(colIdx, rowIdx);
                    float fx = frac((wp.x + rowShift) / slabW);
                    float fy = frac(wp.y / rowH);
                    cellUV = float2(fx, fy);
                    mortarDist = min(min(fx, 1.0 - fx) * slabW, min(fy, 1.0 - fy) * rowH);
                }

                // Single bespoke circular stone courtyard inlay ONCE at the front gate plaza (X=55.5, Z=0)
                float2 plazaRel = pWS.xz - float2(55.5, _AvenueCenterZ);
                float plazaR = length(plazaRel);
                if (plazaR < 3.6)
                {
                    float ang = atan2(plazaRel.y, plazaRel.x);
                    float ringIdx = floor(plazaR / 0.72);
                    float segs = max(6.0, floor(ringIdx * 6.0 + 6.0));
                    float angCell = floor((ang + 3.14159265) / (6.2831853 / segs));
                    cellID = float2(angCell + 200.0, ringIdx + 200.0);
                    float fr = frac(plazaR / 0.72);
                    float fa = frac((ang + 3.14159265) / (6.2831853 / segs));
                    mortarDist = min(min(fr, 1.0 - fr) * 0.72, min(fa, 1.0 - fa) * (plazaR * 6.2831853 / segs));
                }

                // Unique per-flagstone random UV offset & rotation so NO TWO STONES EVER LOOK REPEATED!
                float2 slabOff = hash22(cellID) * 10.0;
                float slabTone = lerp(0.76, 1.18, hash21(cellID + 5.2));
                float slabWarm = hash21(cellID + 13.7);
                half3 stoneTint = lerp(half3(0.92h, 0.95h, 1.02h), half3(1.06h, 1.00h, 0.92h), (half)slabWarm);

                float2 stoneUV = pWS.xz * 0.42 + slabOff;
                half3 detailCol = SAMPLE_TEXTURE2D(_StoneTex, sampler_StoneTex, stoneUV).rgb;
                half3 tNrm = UnpackNormalScale(SAMPLE_TEXTURE2D(_StoneNrm, sampler_StoneNrm, stoneUV), _BumpScale);

                // Crisp dark mortar crevice & softly beveled stone edge
                float mortarMask = 1.0 - smoothstep(0.018, 0.048, mortarDist);
                float edgeBevel = smoothstep(0.030, 0.11, mortarDist);

                half3 albedo = detailCol * _BaseColor.rgb * stoneTint * (half)(slabTone * (0.82 + 0.18 * edgeBevel));

                // Non-repeating world-space weathering:
                // 1) Worn lighter footstep/carriage track down the center of the avenue
                float centerWear = exp(-absZ * absZ * 0.16) * (0.7 + 0.3 * fbm2D(pWS.xz * 0.18));
                albedo = lerp(albedo, albedo * half3(1.12h, 1.10h, 1.06h), (half)(centerWear * 0.32));

                // 2) Large organic damp earth, fallen-leaf grime & shadow blotches
                float macroGrime = fbm2D(pWS.xz * 0.11 + float2(4.1, 8.9));
                float grimeMask = smoothstep(0.40, 0.76, macroGrime);
                albedo = lerp(albedo, albedo * half3(0.54h, 0.52h, 0.50h), (half)(grimeMask * 0.48));

                // 3) Creeping moss & damp weeds in mortar crevices & encroaching from garden edges
                float mossN = fbm2D(pWS.xz * 0.48 + float2(17.3, 2.6));
                float edgeEncroach = isFrontAvenue ? smoothstep(_AvenueHalfWidth - 1.35, _AvenueHalfWidth + 0.1, absZ) : 0.0;
                float mossMask = saturate(smoothstep(0.50, 0.76, mossN + mortarMask * 0.45 + edgeEncroach * 0.42));
                albedo = lerp(albedo, _MortarColor.rgb, (half)(mortarMask * 0.88));
                albedo = lerp(albedo, _MossColor.rgb, (half)(mossMask * 0.65));

                // 4) Subtle damp rain puddles in irregular low hollows (darken stone & reflect moonlight!)
                float puddleField = fbm2D(pWS.xz * 0.16 + float2(29.4, 14.2));
                float puddleMask = smoothstep(0.56, 0.72, puddleField) * _PuddleStrength * (1.0 - mossMask * 0.8);
                albedo = lerp(albedo, albedo * half3(0.52h, 0.56h, 0.62h), (half)(puddleMask * 0.75));

                // Flatten normal smoothly inside rain puddles for realistic mirror-like wet sheen
                float3 nStone = normalize(float3(tNrm.x + nGeom.x, nGeom.y, tNrm.y + nGeom.z));
                float3 nWS = normalize(lerp(nStone, nGeom, puddleMask * 0.88));

                half smooth = saturate(0.18h + (half)(puddleMask * 0.66 - mortarMask * 0.12 - mossMask * 0.10));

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
                surfaceData.metallic = 0.0h;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.smoothness = smooth;
                surfaceData.occlusion = lerp(1.0h, 0.65h, (half)mortarMask);
                surfaceData.emission = albedo * half3(0.45h, 0.58h, 0.85h) * _MoonAmbientBoost;
                surfaceData.alpha = 1.0h;

                half4 col = UniversalFragmentPBR(inputData, surfaceData);
                col.rgb = MixFog(col.rgb, inputData.fogCoord);
                return col;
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
