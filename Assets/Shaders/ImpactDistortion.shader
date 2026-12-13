Shader "Soulknocked/ImpactDistortion"
{
    Properties
    {
        _DistortionStrength ("Distortion Strength", Float) = 0.06
        _RingRadius ("Ring Radius", Range(0.0, 0.5)) = 0.35
        _RingThickness ("Ring Thickness", Range(0.01, 0.3)) = 0.12
        _TintColor ("Subtle Edge Tint", Color) = (1, 1, 1, 0)
    }

    SubShader
    {
        Tags 
        { 
            "RenderType" = "Transparent" 
            "Queue" = "Transparent+50" 
            "RenderPipeline" = "UniversalPipeline" 
        }

        ZWrite Off
        Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR; // Particle System controls fade-out via vertex alpha
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 screenPos : TEXCOORD1;
                float4 color : COLOR;
            };

            float _DistortionStrength;
            float _RingRadius;
            float _RingThickness;
            float4 _TintColor;

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.screenPos = ComputeScreenPos(OUT.positionHCS);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 centeredUV = IN.uv - 0.5;
                float dist = length(centeredUV);

                // Smooth ring mask that fades completely to 0 before reaching the quad edges
                float ringMask = 1.0 - smoothstep(0.0, _RingThickness, abs(dist - _RingRadius));
                float edgeFade = 1.0 - smoothstep(0.40, 0.50, dist);
                float mask = ringMask * edgeFade * IN.color.a;

                // Push screen UVs radially outward from the impact center
                float2 dir = dist > 0.0001 ? (centeredUV / dist) : float2(0.0, 0.0);
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;
                float2 distortedUV = clamp(screenUV - (dir * _DistortionStrength * mask), 0.001, 0.999);

                half3 sceneColor = SampleSceneColor(distortedUV);

                // Subtle chromatic aberration split on heavy hits
                half r = SampleSceneColor(clamp(distortedUV + dir * 0.004 * mask, 0.001, 0.999)).r;
                half b = SampleSceneColor(clamp(distortedUV - dir * 0.004 * mask, 0.001, 0.999)).b;
                sceneColor = half3(r, sceneColor.g, b);

                // Add faint energy rim tint
                sceneColor += _TintColor.rgb * _TintColor.a * mask;

                return half4(sceneColor, mask > 0.001 ? 1.0 : 0.0);
            }
            ENDHLSL
        }
    }
}