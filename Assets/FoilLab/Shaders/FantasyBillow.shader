// FantasyBillow.shader — setpieces.js 'sp.billow' for Unity: the Cloud Sea's two scrolling billow planes over the cloud surface (a deep sea of cloud). World-space fbm, faded with distance.
Shader "FoilLab/FantasyBillow"
{
    Properties
    {
        uCol ("Colour", Vector) = (1, 0.95, 0.9, 1)
        uSc ("Scale", Float) = 0.012
        uSp ("Speed", Float) = 0.6
        uAl ("Alpha", Float) = 0.55
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+1" }
        Pass
        {
            Name "FantasyBillow"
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
                float3 uCol; float uSc, uSp, uAl;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 w : TEXCOORD0; };

            Varyings Vert(Attributes IN)
            {
                Varyings o; float3 ws = TransformObjectToWorld(IN.positionOS);
                o.positionCS = TransformWorldToHClip(ws); o.w = float3(ws.x, ws.y, -ws.z); return o;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float3 w = IN.w;
                float2 q = w.xz * uSc + float2(-uTime * uSp * 0.05, uTime * 0.01);
                float b = fbm2g(q) * 0.65 + fbm2g(q * 2.3 + 4.1) * 0.35;
                float a = smoothstep(0.42, 0.78, b) * uAl * (1.0 - smoothstep(180.0, 280.0, length(w.xz - cameraPosition.xz)) * 0.3);
                if (a < 0.01) discard;
                float3 c = applyFog(uCol * (0.85 + 0.3 * b), w, cameraPosition, uSunDir);
                return float4(toneMapping(c), a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
