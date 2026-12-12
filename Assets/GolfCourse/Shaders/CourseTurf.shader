Shader "Golf/Course Turf"
{
    Properties
    {
        [MainColor] _BaseColor("Turf", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
        CBUFFER_END
        ENDHLSL
        Pass
        {
            Name "Turf"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct Output
            {
                float4 clip : SV_POSITION;
                float3 world : TEXCOORD0;
                half4 ambientFog : TEXCOORD1;
                half3 direct : TEXCOORD2;
            };
            Output Vert(float3 p : POSITION, float3 n : NORMAL)
            {
                Output o;
                o.world = TransformObjectToWorld(p);
                o.clip = TransformWorldToHClip(o.world);
                half3 normal = TransformObjectToWorldNormal(n);
                Light sun = GetMainLight();
                half3 diffuse = .96h * _BaseColor.rgb;
                o.ambientFog = half4(diffuse * SampleSH(normal), ComputeFogFactor(o.clip.z));
                o.direct = diffuse * sun.color * saturate(dot(normal,sun.direction));
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                half shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
                shadow = lerp(shadow, 1, GetMainLightShadowFade(i.world));
                return half4(MixFog(i.ambientFog.rgb + i.direct * shadow, i.ambientFog.a), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment FragDepth
            float3 _LightDirection;
            float4 Cast(float3 p : POSITION, float3 n : NORMAL) : SV_POSITION
            {
                float3 biased = ApplyShadowBias(TransformObjectToWorld(p),TransformObjectToWorldNormal(n),_LightDirection);
                return ApplyShadowClamping(TransformWorldToHClip(biased));
            }
            half4 FragDepth() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Depth
            #pragma fragment DepthFrag
            float4 Depth(float3 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p); }
            float DepthFrag(float4 p : SV_POSITION) : SV_Target { return p.z; }
            ENDHLSL
        }
    }
}
