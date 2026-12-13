// CrestFoam.shader — the persistent crest foam (GodotOceanWaves' foam buffer). One 256² target in the wind-sea cascade's grid
// space (the Lagrangian coordinate: a texel rides the water's horizontal motion, and the wave pattern moves through it), blitted
// ping-pong once per frame by FftOceanUpload: foam grows linearly where the cascade's horizontal Jacobian folds (J < 1 - thr) and
// decays exponentially elsewhere, so a breaking crest leaves a trailing streak across the wave behind it. R = foam 0..1,
// G = the crest source this frame (the spray emitter and the water's SSS read it). Reads the same grids the vertex stage does.
Shader "Hidden/FoilLab/CrestFoam"
{
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "FoilLabCrestFoam"
            ZTest Always ZWrite Off Cull Off Blend Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabGerstner.hlsl"
            #include "Include/FoilLabFft.hlsl"

            TEXTURE2D(_FoamPrev); SAMPLER(sampler_FoamPrev); float _FoamTexel;   // _FoamPrev: a global set by FftOceanUpload (as WakeFieldView's uPrev)
            float _FoamDt, _FoamTau, _FoamGrow, _FoamThr, _FoamSoft, _FoamF, _FoamK;

            struct Attr { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V2F { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V2F Vert(Attr i) { V2F o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.uv = i.uv; return o; }

            float4 Frag(V2F i) : SV_Target
            {
                // The grid coordinate of cascade c at world point w is w * N_c / L_c (the mesh origin cancels), so a texel of this target (the wind-sea tile
                // at the origin) names one world point, and the swell cascade's grid coordinate there is the same point scaled by the two patch densities.
                float n = uFft[2].w, n0 = uFft[1].w;
                float2 g = i.uv * n - 0.5;                             // wind-sea grid coordinate of this texel's centre
                float2 g0 = (g + 0.5) * (uFft[1].x / uFft[2].x) - 0.5; // the swell cascade's coordinate at the same world point
                float w = uFft[0].y;
                float4 s = FL_FftBilerp(_FftN1_0, _FftN1_1, g, (int)n, w) * _FoamF;    // (Sx, Sz, Jxx, Jzz)
                float4 s0 = FL_FftBilerp(_FftN0_0, _FftN0_1, g0, (int)n0, w) * _FoamF;
                float jxz = (FL_FftBilerp(_FftD1_0, _FftD1_1, g, (int)n, w).w + FL_FftBilerp(_FftD0_0, _FftD0_1, g0, (int)n0, w).w) * _FoamF;
                float jac = (1.0 + s.z + s0.z) * (1.0 + s.w + s0.w) - jxz * jxz;
                float src = smoothstep(_FoamThr, _FoamThr + _FoamSoft, (1.0 - jac) * _FoamK);   // folding crest; _FoamK lifts the wind-sea band alone (the swell breaks too, but lives in the other cascade)
                // a little diffusion each frame (a crest line is one or two texels wide; breaking foam spreads into a patch), then the decay
                float2 tx = _FoamTexel;
                float2 pc = SAMPLE_TEXTURE2D_LOD(_FoamPrev, sampler_FoamPrev, i.uv, 0.0).xy;
                float blur = 0.25 * (SAMPLE_TEXTURE2D_LOD(_FoamPrev, sampler_FoamPrev, i.uv + float2(tx.x, 0), 0.0).x + SAMPLE_TEXTURE2D_LOD(_FoamPrev, sampler_FoamPrev, i.uv - float2(tx.x, 0), 0.0).x
                                  + SAMPLE_TEXTURE2D_LOD(_FoamPrev, sampler_FoamPrev, i.uv + float2(0, tx.y), 0.0).x + SAMPLE_TEXTURE2D_LOD(_FoamPrev, sampler_FoamPrev, i.uv - float2(0, tx.y), 0.0).x);
                float prev = lerp(pc.x, blur, 0.3);
                float foam = saturate(prev * exp(-_FoamDt / _FoamTau) + src * _FoamGrow * _FoamDt);
                return float4(foam, src, 0.0, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
