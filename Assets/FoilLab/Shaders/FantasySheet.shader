// FantasySheet.shader — waterworks.js SHEET_VS / SHEET_FS for Unity: a glassy sheet of water (a side sheet pouring off a raised band, a wall beside a sunken one, the curtain at a
// level change). uv0 = (metres along the river, 0 at the band's water .. 1 at the open water's level). uFlow: > 0 pours down (foam at the foot), < 0 shimmers up (foam at the crest).
Shader "FoilLab/FantasySheet"
{
    Properties
    {
        uTint ("Tint", Vector) = (0.4, 0.7, 0.8, 1)
        uFoam ("Foam", Vector) = (0.9, 0.95, 1, 1)
        uFlow ("Flow", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+3" }
        Pass
        {
            Name "FantasySheet"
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
                float3 uTint, uFoam; float uFlow;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float2 uv : TEXCOORD2; };

            Varyings Vert(Attributes IN)
            {
                Varyings o; float3 ws = TransformObjectToWorld(IN.positionOS); float3 nw = TransformObjectToWorldNormal(IN.normalOS);
                o.positionCS = TransformWorldToHClip(ws);
                o.w = float3(ws.x, ws.y, -ws.z); o.n = float3(nw.x, nw.y, -nw.z);   // the web frame (z mirrored), as the other fantasy shaders
                o.uv = IN.uv; return o;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 vUv = IN.uv; float3 w = IN.w;
                float n = fbm2g(float2(vUv.x * 0.22, vUv.y * 5.0 + uTime * uFlow * 1.4)), streak = smoothstep(0.5, 0.85, n);
                float3 V = normalize(cameraPosition - w); float fr = pow(1.0 - abs(dot(normalize(IN.n), V)), 2.0);
                float3 c = lerp(uTint, uFoam, 0.08 + 0.6 * streak * streak);
                float crest = smoothstep(0.82, 1.0, vUv.y) * (uFlow < 0.0 ? 1.0 : 0.0) + smoothstep(0.18, 0.0, vUv.y) * (uFlow > 0.0 ? 1.0 : 0.0);
                c = lerp(c, uFoam * 1.15, crest);
                float a = (0.12 + 0.42 * streak * streak + 0.3 * fr) * smoothstep(0.0, 0.06, vUv.y) * smoothstep(1.0, 0.9, vUv.y) + crest * 0.45;
                c = applyFog(c, w, cameraPosition, uSunDir);
                c = toneMapping(c);
                if (any(isnan(c)) || any(isinf(c))) c = 0;
                return float4(c, clamp(a, 0.0, 0.92));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
