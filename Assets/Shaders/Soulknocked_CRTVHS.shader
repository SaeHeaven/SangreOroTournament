Shader "UI/Soulknocked_CRTVHS"
{
    Properties
    {
        [PerRendererData] _MainTex ("World Feed (RenderTexture)", 2D) = "white" {}
        _UITex ("TV UI Overlay (RenderTexture)", 2D) = "black" {}
        _HasUITex ("Has UI Texture", Float) = 0.0

        [Header(Runtime Controller Properties)]
        _BlendAmount ("CRT Blend Amount", Range(0, 1)) = 1.0
        _PowerOnBeam ("CRT Power Beam", Range(0, 1)) = 1.0
        _StaticBurst ("Channel Switch Static Burst", Range(0, 1)) = 0.0
        _VerticalRoll ("Vertical Roll Offset", Range(-1, 1)) = 0.0
        _VHSTrackingIntensity ("VHS Interference Level (0 = Clean Tape, 1 = Heavy Interference)", Range(0, 1)) = 0.0

        [Header(Baseline VHS and CRT Look at Zero Interference)]
        _Curvature ("CRT Screen Curvature", Range(0, 0.5)) = 0.16
        _ScanlineCount ("Scanline Density", Range(180, 720)) = 360.0
        _ScanlineIntensity ("Scanline Darkness", Range(0, 0.6)) = 0.20
        _CleanVHSSoftness ("Baseline VHS Analog Blur", Range(0, 0.003)) = 0.0007
        _CleanChromaBleed ("Baseline VHS Color Bleed", Range(0, 0.003)) = 0.0005
        _VignetteStrength ("CRT Corner Vignette", Range(0, 0.6)) = 0.22

        [Header(High Interference Scaling)]
        _MaxHorizontalJitter ("Max Horizontal Line Jitter", Range(0, 0.08)) = 0.028
        _MaxTrackingTear ("Max Tracking Band Tear", Range(0, 0.15)) = 0.075
        _MaxChromaSplit ("Max Interference RGB Split", Range(0, 0.04)) = 0.016
        _MaxStaticSnow ("Max Interference Static Snow", Range(0, 1.0)) = 0.62

        [HideInInspector] _StencilComp ("Stencil Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil ID", Float) = 0
        [HideInInspector] _StencilOp ("Stencil Operation", Float) = 0
        [HideInInspector] _StencilWriteMask ("Stencil Write Mask", Float) = 255
        [HideInInspector] _StencilReadMask ("Stencil Read Mask", Float) = 255
        [HideInInspector] _ColorMask ("Color Mask", Float) = 15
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
            Name "SoulknockedCRTVHS"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
                float4 color  : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv     : TEXCOORD0;
                float4 color  : COLOR;
            };

            sampler2D _MainTex;
            sampler2D _UITex;
            float _HasUITex;

            float _BlendAmount;
            float _PowerOnBeam;
            float _StaticBurst;
            float _VerticalRoll;
            float _VHSTrackingIntensity;

            float _Curvature;
            float _ScanlineCount;
            float _ScanlineIntensity;
            float _CleanVHSSoftness;
            float _CleanChromaBleed;
            float _VignetteStrength;

            float _MaxHorizontalJitter;
            float _MaxTrackingTear;
            float _MaxChromaSplit;
            float _MaxStaticSnow;

            float Hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float Noise1D(float x)
            {
                float i = floor(x);
                float f = frac(x);
                float u = f * f * (3.0 - 2.0 * f);
                return lerp(Hash12(float2(i, 17.0)), Hash12(float2(i + 1.0, 17.0)), u);
            }

            float2 ApplyCRTCurvature(float2 uv, float curveAmount)
            {
                float2 centered = uv * 2.0 - 1.0;
                float2 offset = abs(centered.yx) * curveAmount;
                centered = centered + centered * (offset * offset);
                return centered * 0.5 + 0.5;
            }

            // Composites the 3D world feed with the TV UI overlay and applies subtle horizontal VHS tape bandwidth softness
            fixed3 SampleCompositeFeed(float2 uv, float blurRadius)
            {
                float2 clampedUV = clamp(uv, 0.001, 0.999);
                fixed4 worldCol = tex2D(_MainTex, clampedUV);

                if (blurRadius > 0.00001)
                {
                    fixed4 leftCol  = tex2D(_MainTex, clamp(uv - float2(blurRadius, 0.0), 0.001, 0.999));
                    fixed4 rightCol = tex2D(_MainTex, clamp(uv + float2(blurRadius, 0.0), 0.001, 0.999));
                    worldCol = worldCol * 0.55 + (leftCol + rightCol) * 0.225;
                }

                if (_HasUITex > 0.5)
                {
                    fixed4 uiCol = tex2D(_UITex, clampedUV);
                    if (blurRadius > 0.00001)
                    {
                        fixed4 uiL = tex2D(_UITex, clamp(uv - float2(blurRadius * 0.65, 0.0), 0.001, 0.999));
                        fixed4 uiR = tex2D(_UITex, clamp(uv + float2(blurRadius * 0.65, 0.0), 0.001, 0.999));
                        uiCol = uiCol * 0.65 + (uiL + uiR) * 0.175;
                    }
                    worldCol.rgb = lerp(worldCol.rgb, uiCol.rgb, uiCol.a);
                }

                return worldCol.rgb;
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float blend = saturate(_BlendAmount);

                // Bypass CRT/VHS completely when zoomed all the way into gameplay
                if (blend <= 0.001)
                {
                    return tex2D(_MainTex, i.uv) * i.color;
                }

                // 1. CRT Tube Curvature
                float2 uv = ApplyCRTCurvature(i.uv, _Curvature * blend);
                if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
                {
                    return fixed4(0.0, 0.0, 0.0, 1.0);
                }

                // 2. CRT Power-On / Power-Off Collapse Beam
                float beam = saturate(_PowerOnBeam);
                if (beam < 0.999)
                {
                    float halfW = saturate(beam / 0.35) * 0.5;
                    float halfH = lerp(0.004, 0.5, saturate((beam - 0.30) / 0.70));
                    float2 distFromCenter = abs(uv - 0.5);

                    if (distFromCenter.x > halfW || distFromCenter.y > halfH)
                    {
                        return fixed4(0.0, 0.0, 0.0, 1.0);
                    }
                }

                // 3. Vertical Hold Roll
                uv.y = frac(uv.y + _VerticalRoll * blend);

                // interference = 0.0 means ZERO jitter/snow; 1.0 means heavy signal interference
                float interference = saturate(_VHSTrackingIntensity) * blend;
                float interferenceCurve = interference * interference;

                // 4. Rolling VHS Tracking Bar (completely inactive when interference == 0)
                float trackingActive = smoothstep(0.01, 0.08, interference);
                float trackPos = frac(_Time.y * 0.24);
                float distToTrack = abs(uv.y - trackPos);
                distToTrack = min(distToTrack, 1.0 - distToTrack);
                float bandHeight = lerp(0.02, 0.14, interference);
                float trackingBand = (1.0 - smoothstep(0.0, bandHeight, distToTrack)) * trackingActive;

                // 5. Horizontal Sync Jitter & Tracking Tear (0.0 when interference == 0)
                float scanlineIndex = floor(uv.y * 260.0);
                float lineRand = Hash12(float2(scanlineIndex, floor(_Time.y * 45.0))) * 2.0 - 1.0;
                float waveFlutter = sin(uv.y * 95.0 + _Time.y * 38.0) * 0.5
                                  + (Noise1D(uv.y * 40.0 + _Time.y * 25.0) - 0.5);

                float baseJitter = (waveFlutter * 0.45 + lineRand * 0.55) * (_MaxHorizontalJitter * interferenceCurve);
                float bandTear = (lineRand * 0.75 + sin(uv.y * 180.0 - _Time.y * 70.0) * 0.25)
                               * (_MaxTrackingTear * interference * trackingBand);

                uv.x += baseJitter + bandTear;

                // 6. Composite World + UI with Baseline VHS Softness & Interference Chroma Split
                float vhsSoftness = (_CleanVHSSoftness + interference * 0.0018) * blend;
                float chromaOffset = (_CleanChromaBleed + interferenceCurve * _MaxChromaSplit + trackingBand * interference * 0.012) * blend;

                fixed3 centerSample = SampleCompositeFeed(uv, vhsSoftness);
                float rChan = SampleCompositeFeed(uv + float2(chromaOffset, 0.0), vhsSoftness).r;
                float bChan = SampleCompositeFeed(uv - float2(chromaOffset, 0.0), vhsSoftness).b;
                fixed3 color = fixed3(rChan, centerSample.g, bChan);

                // 7. Analog Signal Washout & Tape Dropout Streaks (only when interference > 0)
                if (interference > 0.001)
                {
                    float flicker = 1.0 - (Hash12(float2(floor(_Time.y * 24.0), 3.1)) * 0.16 * interferenceCurve);
                    color *= flicker;
                    // Slight black-level lift / contrast washout on noisy feeds
                    color = lerp(color, color * 0.72 + 0.16, interferenceCurve * 0.55);

                    // Horizontal white/dark tape dropout lines
                    float streakSeed = Hash12(float2(floor(uv.y * 220.0), floor(_Time.y * 30.0)));
                    float streakThreshold = 1.0 - (interferenceCurve * 0.09 + trackingBand * interference * 0.18);
                    if (streakSeed > streakThreshold)
                    {
                        float streakSeg = Noise1D(uv.x * 14.0 + streakSeed * 50.0);
                        float streakMask = step(0.42, streakSeg);
                        color = lerp(color, fixed3(0.88, 0.90, 0.92), streakMask * (0.35 + 0.55 * interference));
                    }
                }

                // 8. Static Snow (0 when interference == 0; scales strongly with interference & tracking band)
                float grain = Hash12(uv * float2(640.0, 480.0) + frac(_Time.yy * float2(73.1, 91.7)));
                float interferenceSnow = (interferenceCurve * _MaxStaticSnow) + (trackingBand * interference * 0.65);
                float totalSnow = saturate(interferenceSnow + _StaticBurst * 0.95);
                color = lerp(color, fixed3(grain, grain, grain), totalSnow);

                // 9. CRT Scanlines & Phosphor Vignette
                float scanlineWave = sin(uv.y * _ScanlineCount * 3.14159265);
                float scanlineFactor = 1.0 - (_ScanlineIntensity * blend * (0.5 - 0.5 * scanlineWave));
                color *= scanlineFactor;

                float2 vigUV = uv * (1.0 - uv.yx);
                float vig = pow(saturate(vigUV.x * vigUV.y * 16.0), _VignetteStrength * blend);
                color *= lerp(1.0, vig, blend);

                // Brighten collapse line slightly during CRT power on/off
                if (beam < 0.999)
                {
                    color += (1.0 - beam) * 0.45;
                }

                return fixed4(saturate(color), 1.0) * i.color;
            }
            ENDCG
        }
    }
}