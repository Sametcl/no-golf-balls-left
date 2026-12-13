Shader "Custom/PerimeterMist"
{
    Properties
    {
        _MistColor ("Mist Color", Color) = (0.78, 0.88, 0.95, 1.0)
        _Opacity ("Max Mist Opacity", Range(0, 1)) = 0.42
        _ClearHalfX ("Playable Clear Half X", Float) = 114.0
        _ClearHalfZ ("Playable Clear Half Z", Float) = 146.0
        _FadeWidth ("Outer Fade Width", Float) = 0.65
        _NoiseScale ("Mist Cloud Scale", Float) = 0.014
        _WindSpeed ("Mist Drift Speed", Float) = 0.018
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+5" }

        Pass
        {
            Name "PerimeterMistPass"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MistColor;
                float  _Opacity;
                float  _ClearHalfX;
                float  _ClearHalfZ;
                float  _FadeWidth;
                float  _NoiseScale;
                float  _WindSpeed;
            CBUFFER_END

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float smoothNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbmMist(float2 p)
            {
                float v = 0.0;
                v += 0.55 * smoothNoise(p);
                v += 0.30 * smoothNoise(p * 2.1 + float2(11.3, 7.1));
                v += 0.15 * smoothNoise(p * 4.3 - float2(5.2, 13.7));
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Playable course boundary (superellipse matching the rounded perimeter fence!)
                float nx = abs(IN.positionWS.x) / max(1.0, _ClearHalfX);
                float nz = abs(IN.positionWS.z) / max(1.0, _ClearHalfZ);
                float rNorm = pow(pow(nx, 5.0) + pow(nz, 5.0), 0.2);

                // 0.0 inside the playable golf course -> smooth ramp outside the fence!
                float outerMask = smoothstep(1.02, 1.02 + _FadeWidth, rNorm);
                // Gently taper far outer edge so mist never forms a hard outer border
                float farFade = 1.0 - smoothstep(2.4, 3.6, rNorm);

                // Soft vertical feathering (UV.y = 0 bottom .. 1 top for mist curtains, or 0.5 for horizontal layers)
                float edgeV = smoothstep(0.0, 0.28, IN.uv.y) * (1.0 - smoothstep(0.65, 1.0, IN.uv.y));

                // Dual-layer gently drifting alpine mist wisps
                float t = _Time.y * _WindSpeed;
                float2 p1 = IN.positionWS.xz * _NoiseScale + float2(t, t * 0.45);
                float2 p2 = IN.positionWS.xz * (_NoiseScale * 1.65) + float2(-t * 0.65, t * 0.35);
                float mistPattern = 0.60 * fbmMist(p1) + 0.40 * fbmMist(p2);
                float wispy = smoothstep(0.22, 0.82, mistPattern);

                float alpha = outerMask * farFade * edgeV * lerp(0.55, 1.0, wispy) * _Opacity;
                return half4(_MistColor.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
