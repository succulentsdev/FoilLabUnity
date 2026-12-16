// FoilLabFft.hlsl — the GPU copy of SpectralOcean (the multi-cascade FFT sea the physics rides). Web frame, +y up.
// FftOceanUpload fills, per ridden cascade c (0, 1), two displacement textures _FftDc_0 / _FftDc_1 (RGBA float: Dx, Dy, Dz,
// Jxz; grids n and n+1) and two normal mip chains _FftNc_0 / _FftNc_1 (RGBA half: Sx, Sz, Jxx, Jzz); the detail cascade
// two RG half mip chains _FftS2_0 / _FftS2_1 (Sx, Sz). uFft (SpectralOcean.FillGpu):
//   [0] (on, blend weight texture 0 → 1, breaking cap coefficient, reference depth)
//   [1..3] per cascade (N / L, origin in grid cells x, z, N): grid coordinate = (mesh-local position) · N / L + origin
//   [4..5] per ridden cascade (mean k, 1 / Ks(ref), swell share, slope variance)
//   [6] (detail slope variance, detail on, 0, 0)
//   [7..8] cascades 3 and 4 (normal-only ripple bands, _FftS3_n / _FftS4_n, RG half mip chains) as [1..3]
//   [9] (cascade 3 slope variance, cascade 4 slope variance, finer cascades on, 0)
// Every cascade c also has _FftMc_0 / _FftMc_1: the mip chain of (Sx², Sz², SxSz) for LEAN mapping (Olano and Baker 2010):
// mip(S²) − mip(S)² is the slope covariance inside the pixel's footprint, the anisotropic roughness the sun glitter and the
// reflection blur are built on (FL_FftShadeLean).
// FL_FftFactors / FL_FftDisp mirror SpectralOcean.Factors / DispJ term for term: periodic bilinear with exact weights from
// Load, the two grids blended first, as the CPU. GerstnerGpuParityTests runs them in a compute shader against
// WaveModel.SampleWave. Include after FoilLabGerstner.hlsl (FL_ShelterFields, FL_Shoal).
#ifndef FOILLAB_FFT_INCLUDED
#define FOILLAB_FFT_INCLUDED

uniform float4 uFft[10];
TEXTURE2D_FLOAT(_FftD0_0); TEXTURE2D_FLOAT(_FftD0_1);
TEXTURE2D_FLOAT(_FftD1_0); TEXTURE2D_FLOAT(_FftD1_1);
TEXTURE2D(_FftN0_0); TEXTURE2D(_FftN0_1);
TEXTURE2D(_FftN1_0); TEXTURE2D(_FftN1_1);
TEXTURE2D(_FftS2_0); TEXTURE2D(_FftS2_1);
TEXTURE2D(_FftS3_0); TEXTURE2D(_FftS3_1);
TEXTURE2D(_FftS4_0); TEXTURE2D(_FftS4_1);
TEXTURE2D(_FftM0_0); TEXTURE2D(_FftM0_1);
TEXTURE2D(_FftM1_0); TEXTURE2D(_FftM1_1);
TEXTURE2D(_FftM2_0); TEXTURE2D(_FftM2_1);
TEXTURE2D(_FftM3_0); TEXTURE2D(_FftM3_1);
TEXTURE2D(_FftM4_0); TEXTURE2D(_FftM4_1);
SAMPLER(sampler_FftN0_0);   // trilinear, repeat, aniso 4: shared by every FFT texture (one sampler slot)

bool FL_FftOn() { return uFft[0].x > 0.5; }
// the two finer normal-only cascades (3, 4) are being uploaded (quality tier "detail" on)
bool FL_FftExtraOn() { return uFft[9].z > 0.5; }

// LEAN mapping strength: 0 = the analytic isotropic variance of the scales a pixel cannot resolve (the old roughness), 1 = the
// anisotropic covariance measured from the cascades' own slope moments. WaterRealistic defines it as its "LEAN slope statistics" slider.
#ifndef FL_LEAN_K
#define FL_LEAN_K 1.0
#endif

