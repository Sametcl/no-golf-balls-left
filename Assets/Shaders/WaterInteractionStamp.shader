Shader "Custom/WaterInteractionStamp"
{
    Properties
    {
        _StampPosRadius ("CenterXZ, OuterRadius, InnerRadius", Vector) = (0, 0, 3, 0.45)
        _StampParams ("Mode(0=Collar,1=Ring), Age01, FoamStrength, WaveAmp", Vector) = (0, 0, 0.9, 0.06)
        _StampFlow ("VelX, VelZ, RingWidth, PhaseOffset", Vector) = (0, 0, 0.36, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "ShoreLineSurfaceEffectStamp"
            // Exact HardArtcore ShoreLine Surface Effects contract:
            // RGB = (height m, -dh/dx, -dh/dz) summed across stamps; A = foam (0..1) takes Max!
            Blend One One
            BlendOp Add, Max
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            // Required for _Time and URP shader macros BEFORE HAW_SurfaceEffectsSource.hlsl!
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../HardArtcore/ShoreLine/Shaders/Includes/HAW_SurfaceEffectsSource.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION; // Unit quad in XZ: [-1, 1] x [-1, 1]
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float2 localMeters : TEXCOORD0;
            };

            // Plain uniforms (outside UnityPerMaterial) so per-draw MaterialPropertyBlock always updates cleanly!
            float4 _StampPosRadius; // xy = centerXZ, z = outerRadius, w = innerRadius
            float4 _StampParams;    // x = mode (0=body collar, 1=expanding wake/ripple ring), y = age01, z = foamStrength, w = waveAmp
            float4 _StampFlow;      // xy = moveDirXZ, z = ringBandWidth, w = phaseSeed

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float2 local = IN.positionOS.xz * _StampPosRadius.z;
                float3 posWS = float3(_StampPosRadius.x + local.x, 0.0, _StampPosRadius.y + local.y);
                OUT.positionCS  = HAW_WorldToEffectsClip(posWS);
                OUT.localMeters = local;
                return OUT;
            }

            float4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.localMeters;
                float dist = length(p);
                float outerR = max(_StampPosRadius.z, 0.05);
                if (dist >= outerR)
                    return float4(0.0, 0.0, 0.0, 0.0);

                float2 radialDir = dist > 1e-4 ? (p / dist) : float2(1.0, 0.0);
                float innerR = max(_StampPosRadius.w, 0.05);
                float mode   = _StampParams.x;
                float age01  = saturate(_StampParams.y);
                float foamSt = _StampParams.z;
                float amp    = _StampParams.w;

                float height = 0.0;
                float2 slope = float2(0.0, 0.0);
                float foam   = 0.0;

                if (mode < 0.5)
                {
                    // ------------------------------------------------------------------
                    // MODE 0: Organic Body-Water Contact & Gentle Asymmetrical Treading Shimmer
                    //   Replaces the rigid circular bullseye with softly orbiting offset fluid
                    //   lobes, angularly warped breathing foam contour, and true 2D cross-wave
                    //   gradients (completely breaks circular symmetry, subtle and natural).
                    // ------------------------------------------------------------------
                    float ang = atan2(p.y, p.x);
                    // Gentle organic contour warp (integer harmonics = zero seam, never a strict circle)
                    float shapeWarp = 0.16 * sin(ang * 2.0 + _Time.y * 0.95)
                                    + 0.11 * cos(ang * 3.0 - _Time.y * 1.25)
                                    + 0.07 * sin(ang * 5.0 + _Time.y * 0.70);
                    float warpedDist = max(0.0, dist * (1.0 + shapeWarp));

                    float collarOuter = innerR + 0.52;
                    float bodyFill = 1.0 - smoothstep(innerR * 0.48, collarOuter, warpedDist);
                    float edgeBand = exp(-pow((warpedDist - innerR * 1.04) / max(0.22, innerR * 0.50), 2.0));
                    float foamPulse = 0.86 + 0.14 * sin(ang * 3.0 + _Time.y * 1.45) * cos(ang * 2.0 - _Time.y * 1.05);
                    foam = saturate((bodyFill * 0.58 + edgeBand * 0.58) * foamSt * foamPulse);

                    // Two gently shifting offset bobbing lobes (like natural body/hand micro-motion)
                    float2 offA = float2(cos(_Time.y * 0.58) * 0.24, sin(_Time.y * 0.58) * 0.24);
                    float2 offB = -offA * 0.85 + float2(-sin(_Time.y * 0.43) * 0.10, cos(_Time.y * 0.43) * 0.10);
                    float2 vA = p - offA;
                    float2 vB = p - offB;
                    float dA = length(vA);
                    float dB = length(vB);
                    float2 dirA = dA > 1e-4 ? (vA / dA) : float2(1.0, 0.0);
                    float2 dirB = dB > 1e-4 ? (vB / dB) : float2(0.0, 1.0);
                    float smoothA = smoothstep(0.0, 0.25, dA);
                    float smoothB = smoothstep(0.0, 0.25, dB);

                    float u = saturate(dist / outerR);
                    float env = (1.0 - u) * (1.0 - u) * smoothstep(0.0, 0.16, u);

                    // Low-frequency understated organic lapping (no sonar rings!)
                    float phaseA = dA * 3.6 - _Time.y * 2.3 + _StampFlow.w;
                    float phaseB = dB * 4.5 - _Time.y * 1.85 + ang;
                    float wA = sin(phaseA) * 0.55;
                    float wB = cos(phaseB) * 0.45;

                    // Gentle oblique cross-wave break-up so ridges dissolve into organic water facets
                    float crossPhase = p.x * 2.9 + p.y * 2.3 - _Time.y * 1.55;
                    float crossBreak = 0.68 + 0.32 * sin(crossPhase);
                    float dCross = 0.32 * cos(crossPhase);

                    height = amp * (wA + wB) * crossBreak * env * 0.62;

                    // True 2D gradient (breaks circular specular symmetry completely)
                    float dWA = cos(phaseA) * 3.6 * 0.55 * smoothA;
                    float dWB = -sin(phaseB) * 4.5 * 0.45 * smoothB;
                    float2 gradH = (dWA * dirA + dWB * dirB) * crossBreak
                                 + (wA + wB) * dCross * float2(2.9, 2.3) * 0.35;
                    slope = -amp * gradH * env * 0.95;
                }
                else
                {
                    // ------------------------------------------------------------------
                    // MODE 1: Expanding Wake / Swimming Trail / Entry Splash Ring
                    //   Crisp expanding concentric water wave ring + dissolving white
                    //   bubble trail left behind the swimming character!
                    // ------------------------------------------------------------------
                    float fadeIn  = smoothstep(0.0, 0.06, age01);
                    float fadeOut = pow(1.0 - age01, 1.15);
                    float fade    = fadeIn * fadeOut;

                    float ringR = lerp(innerR * 0.80, outerR * 0.88, pow(age01, 0.76));
                    float band  = max(_StampFlow.z, 0.24) * (1.0 + age01 * 0.65);
                    float dr    = dist - ringR;
                    float g     = exp(-(dr * dr) / (2.0 * band * band));

                    // Leading crest + trailing trough wave ring
                    float waveFreq = 2.55 / band;
                    float sinW = sin(dr * waveFreq);
                    float cosW = cos(dr * waveFreq);
                    height = amp * fade * sinW * g;
                    float dhdr = amp * 2.4 * fade * (waveFreq * cosW - (dr / (band * band)) * sinW) * g;
                    slope = -dhdr * radialDir;

                    // Balanced broken organic bubble rings trailing cleanly behind the swimmer
                    float ringFoamDecay = pow(1.0 - age01, 1.65);
                    float foamRing = exp(-(dr * dr) / (2.0 * (band * 0.82) * (band * 0.82)));
                    float trailCore = (1.0 - smoothstep(0.0, innerR * 1.38 + age01 * 0.65, dist)) * pow(1.0 - age01, 2.15);
                    foam = saturate((foamRing * 0.76 + trailCore * 0.44) * foamSt * ringFoamDecay);
                }

                // Exact ShoreLine contract: (height m, -dh/dx, -dh/dz, foam 0..1)
                float slopeLen = length(slope);
                if (slopeLen > 2.2) slope *= (2.2 / slopeLen);

                return float4(height, slope.x, slope.y, saturate(foam));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
