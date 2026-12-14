Shader "Custom/URP_StylizedPathDirt"
{
    Properties
    {
        _BaseColor ("Base Sand Dirt Color", Color) = (0.78, 0.64, 0.44, 1)
        _LightPatchTint ("Sunlit Sand Tint", Color) = (1.09, 1.07, 0.99, 1)
        _DarkPatchTint ("Compacted Ochre Tint", Color) = (0.87, 0.84, 0.80, 1)
        _DetailNoiseTex ("Detail Noise (RGBA)", 2D) = "gray" {}
        _MacroScale ("Macro Sand Patch Scale", Range(0.01, 0.25)) = 0.055
        _MacroStrength ("Macro Variation", Range(0, 0.40)) = 0.14
        _GrainScale ("Fine Sand Grit Scale", Range(0.1, 3.0)) = 0.85
        _GrainStrength ("Fine Sand Grit Contrast", Range(0, 0.25)) = 0.08
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_DetailNoiseTex);
            SAMPLER(sampler_DetailNoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _LightPatchTint;
                half4 _DarkPatchTint;
                float _MacroScale;
                half  _MacroStrength;
                float _GrainScale;
                half  _GrainStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS   = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.fogFactor  = (half)ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float2 xz = IN.positionWS.xz;
                half4 macroS = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _MacroScale);
                half4 grainS = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _GrainScale);

                // Warm low-poly sunlit sand vs compacted ochre patches
                half3 tint = lerp(_DarkPatchTint.rgb, _LightPatchTint.rgb, macroS.r);
                half3 albedo = lerp(_BaseColor.rgb, _BaseColor.rgb * tint, _MacroStrength * 3.4h);

                // Subtle fine sandy grit up close (fades smoothly 15..42m for ZERO distant shimmer!)
                half camDist = (half)length(IN.positionWS - _WorldSpaceCameraPos.xyz);
                half grainFade = saturate(1.0h - (camDist - 15.0h) * (1.0h / 27.0h));
                albedo *= (1.0h + (grainS.b - 0.5h) * (2.0h * _GrainStrength * grainFade));

                // Preserve crisp low-poly faceted normal from Blender geometry!
                half3 normalWS = normalize((half3)IN.normalWS);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = saturate(dot(normalWS, (half3)mainLight.direction));
                half3 direct = (half3)mainLight.color * (ndotl * (half)mainLight.shadowAttenuation);
                half3 ambient = (half3)SampleSH(normalWS);

                half3 finalColor = albedo * (direct + ambient);
                finalColor = MixFog(finalColor, IN.fogFactor);
                return half4(finalColor, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    OUT.positionCS.z = min(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    OUT.positionCS.z = max(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVert
            #pragma fragment DepthOnlyFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings DepthOnlyVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthOnlyFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback "Universal Render Pipeline/Lit"
}
