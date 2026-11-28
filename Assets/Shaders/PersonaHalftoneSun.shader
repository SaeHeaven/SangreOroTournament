Shader "Custom/PersonaHalftoneSun"
{
    Properties
    {
        [Header(Base Colors)]
        _BaseMap ("Albedo Texture", 2D) = "white" {}
        _LitColor ("Lit Color (Highlight)", Color) = (1.0, 0.88, 0.25, 1.0)
        _MidColor ("Midtone Color", Color) = (0.95, 0.45, 0.08, 1.0)
        _ShadowColor ("Deep Shadow Ink Color", Color) = (0.06, 0.05, 0.08, 1.0)
        _DotColor ("Halftone Dot Color", Color) = (0.04, 0.03, 0.06, 1.0)

        [Header(High Contrast Cel Bands)]
        _LitThreshold ("Lit Band Threshold", Range(-1, 1)) = 0.25
        _ShadowThreshold ("Shadow Band Threshold", Range(-1, 1)) = -0.15
        _BandSmoothness ("Band Edge Sharpness", Range(0.001, 0.2)) = 0.015

        [Header(Halftone Shadow Dots)]
        _DotDensity ("Dot Grid Density", Range(20, 250)) = 95.0
        _DotMaxSize ("Max Dot Radius in Deep Shadow", Range(0.1, 0.95)) = 0.72
        _DotRotation ("Dot Grid Angle (Degrees)", Range(0, 90)) = 45.0
        _HalftoneStrength ("Halftone Contrast", Range(0.01, 0.3)) = 0.05

        [Header(Persona Rim Highlight)]
        _RimColor ("Rim Highlight Color", Color) = (1.0, 0.98, 0.85, 1.0)
        _RimPower ("Rim Tightness", Range(1.0, 12.0)) = 4.5
        _RimThreshold ("Rim Cutoff", Range(0.1, 0.95)) = 0.55
    }

    SubShader
    {
        Tags 
        { 
            "RenderType" = "Opaque" 
            "RenderPipeline" = "UniversalPipeline" 
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 uv          : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 positionWS  : TEXCOORD2;
                float4 screenPos   : TEXCOORD3;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _LitColor;
                float4 _MidColor;
                float4 _ShadowColor;
                float4 _DotColor;
                float _LitThreshold;
                float _ShadowThreshold;
                float _BandSmoothness;
                float _DotDensity;
                float _DotMaxSize;
                float _DotRotation;
                float _HalftoneStrength;
                float4 _RimColor;
                float _RimPower;
                float _RimThreshold;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            // Generates screen-space manga/comic halftone pattern
            float ComputeHalftone(float2 screenUV, float shadowFactor)
            {
                // Aspect-corrected screen coordinates so dots are always perfect circles
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 uv = float2(screenUV.x * aspect, screenUV.y);

                // Rotate grid (45 degrees is classic print halftone)
                float rad = radians(_DotRotation);
                float s = sin(rad);
                float c = cos(rad);
                float2 rotUV = float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);

                // Tile into cells
                float2 gridUV = frac(rotUV * _DotDensity) - 0.5;
                float distFromCenter = length(gridUV) * 1.4142; // Normalize 0..1

                // Dot radius grows larger as shadowFactor increases (0 = no dot, 1 = dense dot)
                float targetRadius = saturate(shadowFactor) * _DotMaxSize;
                return smoothstep(targetRadius + _HalftoneStrength, targetRadius - _HalftoneStrength, distFromCenter);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));

                Light mainLight = GetMainLight();
                float3 lightDir = normalize(mainLight.direction);

                // Raw NdotL (-1 to +1)
                float NdotL = dot(normalWS, lightDir);

                // 1. High-Contrast Cel Bands
                float litMask = smoothstep(_LitThreshold - _BandSmoothness, _LitThreshold + _BandSmoothness, NdotL);
                float midMask = smoothstep(_ShadowThreshold - _BandSmoothness, _ShadowThreshold + _BandSmoothness, NdotL);

                float4 texColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float3 baseAlbedo = texColor.rgb * _LitColor.rgb;
                float3 midAlbedo  = texColor.rgb * _MidColor.rgb;

                // Blend between Deep Shadow -> Midtone -> Bright Lit
                float3 celColor = lerp(_ShadowColor.rgb, midAlbedo, midMask);
                celColor = lerp(celColor, baseAlbedo, litMask);

                // 2. Progressive Halftone Dots in Shadow & Midtone Transitions
                // Shadow intensity ramps smoothly from lit edge into deep shadow
                float shadowDepth = saturate(1.0 - smoothstep(-0.85, _LitThreshold + 0.1, NdotL));
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float dotMask = ComputeHalftone(screenUV, shadowDepth);

                // Apply halftone dots where shadowDepth > 0.05
                float applyDots = step(0.05, shadowDepth) * dotMask;
                celColor = lerp(celColor, _DotColor.rgb, applyDots);

                // 3. Hard Persona Rim Light
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _RimPower);
                float rimMask = smoothstep(_RimThreshold - 0.03, _RimThreshold + 0.03, fresnel) * saturate(NdotL + 0.4);
                celColor = lerp(celColor, _RimColor.rgb, rimMask);

                return half4(celColor, 1.0);
            }
            ENDHLSL
        }
    }
}