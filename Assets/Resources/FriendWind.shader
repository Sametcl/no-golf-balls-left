Shader "GolfPrototype/FriendWind"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS : POSITION; float3 profile : TEXCOORD0; float4 tangent : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 profile : TEXCOORD0; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS);
                float3 side = cross(GetWorldSpaceNormalizeViewDir(p), v.tangent.xyz);
                p += side * rsqrt(max(dot(side, side), 0.0001)) * v.tangent.w;
                o.positionCS = TransformWorldToHClip(p);
                o.profile = v.profile;
                o.profile.y *= smoothstep(0.35, 1.15, o.positionCS.w);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float x = i.profile.x;
                float soft = i.profile.z;
                float aa = max(fwidth(x), 0.06);
                // A narrow white crest fades across the stroke into translucent blue mist.
                float distanceToCrest = abs(x + soft * 0.54);
                float radius = lerp(0.78, 0.10, soft);
                float crest = 1.0 - smoothstep(radius - aa * 0.5, radius + aa * 0.5, distanceToCrest);
                float haze = 1.0 - smoothstep(0.0, 1.0, abs(x));
                float opacity = max(crest * saturate(2.0 * radius / aa), haze * 0.45);
                half3 tint = lerp(half3(0.57h, 0.93h, 1.0h), half3(1.0h, 1.05h, 1.07h), crest);
                return half4(tint, opacity * i.profile.y);
            }
            ENDHLSL
        }
    }
}
