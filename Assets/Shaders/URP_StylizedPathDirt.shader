Shader "Custom/URP_StylizedPathDirt"
{
    Properties
    {
        _BaseColor ("Path Tint", Color) = (1.14, 1.11, 1.04, 1)
        _BaseMap ("Sand Color (Ground033)", 2D) = "white" {}
        [Normal] _BumpMap ("Sand NormalGL (Ground033)", 2D) = "bump" {}
        _BumpScale ("Normal Depth", Range(0, 2.0)) = 0.45
        _OcclusionMap ("Ambient Occlusion (Ground033)", 2D) = "white" {}
        _OcclusionStrength ("AO Depth", Range(0, 1.0)) = 0.26
        _RoughnessMap ("Roughness (Ground033)", 2D) = "white" {}
        _SmoothnessScale ("Sand Sun Sheen", Range(0, 1.0)) = 0.22
        _TileScale ("World Tile Scale (1/m)", Range(0.05, 1.5)) = 0.36
        _DetailNoiseTex ("Macro Anti-Tiling Noise", 2D) = "gray" {}
        _MacroScale ("Macro Breakup Scale", Range(0.01, 0.20)) = 0.045
        _MacroStrength ("Macro Color Variation", Range(0, 0.35)) = 0.12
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

            TEXTURE2D(_BaseMap);        SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);        SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap);   SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_RoughnessMap);   SAMPLER(sampler_RoughnessMap);
            TEXTURE2D(_DetailNoiseTex); SAMPLER(sampler_DetailNoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half  _BumpScale;
                half  _OcclusionStrength;
                half  _SmoothnessScale;
                float _TileScale;
                float _MacroScale;
                half  _MacroStrength;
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
                float2 uv1 = xz * _TileScale;

                // Rotated secondary macro UV eliminates any visible repeating grid across long stretches of sandy road
                const float c37 = 0.7986355;
                const float s37 = 0.6018150;
                float2 xzRot = float2(xz.x * c37 - xz.y * s37, xz.x * s37 + xz.y * c37);
                float2 uv2 = xzRot * (_TileScale * 0.44) + float2(0.37, 0.71);

                half macroN = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _MacroScale).r;
                half blend2 = smoothstep(0.28h, 0.78h, macroN) * 0.34h;

                // 1) Seamless World-Space Ground033 Albedo (brightened warm sunlit sand tone!)
                half3 col1 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv1).rgb;
                half3 col2 = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv2).rgb;
                half3 rawSandCol = lerp(col1, col2, blend2);
                half3 albedo = lerp(rawSandCol, half3(0.95h, 0.89h, 0.76h), 0.24h) * _BaseColor.rgb;
                albedo *= (1.0h + (macroN - 0.5h) * (2.0h * _MacroStrength));

                // 2) Ambient Occlusion from Ground033
                half ao1 = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv1).r;
                half ao2 = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uv2).r;
                half ao = lerp(1.0h, lerp(ao1, ao2, blend2), _OcclusionStrength);

                // 3) Distance shimmer fade (keeps close ripples crisp, distant roads silky smooth with ZERO parazit!)
                float3 viewVec = _WorldSpaceCameraPos.xyz - IN.positionWS;
                half camDist = (half)length(viewVec);
                half3 viewDirWS = (half3)(viewVec / max((float)camDist, 0.0001));
                half detailFade = saturate(1.0h - (camDist - 22.0h) * (1.0h / 46.0h));
                half effBump = _BumpScale * lerp(0.22h, 1.0h, detailFade);

                // 4) World-space XZ Tangent Basis -> Ground033 OpenGL NormalMap (NormalGL)
                half3 geomN = normalize((half3)IN.normalWS);
                half3 T = normalize(half3(1.0h, 0.0h, 0.0h) - geomN * geomN.x);
                half3 B = normalize(cross(T, geomN)); // Points along +Z matching uv.y = world Z

                half3 tsN1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv1), effBump);
                half3 tsN2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv2), effBump * 0.65h);
                // Un-rotate secondary normal back into world XZ frame before blending
                half2 rotN2 = half2(tsN2.x * (half)c37 + tsN2.y * (half)s37, -tsN2.x * (half)s37 + tsN2.y * (half)c37);
                half3 tsN = normalize(lerp(tsN1, half3(rotN2.x, rotN2.y, tsN2.z), blend2));
                half3 normalWS = normalize(T * tsN.x + B * tsN.y + geomN * tsN.z);

                // 5) Roughness-driven soft sunlit sand response (matte & natural, never plasticky!)
                half rough1 = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, uv1).r;
                half rough2 = SAMPLE_TEXTURE2D(_RoughnessMap, sampler_RoughnessMap, uv2).r;
                half roughness = saturate(lerp(rough1, rough2, blend2));
                half smoothness = saturate((1.0h - roughness) * _SmoothnessScale) * detailFade;

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 lightDir = (half3)mainLight.direction;

                half ndotl = saturate(dot(normalWS, lightDir));
                half shadow = (half)mainLight.shadowAttenuation;
                half3 direct = (half3)mainLight.color * (ndotl * shadow);

                // Subtle dry-sand specular sparkle controlled by Roughness map
                half3 halfVec = normalize(lightDir + viewDirWS);
                half ndoth = saturate(dot(normalWS, halfVec));
                half specPow = lerp(12.0h, 48.0h, smoothness);
                half3 spec = (half3)mainLight.color * (pow(ndoth, specPow) * smoothness * 0.24h * ndotl * shadow);

                half3 ambient = max((half3)SampleSH(normalWS), half3(0.28h, 0.27h, 0.22h)) * ao;
                half3 finalColor = albedo * (direct * lerp(1.0h, ao, 0.28h) + ambient) + spec;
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
