Shader "Custom/URP_StylizedBunkerSand"
{
    Properties
    {
        [Header(Base Bunker Sand Color)]
        _BaseColor ("Base Sand Color", Color) = (0.96, 0.85, 0.56, 1)
        _WarmPatchTint ("Sunlit Sand Patch Tint", Color) = (1.06, 1.04, 0.96, 1)
        _CoolPatchTint ("Shaded Sand Dune Tint", Color) = (0.92, 0.88, 0.78, 1)

        [Header(Packed Seamless Procedural Sand Detail)]
        _DetailNoiseTex ("Sand Detail Noise (RGBA)", 2D) = "gray" {}
        _MacroScale ("Macro Sand Patch UV Scale", Range(0.01, 0.20)) = 0.048
        _MacroStrength ("Macro Patch Contrast", Range(0, 0.45)) = 0.14
        _ClumpStrength ("Mid Sand Clump Contrast", Range(0, 0.35)) = 0.10
        _RakeScale ("Bunker Rake Wave Scale", Range(0.5, 6.0)) = 2.6
        _RakeStrength ("Bunker Rake Wave Subtlety", Range(0, 0.15)) = 0.045
        _GrainScale ("Close Sand Grain UV Scale", Range(0.1, 3.0)) = 0.68
        _GrainStrength ("Close Sand Grain Contrast", Range(0, 0.40)) = 0.14
        _GrainNormalStrength ("Close Sand Relief Strength", Range(0, 0.40)) = 0.16

        [Header(Shading)]
        _Smoothness ("Soft Sand Sheen", Range(0, 0.4)) = 0.11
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
                float _RakeScale;
                half  _RakeStrength;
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

                // Same ultra-fast 2 hardware-cached procedural noise taps used by URP_StylizedGolfTurf!
                half4 macroSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _MacroScale);
                half4 grainSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _GrainScale);

                // 1) Organic sunlit golden sand vs shaded ochre patches (R) + soft dune clumps (G)
                half3 patchTint = lerp(_CoolPatchTint.rgb, _WarmPatchTint.rgb, macroSample.r);
                half3 albedo = lerp(_BaseColor.rgb, _BaseColor.rgb * patchTint, _MacroStrength * 3.8h);
                albedo *= (1.0h + (macroSample.g - 0.5h) * (2.0h * _ClumpStrength));

                // 2) Crisp close-up fine sand grain (B) + subtle raked bunker ripple — fades cleanly 18..54m (zero shimmer!)
                float3 viewVec = _WorldSpaceCameraPos.xyz - IN.positionWS;
                half camDist = (half)length(viewVec);
                half3 viewDirWS = (half3)(viewVec / max((float)camDist, 0.0001));
                half detailFade = saturate(1.0h - (camDist - 18.0h) * (1.0h / 36.0h));

                float rakeCoord = (xz.x * 0.78 + xz.y * 0.62) * _RakeScale + (float)macroSample.r * 2.4;
                half rakeWave = (half)sin(rakeCoord);
                albedo *= (1.0h + rakeWave * (_RakeStrength * detailFade));
                albedo *= (1.0h + (grainSample.b - 0.5h) * (2.0h * _GrainStrength * detailFade));

                // Subtle micro-normal relief encoded in (B, A) + gentle rake ripple slope
                half2 nOff = (grainSample.ba - 0.5h) * (2.0h * _GrainNormalStrength * detailFade);
                half rakeSlope = (half)cos(rakeCoord) * (_RakeStrength * 1.4h * detailFade);
                half3 normalWS = normalize((half3)IN.normalWS + half3(nOff.x + rakeSlope * 0.78h, 0.0h, nOff.y + rakeSlope * 0.62h));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 lightDir = (half3)mainLight.direction;
                half shadow = (half)mainLight.shadowAttenuation;

                half rawNdotL = dot(normalWS, lightDir);
                // Soft stylized wrap lighting + warm sand shadow bounce so curved bunker slopes NEVER turn muddy or black!
                half ndotl = saturate((rawNdotL + 0.34h) / 1.34h);
                half softShadow = lerp(0.32h, 1.0h, shadow);
                half fresnel = pow(1.0h - saturate(dot(normalWS, viewDirWS)), 3.0h) * _Smoothness * saturate(rawNdotL);

                half3 direct = (half3)mainLight.color * ((ndotl * softShadow * 0.86h) + fresnel * shadow);
                half3 skyAmbient = (half3)SampleSH(normalWS);
                half3 warmBounce = max(skyAmbient, half3(0.34h, 0.31h, 0.23h));
                half3 ambient = lerp(warmBounce, warmBounce * half3(1.10h, 1.04h, 0.90h), 0.55h);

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

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS   = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_Target
            {
                return half4(normalize((half3)IN.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
