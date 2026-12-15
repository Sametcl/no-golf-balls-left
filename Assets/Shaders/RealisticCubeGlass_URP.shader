Shader "Custom/RealisticCubeGlass_URP"
{
    Properties
    {
        [Header(Crystal Glass Body and Edge Thickness)]
        _GlassTint ("Subtle Glass Transmission Tint", Color) = (0.88, 0.97, 1.00, 1.0)
        _EdgeTint ("Bevel Edge Glass Thickness Tint (Sea-Green / Ice-Cyan)", Color) = (0.52, 0.96, 0.93, 1.0)
        _BaseAlpha ("Center Facing Absorption (Low = Crystal Clear)", Range(0.0, 0.25)) = 0.05
        _EdgeThicknessBoost ("Bevel Edge Optical Glow", Range(0.0, 1.5)) = 0.65

        [Header(Fresnel and Environment Reflections)]
        _FresnelPower ("Fresnel Power (3.5 - 4.5)", Range(1.5, 7.0)) = 3.8
        _FresnelStrength ("Fresnel Reflection Intensity", Range(0.0, 2.5)) = 1.25
        _EnvReflectionStrength ("Reflection Probe Intensity", Range(0.0, 3.0)) = 1.65

        [Header(Optical Refraction IOR 1.5)]
        _IOR ("Index of Refraction", Range(1.0, 1.8)) = 1.50
        _RefractionStrength ("Screen Refraction Distortion", Range(0.0, 0.06)) = 0.022
        _RefractionBlend ("Refracted Edge Distortion Weight", Range(0.0, 0.75)) = 0.24

        [Header(Sharp Specular Glints)]
        _Smoothness ("Glass Smoothness (0.96 - 0.99)", Range(0.88, 0.995)) = 0.98
        _SpecularIntensity ("Crystal, Lantern & Gold Specular Glint", Range(0.0, 4.0)) = 2.40
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _GlassTint;
            half4 _EdgeTint;
            half  _BaseAlpha;
            half  _EdgeThicknessBoost;
            half  _FresnelPower;
            half  _FresnelStrength;
            half  _EnvReflectionStrength;
            float _IOR;
            float _RefractionStrength;
            half  _RefractionBlend;
            half  _Smoothness;
            half  _SpecularIntensity;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            half4  color      : COLOR; // R = 1.0 on micro-beveled edges & bottom glass rim thickness!
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3  normalWS   : TEXCOORD1;
            float4 screenPos  : TEXCOORD2;
            half   edgeMask   : TEXCOORD3;
            half   fogFactor  : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        Varyings GlassVert(Attributes IN)
        {
            Varyings OUT;
            UNITY_SETUP_INSTANCE_ID(IN);
            UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

            VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
            VertexNormalInputs   nrmInputs = GetVertexNormalInputs(IN.normalOS);

            OUT.positionCS = posInputs.positionCS;
            OUT.positionWS = posInputs.positionWS;
            OUT.normalWS   = NormalizeNormalPerVertex(nrmInputs.normalWS);
            OUT.screenPos  = ComputeScreenPos(posInputs.positionCS);
            OUT.edgeMask   = IN.color.r;
            OUT.fogFactor  = (half)ComputeFogFactor(posInputs.positionCS.z);
            return OUT;
        }

        half ComputeGlassGGX(half3 N, half3 V, half3 L, half roughness)
        {
            half3 H = normalize(L + V);
            half NdotH = saturate(dot(N, H));
            half NdotL = saturate(dot(N, L));
            half NdotV = saturate(dot(N, V)) + 1e-4h;
            half a  = max(roughness * roughness, 0.0016h);
            half a2 = a * a;
            half d  = (NdotH * NdotH) * (a2 - 1.0h) + 1.0h;
            half D  = a2 / (3.14159h * d * d + 1e-5h);
            half k  = (roughness + 1.0h);
            k = (k * k) * 0.125h;
            half Gv = NdotV / (NdotV * (1.0h - k) + k);
            half Gl = NdotL / (NdotL * (1.0h - k) + k);
            return saturate((D * Gv * Gl) / (4.0h * NdotV + 1e-4h)) * NdotL;
        }

        // Physical Premultiplied Glass Shading (Blend One OneMinusSrcAlpha):
        // Crystal-clear optical transmission straight-on + vivid Fresnel reflections, ReflectionProbe cavern mirror,
        // sharp Forward+ specular glints, subtle IOR 1.5 edge refraction, and luminous sea-glass beveled edges!
        half4 ShadeRealisticGlass(Varyings IN, half passWeight, bool flipNormal)
        {
            UNITY_SETUP_INSTANCE_ID(IN);

            float3 pWS = IN.positionWS;
            half3 N = normalize(IN.normalWS) * (flipNormal ? -1.0h : 1.0h);
            half3 V = normalize(GetWorldSpaceViewDir(pWS));

            half NdotV = saturate(dot(N, V));
            half edgeFactor = saturate(IN.edgeMask);

            // 1) Crisp Schlick + Artistic Fresnel (near-zero at center, mirror bright at grazing angles!)
            half fresnel = pow(1.0h - NdotV, _FresnelPower);
            half schlick = 0.035h + 0.965h * fresnel;

            // 2) Reflection Probe Sampling + Subtle Cavern Specular Band Fallback (NEVER flat grey mud!)
            half3 reflectDir = reflect(-V, N);
            half perceptualRoughness = saturate(1.0h - _Smoothness);
            half2 normScreenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
            half3 probeRefl = GlossyEnvironmentReflection(reflectDir, pWS, perceptualRoughness, 1.0h, normScreenUV);

            // Subtle crisp studio-cavern cyan/sky grazing reflection sheen so glass always reads like polished crystal
            half upBand = smoothstep(0.05h, 0.85h, reflectDir.y);
            half3 subtleCavernSheen = lerp(half3(0.08h, 0.24h, 0.34h), half3(0.36h, 0.72h, 0.86h), upBand) * 0.38h;
            half3 envRefl = (probeRefl * _EnvReflectionStrength + subtleCavernSheen) * (0.35h + 0.65h * fresnel);

            // 3) Optical IOR 1.5 Screen-Space Refraction via _CameraOpaqueTexture (focused cleanly on beveled edges & oblique glass!)
            float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-4);
            float3 normalVS = TransformWorldToViewDir(N, true);
            float iorScale  = (_IOR - 1.0) * 2.0;
            float2 uvOffset = normalVS.xy * (_RefractionStrength * iorScale * (0.65 + (float)edgeFactor * 1.65));
            float2 refrUV   = clamp(screenUV + uvOffset, float2(0.002, 0.002), float2(0.998, 0.998));

            float2 chromOff = uvOffset * (0.16 * (0.30 + (float)edgeFactor));
            half rS = SampleSceneColor(clamp(refrUV + chromOff, float2(0.002, 0.002), float2(0.998, 0.998))).r;
            half gS = SampleSceneColor(refrUV).g;
            half bS = SampleSceneColor(clamp(refrUV - chromOff, float2(0.002, 0.002), float2(0.998, 0.998))).b;
            half3 refracted = half3(rS, gS, bS) * _GlassTint.rgb;

            // 4) Razor-Sharp GGX Specular Glints from Main Light + ALL Cave Forward+ Additional Lights (Crystals, Lanterns, Golden Light!)
            half3 specTotal = half3(0.0h, 0.0h, 0.0h);

            Light mainLight = GetMainLight();
            specTotal += mainLight.color * (ComputeGlassGGX(N, V, normalize(mainLight.direction), perceptualRoughness) * 0.45h);

            #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = pWS;
                inputData.normalizedScreenSpaceUV = normScreenUV;

                uint pixelLightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
                {
                    Light light = GetAdditionalLight(lightIndex, pWS, half4(1, 1, 1, 1));
                    half atten = light.distanceAttenuation * light.shadowAttenuation;
                    half sp = ComputeGlassGGX(N, V, normalize(light.direction), perceptualRoughness);
                    specTotal += light.color * (sp * atten);
                }
                #endif

                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light light = GetAdditionalLight(lightIndex, pWS, half4(1, 1, 1, 1));
                    half atten = light.distanceAttenuation * light.shadowAttenuation;
                    half sp = ComputeGlassGGX(N, V, normalize(light.direction), perceptualRoughness);
                    specTotal += light.color * (sp * atten);
                LIGHT_LOOP_END
            #endif

            specTotal *= _SpecularIntensity;

            // 5) Tempered Sea-Glass / Ice-Cyan Micro-Bevel Edge Thickness Highlight!
            half edgeSparkle = edgeFactor * (0.42h + 0.58h * fresnel);
            half3 edgeGlow = _EdgeTint.rgb * edgeSparkle * _EdgeThicknessBoost;

            // 6) Premultiplied Alpha Output (RGB = reflected + refracted + specular + edge light; A = optical absorption only!)
            //    Straight-on center A ~ 0.05 -> 95% crystal clear transmission (zero grey mud, lush fog clearly visible inside!)
            half refrAlpha = _RefractionBlend * saturate(fresnel * 0.65h + edgeFactor * 0.85h) * passWeight;
            half absorbAlpha = saturate((_BaseAlpha + fresnel * 0.24h + edgeFactor * 0.22h) * passWeight + refrAlpha);

            half3 premulRGB = refracted * refrAlpha
                            + envRefl * (schlick * _FresnelStrength * passWeight)
                            + specTotal * passWeight
                            + edgeGlow * passWeight;

            // Apply subtle cavern fog attenuation proportionally to alpha so glass integrates naturally into cave mist
            half fogCoord = InitializeInputDataFog(float4(pWS, 1.0), IN.fogFactor);
            half3 foggedRGB = MixFog(premulRGB, fogCoord);
            premulRGB = lerp(premulRGB, foggedRGB, absorbAlpha);

            return half4(premulRGB, absorbAlpha);
        }
        ENDHLSL

        // SINGLE-PASS PHYSICAL DOUBLE-WALLED CRYSTAL GLASS (Cull Back renders BOTH the outer glass wall
        // AND the physical far inner glass wall + 1.5cm beveled bottom rim lip cleanly with ZERO overdraw!)
        Pass
        {
            Name "GlassFrontFaceOuter"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex GlassVert
            #pragma fragment FragFront
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 FragFront(Varyings IN) : SV_Target
            {
                return ShadeRealisticGlass(IN, 1.0h, false);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
