Shader "Golf/Supplied Cave Ivy"
{
    Properties
    {
        _BaseMap ("Original albedo and opacity", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Original normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,1)) = .45
        _MetallicGlossMap ("Packed AO (G), smoothness (A)", 2D) = "white" {}
        _OcclusionMap ("Original AO", 2D) = "white" {}
        _OcclusionStrength ("AO strength", Range(0,1)) = .65
        _Smoothness ("Smoothness scale", Range(0,1)) = 1
        _Cutoff ("Alpha cutoff", Range(0,1)) = .42
        _BackingEdgeBlend ("Soften ivy backing card borders", Range(0,1)) = 0
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha clip", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [HideInInspector] _ReceiveShadows ("Receive shadows", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull [_Cull]
        ZWrite On
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _BumpScale;
            half _OcclusionStrength;
            half _Smoothness;
            half _Cutoff;
            half _AlphaClip;
            half _BackingEdgeBlend;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
        struct Attributes
        {
            float4 positionOS:POSITION; float3 normalOS:NORMAL;
            float4 tangentOS:TANGENT; float2 uv:TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0;
            half3 normalWS:TEXCOORD1; half4 tangentWS:TEXCOORD2;
            float2 uv:TEXCOORD3; half fog:TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        Varyings Vert(Attributes input)
        {
            Varyings output=(Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);UNITY_TRANSFER_INSTANCE_ID(input,output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs p=GetVertexPositionInputs(input.positionOS.xyz);
            VertexNormalInputs n=GetVertexNormalInputs(input.normalOS,input.tangentOS);
            output.positionCS=p.positionCS;output.positionWS=p.positionWS;
            output.normalWS=n.normalWS;output.tangentWS=half4(n.tangentWS,input.tangentOS.w*GetOddNegativeScale());
            output.uv=TRANSFORM_TEX(input.uv,_BaseMap);output.fog=ComputeFogFactor(p.positionCS.z);
            return output;
        }
        half4 Albedo(Varyings input)
        {
            half4 color=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv)*_BaseColor;
            // The source ivy backing uses a tile-sized card. Break its straight
            // border while retaining the original RGB/opacity artwork and UVs.
            float2 uv=input.uv;
            float edge=min(min(uv.x,1-uv.x),min(uv.y,1-uv.y));
            float irregularity=.025*sin(uv.x*53+sin(uv.y*29))+.025*sin(uv.y*47);
            color.a*=lerp(1,smoothstep(.015,.15,edge+irregularity),_BackingEdgeBlend);
            clip(color.a-_Cutoff);return color;
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _METALLICSPECGLOSSMAP
            #pragma shader_feature_local _OCCLUSIONMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            half4 Frag(Varyings input,FRONT_FACE_TYPE face:FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 color=Albedo(input);
                half3 n=normalize(input.normalWS);
                half3 t=normalize(input.tangentWS.xyz);
                half3 b=cross(n,t)*input.tangentWS.w;
                half3 normalTS=UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,input.uv),_BumpScale);
                // Leaf cards must be lit from the visible side, including their backs.
                // Cull Off alone does not flip normals in URP Lit.
                n=normalize(t*normalTS.x+b*normalTS.y+n*normalTS.z)*IS_FRONT_VFACE(face,1,-1);
                half4 mask=SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,input.uv);
                InputData d=(InputData)0;
                d.positionWS=input.positionWS;d.positionCS=input.positionCS;d.normalWS=n;
                d.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.positionWS);
                d.shadowCoord=TransformWorldToShadowCoord(input.positionWS);
                d.bakedGI=SampleSH(n);d.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                d.shadowMask=half4(1,1,1,1);d.vertexLighting=VertexLighting(input.positionWS,n);
                SurfaceData s=(SurfaceData)0;
                s.albedo=color.rgb;s.alpha=1;s.smoothness=mask.a*_Smoothness;
                s.normalTS=half3(0,0,1);s.occlusion=lerp(1,mask.g,_OcclusionStrength);
                half4 result=UniversalFragmentPBR(d,s);result.rgb=MixFog(result.rgb,input.fog);result.a=1;
                return result;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            half4 Depth(Varyings input):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);Albedo(input);return 0;
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Normals
            #pragma multi_compile_instancing
            half4 Normals(Varyings input,FRONT_FACE_TYPE face:FRONT_FACE_SEMANTIC):SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);Albedo(input);
                return half4(normalize(input.normalWS)*IS_FRONT_VFACE(face,1,-1),0);
            }
            ENDHLSL
        }
    }
}
