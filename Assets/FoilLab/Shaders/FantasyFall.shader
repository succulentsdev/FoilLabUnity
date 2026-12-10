// FantasyFall.shader — gorge.js FALL_VS / FALL_FS for Unity: a ribbon waterfall off the gorge rim (uv0 across / up the ribbon).
Shader "FoilLab/FantasyFall"
{
    Properties { uTint ("Tint", Vector) = (0.9, 0.95, 1, 1) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+2" }
        Pass
        {
            Name "FantasyFall"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ FA_ULTRA
            #pragma multi_compile _ FA_STYLIZED
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Include/FantasyFogCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float3 uTint;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 w : TEXCOORD0; float2 uv : TEXCOORD1; };

            Varyings Vert(Attributes IN)
            {
                Varyings o; float3 ws = TransformObjectToWorld(IN.positionOS);
                o.positionCS = TransformWorldToHClip(ws); o.w = float3(ws.x, ws.y, -ws.z); o.uv = IN.uv; return o;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 vUv = IN.uv;
                float edge = smoothstep(0.0, 0.25, vUv.x) * smoothstep(1.0, 0.75, vUv.x);
                float n = fbm2g(float2(vUv.x * 7.0, vUv.y * 3.0 + uTime * 1.6)), m = smoothstep(0.35, 0.75, n);
                float a = edge * (0.25 + 0.6 * m) * smoothstep(0.0, 0.04, vUv.y) * (0.6 + 0.4 * smoothstep(0.0, 0.2, 1.0 - vUv.y));
                float3 c = uTint * (0.8 + 0.5 * m);
                c = applyFog(c, IN.w, cameraPosition, uSunDir);
                return float4(toneMapping(c), a * (1.0 - fogFactor(IN.w, cameraPosition) * 0.6));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
