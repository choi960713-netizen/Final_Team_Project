Shader "HGD/Mansion/Storm Sky"
{
    Properties
    {
        [HDR] _Zenith("Zenith", Color) = (0.008,0.012,0.024,1)
        [HDR] _Horizon("Horizon haze", Color) = (0.036,0.045,0.065,1)
        [HDR] _CloudInk("Cloud shadows", Color) = (0.008,0.010,0.016,1)
        [HDR] _CloudSilver("Clouds near the moon", Color) = (0.077,0.093,0.121,1)
        [HDR] _MoonColor("Cloud-filtered moonlight", Color) = (0.21,0.28,0.43,1)
        _MoonDirection("Direction to the moon", Vector) = (-0.67,0.39,0.63,0)
        _CloudCover("Overcast", Range(0,1)) = .74
        _CloudContrast("Cloud contrast", Range(.5,2)) = 1.23
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"
               "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Zenith;
            half4 _Horizon;
            half4 _CloudInk;
            half4 _CloudSilver;
            half4 _MoonColor;
            float4 _MoonDirection;
            half _CloudCover;
            half _CloudContrast;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.direction = mul((float3x3)unity_ObjectToWorld, v.positionOS.xyz);
                return o;
            }

            float Hash(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031,.1033,.0973));
                h += dot(h,h.yzx + 33.33);
                return frac((h.x+h.y)*h.z);
            }
            float Noise(float2 p)
            {
                float2 base = floor(p);
                float2 weight = frac(p);
                weight = weight*weight*(3-2*weight);
                return lerp(lerp(Hash(base),Hash(base+float2(1,0)),weight.x),
                            lerp(Hash(base+float2(0,1)),Hash(base+1),weight.x),weight.y);
            }
            float CloudNoise(float2 p)
            {
                const float2x2 turn = float2x2(.82,-.57,.57,.82);
                float n = .52*Noise(p);
                p = mul(turn,p)*2.08+4.2;
                n += .26*Noise(p);
                p = mul(turn,p)*2.18-7.4;
                n += .14*Noise(p);
                p = mul(turn,p)*2.05+1.9;
                return n + .08*Noise(p);
            }
            half4 Frag(Varyings input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 d = normalize(input.direction);
                float height = saturate(d.y);
                float angle = saturate(dot(d,normalize(_MoonDirection.xyz)));
                float nearMoon = pow(angle,11);
                float distantHalo = pow(angle,3.5);
                half3 clear = lerp(_Horizon.rgb,_Zenith.rgb,smoothstep(-.02,.74,d.y));
                clear += _MoonColor.rgb*(.09*distantHalo + .40*nearMoon);

                float2 horizonPlane = d.xz / (.43 + height*.88);
                float2 broad = horizonPlane * float2(4.1,3.0) + float2(5.1,-2.8);
                float2 wind = float2(Noise(broad*.58+1.4),Noise(broad*.52-3.1))-.5;
                float highDeck = CloudNoise(broad + wind*.65);
                float2 low = mul(float2x2(.93,-.37,.37,.93),horizonPlane) *
                    float2(6.2,3.4) + float2(-4.5,6.7);
                float lowerDeck = CloudNoise(low + wind*.84);
                float edge = lerp(.53,.31,_CloudCover);
                float billow = smoothstep(edge-.08,edge+.27,highDeck);
                float curtain = smoothstep(edge+.015,edge+.30,lowerDeck);
                float obscured = saturate(billow*.64 + curtain*.78);
                float contrast = saturate((highDeck*.60+lowerDeck*.40-.5)*_CloudContrast+.47);
                float diffusedRim = (1-smoothstep(.21,.73,obscured))*nearMoon;
                half3 clouds = lerp(_CloudInk.rgb,_CloudSilver.rgb,
                    saturate(.12 + (1-contrast)*.36 + distantHalo*.38 + diffusedRim*.71));
                clouds *= lerp(1.21,.54,curtain);

                half3 sky = lerp(clear,clouds,obscured);
                sky += _MoonColor.rgb * pow(angle,170) * (1-obscured)*.27;
                sky = lerp(_Horizon.rgb*.76,sky,smoothstep(-.10,.09,d.y));
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