// SpectralOcean.Factor: the cascade's blend of wind-sea and swell attenuation × shoaling at its mean k, under the cap
float FL_FftFactor(int c, float aw, float asw, float hs, float cap)
{
    float4 s = uFft[4 + c];
    float a = aw + (asw - aw) * s.z;
    return a * min(clamp(FL_Shoal(s.x, hs) * s.y, 0.0, 2.0), cap);
}

// SpectralOcean.Factors at the undisplaced point p (web frame, absolute)
void FL_FftFactors(float2 p, out float f0, out float f1, out float depth)
{
    float aw, asw;
    FL_ShelterFields(p, uFft[0].w, aw, asw, depth);
    float hs = min(max(depth, 0.0), uFft[0].w), cap = uFft[0].z * hs;
    f0 = FL_FftFactor(0, aw, asw, hs, cap);
    f1 = FL_FftFactor(1, aw, asw, hs, cap);
}

// SpectralOcean.Sample: grids blended (a + (b − a)·w), then bilinear with exact weights; periodic
float4 FL_FftBilerp(TEXTURE2D(a), TEXTURE2D(b), float2 g, int n, float w)
{
    float2 gf = floor(g), fr = g - gf;
    int msk = n - 1;
    int2 i0 = int2(gf) & msk, i1 = (i0 + 1) & msk;
    float4 a00 = LOAD_TEXTURE2D(a, i0), a10 = LOAD_TEXTURE2D(a, int2(i1.x, i0.y));
    float4 a01 = LOAD_TEXTURE2D(a, int2(i0.x, i1.y)), a11 = LOAD_TEXTURE2D(a, i1);
    float4 b00 = LOAD_TEXTURE2D(b, i0), b10 = LOAD_TEXTURE2D(b, int2(i1.x, i0.y));
    float4 b01 = LOAD_TEXTURE2D(b, int2(i0.x, i1.y)), b11 = LOAD_TEXTURE2D(b, i1);
    float4 v00 = a00 + (b00 - a00) * w, v10 = a10 + (b10 - a10) * w;
    float4 v01 = a01 + (b01 - a01) * w, v11 = a11 + (b11 - a11) * w;
    float4 r0 = v00 + (v10 - v00) * fr.x, r1 = v01 + (v11 - v01) * fr.x;
    return r0 + (r1 - r0) * fr.y;
}

float4 FL_FftCasc(int c) { return uFft[c < 3 ? 1 + c : 4 + c]; }   // (N / L, origin x, origin z, N) of cascade c
float2 FL_FftGrid(int c, float2 lm) { float4 cc = FL_FftCasc(c); return lm * cc.x + cc.yz; }

// SpectralOcean.DispJ (displacement only) at mesh-local lm with factors f0 / f1. spacing: the mesh's cell size there; a
// cascade fades out where the mesh cannot carry its shortest waves (4 cells), 0 = all (the physics / the parity test)
float3 FL_FftDisp(float2 lm, float f0, float f1, float spacing)
{
    float w = uFft[0].y;
    float k0 = f0 * (1.0 - smoothstep(1.5 / uFft[1].x, 4.0 / uFft[1].x, spacing));
    float k1 = f1 * (1.0 - smoothstep(1.5 / uFft[2].x, 4.0 / uFft[2].x, spacing));
    float3 d = 0;
    if (k0 != 0) d += k0 * FL_FftBilerp(_FftD0_0, _FftD0_1, FL_FftGrid(0, lm), (int)uFft[1].w, w).xyz;
    if (k1 != 0) d += k1 * FL_FftBilerp(_FftD1_0, _FftD1_1, FL_FftGrid(1, lm), (int)uFft[2].w, w).xyz;
    return d;
}

