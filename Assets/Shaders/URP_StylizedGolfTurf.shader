Shader "Custom/URP_StylizedGolfTurf"
{
    Properties
    {
        [Header(Base Turf Color)]
        _BaseColor ("Base Color", Color) = (0.45, 0.62, 0.23, 1)
        _WarmPatchTint ("Sunlit Patch Tint", Color) = (1.10, 1.12, 0.94, 1)
        _CoolPatchTint ("Shaded Patch Tint", Color) = (0.87, 0.92, 0.88, 1)

        [Header(Packed Seamless Detail Texture)]
        _DetailNoiseTex ("Turf Detail Noise (RGBA)", 2D) = "gray" {}
        _MacroScale ("Macro Patch UV Scale", Range(0.005, 0.15)) = 0.022
        _MacroStrength ("Macro Patch Contrast", Range(0, 0.45)) = 0.14
        _ClumpStrength ("Mid Tuft Clump Contrast", Range(0, 0.35)) = 0.10
        _GrainScale ("Close Blade Grain UV Scale", Range(0.05, 2.5)) = 0.42
        _GrainStrength ("Close Blade Grain Contrast", Range(0, 0.40)) = 0.15
        _GrainNormalStrength ("Close Blade Relief Strength", Range(0, 0.40)) = 0.14

        [Header(Shading)]
        _Smoothness ("Velvet Sheen", Range(0, 0.4)) = 0.08

        [Header(Organic Sandy Path Edge Blend)]
        _PathTint ("Path Sand Tint", Color) = (1.14, 1.11, 1.04, 1)
        _PathBaseMap ("Path Sand Color (Ground033)", 2D) = "white" {}
        [Normal] _PathBumpMap ("Path Sand NormalGL (Ground033)", 2D) = "bump" {}
        _PathBumpScale ("Path Normal Depth", Range(0, 2.0)) = 0.45
        _PathOcclusionMap ("Path Sand AO (Ground033)", 2D) = "white" {}
        _PathOcclusionStrength ("Path AO Depth", Range(0, 1.0)) = 0.26
        _PathRoughnessMap ("Path Sand Roughness (Ground033)", 2D) = "white" {}
        _PathSmoothnessScale ("Path Sand Sheen", Range(0, 1.0)) = 0.22
        _PathTileScale ("Path World Tile Scale (1/m)", Range(0.05, 1.5)) = 0.36
        _PathMacroScale ("Path Macro Breakup Scale", Range(0.01, 0.20)) = 0.045
        _PathMacroStrength ("Path Macro Variation", Range(0, 0.35)) = 0.12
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
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                half   fogFactor  : TEXCOORD2;
                half   sandMask   : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_DetailNoiseTex);   SAMPLER(sampler_DetailNoiseTex);
            TEXTURE2D(_PathBaseMap);      SAMPLER(sampler_PathBaseMap);
            TEXTURE2D(_PathBumpMap);      SAMPLER(sampler_PathBumpMap);
            TEXTURE2D(_PathOcclusionMap); SAMPLER(sampler_PathOcclusionMap);
            TEXTURE2D(_PathRoughnessMap); SAMPLER(sampler_PathRoughnessMap);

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

                half4 _PathTint;
                half  _PathBumpScale;
                half  _PathOcclusionStrength;
                half  _PathSmoothnessScale;
                float _PathTileScale;
                float _PathMacroScale;
                half  _PathMacroStrength;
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
                // Vertex color R = 1.0 on pure grass (also default when no vertex color exists!), 0.0 at sandy path border!
                OUT.sandMask   = saturate(1.0h - (half)IN.color.r);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float2 xz = IN.positionWS.xz;

                // ONLY 2 hardware-cached mipmapped texture taps on 95% of course (zero FPS impact!)
                half4 macroSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _MacroScale);
                half4 grainSample = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _GrainScale);

                // 1) Macro meadow sunlit/shaded patches (R) + mid-scale tuft clumps (G)
                half3 patchTint = lerp(_CoolPatchTint.rgb, _WarmPatchTint.rgb, macroSample.r);
                half3 albedo = lerp(_BaseColor.rgb, _BaseColor.rgb * patchTint, _MacroStrength * 3.8h);
                albedo *= (1.0h + (macroSample.g - 0.5h) * (2.0h * _ClumpStrength));

                // 2) Crisp close-up stylized grass blade grain (B) — fades cleanly 18..54m for zero distant shimmer
                float3 viewVec = _WorldSpaceCameraPos.xyz - IN.positionWS;
                half camDist = (half)length(viewVec);
                half3 viewDirWS = (half3)(viewVec / max((float)camDist, 0.0001));
                half grainFade = saturate(1.0h - (camDist - 18.0h) * (1.0h / 36.0h));
                albedo *= (1.0h + (grainSample.b - 0.5h) * (2.0h * _GrainStrength * grainFade));

                half3 geomN = normalize((half3)IN.normalWS);
                half2 nOff = (grainSample.ba - 0.5h) * (2.0h * _GrainNormalStrength * grainFade);
                half3 turfNormalWS = normalize(geomN + half3(nOff.x, 0.0h, nOff.y));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half3 lightDir = (half3)mainLight.direction;
                half shadow = (half)mainLight.shadowAttenuation;

                half ndotl = saturate(dot(turfNormalWS, lightDir));
                half fresnel = pow(1.0h - saturate(dot(turfNormalWS, viewDirWS)), 3.0h) * _Smoothness * ndotl;

                half3 direct = (half3)mainLight.color * ((ndotl + fresnel) * shadow);
                half3 ambient = (half3)SampleSH(turfNormalWS);
                half3 litColor = albedo * (direct + ambient);

                // 3) Organic Grass-to-Ground033 Sand Edge Blend ONLY along the narrow road transition border!
                half rawSand = IN.sandMask;
                if (rawSand > 0.004h)
                {
                    float2 uv1 = xz * _PathTileScale;
                    const float c37 = 0.7986355;
                    const float s37 = 0.6018150;
                    float2 xzRot = float2(xz.x * c37 - xz.y * s37, xz.x * s37 + xz.y * c37);
                    float2 uv2 = xzRot * (_PathTileScale * 0.44) + float2(0.37, 0.71);

                    half pathMacroN = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * _PathMacroScale).r;
                    half blend2 = smoothstep(0.28h, 0.78h, pathMacroN) * 0.34h;

                    half3 col1 = SAMPLE_TEXTURE2D(_PathBaseMap, sampler_PathBaseMap, uv1).rgb;
                    half3 col2 = SAMPLE_TEXTURE2D(_PathBaseMap, sampler_PathBaseMap, uv2).rgb;
                    half3 rawSandCol = lerp(col1, col2, blend2);
                    half3 sandAlbedo = lerp(rawSandCol, half3(0.95h, 0.89h, 0.76h), 0.24h) * _PathTint.rgb;
                    sandAlbedo *= (1.0h + (pathMacroN - 0.5h) * (2.0h * _PathMacroStrength));

                    half ao1 = SAMPLE_TEXTURE2D(_PathOcclusionMap, sampler_PathOcclusionMap, uv1).r;
                    half ao2 = SAMPLE_TEXTURE2D(_PathOcclusionMap, sampler_PathOcclusionMap, uv2).r;
                    half sandAO = lerp(1.0h, lerp(ao1, ao2, blend2), _PathOcclusionStrength);

                    half detailFade = saturate(1.0h - (camDist - 22.0h) * (1.0h / 46.0h));
                    half effBump = _PathBumpScale * lerp(0.22h, 1.0h, detailFade);

                    half3 T = normalize(half3(1.0h, 0.0h, 0.0h) - geomN * geomN.x);
                    half3 B = normalize(cross(T, geomN));

                    half3 tsN1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_PathBumpMap, sampler_PathBumpMap, uv1), effBump);
                    half3 tsN2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_PathBumpMap, sampler_PathBumpMap, uv2), effBump * 0.65h);
                    half2 rotN2 = half2(tsN2.x * (half)c37 + tsN2.y * (half)s37, -tsN2.x * (half)s37 + tsN2.y * (half)c37);
                    half3 tsN = normalize(lerp(tsN1, half3(rotN2.x, rotN2.y, tsN2.z), blend2));
                    half3 sandNormalWS = normalize(T * tsN.x + B * tsN.y + geomN * tsN.z);

                    half rough1 = SAMPLE_TEXTURE2D(_PathRoughnessMap, sampler_PathRoughnessMap, uv1).r;
                    half rough2 = SAMPLE_TEXTURE2D(_PathRoughnessMap, sampler_PathRoughnessMap, uv2).r;
                    half roughness = saturate(lerp(rough1, rough2, blend2));
                    half sandSmooth = saturate((1.0h - roughness) * _PathSmoothnessScale) * detailFade;

                    half sandNdotL = saturate(dot(sandNormalWS, lightDir));
                    half3 sandDirect = (half3)mainLight.color * (sandNdotL * shadow);
                    half3 halfVec = normalize(lightDir + viewDirWS);
                    half ndoth = saturate(dot(sandNormalWS, halfVec));
                    half specPow = lerp(12.0h, 48.0h, sandSmooth);
                    half3 sandSpec = (half3)mainLight.color * (pow(ndoth, specPow) * sandSmooth * 0.24h * sandNdotL * shadow);
                    half3 sandAmbient = max((half3)SampleSH(sandNormalWS), half3(0.28h, 0.27h, 0.22h)) * sandAO;
                    half3 sandLit = sandAlbedo * (sandDirect * lerp(1.0h, sandAO, 0.28h) + sandAmbient) + sandSpec;

                    // Multi-frequency organic grass-encroachment breakup (ZERO straight artificial border line!)
                    // Strictly preserves 0.0 at outer boundary and 1.0 at path seam -> 100% invisible seam!
                    half edgeMid  = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * 0.18).r;
                    half edgeFine = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, xz * 0.88).g;
                    half edgeNoise = edgeMid * 0.58h + edgeFine * 0.42h;
                    half edgeWindow = saturate(rawSand * (1.0h - rawSand) * 4.0h);
                    half organic = saturate(rawSand + ((edgeNoise - 0.5h) * 0.82h + (sandAO - 0.5h) * 0.22h) * edgeWindow);
                    half sandFactor = smoothstep(0.14h, 0.86h, organic);

                    litColor = lerp(litColor, sandLit, sandFactor);
                }

                half3 finalColor = MixFog(litColor, IN.fogFactor);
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
