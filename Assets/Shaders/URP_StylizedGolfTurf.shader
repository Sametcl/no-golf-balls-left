Shader "Custom/URP_StylizedGolfTurf"
{
    Properties
    {
        [Header(Base Turf Color)]
        _BaseColor ("Base Color", Color) = (0.45, 0.62, 0.23, 1)
        _WarmPatchTint ("Sunlit Patch Tint", Color) = (1.10, 1.12, 0.94, 1)
        _CoolPatchTint ("Shaded Patch Tint", Color) = (0.87, 0.92, 0.88, 1)

        [Header(Packed Seamless Detail Texture - 2 Fast Hardware Taps)]
        _DetailNoiseTex ("Turf Detail Noise (RGBA)", 2D) = "gray" {}
        _MacroScale ("Macro Patch UV Scale", Range(0.005, 0.15)) = 0.022
        _MacroStrength ("Macro Patch Contrast", Range(0, 0.45)) = 0.14
        _ClumpStrength ("Mid Tuft Clump Contrast", Range(0, 0.35)) = 0.10
        _GrainScale ("Close Blade Grain UV Scale", Range(0.05, 2.5)) = 0.42
        _GrainStrength ("Close Blade Grain Contrast", Range(0, 0.40)) = 0.15
        _GrainNormalStrength ("Close Blade Relief Strength", Range(0, 0.40)) = 0.14

        [Header(Shading)]
        _Smoothness ("Velvet Sheen", Range(0, 0.4)) = 0.08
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
                half4 _WarmPatchTint;
                half4 _CoolPatchTint;
                float _MacroScale;
                half  _MacroStrength;
                half  _ClumpStrength;
                float _GrainScale;
                half  _GrainStrength;
                half  _GrainNormalStrength;
                half  _Smoothness;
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

                // ONLY 2 hardware-cached mipmapped texture taps (zero FPS impact!)
                half4 macroSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _MacroScale);
                half4 grainSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _GrainScale);

                // 1) Macro meadow sunlit/shaded patches (R) + mid-scale tuft clumps (G)
                half3 patchTint = lerp(_CoolPatchTint.rgb, _WarmPatchTint.rgb, macroSample.r);
                half3 albedo = lerp(_BaseColor.rgb, _BaseColor.rgb * patchTint, _MacroStrength * 3.8h);
                albedo *= (1.0h + (macroSample.g - 0.5h) * (2.0h * _ClumpStrength));

                // 2) Crisp close-up stylized grass blade grain (B) — smoothly fades out beyond 18..55m to eliminate distant moire shimmer!
                half camDist = (half)length(IN.positionWS - _WorldSpaceCameraPos.xyz);
                half grainFade = saturate(1.0h - (camDist - 18.0h) * (1.0h / 36.0h));
                albedo *= (1.0h + (grainSample.b - 0.5h) * (2.0h * _GrainStrength * grainFade));

                // Subtle micro-normal relief encoded in (B, A), fading cleanly with distance
                half2 nOff = (grainSample.ba - 0.5h) * (2.0h * _GrainNormalStrength * grainFade);
                half3 normalWS = normalize((half3)IN.normalWS + half3(nOff.x, 0.0h, nOff.y));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half ndotl = saturate(dot(normalWS, (half3)mainLight.direction));
                half3 viewDirWS = (half3)SafeNormalize(_WorldSpaceCameraPos.xyz - IN.positionWS);
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 3.0h) * _Smoothness * ndotl;

                half3 direct = (half3)mainLight.color * ((ndotl + fresnel) * (half)mainLight.shadowAttenuation);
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

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    OUT.positionCS.z = min(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    OUT.positionCS.z = max(OUT.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
