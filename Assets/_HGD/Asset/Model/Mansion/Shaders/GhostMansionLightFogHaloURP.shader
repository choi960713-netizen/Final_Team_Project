Shader "HGD/GhostMansion/LightFogHaloURP"
{
    Properties
    {
        [HDR] _FogColor("Light Fog Color", Color) = (1.0, 0.68, 0.34, 1)
        _Intensity("Fog Intensity", Range(0, 3)) = 0.24
        _Power("Radial Falloff Power", Range(1.0, 8)) = 4.8
        _ConeMode("Cone Mode (0=Sphere Halo, 1=Lamp Cone)", Float) = 0
        _NoiseStrength("Mist Swirl Strength", Range(0, 1)) = 0.28
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+60" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "LightFogHalo"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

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
                half4 _FogColor;
                half  _Intensity;
                float _Power;
                float _ConeMode;
                float _NoiseStrength;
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
                float ndotv = saturate(dot(nWS, vWS));

                float n1 = noise2D(IN.positionWS.xz * 0.35 + float2(_Time.y * 0.06, _Time.y * 0.04));
                float n2 = noise2D(IN.positionWS.xy * 0.55 - float2(_Time.y * 0.04, _Time.y * 0.05));
                float mist = lerp(1.0, 0.76 + 0.48 * (n1 * 0.55 + n2 * 0.45), _NoiseStrength);

                float alpha = 0.0;
                if (_ConeMode < 0.5)
                {
                    // Zero well before the silhouette edge -> ZERO visible sphere boundary!
                    float core = smoothstep(0.24, 1.0, ndotv);
                    alpha = pow(core, _Power) * mist;
                }
                else
                {
                    // Soft downward volumetric streetlamp mist cone
                    float topFade = smoothstep(0.0, 0.14, IN.uv.y);
                    float botFade = pow(saturate(1.0 - IN.uv.y), 1.65);
                    float edgeFade = pow(smoothstep(0.10, 1.0, ndotv), 2.3);
                    alpha = topFade * botFade * edgeFade * mist;
                }

                half3 col = _FogColor.rgb * (half)(alpha * _Intensity);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
