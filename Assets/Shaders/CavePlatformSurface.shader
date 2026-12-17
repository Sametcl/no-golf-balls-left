Shader "Golf/Cave Platform Surface"
{
    Properties
    {
        [Header(Base Surface)]
        _BaseColor ("Base Color", Color) = (0.58, 0.54, 0.49, 1)
        _BaseMap ("Stylized Albedo (Tileable)", 2D) = "white" {}
        [Normal] _BumpMap ("Stylized Normal (Tileable)", 2D) = "bump" {}
        _BumpScale ("Normal Relief Strength", Range(0, 2.0)) = 0.65
        _OcclusionMap ("Ambient Occlusion (Tileable)", 2D) = "white" {}

        [Header(Stylized Painterly Variation)]
        _DetailNoiseTex ("Macro Detail Noise", 2D) = "gray" {}
        _WarmTint ("Warm Mineral / Timber Tint", Color) = (1.07, 1.03, 0.96, 1)
        _CoolTint ("Cool Shaded Tint", Color) = (0.89, 0.93, 1.00, 1)
        _MacroScale ("Macro Breakup Scale (1/m)", Range(0.01, 0.50)) = 0.065
        _MacroStrength ("Macro Painterly Contrast", Range(0, 0.45)) = 0.16

        [Header(Triplanar Projection)]
        _TileScale ("Triplanar Tile Scale (1/m)", Range(0.05, 4.0)) = 0.36
        _UseObjectSpace ("Use Object Space Triplanar (0=World, 1=Object)", Range(0, 1)) = 0.0
        _TriplanarSharpness ("Triplanar Blend Sharpness", Range(1.0, 8.0)) = 4.0

        [Header(PBR Shading)]
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.10
        _OcclusionStrength ("Crevice AO Depth", Range(0, 1)) = 0.24
        _DetailFadeStart ("Normal Fade Start (m)", Float) = 20.0
        _DetailFadeEnd ("Normal Fade End (m)", Float) = 58.0

        [Header(Emission for Crystals and Lanterns)]
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionTexStrength ("Texture Modulates Emission", Range(0, 1)) = 0.0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        // =====================================================================
        // PASS 1: FORWARD+ PBR LIT WITH TRIPLANAR STYLIZED TEXTURES & NORMALS
        // =====================================================================
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);        SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);        SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap);   SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_DetailNoiseTex); SAMPLER(sampler_DetailNoiseTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half  _BumpScale;
                half4 _WarmTint;
                half4 _CoolTint;
                float _MacroScale;
                half  _MacroStrength;
                float _TileScale;
                half  _UseObjectSpace;
                half  _TriplanarSharpness;
                half  _Metallic;
                half  _Smoothness;
                half  _OcclusionStrength;
                float _DetailFadeStart;
                float _DetailFadeEnd;
                half4 _EmissionColor;
                half  _EmissionTexStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.color = IN.color;
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS   = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.positionOS = IN.positionOS.xyz;
                OUT.normalOS   = normalize(IN.normalOS);
                OUT.fogFactor  = (half)ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                bool useObj = (_UseObjectSpace > 0.5h);
                float3 pSpace = useObj ? IN.positionOS : IN.positionWS;
                half3  nSpace = normalize(useObj ? (half3)IN.normalOS : (half3)IN.normalWS);

                // Sharp low-poly triplanar blend weights (ZERO UV stretch across flat-shaded facets!)
                half3 blendW = pow(abs(nSpace), _TriplanarSharpness);
                blendW /= max(blendW.x + blendW.y + blendW.z, 1e-4h);

                float2 uvX = pSpace.zy * _TileScale;
                float2 uvY = pSpace.xz * _TileScale;
                float2 uvZ = pSpace.xy * _TileScale;

                // 1) Triplanar stylized albedo
                half3 colX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 colY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 colZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 texCol = colX * blendW.x + colY * blendW.y + colZ * blendW.z;
                // Retain the existing rock texture as subtle neutral limestone variation.
                half gray = dot(texCol, half3(0.2126h, 0.7152h, 0.0722h));
                texCol = lerp(half3(0.62h, 0.64h, 0.67h), gray.xxx, 0.28h);

                // 2) Macro painterly warm/cool organic variation (breaks up tiling on large cave vaults, matching Turf & Sand!)
                float2 macroUV = IN.positionWS.xz * _MacroScale + float2(IN.positionWS.y * _MacroScale * 0.55, 0.0);
                half2 macroN = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, macroUV).rg;
                half3 macroTint = lerp(_CoolTint.rgb, _WarmTint.rgb, macroN.r);
                half3 albedo = _BaseColor.rgb * texCol * IN.color.rgb;
                albedo = lerp(albedo, albedo * macroTint, _MacroStrength * 3.2h);
                albedo *= (1.0h + (macroN.g - 0.5h) * (_MacroStrength * 0.9h));

                // 3) Distance-faded triplanar normal relief (crisp close up, ZERO distant shimmer!)
                float3 viewVec = _WorldSpaceCameraPos.xyz - IN.positionWS;
                float camDist = length(viewVec);
                half3 viewDirWS = (half3)(viewVec / max(camDist, 1e-4));
                half detailFade = (half)saturate(1.0 - (camDist - _DetailFadeStart) / max(_DetailFadeEnd - _DetailFadeStart, 1.0));
                half effBump = _BumpScale * lerp(0.18h, 1.0h, detailFade);

                half3 finalNormalWS = normalize((half3)IN.normalWS);
                if (effBump > 0.005h)
                {
                    half3 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), effBump);
                    half3 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), effBump);
                    half3 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), effBump);

                    // UDN tangent perturbation strictly preserving flat-shaded facet sign (zero flipped normals!)
                    half3 wX = half3(nSpace.x, nSpace.y + tx.y, nSpace.z + tx.x);
                    half3 wY = half3(nSpace.x + ty.x, nSpace.y, nSpace.z + ty.y);
                    half3 wZ = half3(nSpace.x + tz.x, nSpace.y + tz.y, nSpace.z);
                    half3 perturbedSpace = normalize(wX * blendW.x + wY * blendW.y + wZ * blendW.z);

                    finalNormalWS = useObj
                        ? normalize((half3)TransformObjectToWorldNormal((float3)perturbedSpace))
                        : perturbedSpace;
                }

                // 4) Triplanar Ambient Occlusion (uses real _OcclusionMap when provided, blends softly with crevice shading!)
                half aoX = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvX).r;
                half aoY = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvY).r;
                half aoZ = SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvZ).r;
                half mapAO = aoX * blendW.x + aoY * blendW.y + aoZ * blendW.z;
                half texLum = dot(texCol, half3(0.299h, 0.587h, 0.114h));
                half occlusion = lerp(1.0h, saturate(mapAO * lerp(0.88h, 1.05h, saturate(texLum))), _OcclusionStrength);

                // 5) Optional texture-modulated HDR emission (faceted sparkling crystals & leaded amber lantern glass!)
                half3 emission = _EmissionColor.rgb;
                if (_EmissionTexStrength > 0.001h)
                {
                    half emMod = lerp(1.0h, saturate(texLum * 1.25h), _EmissionTexStrength);
                    emission *= emMod;
                }

                // 6) Full URP 6 Forward+ PBR lighting (ALL Point Lights, Spot Lights, Shadows, SSAO, GI, Fog!)
                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = finalNormalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactor);
                inputData.vertexLighting = half3(0.0h, 0.0h, 0.0h);
                inputData.bakedGI = SampleSH(finalNormalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.metallic = _Metallic;
                surfaceData.smoothness = _Smoothness * lerp(0.55h, 1.0h, detailFade);
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                surfaceData.emission = emission;
                surfaceData.occlusion = occlusion;
                surfaceData.alpha = 1.0h;

                half4 finalCol = UniversalFragmentPBR(inputData, surfaceData);
                finalCol.rgb = MixFog(finalCol.rgb, inputData.fogCoord);
                return half4(finalCol.rgb, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2: SHADOW CASTER (Main Directional + Punctual Spot Light Shadows!)
        // =====================================================================
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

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

                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 3: DEPTH ONLY (Powers ShoreLine Water Depth Foam & Forward+!)
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthOnlyVertex(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthOnlyFragment(Varyings IN) : SV_Target
            {
                return IN.positionCS.z;
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 4: DEPTH NORMALS (Powers URP SSAO & Screen-Space Effects!)
        // =====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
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

            Varyings DepthNormalsVertex(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS   = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 DepthNormalsFragment(Varyings IN) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0h);
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
