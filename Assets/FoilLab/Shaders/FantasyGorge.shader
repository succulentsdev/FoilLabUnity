// FantasyGorge.shader — gorge.js WALL_VS / WALL_FS for Unity: the gorge's basalt walls (tall columns, horizontal flows, wet streaks, moss on the ledges, glowing veins in the abyss). uv0.x = aH, the
// wall's height fraction. uLift = the gorge's own height offset (it rides up and down with the world), so the pattern stays on the rock.
Shader "FoilLab/FantasyGorge"
{
    Properties
    {
        uRock ("Rock", Vector) = (0.2, 0.2, 0.2, 1)
        uRock2 ("Rock 2", Vector) = (0.05, 0.05, 0.05, 1)
        uMoss ("Moss", Vector) = (0.1, 0.25, 0.08, 1)
        uVein ("Vein", Vector) = (0, 0, 0, 1)
        uVeinAmt ("Vein amount", Float) = 0
        uLift ("Lift", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Name "FantasyGorge"
            Tags { "LightMode" = "UniversalForward" }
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
                float3 uRock, uRock2, uMoss, uVein; float uVeinAmt, uLift;
            CBUFFER_END
            float3 uSunCol, uAmbSky, uAmbGround;

            float2 gcell2(float2 p)
            {
                float2 i = floor(p), f = frac(p); float d1 = 8.0, d2 = 8.0;
                for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                { float2 g = float2(x, y); float2 o = float2(fh2(i + g), fh2(i + g + 31.7)); float d = length(g + o - f); if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d; }
                return float2(d1, d2 - d1);
            }

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float h : TEXCOORD2; };

            Varyings Vert(Attributes IN)
            {
                Varyings o; float3 ws = TransformObjectToWorld(IN.positionOS); float3 nw = TransformObjectToWorldNormal(IN.normalOS);
                o.positionCS = TransformWorldToHClip(ws); o.w = float3(ws.x, ws.y, -ws.z); o.n = float3(nw.x, nw.y, -nw.z); o.h = IN.uv.x; return o;
            }

            float4 Frag(Varyings IN, FRONT_FACE_TYPE facing : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float3 N = normalize(IN.n); if (!IS_FRONT_VFACE(facing, true, false)) N = -N;
                float3 p = IN.w; p.y -= uLift;   // pattern in the gorge's own frame (it rides up and down)
                float2 cc = gcell2(float2(p.x * 0.11 + p.z * 0.07, p.y * 0.018));
                float cols = smoothstep(0.0, 0.12, cc.y), flows = 0.5 + 0.5 * sin(p.y * 0.21 + fbm2g(p.xz * 0.01) * 6.0);
                float streak = smoothstep(0.55, 0.85, fbm2g(float2(p.x * 0.05 + p.z * 0.03, p.y * 0.004)));
                float3 base = lerp(uRock2, uRock, 0.55 + 0.45 * flows) * (0.72 + 0.28 * cols) * (1.0 - 0.35 * streak);
                float lev = smoothstep(0.55, 0.85, N.y), moss = clamp(lev + 0.35 * smoothstep(0.62, 0.78, fbm2g(p.xz * 0.03 + p.y * 0.02)) * (1.0 - lev), 0.0, 1.0);
                base = lerp(base, uMoss * (0.8 + 0.4 * fbm2g(p.xz * 0.08)), moss * smoothstep(0.02, 0.1, IN.h));
                float dif = max(dot(N, uSunDir), 0.0);
                float3 amb = lerp(uAmbGround, uAmbSky, 0.5 + 0.5 * N.y);
                float3 col = base * (amb * 1.15 + uSunCol * dif * 0.9);
                if (uVeinAmt > 0.0) col += uVein * uVeinAmt * smoothstep(0.9, 1.0, sin(p.y * 0.3 + fbm2g(p.xz * 0.02 + p.y * 0.01) * 9.0)) * (0.6 + 0.4 * sin(uTime * 0.7 + p.x * 0.01));
                col = applyFog(col, IN.w, cameraPosition, uSunDir);
                col = toneMapping(col);
                if (any(isnan(col)) || any(isinf(col))) col = 0;
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
