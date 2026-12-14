// WakeMask.shader — rasterises the foam trail ribbons (FoamTrails.cs, the same mesh FoamSprayView fills) top-down into the
// world-space wake mask that WaterRealistic reads (Include/FoilLabWake.hlsl). It writes smooth fields only, never a foam
// pattern: the lace is drawn by the water shader in world space, so no ribbon edge, quad or ribbon-local coordinate can
// show. All channels blend with Max, so overlapping trails (two hulls, boards, rudders), folds in a turn and ribbon
// ends merge instead of stacking.
//   R  foam coverage   strength x cross-track profile (centre, then the Kelvin arms), 0 well inside the ribbon edge
//   G  youth           1 - age / life where the trail has foam (the water erodes the lace by it)
//   B  bubbles         the wider, longer-lived subsurface trail
//   A  youth (s)       1 - age / 40 s, for the slow outward spreading of the lace
// Vertex data is web-frame world space; clip space comes straight from the mask window (uWakeMaskXf), so no camera or
// view-projection matrix is involved.
Shader "Hidden/FoilLab/WakeMask"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "FoilLabWakeMask"
            ZTest Always ZWrite Off Cull Off
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            float4 uWakeMaskXf;    // xy = web-frame xz of uv (0, 0), z = 1 / window size (m), w = on
            float2 uWakeMaskDrift; // the water's drift (m/s): the same offset TrailVS applies (position + drift x age)

            // position (x, 0, z) web frame; aA = (across u, along m, half width m, seed); aB = (age s, life s, strength, kind)
            struct Attributes { float3 positionOS : POSITION; float4 aA : TEXCOORD0; float4 aB : TEXCOORD1; };
            struct V2F { float4 positionCS : SV_POSITION; float4 aA : TEXCOORD0; float4 aB : TEXCOORD1; };

            V2F Vert(Attributes IN)
            {
                V2F o;
                float2 p = IN.positionOS.xz + uWakeMaskDrift * IN.aB.x;
                float2 uv = (p - uWakeMaskXf.xy) * uWakeMaskXf.z;
                float2 ndc = uv * 2.0 - 1.0;
                #if UNITY_UV_STARTS_AT_TOP
                    ndc.y = -ndc.y;   // rendering into a target: keep row 0 at uv.y = 0, as the water samples it
                #endif
                o.positionCS = float4(ndc, 0.5, 1.0);
                o.aA = IN.aA; o.aB = IN.aB;
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float u = abs(i.aA.x);
                float age = i.aB.x, life = max(i.aB.y, 0.1), k = saturate(i.aB.z);
                bool strut = i.aB.w > 0.5;
                float t = saturate(age / life);
                // cross-track: a full churn down the centre that splits into the two Kelvin arms as it ages. Everything is
                // zero by |u| = 0.94, so the ribbon's own straight edge (|u| = 1) never carries foam; the water shader's noise
                // makes the boundary ragged.
                float centre = 1.0 - smoothstep(0.30, 0.86, u);
                float armW = 0.13 + 0.07 * t;
                float arms = exp(-((u - 0.60) * (u - 0.60)) / (armW * armW));
                float split = smoothstep(0.6, 3.5, age) * (strut ? 0.6 : 1.0);
                float across = lerp(centre, max(arms, 0.45 * centre), split) * (1.0 - smoothstep(0.80, 0.94, u));
                // dissolve fully before the trail's last point
                float tail = 1.0 - smoothstep(0.80, 0.97, t);
                float cov = k * across * tail;
                // bubbles: wider than the foam, softer, and they outlast it
                float airAcross = 1.0 - smoothstep(0.45, 0.97, u);
                float air = k * airAcross * (1.0 - smoothstep(0.55, 1.0, t)) * (strut ? 0.55 : 1.0);
                float own = saturate(across * 4.0) * step(0.004, k);   // youth only where this trail has foam
                return float4(cov, (1.0 - t) * own, air, saturate(1.0 - age / 40.0) * own);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
