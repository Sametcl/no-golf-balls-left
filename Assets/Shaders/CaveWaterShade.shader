Shader "Custom/CaveWaterShade"
{
    Properties
    {
        _Strength ("Darkening Strength", Range(0, 2)) = 1.0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" }

        Pass
        {
            Name "CaveWaterMultiply"
            Tags { "LightMode"="UniversalForward" }

            Blend DstColor Zero
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
            };

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Multiplicative darkening: white (1,1,1) = unchanged water, black (0,0,0) = pitch-black cave water
                half3 shade = pow(saturate(IN.color.rgb), _Strength);
                return half4(shade, 1.0);
            }
            ENDHLSL
        }
    }
}
