Shader "HGD/MansionProps/StylizedLowPolyURP"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [NoScaleOffset] _PatinaMap ("Grime / Streaks / Pitting", 2D) = "white" {}
        _Wear ("Age",Range(0,1)) = 0
        _Ferrous ("Oxidized Iron",Range(0,1)) = 0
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
        [HideInInspector] _WardrobeHoverBoost ("Wardrobe hover", Float) = 0
        [HDR] _EmissionColor ("Emission Color", Color) = (0,0,0,1)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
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

            TEXTURE2D(_PatinaMap); SAMPLER(sampler_PatinaMap);
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half _Wear; half _Ferrous;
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
                float _WardrobeHoverBoost;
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

            float3 StylizedPolyArtLight(Light light, half3 N, half3 V, half3 albedo, half metallic, half smoothness, half3 shadowTint, half softness)
            {
                half NdotL = dot(N, light.direction);
                // 3-band crisp Poly-Art stylized shading ramp (shadow -> midtone -> bright highlight)
                half band1 = smoothstep(-softness * 0.5, softness * 0.7, NdotL);
                half band2 = smoothstep(0.45 - softness * 0.4, 0.45 + softness * 0.4, NdotL);
                half ramp = band1 * 0.19h + band2 * 0.27h + saturate(NdotL) * 0.54h;

                // 거리에 따른 감쇠는 한 번만 적용하고 가까운 광원의 세기를 완만하게 제한한다.
                float3 energy = max(0.0, (float3)light.color) * light.distanceAttenuation * light.shadowAttenuation;
                float peak = max(energy.r, max(energy.g, energy.b));
                energy /= 1.0 + 0.44 * peak;
                half3 diffuse = albedo * lerp(shadowTint * 0.16h, 1.0h, ramp);
                half3 H = SafeNormalize(light.direction + V);
                half spec = pow(saturate(dot(N, H)), exp2(3.0h + smoothness * 5.0h));
                half band = smoothstep(0.48h, 0.68h, spec) * saturate(NdotL * 4.0h);
                half3 sheen = lerp(half3(0.035h, 0.035h, 0.035h), lerp(albedo, half3(0.83,0.78,0.66), 0.35h) * 0.54h, metallic);
                return energy * (diffuse + sheen * band * smoothness);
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
                half3 N = normalize(lerp(smoothN, flatN, lerp(0.55, 0.93, _PolyFacetBlend)));

                half3 V = normalize(GetWorldSpaceViewDir(IN.posWS));
                // 물체를 들거나 회전해도 얼룩과 흠집은 표면을 따라간다.
                float3 p = TransformWorldToObject(IN.posWS) * 0.68;
                half3 normOS = TransformWorldToObjectNormal(N);
                half3 w = abs(normOS); w *= w; w *= w;
                w /= max(dot(w, half3(1,1,1)),0.001);
                half3 mask = SAMPLE_TEXTURE2D(_PatinaMap,sampler_PatinaMap,p.zy).rgb*w.x
                           + SAMPLE_TEXTURE2D(_PatinaMap,sampler_PatinaMap,p.xz).rgb*w.y
                           + SAMPLE_TEXTURE2D(_PatinaMap,sampler_PatinaMap,p.xy).rgb*w.z;
                half damp = smoothstep(.34,.82,mask.r + .43*(mask.g-.32));
                half grime = _Wear*saturate(.83*damp+.28*smoothstep(.42,.76,mask.g));
                half dust = _Wear*saturate(normOS.y)*smoothstep(.27,.77,mask.b+.25*mask.r);
                half rust = _Ferrous*_Wear*smoothstep(.62,.88,mask.r+.42*(mask.b-.35));
                albedo *= 1.0-grime*half3(.72,.81,.88);
                albedo = lerp(albedo,half3(.134,.048,.017),rust*.85);
                albedo = lerp(albedo,half3(.19,.15,.11),dust*.27);
                albedo += _Wear*smoothstep(.75,.98,mask.b)*(.036+.11*_Ferrous);

                // Clean Poly-Art ambient fill (no muddy black shadows, no purple tint on ivory!)
                half facing = saturate(dot(N, half3(-0.43h, 0.80h, 0.41h)) * 0.5h + 0.5h);
                half3 ambient = albedo * (max(0.0h, SampleSH(N)) * 0.58h + _ShadowTint.rgb * (0.10h + facing * 0.22h));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.posWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 color = ambient + StylizedPolyArtLight(mainLight, N, V, albedo, _Metallic, _Smoothness, _ShadowTint.rgb, _ToonSoftness);

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.posWS;
                inputData.normalWS = N;
                inputData.viewDirectionWS = V;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);

                #if defined(_ADDITIONAL_LIGHTS)
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light addLight = GetAdditionalLight(lightIndex, IN.posWS, half4(1,1,1,1));
                        color += StylizedPolyArtLight(addLight, N, V, albedo, _Metallic, _Smoothness, _ShadowTint.rgb, _ToonSoftness) * 0.85;
                    LIGHT_LOOP_END
                #endif

                half sky = reflect(-V,N).y;
                half reflection = .018 + .08*smoothstep(.29,.43,sky)+.115*(1-smoothstep(.015,.12,abs(sky-.22)));
                color += _Ferrous*(1-rust)*(1-grime*.84)*reflection*half3(.62,.75,.91)*saturate(.15+5*max(color.r,color.b));
                // Crisp Poly-Art Fresnel rim highlight
                half rim = smoothstep(0.45, 0.85, pow(1.0 - saturate(dot(N, V)), _RimPower)) * _RimStrength;
                color += _RimColor.rgb * rim * (0.075 + 0.22 * albedo);
                color *= lerp(0.66h, 1.12h, facing);
                color += albedo * (0.012h + 0.04h * facing);

                // 여러 광원이 겹쳐도 밝은 면의 색상 비율을 유지한다.
                float brightest = max(color.r, max(color.g, color.b));
                float excess = max(0.0, brightest - 0.37);
                color *= (0.37 + excess / (1.0 + excess / 0.48)) / max(0.37, brightest);
                color += _EmissionColor.rgb;
                color = MixFog(color, IN.fogFactor);
                return half4(color * (1.0 + _WardrobeHoverBoost), 1.0);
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
