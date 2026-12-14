Shader "HGD/GhostMansion/DriftingGroundMistURP"
{
    Properties
    {
        _MistColor("Ground Mist Color", Color) = (0.34, 0.44, 0.62, 1)
        _Opacity("Mist Opacity", Range(0, 1)) = 0.24
        _NoiseScale("Mist Cloud Scale", Range(0.01, 0.25)) = 0.045
        _DriftSpeed("Drift Speed", Range(0, 0.2)) = 0.018
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+30" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "GroundMist"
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
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _MistColor;
                half  _Opacity;
                float _NoiseScale;
                float _DriftSpeed;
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

            float fbm(float2 p)
            {
                float v = 0.0;
                float a = 0.5;
                v += a * noise2D(p); p *= 2.04; a *= 0.5;
                v += a * noise2D(p); p *= 2.03; a *= 0.5;
                v += a * noise2D(p);
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = IN.uv;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Smooth radial edge fade so the mist plane NEVER shows rectangular borders
                float2 d = (IN.uv - 0.5) * 2.0;
                float radial = 1.0 - smoothstep(0.45, 1.0, length(d));

                // Two overlapping slowly drifting mist layers in world space
                float2 p1 = IN.positionWS.xz * _NoiseScale + float2(_Time.y * _DriftSpeed, _Time.y * _DriftSpeed * 0.45);
                float2 p2 = IN.positionWS.xz * (_NoiseScale * 1.85) + float2(-_Time.y * _DriftSpeed * 0.7, _Time.y * _DriftSpeed * 0.6);
                float wisp = fbm(p1) * 0.62 + fbm(p2) * 0.38;
                float mistMask = smoothstep(0.32, 0.76, wisp);

                // Fade gently if camera is nearly coplanar or super close
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float nearFade = smoothstep(1.5, 6.0, camDist);

                half alpha = (half)(radial * mistMask * nearFade) * _Opacity;
                half3 col = MixFog(_MistColor.rgb, IN.fogFactor);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
