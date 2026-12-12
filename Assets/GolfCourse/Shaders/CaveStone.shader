Shader "Golf/Cave Stone"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Varyings { float4 pos : SV_POSITION; half3 tint : COLOR; half fog : TEXCOORD0; };
            Varyings Vert(float3 p : POSITION, half4 tint : COLOR)
            {
                Varyings o;
                o.pos=TransformObjectToHClip(p);
                o.tint=tint.rgb;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(MixFog(i.tint,i.fog),1); }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
