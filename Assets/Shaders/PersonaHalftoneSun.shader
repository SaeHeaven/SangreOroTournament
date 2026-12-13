Shader "Custom/PersonaHalftoneSun"
{
    Properties
    {
        [Header(Unlit Albedo and Halftone Ink)]
        _BaseMap ("Albedo Texture", 2D) = "white" {}
        _BaseTint ("Unlit Base Tint (White = Raw Texture)", Color) = (1.0, 1.0, 1.0, 1.0)
        _DotColor ("Halftone Shadow Dot Color", Color) = (0.04, 0.035, 0.06, 1.0)
        _DotOpacity ("Halftone Dot Opacity", Range(0.0, 1.0)) = 1.0

        [Header(Virtual Shadow Placement)]
        _ShadowThreshold ("Shadow Start Threshold", Range(-1, 1)) = 0.12
        _ShadowSoftness ("Shadow Gradient Width", Range(0.05, 1.5)) = 0.65
        _CastShadowStrength ("Cast Shadow Dot Density", Range(0.0, 1.0)) = 0.85

        [Header(Gradual Halftone Dot Pattern)]
        _DotDensity ("Dot Grid Density", Range(20, 250)) = 110.0
        _DotMaxSize ("Max Dot Size (Darkest Core)", Range(0.1, 0.95)) = 0.82
        _DotFalloff ("Dot Size Gradient Curve", Range(0.4, 2.5)) = 1.1
        _DotRotation ("Dot Grid Angle (Degrees)", Range(0, 90)) = 45.0
        _HalftoneEdgeSharpness ("Dot Edge Crispness", Range(0.005, 0.15)) = 0.025

        [Header(Optional Comic Rim Highlight)]
        _RimStrength ("Rim Highlight Opacity (0 = Off)", Range(0.0, 1.0)) = 0.0
        _RimColor ("Rim Highlight Color", Color) = (1.0, 0.98, 0.92, 1.0)
        _RimPower ("Rim Tightness", Range(1.0, 12.0)) = 4.5
        _RimThreshold ("Rim Cutoff", Range(0.1, 0.95)) = 0.60

        [Header(Optional Metallic and Reflections)]
        _ReflectionBlend ("Metallic Reflection Blend (0 = Flat Unlit)", Range(0.0, 1.0)) = 0.0
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.85
        _Smoothness ("Smoothness", Range(0.0, 1.0)) = 0.80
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
            Name "ForwardUnlitHalftone"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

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
                float4 _BaseTint;
                float4 _DotColor;
                float _DotOpacity;
                float _ShadowThreshold;
                float _ShadowSoftness;
                float _CastShadowStrength;
                float _DotDensity;
                float _DotMaxSize;
                float _DotFalloff;
                float _DotRotation;
                float _HalftoneEdgeSharpness;
                float _RimStrength;
                float4 _RimColor;
                float _RimPower;
                float _RimThreshold;
                float _ReflectionBlend;
                float _Metallic;
                float _Smoothness;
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

            float ComputeHalftone(float2 screenUV, float shadowDepth)
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 uv = float2(screenUV.x * aspect, screenUV.y);

                float rad = radians(_DotRotation);
                float s = sin(rad);
                float c = cos(rad);
                float2 rotUV = float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);

                float2 gridUV = frac(rotUV * _DotDensity) - 0.5;
                float distFromCenter = length(gridUV) * 1.4142;

                float shapedDepth = pow(saturate(shadowDepth), _DotFalloff);
                float targetRadius = shapedDepth * _DotMaxSize;

                float dotShape = smoothstep(
                    targetRadius + _HalftoneEdgeSharpness,
                    targetRadius - _HalftoneEdgeSharpness,
                    distFromCenter
                );

                return dotShape * smoothstep(0.015, 0.06, shadowDepth);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(input.positionWS));

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 lightDir = normalize(mainLight.direction);

                float NdotL = dot(normalWS, lightDir);
                float shadowStart = _ShadowThreshold;
                float shadowDeepCore = _ShadowThreshold - _ShadowSoftness;
                float formShadowDepth = saturate((shadowStart - NdotL) / max(0.001, shadowStart - shadowDeepCore));

                float castShadowDepth = (1.0 - mainLight.shadowAttenuation) * _CastShadowStrength;
                float totalShadowDepth = max(formShadowDepth, castShadowDepth);

                float4 texColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                float3 unlitColor = texColor.rgb * _BaseTint.rgb;
                float3 surfaceColor = unlitColor;

                // Optional Metallic & Smoothness Reflections (skipped completely when 0)
                if (_ReflectionBlend > 0.001)
                {
                    half alpha = 1.0;
                    BRDFData brdfData;
                    InitializeBRDFData(unlitColor, _Metallic, half3(0.0, 0.0, 0.0), _Smoothness, alpha, brdfData);

                    half3 reflectVector = reflect(-viewDirWS, normalWS);
                    half NoV = saturate(dot(normalWS, viewDirWS));
                    half fresnelTerm = Pow4(1.0 - NoV);

                    // Skybox / Reflection Probe bounce + Main Light specular shine
                    half3 indirectSpecular = GlossyEnvironmentReflection(reflectVector, brdfData.perceptualRoughness, 1.0);
                    half3 envReflection = indirectSpecular * EnvironmentBRDFSpecular(brdfData, fresnelTerm);
                    half3 directSpecular = DirectBRDFSpecular(brdfData, normalWS, lightDir, viewDirWS)
                                         * mainLight.color * mainLight.shadowAttenuation * saturate(NdotL) * brdfData.specular;

                    // Keep base stylized color visible while tinting reflections like true metal
                    float3 metallicSurface = brdfData.diffuse + envReflection + directSpecular;
                    surfaceColor = lerp(unlitColor, metallicSurface, _ReflectionBlend);
                }

                // Layer Halftone Shadow Dots on top
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 0.0001);
                float dotMask = ComputeHalftone(screenUV, totalShadowDepth) * _DotOpacity;
                float3 finalColor = lerp(surfaceColor, _DotColor.rgb, dotMask);

                // Optional Comic Rim Highlight
                if (_RimStrength > 0.001)
                {
                    float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _RimPower);
                    float rimMask = smoothstep(_RimThreshold - 0.03, _RimThreshold + 0.03, fresnel) * saturate(NdotL + 0.4);
                    finalColor = lerp(finalColor, _RimColor.rgb, rimMask * _RimStrength);
                }

                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }
}