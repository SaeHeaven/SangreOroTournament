Shader "Custom/ImpactFrameCharacter"
{
    Properties
    {
        [MainColor] _BaseColor("Base Highlight Color", Color) = (1, 1, 1, 1)
        _ShadowColor("Shadow Color", Color) = (0, 0, 0, 1)
        _Threshold("Lighting Threshold", Range(-1, 1)) = 0.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        LOD 100

        Pass
        {
            Name "Unlit"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowColor;
                half _Threshold;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Simple View-Space / World-Normal shading (works without any lights in scene)
                float3 normalWS = normalize(input.normalWS);
                float3 lightDir = normalize(float3(0.5, 1.0, 0.5)); // Hardcoded directional angle

                float NdotL = dot(normalWS, lightDir);
                return (NdotL > _Threshold) ? _BaseColor : _ShadowColor;
            }
            ENDHLSL
        }
    }
}