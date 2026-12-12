Shader "Golf/Cave Water Shade"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+20" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend Zero SrcColor
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 pos : SV_POSITION; half3 tint : COLOR; };
            Varyings Vert(float3 p : POSITION, half4 tint : COLOR)
            {
                Varyings o;
                o.pos=TransformObjectToHClip(p);
                o.tint=tint.rgb;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(i.tint,1); }
            ENDHLSL
        }
    }
}
