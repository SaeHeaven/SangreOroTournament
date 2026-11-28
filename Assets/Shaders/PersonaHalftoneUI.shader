Shader "Custom/PersonaHalftoneUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        [Header(Independent Edge Dissolve)]
        _DissolveRight  ("Right Edge Dissolve", Range(0.0, 1.0)) = 0.35
        _DissolveLeft   ("Left Edge Dissolve", Range(0.0, 1.0)) = 0.0
        _DissolveTop    ("Top Edge Dissolve", Range(0.0, 1.0)) = 0.0
        _DissolveBottom ("Bottom Edge Dissolve", Range(0.0, 1.0)) = 0.0
        _EdgeSharpness  ("Dissolve Falloff Curve", Range(0.4, 4.0)) = 1.3

        [Header(Orientation Fixes)]
        [Toggle] _FlipX ("Flip Horizontal (Left / Right)", Float) = 0
        [Toggle] _FlipY ("Flip Vertical (Top / Bottom)", Float) = 0

        [Header(Halftone Dots)]
        _DotDensity  ("Dot Density", Range(10, 140)) = 42.0
        _DotRotation ("Dot Grid Angle (Degrees)", Range(0, 90)) = 45.0
        _DotSoftness ("Dot Edge Softness", Range(0.01, 0.25)) = 0.04

        [Header(Animated Wave Pulse)]
        _WaveSpeed     ("Wave Speed", Range(0.0, 10.0)) = 3.2
        _WaveFrequency ("Wave Frequency", Range(1.0, 25.0)) = 9.0
        _WaveAmplitude ("Wave Dot Pulse Strength", Range(0.0, 0.5)) = 0.22
        _WaveAngle     ("Wave Travel Angle (Degrees)", Range(0, 360)) = 25.0

        // Required Unity UI Stencil & Masking properties
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
            "RenderPipeline" = "UniversalPipeline"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _DissolveRight;
                float _DissolveLeft;
                float _DissolveTop;
                float _DissolveBottom;
                float _EdgeSharpness;
                float _FlipX;
                float _FlipY;
                float _DotDensity;
                float _DotRotation;
                float _DotSoftness;
                float _WaveSpeed;
                float _WaveFrequency;
                float _WaveAmplitude;
                float _WaveAngle;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.color = input.color * _Color;
                output.screenPos = ComputeScreenPos(output.positionCS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 texColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * input.color;

                // Optional UV flip if the RectTransform is mirrored (Scale X = -1)
                float2 uv = input.uv;
                if (_FlipX > 0.5) uv.x = 1.0 - uv.x;
                if (_FlipY > 0.5) uv.y = 1.0 - uv.y;

                // Independent per-edge dissolve calculation (0 = no dissolve on that edge)
                float leftSolid   = (_DissolveLeft   > 0.001) ? saturate(uv.x         / _DissolveLeft)   : 1.0;
                float rightSolid  = (_DissolveRight  > 0.001) ? saturate((1.0 - uv.x) / _DissolveRight)  : 1.0;
                float bottomSolid = (_DissolveBottom > 0.001) ? saturate(uv.y         / _DissolveBottom) : 1.0;
                float topSolid    = (_DissolveTop    > 0.001) ? saturate((1.0 - uv.y) / _DissolveTop)    : 1.0;

                float solidFactor = min(min(leftSolid, rightSolid), min(bottomSolid, topSolid));
                solidFactor = pow(solidFactor, _EdgeSharpness);

                // Screen-space aspect-corrected grid so dots stay circular on wide banners
                float2 screenUV = input.screenPos.xy / input.screenPos.w;
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 aspectUV = float2(screenUV.x * aspect, screenUV.y);

                // Rotate halftone grid
                float rad = radians(_DotRotation);
                float s = sin(rad);
                float c = cos(rad);
                float2 rotUV = float2(aspectUV.x * c - aspectUV.y * s, aspectUV.x * s + aspectUV.y * c);

                // Tile into cells
                float2 gridUV = frac(rotUV * _DotDensity) - 0.5;
                float distFromDotCenter = length(gridUV) * 1.4142;

                // Traveling wave modulation across the panel
                float waveRad = radians(_WaveAngle);
                float2 waveDir = float2(cos(waveRad), sin(waveRad));
                float waveCoord = dot(aspectUV, waveDir) * _WaveFrequency - (_Time.y * _WaveSpeed);
                float waveOffset = sin(waveCoord) * _WaveAmplitude;

                // Combine edge falloff + animated wave to drive dot radius
                float animatedRadius = saturate(solidFactor + waveOffset * (1.0 - solidFactor)) * 1.15;

                // Keep interior 100% solid where solidFactor reaches 1.0
                float dotAlpha = smoothstep(animatedRadius + _DotSoftness, animatedRadius - _DotSoftness, distFromDotCenter);
                float finalHalftoneMask = lerp(dotAlpha, 1.0, step(0.99, solidFactor));

                texColor.a *= finalHalftoneMask;
                return texColor;
            }
            ENDHLSL
        }
    }
}