// the slope covariance of a footprint: mip(S²) − mip(S)² from the blended moment and mean slope, scaled by the cascade factor²
float3 FL_FftCov(TEXTURE2D(m0), TEXTURE2D(m1), float2 uv, float2 gx, float2 gy, float w, float2 mean, float f)
{
    float3 mA = SAMPLE_TEXTURE2D_GRAD(m0, sampler_FftN0_0, uv, gx, gy).xyz, mB = SAMPLE_TEXTURE2D_GRAD(m1, sampler_FftN0_0, uv, gx, gy).xyz;
    float3 mm = mA + (mB - mA) * w;
    return f * f * float3(max(mm.x - mean.x * mean.x, 0.0), max(mm.y - mean.y * mean.y, 0.0), mm.z - mean.x * mean.y);
}

// one ridden cascade's slope / Jacobian terms, filtered by the pixel's footprint (mips + aniso), the slope variance
// the filter removed (analytic: it goes to the roughness so far water stays a rough sea, not a mirror) and the LEAN covariance
void FL_FftCascadeShade(TEXTURE2D(n0), TEXTURE2D(n1), TEXTURE2D(d0), TEXTURE2D(d1), TEXTURE2D(m0), TEXTURE2D(m1), int c, float2 lm, float2 dpx, float2 dpy,
                        float f, float w, inout float4 acc, inout float jxz, inout float slopeVar, inout float3 cov)
{
    float4 cc = uFft[1 + c];
    float2 uv = (FL_FftGrid(c, lm) + 0.5) / cc.w;
    float2 gx = dpx * (cc.x / cc.w), gy = dpy * (cc.x / cc.w);
    float rho = max(length(dpx), length(dpy)) * cc.x;   // grid cells per pixel
    float lost = smoothstep(0.7, 3.0, rho);
    float4 nA = SAMPLE_TEXTURE2D_GRAD(n0, sampler_FftN0_0, uv, gx, gy), nB = SAMPLE_TEXTURE2D_GRAD(n1, sampler_FftN0_0, uv, gx, gy);
    float4 nm = nA + (nB - nA) * w;
    acc += f * nm;
    float jA = SAMPLE_TEXTURE2D_LOD(d0, sampler_FftN0_0, uv, 0.0).w, jB = SAMPLE_TEXTURE2D_LOD(d1, sampler_FftN0_0, uv, 0.0).w;
    jxz += f * (jA + (jB - jA) * w) * (1.0 - lost);
    slopeVar += f * f * uFft[4 + c].w * lost;
    cov += FL_FftCov(m0, m1, uv, gx, gy, w, nm.xy, f);
}

// one normal-only cascade (2, 3, 4): slopes Sx, Sz scaled by fd, plus the same two variance terms
void FL_FftDetailCascade(TEXTURE2D(s0), TEXTURE2D(s1), TEXTURE2D(m0), TEXTURE2D(m1), int c, float anaVar, float2 lm, float2 dpx, float2 dpy,
                         float fd, float w, inout float4 acc, inout float slopeVar, inout float3 cov)
{
    float4 cc = FL_FftCasc(c);
    float2 uv = (FL_FftGrid(c, lm) + 0.5) / cc.w;
    float2 gx = dpx * (cc.x / cc.w), gy = dpy * (cc.x / cc.w);
    float lost = smoothstep(0.7, 3.0, max(length(dpx), length(dpy)) * cc.x);
    float2 sA = SAMPLE_TEXTURE2D_GRAD(s0, sampler_FftN0_0, uv, gx, gy).xy, sB = SAMPLE_TEXTURE2D_GRAD(s1, sampler_FftN0_0, uv, gx, gy).xy;
    float2 sm = sA + (sB - sA) * w;
    acc.xy += fd * sm;
    slopeVar += fd * fd * anaVar * lost;
    cov += FL_FftCov(m0, m1, uv, gx, gy, w, sm, fd);
}

