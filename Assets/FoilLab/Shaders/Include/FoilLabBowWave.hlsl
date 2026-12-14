// FoilLabBowWave.hlsl — shared pieces of the four bow wave layers (BowSheet, BowCrestFoam, BowSpray, and the hull soak): noise
// (gradient, cellular, fbm), the two foam patterns (dense churning froth and lacy cellular spume, each panned on its own), a
// transmission lobe standing in for an HDRP diffusion profile (these are hand-written forward shaders, which HDRP's SSS
// pipeline does not serve, so the profile's colour and thickness are evaluated here), soft depth fade against the opaque scene
// (_FlSceneDepth: hulls, foils, terrain), the water height grid BowWaveView fills around the boat (particles fade where they
// fall back into the water, crest foam lands on it, the hull soak measures from it), and the water's own tone map so every layer matches it.
// Include after FoilLabHDRP.hlsl.
#ifndef FOILLAB_BOWWAVE_INCLUDED
#define FOILLAB_BOWWAVE_INCLUDED

// ---------------------------------------------------------------- noise
float FLB_Hash12(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 FLB_Hash22(float2 p) { float3 q = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float3 FLB_Hash33(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return frac((p.xxy + p.yxx) * p.zyx); }

// 2-D gradient noise, about -1 … 1
float FLB_Noise2(float2 p)
{
    float2 i = floor(p), f = frac(p), u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float2 g00 = FLB_Hash22(i) * 2.0 - 1.0, g10 = FLB_Hash22(i + float2(1, 0)) * 2.0 - 1.0;
    float2 g01 = FLB_Hash22(i + float2(0, 1)) * 2.0 - 1.0, g11 = FLB_Hash22(i + float2(1, 1)) * 2.0 - 1.0;
    float n00 = dot(g00, f), n10 = dot(g10, f - float2(1, 0)), n01 = dot(g01, f - float2(0, 1)), n11 = dot(g11, f - float2(1, 1));
    return 1.4 * lerp(lerp(n00, n10, u.x), lerp(n01, n11, u.x), u.y);
}

// 3-D gradient noise, about -1 … 1 (turbulence)
float FLB_Noise3(float3 p)
{
    float3 i = floor(p), f = frac(p), u = f * f * (3.0 - 2.0 * f);
    float r = 0.0;
    [unroll] for (int k = 0; k < 8; k++)
    {
        float3 o = float3(k & 1, (k >> 1) & 1, (k >> 2) & 1);
        float3 g = FLB_Hash33(i + o) * 2.0 - 1.0;
        float w = (o.x > 0.5 ? u.x : 1.0 - u.x) * (o.y > 0.5 ? u.y : 1.0 - u.y) * (o.z > 0.5 ? u.z : 1.0 - u.z);
        r += w * dot(g, f - o);
    }
    return 1.6 * r;
}

// cellular noise: x = distance to the nearest feature (F1), y = F2 - F1 (0 on a cell wall)
float2 FLB_Voronoi(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float f1 = 8.0, f2 = 8.0;
    [unroll] for (int y = -1; y <= 1; y++)
        [unroll] for (int x = -1; x <= 1; x++)
        {
            float2 o = float2(x, y);
            float2 r = o + FLB_Hash22(i + o) - f;
            float d = dot(r, r);
            if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
        }
    f1 = sqrt(f1); f2 = sqrt(f2);
    return float2(f1, f2 - f1);
}

float FLB_Fbm2(float2 p) { return 0.5 * FLB_Noise2(p) + 0.28 * FLB_Noise2(p * 2.07 + 5.3) + 0.14 * FLB_Noise2(p * 4.13 + 1.7) + 0.08 * FLB_Noise2(p * 8.31 + 9.2); }

// ---------------------------------------------------------------- foam (dual panning: two patterns on their own drifts)
// A: dense, churning froth (domain-warped fbm, boiling in time), 0 … 1
float FLB_FoamDense(float2 p, float t)
{
    float2 w = float2(FLB_Noise2(p * 0.7 + float2(t * 0.35, 0.0)), FLB_Noise2(p * 0.7 + float2(4.1, -t * 0.3)));
    float n = FLB_Fbm2(p + 0.9 * w + float2(0.0, t * 0.25));
    return saturate(0.5 + 0.75 * n);
}

// B: lacy cellular seafoam (spume): bright cell walls, open holes, two scales, 0 … 1
float FLB_FoamLace(float2 p, float t)
{
    float2 c1 = FLB_Voronoi(p + float2(0.0, t * 0.12));
    float2 c2 = FLB_Voronoi(p * 2.3 + float2(t * 0.2, 3.7));
    float walls = (1.0 - smoothstep(0.02, 0.16, c1.y)) * 0.75 + (1.0 - smoothstep(0.02, 0.12, c2.y)) * 0.45;
    float bubbles = smoothstep(0.35, 0.05, c2.x) * 0.25;   // small closed bubbles inside the cells
    return saturate(walls + bubbles);
}

// ---------------------------------------------------------------- lighting
// sRGB hex colours from the spec, as linear values
#define FLB_EMERALD float3(0.0040, 0.1070, 0.0865)   // #0D5C53
#define FLB_TEAL    float3(0.0130, 0.3916, 0.3050)   // #1EA896
#define FLB_FOAM    float3(0.9130, 0.9130, 0.9130)   // #F5F5F5

// Henyey-Greenstein phase (forward scattering for g > 0), normalised to 1 at g = 0
float FLB_Phase(float cosTheta, float g)
{
    float g2 = g * g;
    return (1.0 - g2) / pow(max(1.0 + g2 - 2.0 * g * cosTheta, 1e-4), 1.5);
}

// Light through a thin translucent layer (what an HDRP diffusion profile's transmission gives a thin object): the profile's
// transmission tint, Beer-Lambert falloff through `thickness` (m) at `extinction` per m, a forward lobe toward the sun and a
// wrap term for light entering the far face. V toward the eye, L toward the sun, N the shading normal facing the eye.
float3 FLB_Transmit(float3 sun, float3 tint, float thickness, float extinction, float3 N, float3 V, float3 L, float fwdPower)
{
    float fwd = pow(saturate(dot(V, -L)), fwdPower);
    float wrap = saturate(dot(-N, L) * 0.6 + 0.4);
    return sun * tint * exp(-extinction * thickness) * (1.6 * fwd + 0.35 * wrap);
}

float3 FLB_ToneMap(float3 e, float brightness, float atmExposure)
{
    e *= brightness;
    if (FL_IsPhysical()) return e;
    float ex = atmExposure > 0 ? atmExposure : 1.0;
    const float3x3 ACESIn = float3x3(0.59719, 0.35458, 0.04823, 0.07600, 0.90834, 0.01566, 0.02840, 0.13383, 0.83777);
    const float3x3 ACESOut = float3x3(1.60475, -0.53108, -0.07367, -0.10208, 1.10813, -0.00605, -0.00327, -0.07276, 1.07602);
    float3 c = mul(ACESIn, e * ex / 0.6);
    c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
    return saturate(mul(ACESOut, c));
}

float3 FLB_Sky(float3 R, float rough)
{
    if (FL_IsPhysical()) return FL_SkyRadiance(R, PerceptualRoughnessToMipmapLevel(rough));
    return GlossyEnvironmentReflection(R, rough, 1.0);
}

// GGX specular for a light of colour `sun` (smoothness s), Schlick Fresnel from f0
float3 FLB_Spec(float3 sun, float3 N, float3 V, float3 L, float smoothness, float f0)
{
    float rough = max(1.0 - smoothness, 0.02);
    float a2 = rough * rough * rough * rough;
    float3 H = normalize(L + V);
    float nh = saturate(dot(N, H)), nl = saturate(dot(N, L));
    float D = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
    float F = f0 + (1.0 - f0) * pow(1.0 - saturate(dot(H, V)), 5.0);
    return sun * D * F * 0.25 * nl;
}

// ---------------------------------------------------------------- soft depth fade against the opaque scene
// 0 where the fragment touches a hull / foil / shore, 1 `dist` metres in front of it. eyeDepth: the fragment's view depth.
float FLB_SceneFade(float4 positionCS, float eyeDepth, float dist)
{
    float2 uv = positionCS.xy * _ScreenSize.zw;
    float raw = SampleSceneDepth(uv);
    float scene = LinearEyeDepth(raw, _ZBufferParams);
    return saturate((scene - eyeDepth) / max(dist, 1e-3));
}

// ---------------------------------------------------------------- the water height grid (BowWaveView)
TEXTURE2D(_FlBowWaterH);
float4 _FlBowWaterGrid;   // xy: grid origin (Unity world x, z), z: 1 / extent (m), w: 1 when the grid holds heights this frame
float _FlBowWaterRest;    // the water level where the grid has nothing (m)

float FLB_WaterHeight(float2 xz)
{
    if (_FlBowWaterGrid.w < 0.5) return _FlBowWaterRest;
    float2 uv = (xz - _FlBowWaterGrid.xy) * _FlBowWaterGrid.z;
    return SAMPLE_TEXTURE2D_LOD(_FlBowWaterH, s_linear_clamp_sampler, uv, 0).r;
}

#endif
