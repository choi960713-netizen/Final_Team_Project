Shader "HGD/MansionProps/StylizedLowPolyURP"
{
    Properties
    {
        _BaseMap ("Albedo (Poly-Art Stylized)", 2D) = "white" {}
        _BaseColor ("Base Tint", Color) = (1,1,1,1)
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0, 1.5)) = 0.50
        _Metallic ("Metallic", Range(0, 1)) = 0.05
        _Smoothness ("Smoothness", Range(0, 1)) = 0.38
        _PolyFacetBlend ("Poly-Art Facet Blend", Range(0, 1)) = 0.42
        _Saturation ("Stylized Color Vibrancy", Range(0.5, 2.0)) = 1.24
        _ShadowTint ("Stylized Shadow Tint", Color) = (0.46, 0.45, 0.58, 1)
        _ToonSoftness ("Poly-Art Ramp Softness", Range(0.05, 0.5)) = 0.16
        _RimColor ("Stylized Rim Color", Color) = (0.78, 0.82, 0.94, 1)
        _RimPower ("Rim Power", Range(1.5, 8.0)) = 3.8
        _RimStrength ("Rim Strength", Range(0.0, 0.8)) = 0.20
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 posWS      : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 tangentWS  : TEXCOORD3;
                float3 bitanWS    : TEXCOORD4;
                float  fogFactor  : TEXCOORD5;
            };

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                half   _BumpScale;
                half   _Metallic;
                half   _Smoothness;
                half   _PolyFacetBlend;
                half   _Saturation;
                half4  _ShadowTint;
                half   _ToonSoftness;
                half4  _RimColor;
                half   _RimPower;
                half   _RimStrength;
                half4  _EmissionColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs   nrmInputs = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);
                OUT.positionCS = posInputs.positionCS;
                OUT.posWS      = posInputs.positionWS;
                OUT.normalWS   = nrmInputs.normalWS;
                OUT.tangentWS  = nrmInputs.tangentWS;
                OUT.bitanWS    = nrmInputs.bitangentWS;
                OUT.uv         = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half3 StylizedPolyArtLight(Light light, half3 N, half3 V, half3 albedo, half metallic, half smoothness, half3 shadowTint, half softness)
            {
                half NdotL = dot(N, light.direction);
                // 3-band crisp Poly-Art stylized shading ramp (shadow -> midtone -> bright highlight)
                half band1 = smoothstep(-softness * 0.5, softness * 0.7, NdotL);
                half band2 = smoothstep(0.45 - softness * 0.4, 0.45 + softness * 0.4, NdotL);
                half ramp = band1 * 0.76 + band2 * 0.24;

                half atten = light.distanceAttenuation * light.shadowAttenuation;
                half lit = ramp * atten;

                half3 diffColor = lerp(albedo * shadowTint * 0.52, albedo, lit);
                half3 diffuse = diffColor * light.color * max(lit, 0.14 * light.distanceAttenuation);

                // Crisp Poly-Art stylized specular band
                half3 H = normalize(light.direction + V);
                half NdotH = saturate(dot(N, H));
                half specPow = exp2(2.5 + smoothness * 7.0);
                half specRaw = pow(NdotH, specPow);
                half specBand = smoothstep(0.28, 0.50, specRaw) * (0.20 + smoothness * 0.75);
                half3 specCol = lerp(half3(0.10, 0.10, 0.10), albedo, metallic);
                half3 spec = specCol * light.color * specBand * atten * (0.45 + metallic * 1.25);

                return diffuse + spec;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv);
                half3 rawAlbedo = baseSample.rgb * _BaseColor.rgb;

                // Stylized Poly-Art color vibrancy & subtle painterly tonal quantization
                half luma = dot(rawAlbedo, half3(0.299, 0.587, 0.114));
                half3 satAlbedo = saturate(lerp(half3(luma, luma, luma), rawAlbedo, _Saturation));
                half3 quantAlbedo = round(satAlbedo * 12.0) / 12.0;
                half3 albedo = lerp(satAlbedo, quantAlbedo, 0.22);

                // Blend smooth + normal-mapped normal with geometric Poly-Art flat facet normal!
                half3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float3x3 tbn = float3x3(normalize(IN.tangentWS), normalize(IN.bitanWS), normalize(IN.normalWS));
                half3 smoothN = normalize(mul(nTS, tbn));
                half3 flatN = normalize(cross(ddy(IN.posWS), ddx(IN.posWS)));
                // Ensure flatN faces same hemisphere as smoothN
                flatN *= (dot(flatN, smoothN) < 0.0) ? -1.0 : 1.0;
                half3 N = normalize(lerp(smoothN, flatN, _PolyFacetBlend));

                half3 V = normalize(GetWorldSpaceViewDir(IN.posWS));

                // Clean Poly-Art ambient fill (no muddy black shadows, no purple tint on ivory!)
                half3 ambient = SampleSH(N) * albedo * 0.58 + albedo * _ShadowTint.rgb * 0.22;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.posWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 color = ambient + StylizedPolyArtLight(mainLight, N, V, albedo, _Metallic, _Smoothness, _ShadowTint.rgb, _ToonSoftness);

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.posWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.posWS);
                        color += StylizedPolyArtLight(addLight, N, V, albedo, _Metallic, _Smoothness, _ShadowTint.rgb, _ToonSoftness) * 0.85;
                    LIGHT_LOOP_END
                #endif

                // Crisp Poly-Art Fresnel rim highlight
                half rim = smoothstep(0.45, 0.85, pow(1.0 - saturate(dot(N, V)), _RimPower)) * _RimStrength;
                color += _RimColor.rgb * rim * (0.45 + 0.55 * albedo);

                color += _EmissionColor.rgb;
                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0);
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthNormalsPass.hlsl"
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}
