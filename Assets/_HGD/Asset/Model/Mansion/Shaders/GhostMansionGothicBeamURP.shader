Shader "HGD/GhostMansion/GothicWindowBeamURP"
{
    Properties
    {
        [HDR] _BeamColor("Moonlight Beam Color", Color) = (0.26, 0.62, 1.0, 1)
        _Intensity("Beam Intensity", Range(0, 3)) = 0.55
        _EdgePower("Edge Softness", Range(0.5, 4)) = 1.35
        _MullionRays("Gothic Mullion Ray Contrast", Range(0, 1)) = 0.45
        _DustStrength("Floating Dust Shimmer", Range(0, 1)) = 0.24
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+50" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "GothicWindowBeam"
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
                float _EdgePower;
                float _MullionRays;
                float _DustStrength;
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

                // Smooth Fresnel silhouette fade (soft misty volume, zero hard edges)
                float ndotv = saturate(abs(dot(nWS, vWS)));
                float edgeFade = pow(smoothstep(0.08, 0.96, ndotv), _EdgePower);

                // Strongest right inside the window, fading gracefully down onto the floor
                float startFade = smoothstep(0.0, 0.08, IN.uv.y);
                float endFade = pow(saturate(1.0 - IN.uv.y), 1.35);

                // Vertical Gothic lancet mullion light shafts
                float mullion = 0.62 + 0.38 * pow(abs(sin(IN.uv.x * 18.8495)), 0.65);
                mullion = lerp(1.0, mullion, _MullionRays);

                // Gentle drifting dust motes in the moonbeam
                float d1 = noise2D(IN.positionWS.xy * 0.45 + float2(_Time.y * 0.05, -_Time.y * 0.03));
                float d2 = noise2D(IN.positionWS.zy * 0.80 + float2(-_Time.y * 0.04, _Time.y * 0.06));
                float dust = lerp(1.0, 0.78 + 0.44 * (d1 * 0.6 + d2 * 0.4), _DustStrength);

                // Slight distance fade only when camera is literally inside the wall
                float alpha = startFade * endFade * edgeFade * mullion * dust;
                half3 col = _BeamColor.rgb * (half)(alpha * _Intensity);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
