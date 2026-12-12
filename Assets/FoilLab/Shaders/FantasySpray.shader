// FantasySpray.shader — waterworks.js SPRAY_VS / SPRAY_FS for Unity: spray rising where water falls. The web draws GL points; here each point is a quad of 4 vertices that share its
// position (uv0 = the corner 0..1, uv1 = aSeed: phase, spread x, spread z / lift, rate), grown to a pixel size in clip space as gl_PointSize is: _Px * (1.2 + 2.2 life) / distance.
Shader "FoilLab/FantasySpray"
{
    Properties
    {
        uFoam ("Foam", Vector) = (0.95, 0.98, 1, 1)
        _Px ("Point size", Float) = 260
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+4" }
        Pass
        {
            Name "FantasySpray"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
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
                float3 uFoam; float _Px;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float2 corner : TEXCOORD0; float4 seed : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 corner : TEXCOORD0; float vA : TEXCOORD1; };

            Varyings Vert(Attributes IN)
            {
                Varyings o; float4 s = IN.seed;
                float life = frac(uTime * s.w + s.x);
                float3 p = IN.positionOS + float3((s.y - 0.5) * 6.0 * life, (2.0 + 9.0 * s.z) * life - 4.0 * life * life, (s.z - 0.5) * 6.0 * life);
                float3 ws = TransformObjectToWorld(p);
                float dist = max(1.0, -TransformWorldToView(ws).z);
                float4 cs = TransformWorldToHClip(ws);
                float sizePx = _Px * (1.2 + 2.2 * life) / dist;
                cs.xy += (IN.corner * 2.0 - 1.0) * sizePx / _ScreenParams.xy * cs.w;
                o.positionCS = cs; o.corner = IN.corner; o.vA = sin(3.14159 * life) * (0.5 + 0.5 * s.y);
                return o;
            }

            float4 Frag(Varyings IN) : SV_Target
            {
                float2 d = IN.corner - 0.5; float r = dot(d, d); if (r > 0.25) discard;
                return float4(toneMapping(uFoam), IN.vA * (1.0 - r * 4.0) * 0.55);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
