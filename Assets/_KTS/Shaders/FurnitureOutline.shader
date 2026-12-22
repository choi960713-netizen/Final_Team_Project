Shader "KTS/FurnitureOutline"
{
    Properties
    {
        _OutlineColor("Outline Color", Color) = (1,1,1,1)
        _Width("Width (pixels)", Range(0,8)) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _Width;
            CBUFFER_END

            float4 Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL) : SV_POSITION
            {
                // Collapse disabled submeshes before rasterization.
                if (_Width <= 0.0) return float4(0, 0, 0, 1);
                float4 clip = TransformObjectToHClip(positionOS);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);
                float4 direction = mul(UNITY_MATRIX_VP, float4(normalWS, 0));
                float2 pixels = (direction.xy * clip.w - clip.xy * direction.w) * _ScaledScreenParams.xy;
                pixels *= rsqrt(max(dot(pixels, pixels), 1e-8));
                clip.xy += pixels * (2.0 * _Width * clip.w) / _ScaledScreenParams.xy;
                return clip;
            }

            half4 Frag() : SV_Target { return _OutlineColor; }
            ENDHLSL
        }
    }
}
