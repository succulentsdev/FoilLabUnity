// WakeMask.shader — rasterises the foam trail ribbons (FoamTrails.cs, the same mesh FoamSprayView fills) top-down into the
// world-space wake mask that WaterRealistic reads (Include/FoilLabWake.hlsl). It writes smooth fields only, never a foam
// pattern: the lace is drawn by the water shader in world space, so no ribbon edge, quad or ribbon-local coordinate can
// show. All channels blend with Max, so overlapping trails (two hulls, boards, rudders), folds in a turn and ribbon
// ends merge instead of stacking.
//   R  foam coverage   strength x cross-track profile (a hollow V: the Kelvin arms, faint in the middle), 0 before the edge
//   G  youth           1 - age / life wherever the trail is (the water erodes the lace and fades both layers by it)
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
                float d = abs(i.aA.x);   // 0 on the trail's centre line, 1 on its outer edges (the diverging Kelvin lines)
                float hw = max(i.aA.z, 0.05);   // half width, m (WakeMaskView keeps it opening at the Kelvin angle)
                float age = i.aB.x, life = max(i.aB.y, 0.1), k = saturate(i.aB.z);
                bool strut = i.aB.w > 0.5;
                float t = saturate(age / life);
                // cross-track, a sailboat's hollow V: the foam rides the two diverging arms just inside the Kelvin lines,
                // with only a faint 0.1 to 0.25 down the middle, no white carpet on the centre line. The arms keep a width
                // in metres (about 0.8 m at 5.5 m, 1.7 m at 30 m) as the V opens, and the middle stays a narrow hull track,
                // so the V's of several hulls cross as thin arms. Everything is zero before d = 1, so the ribbon's own
                // straight edge never carries foam; the water shader's noise makes it ragged.
                float sd = (0.6 + 0.035 * hw) / hw;                      // arm width, in units of d
                float dp = clamp(1.0 - 2.2 * sd, 0.5, 0.9);              // arm centre
                float arms = exp(-((d - dp) * (d - dp)) / (sd * sd));
                float x = d * hw;                                        // metres off the centre line
                float centre = lerp(0.24, 0.12, smoothstep(0.0, 0.5, t)) * (1.0 - smoothstep(1.6, 3.0, x));
                float across = max(arms, centre) * (1.0 - smoothstep(1.0 - 1.15 * sd, 0.99, d));
                // dissolve fully before the trail's last point (the water adds noise to this edge, and WakeMaskView fades
                // the last metres of every trail too, so a trail cut short by its point budget still ends softly)
                float tail = 1.0 - smoothstep(0.70, 0.97, t);
                float cov = k * across * tail;
                // bubbles: a faint turquoise along the hull's track (as wide as the young V, ~5.5 m), stronger under the
                // arms, with the same tail
                float wa = min(hw, 5.5);
                float airMid = 1.0 - smoothstep(0.6 * wa, wa, x);
                float airArms = exp(-((d - dp) * (d - dp)) / (2.56 * sd * sd));
                float airAcross = max(0.22 * airMid, airArms) * (1.0 - smoothstep(1.0 - 1.4 * sd, 1.0, d));
                float air = k * airAcross * tail * (strut ? 0.55 : 1.0);
                float own = step(0.004, k);   // youth wherever this trail is, so the water can fade both layers by age
                return float4(cov, (1.0 - t) * own, air, saturate(1.0 - age / 40.0) * own);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
