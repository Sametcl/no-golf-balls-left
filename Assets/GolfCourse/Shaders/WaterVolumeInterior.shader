Shader "Golf/Water Volume Interior"
{
    Properties { _BaseColor("Underwater Color", Color) = (.035,.30,.34,.6) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Name "WaterInterior"
            Tags { "LightMode"="UniversalForward" }
            Cull Front
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END
            float _GolfCameraUnderwater;
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output; output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS); return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                clip(_GolfCameraUnderwater - .5);
                float depth = distance(_WorldSpaceCameraPos, input.positionWS);
                half daylight = smoothstep(-92.0, -67.0, _WorldSpaceCameraPos.x);
                return half4(_BaseColor.rgb * daylight, lerp(1, saturate(_BaseColor.a + depth * .012), daylight));
            }
            ENDHLSL
        }
    }
}