// fold-safe wave normal. The displaced surface's normal is cross(B, T), and its height component is the Jacobian, so where a
// choppy crest folds over itself (Jacobian <= 0) the normal turned upside down, and just short of the fold it lay nearly flat.
// Those pixels drew Fresnel 1 (a full sky mirror) and a broken glint: single cool-white dots on open water, even looking
// straight down. Near a fold, hand over to the slope normal (-Sx, 1, -Sz), which always points up; elsewhere unchanged.
// FL_FOLD_SAFE_K: 0 = the old normal, 1 = fold-safe. WaterRealistic defines it as its "Folding crests" slider before this include.
#ifndef FL_FOLD_SAFE_K
#define FL_FOLD_SAFE_K 1.0
#endif
float3 FL_FoldSafeNormal(float3 T, float3 Bv, float k)
{
    float3 n = cross(Bv, T);                         // n.y is the Jacobian
    float3 ns = float3(-T.y, 1.0, -Bv.y);            // slopes alone: up-facing by construction
    float w = smoothstep(0.05, 0.35, n.y);           // full choppy normal from a Jacobian of 0.35 up
    w = lerp(1.0, w, saturate(k));
    float3 nc = n * rsqrt(max(dot(n, n), 1e-12));
    return normalize(lerp(ns * rsqrt(dot(ns, ns)), nc, w));
}

// normal (web frame), Jacobian, unresolved slope variance and its LEAN covariance (Sx², Sz², SxSz of what the pixel cannot
// resolve) at mesh-local lm; detailK scales the normal-only cascades (with the cascade-1 factor). dpx / dpy: ddx / ddy of the position.
void FL_FftShadeLean(float2 lm, float2 dpx, float2 dpy, float f0, float f1, float detailK, out float3 nWeb, out float3 nRes, out float jac, out float slopeVar, out float3 cov)
{
    float w = uFft[0].y;
    float4 acc = 0;   // (Sx, Sz, Jxx, Jzz)
    float jxz = 0;
    slopeVar = 0;
    cov = 0;
    FL_FftCascadeShade(_FftN0_0, _FftN0_1, _FftD0_0, _FftD0_1, _FftM0_0, _FftM0_1, 0, lm, dpx, dpy, f0, w, acc, jxz, slopeVar, cov);
    FL_FftCascadeShade(_FftN1_0, _FftN1_1, _FftD1_0, _FftD1_1, _FftM1_0, _FftM1_1, 1, lm, dpx, dpy, f1, w, acc, jxz, slopeVar, cov);
    // the wave normal before the normal-only detail cascades: what a planar mirror should follow (nRes)
    {
        float3 Tr = float3(1 + acc.z, acc.x, jxz), Br = float3(jxz, acc.y, 1 + acc.w);
        nRes = FL_FoldSafeNormal(Tr, Br, FL_FOLD_SAFE_K);
    }
    if (uFft[6].y > 0.5)
    {
        float fd = f1 * detailK;
        FL_FftDetailCascade(_FftS2_0, _FftS2_1, _FftM2_0, _FftM2_1, 2, uFft[6].x, lm, dpx, dpy, fd, w, acc, slopeVar, cov);
        if (FL_FftExtraOn())
        {
            FL_FftDetailCascade(_FftS3_0, _FftS3_1, _FftM3_0, _FftM3_1, 3, uFft[9].x, lm, dpx, dpy, fd, w, acc, slopeVar, cov);
            FL_FftDetailCascade(_FftS4_0, _FftS4_1, _FftM4_0, _FftM4_1, 4, uFft[9].y, lm, dpx, dpy, fd, w, acc, slopeVar, cov);
        }
    }
    // LEAN on: the measured anisotropic covariance replaces the analytic isotropic one (slopeVar = its trace, as before the total variance)
    float lean = saturate(FL_LEAN_K);
    float3 anaCov = float3(0.5 * slopeVar, 0.5 * slopeVar, 0.0);
    cov = lerp(anaCov, cov, lean);
    slopeVar = lerp(slopeVar, cov.x + cov.y, lean);
    // SpectralOcean.Sample: tangents (1 + Jxx, Sx, Jxz) and (Jxz, Sz, 1 + Jzz)
    float3 T = float3(1 + acc.z, acc.x, jxz);
    float3 Bv = float3(jxz, acc.y, 1 + acc.w);
    nWeb = FL_FoldSafeNormal(T, Bv, FL_FOLD_SAFE_K);
    jac = (1 + acc.z) * (1 + acc.w) - jxz * jxz;
}

