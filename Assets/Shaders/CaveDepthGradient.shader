Shader "Custom/CaveDepthGradient"
{
    Properties
    {
        _ExitColor ("Cave Exit Color", Color) = (0.46, 0.48, 0.51, 1)
        _DeepColor ("Cave Deep Color", Color) = (0.0, 0.0, 0.0, 1)
        _BlackStart ("Pitch Black Depth (0..1)", Range(0.2, 1.0)) = 0.72
        _FalloffPower ("Smoothness Power", Range(1.0, 4.0)) = 2.0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "CaveGradientPass"
            Tags { "LightMode"="UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _ExitColor;
                half4 _DeepColor;
                half  _BlackStart;
                half  _FalloffPower;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // uv.y = 0 at cave exit (bright), uv.y = 1 at deep back (100% pure pitch-black, NO fog washout!)
                half depth = saturate(IN.uv.y);
                half lightFactor = saturate(1.0h - (depth / max(_BlackStart, 0.01h)));
                lightFactor = pow(lightFactor, _FalloffPower);

                // Subtle directional shading near the sunlit mouth so rock facets still read nicely
                half3 n = normalize(IN.normalWS);
                half shade = lerp(0.75h, 1.08h, saturate(n.y * 0.5h + 0.5h));
                half3 col = lerp(_DeepColor.rgb, _ExitColor.rgb * shade, lightFactor);
                return half4(col, 1.0h);
            }
            ENDHLSL
        }
    }
}
