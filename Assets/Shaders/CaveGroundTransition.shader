Shader "Golf/Cave Ground Transition"
{
    Properties
    {
        [Header(Base Surface and Dual Scale Triplanar)]
        _BaseColor ("Base Tint", Color) = (1.0, 0.98, 0.94, 1)
        _DesaturateBase ("Base Texture Desaturation", Range(0, 1)) = 0.0
        _TextureContrast ("Texture Pattern Contrast (Soften Loud Seams)", Range(0.05, 1.0)) = 0.35
        _BaseMap ("Rock / Ground Albedo (Tileable)", 2D) = "white" {}
        [Normal] _BumpMap ("Rock / Ground Normal (Tileable)", 2D) = "bump" {}
        _BumpScale ("Normal Strength (Stylized 0.4 - 0.5)", Range(0, 1.5)) = 0.45
        _OcclusionMap ("Ambient Occlusion (Tileable)", 2D) = "white" {}
        _OcclusionStrength ("Crevice AO Strength", Range(0, 1)) = 0.48

        [Header(Anti Tiling World Space Triplanar)]
        _DetailNoiseTex ("World Breakup Noise (RGBA)", 2D) = "gray" {}
        _TileScale ("Primary Triplanar Scale (1.0x)", Range(0.05, 3.0)) = 0.16
        _MacroTileRatio ("Secondary Macro Scale Ratio (0.23x)", Range(0.08, 0.65)) = 0.26
        _DualScaleBlend ("Dual Scale Anti-Tiling Blend", Range(0, 0.85)) = 0.54
        _TriplanarSharpness ("Triplanar Blend Sharpness (4-6)", Range(1.0, 8.0)) = 5.0
        _MacroNoiseScale ("Macro Noise Scale (1/m)", Range(0.01, 0.25)) = 0.040
        _WarmTint ("Warm Mineral Variation", Color) = (1.04, 1.00, 0.94, 1)
        _CoolTint ("Cool Stone Variation", Color) = (0.82, 0.88, 0.98, 1)
        _MacroContrast ("Macro Color Contrast", Range(0, 0.45)) = 0.18
        _CavernDepthDarken ("High Vault & Crevice Mood Depth", Range(0, 0.55)) = 0.24

        [Header(Dry Surface PBR)]
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Dry Upper Smoothness (0.15-0.25)", Range(0.05, 0.45)) = 0.20
        _DetailFadeStart ("Normal Fade Start (m)", Float) = 22.0
        _DetailFadeEnd ("Normal Fade End (m)", Float) = 62.0

        [Header(Waterline Wetness and Dripping Stalactites)]
        _WaterLevel ("Water Surface Height (World Y)", Float) = 3.085
        _WetnessRange ("Wetness Rise Above Water (m)", Range(0.1, 4.0)) = 1.50
        _WetAlbedoDarken ("Wet Albedo Darkening (0.25-0.30)", Range(0, 0.50)) = 0.28
        _WetSmoothness ("Wet Surface Smoothness", Range(0.30, 0.95)) = 0.72
        _StalactiteTipWetness ("Stalactite Hanging Tip Wetness", Range(0, 1)) = 0.0
        _CeilingDripWetness ("Ceiling Downward Drip Wetness", Range(0, 1)) = 0.22

        [Header(Procedural Velvety Moss Layer)]
        _MossColorA ("Moss Deep Olive (#3B4D2B)", Color) = (0.231, 0.302, 0.169, 1)
        _MossColorB ("Moss Warm Olive (#4E6337)", Color) = (0.306, 0.388, 0.216, 1)
        _MossAmount ("Moss Coverage Intensity", Range(0, 1.5)) = 0.58
        _MossSharpness ("Moss Edge Sharpness", Range(0.5, 10.0)) = 3.2
        _MossSlopeMin ("Moss Upward Normal Threshold", Range(0.0, 0.9)) = 0.34
        _MossNoiseScale ("Moss Colony Noise Scale", Range(0.02, 0.60)) = 0.14
        _MossSmoothness ("Moss Matte Smoothness", Range(0.05, 0.35)) = 0.15

        [Header(Smooth Per Pixel Underwater Riverbed Blend)]
        _UnderwaterBedBlend ("Enable Underwater Lakebed Blend", Range(0, 1)) = 0.0
        _UnderwaterBedColor ("Underwater Gravel Bed Color", Color) = (0.525, 0.493, 0.408, 1)
        _UnderwaterBedTopY ("Underwater Blend Start Y (Waterline)", Float) = 3.05
        _UnderwaterBedBotY ("Underwater Blend Full Bed Y", Float) = 0.70

        [Header(Shared Sand Surface Across Ground Material Boundaries)]
        _BedMap ("Existing riverbed albedo", 2D) = "white" {}
        [Normal] _BedBumpMap ("Existing riverbed normal", 2D) = "bump" {}
        _BedAOMap ("Existing riverbed occlusion", 2D) = "white" {}
        _BedTileScale ("Shared riverbed scale", Float) = .36
        _BedBumpScale ("Shared riverbed normal strength", Float) = .38
        [Header(Exterior View Cave Interior Shadowing)]
        _CaveInteriorGIOcclusion ("Occlude Outdoor Sky GI Inside Cave", Range(0, 1)) = 0.86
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
        // PASS 1: FORWARD+ PBR LIT WITH WORLD-SPACE DUAL-SCALE TRIPLANAR,
        //         WATERLINE & STALACTITE WETNESS, AND PROCEDURAL MOSS LAYER
        // =====================================================================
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half   objUpY     : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            TEXTURE2D(_BaseMap);        SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);        SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap);   SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_DetailNoiseTex); SAMPLER(sampler_DetailNoiseTex);

            TEXTURE2D(_BedMap); SAMPLER(sampler_BedMap);
            TEXTURE2D(_BedBumpMap); SAMPLER(sampler_BedBumpMap);
            TEXTURE2D(_BedAOMap); SAMPLER(sampler_BedAOMap);
            // Global float driven by CaveAtmosphereFogZone (0 = outside on sunny golf course, 1 = inside cave)
            float _CaveCameraInside;

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half  _DesaturateBase;
                half  _TextureContrast;
                half  _BumpScale;
                half  _OcclusionStrength;

                float _TileScale;
                float _MacroTileRatio;
                half  _DualScaleBlend;
                half  _TriplanarSharpness;
                float _MacroNoiseScale;
                half4 _WarmTint;
                half4 _CoolTint;
                half  _MacroContrast;
                half  _CavernDepthDarken;

                half  _Metallic;
                half  _Smoothness;
                float _DetailFadeStart;
                float _DetailFadeEnd;

                float _WaterLevel;
                float _WetnessRange;
                half  _WetAlbedoDarken;
                half  _WetSmoothness;
                half  _StalactiteTipWetness;
                half  _CeilingDripWetness;

                half4 _MossColorA;
                half4 _MossColorB;
                half  _MossAmount;
                half  _MossSharpness;
                half  _MossSlopeMin;
                float _MossNoiseScale;
                half  _MossSmoothness;

                half  _UnderwaterBedBlend;
                half4 _UnderwaterBedColor;
                float _UnderwaterBedTopY;
                float _UnderwaterBedBotY;
                half  _CaveInteriorGIOcclusion;
                float _BedTileScale;
                half _BedBumpScale;
            CBUFFER_END

            inline float2 RotateMacroUV(float2 uv, float scale)
            {
                // 37-degree rotation + non-rational offset breaks up grid periodicity completely
                const float c37 = 0.7986355;
                const float s37 = 0.6018150;
                float2 rot = float2(uv.x * c37 - uv.y * s37, uv.x * s37 + uv.y * c37);
                return rot * scale + float2(0.37, 0.71);
            }

            inline half3 UnpackRotatedMacroNormal(half3 tsN)
            {
                // Inverse-rotate 37 deg so macro tangent normal aligns cleanly with primary tangent plane
                const half c37 = 0.7986355h;
                const half s37 = 0.6018150h;
                return half3(tsN.x * c37 + tsN.y * s37, -tsN.x * s37 + tsN.y * c37, tsN.z);
            }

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
                OUT.positionOS = IN.positionOS.xyz;
                OUT.objUpY     = (half)TransformObjectToWorldDir(float3(0.0, 1.0, 0.0)).y;
                OUT.fogFactor  = (half)ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float3 pWS = IN.positionWS;
                half3 geomN = normalize((half3)IN.normalWS);
                half sharedNoise = sin(pWS.x * 1.7 + sin(pWS.z * .8)) * .04h + sin(pWS.z * 2.1) * .025h;
                half sharedBedMask = (1.0h - smoothstep((half)_UnderwaterBedBotY, (half)_UnderwaterBedTopY, (half)pWS.y + sharedNoise)) * _UnderwaterBedBlend;

                // 1) World-Space Triplanar Weights (Blend Sharpness ~4.0-6.0 -> crisp, zero UV stretch!)
                half3 blendW = pow(abs(geomN), _TriplanarSharpness);
                blendW /= max(blendW.x + blendW.y + blendW.z, 1e-4h);

                // World-space procedural noise taps (macro colony breakup + mid moisture/moss + fine velvety grain)
                float2 noiseUVMacro = pWS.xz * _MacroNoiseScale + float2(pWS.y * _MacroNoiseScale * 0.65, -pWS.y * _MacroNoiseScale * 0.35);
                float2 noiseUVMid   = pWS.xz * _MossNoiseScale  + float2(pWS.y * _MossNoiseScale  * 0.55,  pWS.y * _MossNoiseScale  * 0.25);
                float2 noiseUVFine  = (pWS.xz + pWS.xy * 0.5) * (_MossNoiseScale * 3.8);

                half4 noiseMacro = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, noiseUVMacro);
                half4 noiseMid   = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, noiseUVMid);
                half4 noiseFine  = SAMPLE_TEXTURE2D(_DetailNoiseTex, sampler_DetailNoiseTex, noiseUVFine);

                // Dual-scale anti-tiling blend weight (1.0x primary + 0.23x rotated macro!)
                half dualMask = smoothstep(0.20h, 0.80h, noiseMacro.r * 0.65h + noiseMid.g * 0.35h) * _DualScaleBlend;

                float scale1 = _TileScale;
                float scale2 = _TileScale * _MacroTileRatio;

                float2 uvX1 = pWS.zy * scale1;
                float2 uvY1 = pWS.xz * scale1;
                float2 uvZ1 = pWS.xy * scale1;

                float2 uvX2 = RotateMacroUV(pWS.zy, scale2);
                float2 uvY2 = RotateMacroUV(pWS.xz, scale2);
                float2 uvZ2 = RotateMacroUV(pWS.xy, scale2);

                // 2) Dual-Scale World-Space Triplanar Albedo (eliminates repeating tiling completely!)
                half3 rawTex = half3(.56h,.56h,.56h);
                UNITY_BRANCH
                if (sharedBedMask < .999h)
                {
                half3 colX = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX1).rgb,
                                  SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX2).rgb, dualMask);
                half3 colY = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY1).rgb,
                                  SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY2).rgb, dualMask);
                half3 colZ = lerp(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ1).rgb,
                                  SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ2).rgb, dualMask);
                rawTex = colX * blendW.x + colY * blendW.y + colZ * blendW.z;
                }

                // Optional gentle desaturation + contrast softening so loud dark cobblestone/brick seams
                // blend smoothly into natural, understated subterranean cave stone!
                half rawLum = dot(rawTex, half3(0.299h, 0.587h, 0.114h));
                half3 desatTex = lerp(rawTex, half3(rawLum, rawLum, rawLum), _DesaturateBase);
                half3 baseTex  = lerp(half3(0.56h, 0.56h, 0.56h), desatTex, _TextureContrast);

                // Organic macro mineral color shift + subterranean height mood gradient
                // (deeper cool slate shadows on high ceiling vaults, torch-receptive mineral walls below!)
                half3 macroTint = lerp(_CoolTint.rgb, _WarmTint.rgb, noiseMacro.g);
                half3 rockAlbedo = baseTex * _BaseColor.rgb;
                rockAlbedo = lerp(rockAlbedo, rockAlbedo * macroTint, _MacroContrast * 3.0h);
                rockAlbedo *= (1.0h + (noiseMid.r - 0.5h) * (_MacroContrast * 0.75h));
                half vaultCool = saturate((half)(pWS.y - (_WaterLevel + 4.5)) * 0.11h) * saturate(-geomN.y * 0.65h + 0.55h);
                half3 vaultTint = lerp(half3(1.0h, 1.0h, 1.0h), half3(0.76h, 0.83h, 0.92h) * (1.0h - _CavernDepthDarken * 0.65h), vaultCool);
                rockAlbedo *= vaultTint;

                // 3) Dual-Scale Triplanar Ambient Occlusion
                half mapAO = 1;
                UNITY_BRANCH
                if (sharedBedMask < .999h)
                {
                half aoX = lerp(SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvX1).r,
                                SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvX2).r, dualMask);
                half aoY = lerp(SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvY1).r,
                                SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvY2).r, dualMask);
                half aoZ = lerp(SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvZ1).r,
                                SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, uvZ2).r, dualMask);
                mapAO = aoX * blendW.x + aoY * blendW.y + aoZ * blendW.z;
                }
                half occlusion = lerp(1.0h, saturate(mapAO * lerp(0.90h, 1.04h, saturate(rawLum))), _OcclusionStrength);

                // 4) Soft Stylized Dual-Scale Triplanar Normal Relief (0.4 - 0.5 strength, distance-faded!)
                float3 viewVec = _WorldSpaceCameraPos.xyz - pWS;
                float camDist = length(viewVec);
                half3 viewDirWS = (half3)(viewVec / max(camDist, 1e-4));
                half detailFade = (half)saturate(1.0 - (camDist - _DetailFadeStart) / max(_DetailFadeEnd - _DetailFadeStart, 1.0));
                half effBump = _BumpScale * lerp(0.20h, 1.0h, detailFade);

                half3 rockNormalWS = geomN;
                if (effBump > 0.005h && sharedBedMask < .999h)
                {
                    half3 tx1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX1), effBump);
                    half3 tx2 = UnpackRotatedMacroNormal(UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX2), effBump * 0.75h));
                    half3 tx  = normalize(lerp(tx1, tx2, dualMask));

                    half3 ty1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY1), effBump);
                    half3 ty2 = UnpackRotatedMacroNormal(UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY2), effBump * 0.75h));
                    half3 ty  = normalize(lerp(ty1, ty2, dualMask));

                    half3 tz1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ1), effBump);
                    half3 tz2 = UnpackRotatedMacroNormal(UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ2), effBump * 0.75h));
                    half3 tz  = normalize(lerp(tz1, tz2, dualMask));

                    half3 wX = half3(geomN.x, geomN.y + tx.y, geomN.z + tx.x);
                    half3 wY = half3(geomN.x + ty.x, geomN.y, geomN.z + ty.y);
                    half3 wZ = half3(geomN.x + tz.x, geomN.y + tz.y, geomN.z);
                    rockNormalWS = normalize(wX * blendW.x + wY * blendW.y + wZ * blendW.z);
                }

                // 5) MOISTURE & WETNESS BAND (_WaterLevel + _WetnessRange ~1.5m + Dripping Stalactite Tips!)
                //    Darkens Albedo 25-30% & lifts Smoothness cleanly from dry (0.15-0.25) -> wet (0.72)!
                half hAboveWater = (half)(pWS.y - _WaterLevel);
                half wavyOffset  = (noiseMid.g - 0.5h) * 0.36h + (noiseMacro.b - 0.5h) * 0.18h;
                half waterWet    = 1.0h - smoothstep(-0.12h, (half)max(_WetnessRange, 0.05), hAboveWater + wavyOffset);

                // Hanging stalactite tip wetness (active on upright hanging Prop_Stalactite where local Y drops toward -2.2m!)
                half isHangingStalactite = step(0.5h, IN.objUpY) * step((half)IN.positionOS.y, -0.30h);
                half stalTipWet = isHangingStalactite * smoothstep(-0.60h, -1.85h, (half)IN.positionOS.y)
                                * saturate(0.68h + noiseMid.r * 0.45h) * _StalactiteTipWetness;

                // Subtle damp ceiling drip patches on downward-facing ceiling vaults
                half ceilDripWet = saturate((-geomN.y - 0.48h) * 2.2h)
                                 * smoothstep(0.46h, 0.82h, noiseMacro.b * 0.6h + noiseMid.g * 0.4h)
                                 * _CeilingDripWetness;

                half wetMask = saturate(max(waterWet, max(stalTipWet, ceilDripWet)));

                // Apply wet rock darkening (-28% default) & glistening moisture smoothness (0.72!)
                half3 albedo = rockAlbedo * lerp(1.0h, 1.0h - _WetAlbedoDarken, wetMask);
                half smoothness = lerp(_Smoothness, _WetSmoothness, wetMask);

                // 5b) SILKY PER-PIXEL SHORELINE-TO-UNDERWATER LAKEBED TRANSITION (ZERO sawtooth zigzag cut!)
                //     Smoothly blends damp shoreline earth into rich stylized river-stone pebbles matching
                //     the cave lakebed, arched entrance tunnel passage AND outdoor golf course riverbed!
                half bedMask = 0.0h;
                if (_UnderwaterBedBlend > 0.01h && sharedBedMask > .001h)
                {
                    // One height mask, texture scale, relief and AO for all three shell submeshes.
                    // Smoothstep uses ascending edges, avoiding undefined reversed-edge behavior.
                    half uwNoise = sin(pWS.x * 1.7 + sin(pWS.z * .8)) * .04h + sin(pWS.z * 2.1) * .025h;
                    bedMask = sharedBedMask;
                    float2 bx = pWS.zy * _BedTileScale, by = pWS.xz * _BedTileScale, bz = pWS.xy * _BedTileScale;
                    half3 bedTex = SAMPLE_TEXTURE2D(_BedMap,sampler_BedMap,bx).rgb * blendW.x
                                 + SAMPLE_TEXTURE2D(_BedMap,sampler_BedMap,by).rgb * blendW.y
                                 + SAMPLE_TEXTURE2D(_BedMap,sampler_BedMap,bz).rgb * blendW.z;
                    half bedLum = dot(bedTex,half3(.299h,.587h,.114h));
                    half3 bedCol = _UnderwaterBedColor.rgb * lerp(.70h,1.28h,saturate(bedLum));
                    half3 nx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BedBumpMap,sampler_BedBumpMap,bx),_BedBumpScale * detailFade);
                    half3 ny = UnpackNormalScale(SAMPLE_TEXTURE2D(_BedBumpMap,sampler_BedBumpMap,by),_BedBumpScale * detailFade);
                    half3 nz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BedBumpMap,sampler_BedBumpMap,bz),_BedBumpScale * detailFade);
                    half3 bedNormal = normalize(half3(geomN.x,geomN.y+nx.y,geomN.z+nx.x)*blendW.x
                                      +half3(geomN.x+ny.x,geomN.y,geomN.z+ny.y)*blendW.y
                                      +half3(geomN.x+nz.x,geomN.y+nz.y,geomN.z)*blendW.z);
                    half bedAO = SAMPLE_TEXTURE2D(_BedAOMap,sampler_BedAOMap,bx).r*blendW.x
                               + SAMPLE_TEXTURE2D(_BedAOMap,sampler_BedAOMap,by).r*blendW.y
                               + SAMPLE_TEXTURE2D(_BedAOMap,sampler_BedAOMap,bz).r*blendW.z;
                    albedo = lerp(albedo,bedCol,bedMask);
                    rockNormalWS = normalize(lerp(rockNormalWS,bedNormal,bedMask));
                    occlusion = lerp(occlusion,lerp(1.0h,bedAO,.36h),bedMask);
                    smoothness = lerp(smoothness,.16h,bedMask);
                }

                // 6) PROCEDURAL ORGANIC MOSS LAYER (World Normal Y + Multi-Scale World Noise + Humidity Boost!)
                //    Olive-green velvet moss (#3B4D2B - #4E6337) with low matte Smoothness (0.15)!
                half upFacing = saturate((geomN.y - _MossSlopeMin) / max(1.0h - _MossSlopeMin, 0.05h));
                half mossNoise = noiseMacro.r * 0.45h + noiseMid.g * 0.38h + noiseFine.b * 0.17h;

                // Keep moss above underwater lakebed (thrives on damp ledges, floor edges & above waterline!)
                half aboveWaterGate = smoothstep(-0.08h, 0.32h, hAboveWater);
                // Humid air right above waterline boosts moss colonization gently on ledges & shoreline rocks!
                half humidBoost = waterWet * aboveWaterGate * saturate(geomN.y + 0.18h) * 0.32h;

                half mossDrive = (upFacing * (0.48h + 0.68h * mossNoise) + humidBoost) * _MossAmount;
                half mossMask = saturate((mossDrive - 0.34h) * _MossSharpness);
                mossMask = smoothstep(0.0h, 1.0h, mossMask) * aboveWaterGate;

                // Rich painterly olive-green velvety moss color with micro-tuft variation
                half mossTone = saturate(noiseMid.r * 0.58h + noiseFine.b * 0.42h);
                half3 mossCol = lerp(_MossColorA.rgb, _MossColorB.rgb, mossTone);
                mossCol *= (0.86h + 0.28h * noiseFine.a);
                // Slightly deeper moss tint right next to damp shoreline
                mossCol *= lerp(1.0h, 0.84h, waterWet * 0.65h);

                albedo = lerp(albedo, mossCol, mossMask);
                // Thick velvety moss stays strictly matte (0.15) while underwater pebbles preserve crisp stone relief!
                smoothness = lerp(smoothness, _MossSmoothness, mossMask);
                half3 finalNormalWS = normalize(lerp(rockNormalWS, geomN, saturate(mossMask * 0.38h + bedMask * 0.24h)));

                // 7) Full Unity 6 URP Forward+ PBR Lighting (ALL Cave Point/Spot Lights, Shadows, SSAO, GI, Fog!)
                InputData inputData = (InputData)0;
                inputData.positionWS = pWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = finalNormalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(pWS);
                inputData.fogCoord = InitializeInputDataFog(float4(pWS, 1.0), IN.fogFactor);
                inputData.vertexLighting = half3(0.0h, 0.0h, 0.0h);
                // When viewed from the bright sunny golf course (_CaveCameraInside ~ 0), occlude bright outdoor
                // midday skylight (SampleSH) smoothly past the cave arch (X = 68.5 -> 100) so the tunnel falls
                // gradually into deep cool shadow with ZERO sudden step! Outdoor river (X <= 68.5) stays untouched!
                float rawDepth = smoothstep(68.5, 100.0, pWS.x);
                float extCaveDepth = (1.0 - saturate(_CaveCameraInside)) * rawDepth;
                half giScale = lerp(1.0h, 1.0h - _CaveInteriorGIOcclusion, (half)extCaveDepth);

                inputData.bakedGI = SampleSH(finalNormalWS) * giScale;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.metallic = _Metallic * (1.0h - mossMask);
                surfaceData.smoothness = smoothness * lerp(0.75h, 1.0h, detailFade);
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                surfaceData.emission = half3(0.0h, 0.0h, 0.0h);
                surfaceData.occlusion = occlusion;
                surfaceData.alpha = 1.0h;

                half4 finalCol = UniversalFragmentPBR(inputData, surfaceData);
                // Silky 44m exponential depth shadow into distant cavern when viewing from sunny golf course
                float rawVeil = smoothstep(73.5, 118.0, pWS.x);
                float extVeil = (1.0 - saturate(_CaveCameraInside)) * (rawVeil * rawVeil * 0.45 + rawVeil * 0.55) * (float)_CaveInteriorGIOcclusion;
                finalCol.rgb = lerp(finalCol.rgb, half3(0.020h, 0.042h, 0.062h), (half)(extVeil * 0.90));
                finalCol.rgb = MixFog(finalCol.rgb, inputData.fogCoord);
                return half4(finalCol.rgb, 1.0h);
            }
            ENDHLSL
        }

        // =====================================================================
        // PASS 2: SHADOW CASTER (Main Directional + Punctual Spot Light Shadows)
        // =====================================================================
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
        // PASS 3: DEPTH ONLY (Powers ShoreLine Water Depth Foam & SSAO Depth!)
        // =====================================================================
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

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
        // PASS 4: DEPTH NORMALS (Powers URP SSAO & Screen-Space Crevice Shading!)
        // =====================================================================
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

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
