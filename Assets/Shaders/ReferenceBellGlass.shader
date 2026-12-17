Shader "Golf/Reference Bell Glass"
{
    Properties { _BaseColor("Glass tint",Color)=(.95,.86,.65,.1) _Smoothness("Smoothness",Range(0,1))=.96 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor; half _Smoothness;
            CBUFFER_END
            struct A {float4 p:POSITION;float3 n:NORMAL;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct V {float4 p:SV_POSITION;float3 w:TEXCOORD0;float3 n:TEXCOORD1;half fog:TEXCOORD2;UNITY_VERTEX_INPUT_INSTANCE_ID};
            V vert(A i) {V o;UNITY_SETUP_INSTANCE_ID(i);UNITY_TRANSFER_INSTANCE_ID(i,o);o.w=TransformObjectToWorld(i.p.xyz);o.p=TransformWorldToHClip(o.w);o.n=TransformObjectToWorldNormal(i.n);o.fog=ComputeFogFactor(o.p.z);return o;}
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n=normalize(i.n),v=GetWorldSpaceNormalizeViewDir(i.w);
                half fres=pow(1-saturate(dot(n,v)),3.4);
                half3 lightDirection=normalize(float3(-.35,.8,-.25));
                half highlight=pow(saturate(dot(reflect(-lightDirection,n),v)),100);
                half3 reflection=GlossyEnvironmentReflection(reflect(-v,n),i.w,1-_Smoothness,1,GetNormalizedScreenSpaceUV(i.p));
                half3 color=_BaseColor.rgb*.30+reflection*.4+half3(1,.73,.29)*(fres*2.3+highlight*3.4);
                color=MixFog(color,i.fog);
                return half4(color,saturate(_BaseColor.a+fres*.62+highlight*.7));
            }
            ENDHLSL
        }
    }
}
