Shader "HGD/GhostMansion/HazyMoonURP"
{
    Properties
    {
        [HDR] _MoonColor("Moon Disc Color", Color) = (0.86, 0.91, 1.0, 1)
        [HDR] _HaloColor("Cloud Halo Color", Color) = (0.34, 0.46, 0.68, 1)
        _MoonRadius("Moon Disc Radius", Range(0.05, 0.35)) = 0.145
        _HazeAmount("Cloud Veil Haze", Range(0, 1)) = 0.58
        _CloudSpeed("Drifting Cloud Speed", Range(0, 0.2)) = 0.015
        _Brightness("Overall Brightness", Range(0, 3)) = 1.15
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "HazyMoon"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _MoonColor;
                half4 _HaloColor;
                float _MoonRadius;
                float _HazeAmount;
                float _CloudSpeed;
                half  _Brightness;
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
                v += a * noise2D(p); p *= 2.05; a *= 0.5;
                v += a * noise2D(p); p *= 2.02; a *= 0.5;
                v += a * noise2D(p); p *= 2.04; a *= 0.5;
                v += a * noise2D(p);
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.uv - 0.5;
                float r = length(p);

                // Soft lunar disc with subtle mare/craters
                float disc = 1.0 - smoothstep(_MoonRadius * 0.84, _MoonRadius * 1.12, r);
                float crater = fbm(p * 14.0 + float2(2.3, 4.1));
                float lunarShade = lerp(0.76, 1.05, crater);

                // Multi-layered misty atmospheric halo (corona)
                float innerHalo = exp(-r * 6.5) * 0.72;
                float outerHalo = exp(-r * 2.8) * 0.42;
                float edgeMask = 1.0 - smoothstep(0.36, 0.50, r);

                // Drifting eerie cloud wisps partially veiling the moon
                float2 cUV = p * float2(4.2, 6.8) + float2(_Time.y * _CloudSpeed, 0.0);
                float clouds = fbm(cUV);
                float cloudVeil = smoothstep(0.34, 0.76, clouds);

                // Veil dims the disc slightly & illuminates the surrounding mist
                float veiledDisc = disc * lunarShade * lerp(1.0, 0.42, cloudVeil * _HazeAmount);
                float cloudGlow = (innerHalo + outerHalo) * lerp(0.75, 1.35, cloudVeil) * edgeMask;

                half3 col = _MoonColor.rgb * (half)veiledDisc + _HaloColor.rgb * (half)cloudGlow;
                col *= _Brightness;

                half alpha = saturate((half)(veiledDisc * 0.92 + cloudGlow * 0.85)) * (half)edgeMask;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
