Shader "Custom/CaveEntranceVeil"
{
    Properties
    {
        _VeilColor ("Veil Shadow Mist Color", Color) = (0.030, 0.060, 0.086, 1.0)
        _DeepColor ("Deep Core Shadow Color", Color) = (0.012, 0.024, 0.038, 1.0)
        _NoiseTex ("Soft Noise Texture", 2D) = "gray" {}
        _MaxOpacity ("Per-Slice Max Opacity", Range(0.0, 1.0)) = 0.24
        _FadeNearDist ("Dissolve Start Distance (m)", Float) = 4.5
        _FadeFarDist ("Full Veil Distance (m)", Float) = 25.0
        _EdgeSoftness ("Edge Feather Softness", Range(0.05, 0.75)) = 0.38
        _DriftSpeed ("Mist Drift Speed", Float) = 0.028
        _MouthStartX ("Progressive Depth Ramp Start X", Float) = 73.5
        _MouthFullX ("Progressive Depth Ramp Full X", Float) = 92.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+15"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "CaveEntranceVeilPass"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Global float driven by CaveAtmosphereFogZone (0 = outside on sunny golf course, 1 = deep inside cave)
            float _CaveCameraInside;

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _VeilColor;
                half4 _DeepColor;
                half  _MaxOpacity;
                float _FadeNearDist;
                float _FadeFarDist;
                half  _EdgeSoftness;
                float _DriftSpeed;
                float _MouthStartX;
                float _MouthFullX;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float3 camPos = GetCameraPositionWS();

                // ONLY active when camera is WEST of this slice looking EAST into the cave!
                // Looking back OUT toward the sunny golf course stays 100% crystal clear!
                float eastViewMask = smoothstep(0.5, 9.5, IN.positionWS.x - camPos.x);

                // Ultra-smooth 20.5m distance dissolve + eye-adaptation fade so individual slices are NEVER visible!
                float dist = distance(camPos, IN.positionWS);
                float distFade = smoothstep(_FadeNearDist, _FadeFarDist, dist);
                distFade = distFade * distFade * (3.0 - 2.0 * distFade);
                float eyeAdaptFade = saturate(1.0 - _CaveCameraInside * 1.12);
                eyeAdaptFade = eyeAdaptFade * eyeAdaptFade;

                // Progressive depth ramp: front slices near mouth are whisper-sheer, deepening smoothly inward!
                float depthRamp = lerp(0.32, 1.0, smoothstep(_MouthStartX, _MouthFullX, IN.positionWS.x));

                // Wide feathered elliptical arch mask -> blends seamlessly into curved rock walls & water surface!
                float2 centered = (IN.uv - 0.5) * 2.0; // [-1..+1]
                float rad = length(float2(centered.x * 0.94, max(centered.y, 0.0) * 1.00));
                float archEdge = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.04, rad);
                float bottomSoft = smoothstep(0.0, 0.24, IN.uv.y);

                // World-space unique mist phase per slice (zero repeated sheet texture between adjacent slices!)
                float t = _Time.y * _DriftSpeed;
                float sliceOff = IN.positionWS.x * 0.073;
                float2 nUV1 = IN.positionWS.zy * 0.13 + float2(t + sliceOff, t * 0.42 - sliceOff * 0.6);
                float2 nUV2 = IN.positionWS.zy * 0.24 + float2(-t * 0.65 - sliceOff * 0.8, t * 0.30 + sliceOff * 0.4);
                float n1 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, nUV1).r;
                float n2 = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, nUV2).g;
                half mistVar = (half)(0.78 + 0.22 * (n1 * 0.6 + n2 * 0.4));

                // Subtle cool-mist outer rim deepening toward dark mysterious core
                half coreMask = saturate(1.0h - (half)rad * 0.80h);
                half3 col = lerp(_VeilColor.rgb, _DeepColor.rgb, coreMask * (half)(0.55 + 0.30 * depthRamp)) * mistVar;

                half alpha = _MaxOpacity * (half)(eastViewMask * distFade * eyeAdaptFade * depthRamp * archEdge * bottomSoft) * mistVar;
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
