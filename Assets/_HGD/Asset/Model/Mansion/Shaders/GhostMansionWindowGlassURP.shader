Shader "HGD/GhostMansion/HauntedWindowGlassURP"
{
    Properties
    {
        _OutsideColor("Outside Glass Tint", Color) = (0.14, 0.20, 0.28, 1)
        _OutsideRimColor("Outside Moonlit Reflection", Color) = (0.36, 0.48, 0.66, 1)
        _OutsideAlpha("Outside Base Opacity", Range(0, 1)) = 0.72
        _OutsideFresnelAlpha("Outside Edge Opacity", Range(0, 1)) = 0.90

        _InsideColor("Inside Glass Tint", Color) = (0.20, 0.26, 0.34, 1)
        _InsideAlpha("Inside Base Opacity (Clear)", Range(0, 1)) = 0.08
        _InsideFresnelAlpha("Inside Edge Opacity", Range(0, 1)) = 0.22

        _GrimeStrength("Dust & Frost Grime", Range(0, 1)) = 0.35
        _LeadGrid("Subtle Diamond Lead Pattern", Range(0, 1)) = 0.18
        _CrackChance("Cracked/Shattered Window Ratio", Range(0, 1)) = 0.50
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        LOD 200

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                nointerpolation float3 objOrigin  : TEXCOORD4;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutsideColor;
                half4 _OutsideRimColor;
                half  _OutsideAlpha;
                half  _OutsideFresnelAlpha;
                half4 _InsideColor;
                half  _InsideAlpha;
                half  _InsideFresnelAlpha;
                half  _GrimeStrength;
                half  _LeadGrid;
                float _CrackChance;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm2D(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * noise2D(p); p *= 2.05; a *= 0.5;
                v += a * noise2D(p); p *= 2.03; a *= 0.5;
                v += a * noise2D(p);
                return v;
            }

            // Anti-aliased line segment distance in UV space (zero shimmering at any distance!)
            float segDist(float2 p, float2 a, float2 b)
            {
                float2 pa = p - a, ba = b - a;
                float h = saturate(dot(pa, ba) / max(0.0001, dot(ba, ba)));
                return length(pa - ba * h);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                OUT.objOrigin = TransformObjectToWorld(float3(0, 0, 0));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                float ndotv = dot(nWS, vWS);
                float isOutside = smoothstep(-0.04, 0.04, ndotv);
                float fresnel = pow(1.0 - saturate(abs(ndotv)), 2.4);

                float2 grimeUV = float2(IN.positionWS.x + IN.positionWS.z, IN.positionWS.y) * 0.75;
                float grime = fbm2D(grimeUV);
                float edgeDust = smoothstep(0.28, 0.50, max(abs(IN.uv.x - 0.5), abs(IN.uv.y - 0.5)));

                // Anti-aliased Gothic diamond leaded lattice (fwidth prevents any distance shimmer!)
                float2 dUV = float2(IN.positionWS.x + IN.positionWS.z, IN.positionWS.y) * 2.0;
                float d1 = abs(frac(dUV.x + dUV.y) - 0.5);
                float d2 = abs(frac(dUV.x - dUV.y) - 0.5);
                float leadAA = max(0.025, fwidth(d1) * 1.5);
                float leadLine = (1.0 - smoothstep(0.015, 0.015 + leadAA, min(d1, d2))) * _LeadGrid;

                // Clean, fwidth-antialiased spiderweb cracks & jagged shattered glass holes (ZERO shimmer!)
                float winSeed = hash21(floor(IN.objOrigin.xz * 1.7 + IN.objOrigin.y * 0.9));
                float crackLine = 0.0;
                float shatterHole = 0.0;

                if (winSeed < _CrackChance)
                {
                    float2 imp = float2(
                        0.28 + 0.44 * hash21(IN.objOrigin.xz + 1.3),
                        0.24 + 0.44 * hash21(IN.objOrigin.zy + 7.9)
                    );
                    float2 rel = IN.uv - imp;
                    float dist = length(rel);
                    float ang = atan2(rel.y, rel.x);
                    float uvAA = max(0.005, length(fwidth(IN.uv)) * 1.6);

                    // 6 crisp, clean straight/slightly kinked fracture segments radiating from impact
                    float minD = 10.0;
                    [unroll]
                    for (int k = 0; k < 6; k++)
                    {
                        float a = (k * 1.0472) + winSeed * 6.283 + (hash21(float2(k, winSeed * 31.0)) - 0.5) * 0.42;
                        float len = 0.18 + 0.20 * hash21(float2(k + 7.0, winSeed * 19.0));
                        float2 endPt = imp + float2(cos(a), sin(a)) * len;
                        float2 midPt = lerp(imp, endPt, 0.52) + float2(-sin(a), cos(a)) * ((hash21(float2(k + 3.0, winSeed)) - 0.5) * 0.045);
                        minD = min(minD, segDist(IN.uv, imp, midPt));
                        minD = min(minD, segDist(IN.uv, midPt, endPt));
                    }

                    // 2 clean smooth concentric web rings
                    float r1 = abs(dist - 0.11);
                    float r2 = abs(dist - 0.21);
                    float ringFade = 1.0 - smoothstep(0.18, 0.30, dist);
                    float crackW = 0.0045 + uvAA * 0.7;

                    float radialMask = 1.0 - smoothstep(crackW * 0.5, crackW * 1.8, minD);
                    float ringMask = (1.0 - smoothstep(crackW * 0.4, crackW * 1.6, min(r1, r2))) * ringFade * 0.65;
                    // Soft distance attenuation so tiny cracks fade cleanly instead of aliasing far away
                    float distFade = saturate(1.0 - uvAA * 22.0);
                    crackLine = saturate((radialMask + ringMask) * distFade);

                    // ~45% of cracked windows have a clean jagged missing-glass hole
                    if (winSeed < _CrackChance * 0.45)
                    {
                        float jaggedR = 0.075 + 0.032 * sin(ang * 5.0 + winSeed * 18.0) + 0.020 * cos(ang * 3.0);
                        shatterHole = 1.0 - smoothstep(jaggedR - uvAA, jaggedR + uvAA, dist);
                        float rim = smoothstep(jaggedR - uvAA * 0.5, jaggedR + uvAA * 0.8, dist)
                                  * (1.0 - smoothstep(jaggedR + uvAA * 0.8, jaggedR + 0.014 + uvAA * 1.6, dist));
                        crackLine = saturate(crackLine + rim * 0.95);
                    }
                }

                float3 refl = reflect(-vWS, nWS);
                float skyGrad = saturate(refl.y * 0.65 + 0.35);
                float moonSpec = pow(saturate(dot(refl, normalize(float3(0.85, 0.42, 0.25)))), 18.0);

                half3 outCol = lerp(_OutsideColor.rgb, _OutsideRimColor.rgb, (half)(fresnel * 0.68 + skyGrad * 0.25));
                outCol += half3(0.55h, 0.70h, 0.95h) * (half)(moonSpec * 0.42);
                outCol = lerp(outCol, half3(0.16h, 0.19h, 0.22h), (half)(grime * _GrimeStrength + edgeDust * 0.28));
                outCol = lerp(outCol, half3(0.05h, 0.06h, 0.07h), (half)leadLine);
                outCol = lerp(outCol, half3(0.72h, 0.80h, 0.90h), (half)(crackLine * 0.62));
                half outAlpha = saturate(lerp(_OutsideAlpha, _OutsideFresnelAlpha, (half)fresnel) + (half)(edgeDust * 0.14 + grime * 0.10 + leadLine * 0.20 + crackLine * 0.22));

                half3 inCol = _InsideColor.rgb + half3(0.18h, 0.24h, 0.34h) * (half)(fresnel * 0.35);
                inCol = lerp(inCol, half3(0.05h, 0.06h, 0.07h), (half)(leadLine * 0.5));
                inCol = lerp(inCol, half3(0.70h, 0.80h, 0.92h), (half)(crackLine * 0.72));
                half inAlpha = saturate(lerp(_InsideAlpha, _InsideFresnelAlpha, (half)fresnel) + (half)(edgeDust * 0.10 + leadLine * 0.14 + crackLine * 0.48));

                half3 col = lerp(inCol, outCol, (half)isOutside);
                half alpha = lerp(inAlpha, outAlpha, (half)isOutside);
                alpha *= (half)(1.0 - shatterHole);

                col = MixFog(col, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