void FL_FftShadeEx(float2 lm, float2 dpx, float2 dpy, float f0, float f1, float detailK, out float3 nWeb, out float3 nRes, out float jac, out float slopeVar)
{
    float3 cov;
    FL_FftShadeLean(lm, dpx, dpy, f0, f1, detailK, nWeb, nRes, jac, slopeVar, cov);
}

void FL_FftShade(float2 lm, float2 dpx, float2 dpy, float f0, float f1, float detailK, out float3 nWeb, out float jac, out float slopeVar)
{
    float3 nRes;
    FL_FftShadeEx(lm, dpx, dpy, f0, f1, detailK, nWeb, nRes, jac, slopeVar);
}

// persistent crest foam (CrestFoam.shader, FftOceanUpload): 256² in the wind-sea cascade's grid space, mip chain. uFoamOn = 0 leaves the
// calm venues exactly as they were (the Jacobian whitecaps alone).
TEXTURE2D(_FftFoam);
uniform float uFoamOn;
static const float FL_FOAM_TEX = 256.0;

// adaptive foam filter: a Catmull-Rom bicubic (five bilinear taps) while a pixel covers under ~0.6 foam texels, so close-up foam edges stay
// crisp; the trilinear, gradient-filtered bilinear read as the footprint grows past ~1.5 texels, so mid and far foam never shimmers.
float2 FL_FftFoam(float2 lm, float2 dpx, float2 dpy)
{
    if (uFoamOn < 0.5) return 0;
    float4 cc = uFft[2];
    float2 uv = (FL_FftGrid(1, lm) + 0.5) / cc.w;
    float2 gx = dpx * (cc.x / cc.w), gy = dpy * (cc.x / cc.w);
    float rho = max(length(gx), length(gy)) * FL_FOAM_TEX;   // foam texels per pixel
    float2 bil = SAMPLE_TEXTURE2D_GRAD(_FftFoam, sampler_FftN0_0, uv, gx, gy).xy;
    if (rho > 1.5) return bil;
    float2 pos = uv * FL_FOAM_TEX, c = floor(pos - 0.5) + 0.5, f = pos - c;
    float2 w0 = f * (-0.5 + f * (1.0 - 0.5 * f)), w1 = 1.0 + f * f * (-2.5 + 1.5 * f), w2 = f * (0.5 + f * (2.0 - 1.5 * f)), w3 = f * f * (-0.5 + 0.5 * f);
    float2 w12 = w1 + w2, off = w2 / w12;
    float2 t0 = (c - 1.0) / FL_FOAM_TEX, t3 = (c + 2.0) / FL_FOAM_TEX, t12 = (c + off) / FL_FOAM_TEX;
    float2 r = SAMPLE_TEXTURE2D_LOD(_FftFoam, sampler_FftN0_0, float2(t12.x, t0.y), 0.0).xy * (w12.x * w0.y)
             + SAMPLE_TEXTURE2D_LOD(_FftFoam, sampler_FftN0_0, float2(t0.x, t12.y), 0.0).xy * (w0.x * w12.y)
             + SAMPLE_TEXTURE2D_LOD(_FftFoam, sampler_FftN0_0, float2(t12.x, t12.y), 0.0).xy * (w12.x * w12.y)
             + SAMPLE_TEXTURE2D_LOD(_FftFoam, sampler_FftN0_0, float2(t3.x, t12.y), 0.0).xy * (w3.x * w12.y)
             + SAMPLE_TEXTURE2D_LOD(_FftFoam, sampler_FftN0_0, float2(t12.x, t3.y), 0.0).xy * (w12.x * w3.y);
    float sw = w12.x * w0.y + w0.x * w12.y + w12.x * w12.y + w3.x * w12.y + w12.x * w3.y;
    float2 cubic = max(r / sw, 0.0);
    return lerp(cubic, bil, smoothstep(0.6, 1.5, rho));
}

#endif
