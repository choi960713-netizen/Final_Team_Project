Shader "HGD/GhostMansion/VolumetricMoonShaftURP"
{
    Properties
    {
        [HDR] _BeamColor("Moonbeam Color", Color) = (0.48, 0.68, 1.0, 1)
        _Intensity("Beam Intensity", Range(0, 3)) = 0.65
        _EdgeSoftness("View Edge Softness", Range(0.5, 5)) = 1.85
        _RayDensity("Light Ray Streaks", Range(0, 1)) = 0.55
        _DustStrength("Floating Dust Shimmer", Range(0, 1)) = 0.30
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+50" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "MoonShaft"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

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
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                half  _Intensity;
                half  _EdgeSoftness;
                half  _RayDensity;
                half  _DustStrength;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.5);
                return frac(p.x * p.y);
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 nWS = normalize(IN.normalWS);
                float3 vWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Soft Fresnel edge fade so beam edges never look hard
                float viewFade = pow(saturate(abs(dot(nWS, vWS))), _EdgeSoftness);

                // Smooth fade along beam length: uv.y = 0 at window, 1 at floor end
                float startFade = smoothstep(0.0, 0.14, IN.uv.y);
                float endFade = pow(saturate(1.0 - IN.uv.y), 1.55);

                // Soft lateral fade across beam width (uv.x in 0..1)
                float sideFade = sin(saturate(IN.uv.x) * 3.14159265);
                sideFade = pow(saturate(sideFade), 1.35);

                // Distinct internal gothic window-mullion light shafts
                float rays = 0.55 + 0.45 * sin(IN.uv.x * 18.85 + 0.6) * sin(IN.uv.x * 9.42);
                rays = lerp(1.0, saturate(rays * 1.15), _RayDensity);

                // Slow drifting dust motes inside the moonbeam
                float dust1 = noise2D(IN.positionWS.xy * 0.45 + float2(_Time.y * 0.08, -_Time.y * 0.05));
                float dust2 = noise2D(IN.positionWS.zy * 0.85 + float2(-_Time.y * 0.06, _Time.y * 0.09));
                float dust = lerp(1.0, 0.72 + 0.58 * (dust1 * 0.6 + dust2 * 0.4), _DustStrength);

                float alpha = startFade * endFade * sideFade * (0.28 + 0.72 * viewFade) * rays * dust;
                half3 col = _BeamColor.rgb * (half)(alpha * _Intensity);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
