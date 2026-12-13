Shader "Custom/UnderwaterSurface"
{
    Properties
    {
        _DeepColor ("Total Internal Reflection Color", Color) = (0.03, 0.26, 0.36, 1.0)
        _SnellColor ("Snell Window Sky Tint", Color) = (0.55, 0.88, 0.96, 1.0)
        [Normal] _NormalMap ("Water Normal Map", 2D) = "bump" {}
        _CausticsMap ("Caustics Texture", 2D) = "black" {}
        _NormalTiling ("Normal Tiling", Float) = 0.22
        _NormalStrength ("Normal Strength", Range(0, 1.5)) = 0.55
        _FlowSpeed ("Flow Speed", Float) = 0.08
        _RefractionStrength ("Sky Refraction Strength", Range(0, 0.15)) = 0.045
        _SunGlintStrength ("Sun Sparkle Strength", Range(0, 3)) = 1.35
        _MinAlpha ("Snell Window Opacity", Range(0, 1)) = 0.22
        _MaxAlpha ("Glancing Angle Opacity", Range(0, 1)) = 0.86
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+2" }

        Pass
        {
            Name "UnderwaterCeilingPass"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            // Cull Front renders ONLY the underside when looking UP from beneath the water!
            // 100% invisible from above water so ShoreLine top surface stays untouched!
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);
            TEXTURE2D(_CausticsMap);
            SAMPLER(sampler_CausticsMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _DeepColor;
                float4 _SnellColor;
                float  _NormalTiling;
                float  _NormalStrength;
                float  _FlowSpeed;
                float  _RefractionStrength;
                float  _SunGlintStrength;
                float  _MinAlpha;
                float  _MaxAlpha;
            CBUFFER_END

            float _HAW_OpaqueTextureAvailable;

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.screenPos  = ComputeScreenPos(posInputs.positionCS);
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Dual-scrolling world-space water ripples matching ShoreLine's river flow
                float2 uv = IN.positionWS.xz * _NormalTiling;
                float t = _Time.y * _FlowSpeed;
                half3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv + t * float2(0.85, 0.52)), _NormalStrength);
                half3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, uv * 0.73 - t * float2(0.35, 0.90)), _NormalStrength);
                half2 rippleXZ = n1.xy + n2.xy;

                // Downward perturbed underside normal
                half3 normalWS = normalize(half3(rippleXZ.x, -1.0, rippleXZ.y));
                half3 viewDir  = SafeNormalize(_WorldSpaceCameraPos.xyz - IN.positionWS);

                // Physical Snell's Window (~48.6 deg critical angle -> cos(48.6 deg) ~ 0.66)
                half ndotv = saturate(dot(normalWS, viewDir));
                half snellWindow = smoothstep(0.34, 0.78, ndotv);

                // Subtle dancing caustics shimmer on the internal-reflection rim
                half caust = SAMPLE_TEXTURE2D(_CausticsMap, sampler_CausticsMap, IN.positionWS.xz * 0.40 + t * float2(0.7, 0.4)).r;

                // Refract real above-water sky/trees/bridges through Snell's Window when opaque texture is available!
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                half3 refractedSky = _SnellColor.rgb;
                if (_HAW_OpaqueTextureAvailable > 0.5)
                {
                    float2 refrUV = clamp(screenUV + rippleXZ * _RefractionStrength, float2(0.002, 0.002), float2(0.998, 0.998));
                    half3 sceneCol = SampleSceneColor(refrUV);
                    refractedSky = lerp(sceneCol, sceneCol * _SnellColor.rgb * 1.15, 0.35);
                }

                // Sun transmission glint sparkling through the overhead ripples
                Light mainLight = GetMainLight();
                half3 sunTransmitDir = normalize(mainLight.direction + half3(rippleXZ.x * 0.6, 0.0, rippleXZ.y * 0.6));
                half sunAlign = saturate(dot(-viewDir, -sunTransmitDir));
                half sunSparkle = pow(sunAlign, 24.0) * _SunGlintStrength * snellWindow;
                half rippleSpec = pow(saturate(dot(reflect(-mainLight.direction, -normalWS), viewDir)), 18.0) * 0.45 * snellWindow;

                // Deep Total Internal Reflection outside Snell's Window -> rippling refracted world inside Snell's Window
                half3 tirColor = _DeepColor.rgb * (0.85 + 0.35 * caust) + half3(0.04, 0.14, 0.18) * saturate(rippleXZ.x + rippleXZ.y + 0.5);
                half3 col = lerp(tirColor, refractedSky, snellWindow);
                col += mainLight.color * (sunSparkle + rippleSpec);

                // Inside Snell's Window, if we already blended real refracted scene, keep clean crisp alpha; outside, solid reflective surface
                half alpha = (_HAW_OpaqueTextureAvailable > 0.5)
                    ? lerp(_MaxAlpha, 0.88, snellWindow * 0.5)
                    : lerp(_MaxAlpha, _MinAlpha, snellWindow);

                col = MixFog(col, IN.fogFactor);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
