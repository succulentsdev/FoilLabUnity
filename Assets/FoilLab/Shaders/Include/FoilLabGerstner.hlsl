// FoilLabGerstner.hlsl — the ONE GPU copy of the wave field the physics rides. Web frame: +y up, z mirrored from Unity's.
//   Sea (the default, uSeaCfg2.w = 1): SeaField's 32 slots (uSeaA / uSeaB / uSeaCfg* from SeaField.FillGpu, every frame) and the
//     shelter grid's three fields (wind-sea attenuation, swell attenuation, depth; uWaveAtten RGBA from WaveFieldUpload).
//     FL_SeaDisp / FL_SeaFactors mirror SeaField.DispJ / BandFactors term for term (phase pre-evaluated in double on the CPU
//     at the render time, positions relative to the mesh origin: no large floats anywhere).
//   Legacy spectra: WaveModel's 14 slots (uWaveA / uWaveB from WaveModel.FillUniforms), FL_WaveDisp / FL_WaveAtten.
// GerstnerGpuParityTests runs this file in a compute shader and checks WaveModel.SampleWave against it (< 2 cm).
// Include after a file that defines the texture macros (FoilLabHDRP.hlsl, or core Common.hlsl).
#ifndef FOILLAB_GERSTNER_INCLUDED
#define FOILLAB_GERSTNER_INCLUDED

#define NW 14
uniform float4 uWaveA[NW];        // (dir.x, dir.z, k, omega)
uniform float4 uWaveB[NW];        // (amp, horizontal amp, phase, wavelength)
uniform float uTime;
uniform float2 uGridOffset;
uniform float uWaveAttenOn;
uniform float4 uWaveAttenXf;      // (x0, z0, cell, n): texel (i, j) centred at (x0 + (i + .5)·cell, z0 + (j + .5)·cell)
TEXTURE2D_FLOAT(uWaveAtten);       // r = wind-sea attenuation (legacy: the only one), g = swell attenuation, b = depth (m)

#define NS 32
uniform float4 uSeaA[NS];         // (dir.x, dir.z, k, band: 0 wind sea, 1 swell, 2 normal-only detail)
uniform float4 uSeaB[NS];         // (amp, horizontal amp, phase at the render time re-based on the origin, wavelength)
uniform float4 uSeaCfg0;          // (displaced slots, all slots, reference depth, breaking cap coefficient 0.78 / Hs)
uniform float4 uSeaCfg1;          // (k0 wind sea, k0 swell, 1 / Ks(ref) wind sea, 1 / Ks(ref) swell)
uniform float4 uSeaCfg2;          // (origin.x, origin.z, Hs total, sea on)
uniform float4 uSeaEnv[4];        // wave-group envelope terms (k.x, k.z, phase re-based on the origin, amp·N): 0, 1 wind; 2, 3 swell

// Gerstner displacement of the undisplaced point p; `spacing` (grid spacing, m) drops waves the mesh cannot carry (0 = all)
float3 FL_WaveDisp(float2 p, float spacing)
{
    float3 d = 0;
    [loop] for (int i = 0; i < NW; i++)
    {
        float4 A = uWaveA[i];
        float4 B = uWaveB[i];
        float f = 1.0 - smoothstep(0.22 * B.w, 0.45 * B.w, spacing);
        float th = A.z * dot(A.xy, p) - A.w * uTime + B.z;
        float s = sin(th);
        float c = cos(th);
        d.x -= f * B.y * A.x * s;
        d.z -= f * B.y * A.y * s;
        d.y += f * B.x * c;
    }
    return d;
}

// ShelterGrid.Attenuation: manual bilinear over the four texels (exact, no filtering-hardware weight rounding), 1 off the grid
float FL_WaveAtten(float2 p)
{
    float n = uWaveAttenXf.w, size = n * uWaveAttenXf.z;
    if (uWaveAttenOn < 0.5 || p.x < uWaveAttenXf.x || p.y < uWaveAttenXf.y || p.x > uWaveAttenXf.x + size || p.y > uWaveAttenXf.y + size) return 1.0;
    float2 g = (p - uWaveAttenXf.xy) / uWaveAttenXf.z - 0.5;
    float2 i0 = floor(g), fr = g - i0;
    int2 a = clamp(int2(i0), 0, int(n) - 1), b = clamp(int2(i0) + 1, 0, int(n) - 1);
    float a00 = LOAD_TEXTURE2D(uWaveAtten, int2(a.x, a.y)).r, a10 = LOAD_TEXTURE2D(uWaveAtten, int2(b.x, a.y)).r;
    float a01 = LOAD_TEXTURE2D(uWaveAtten, int2(a.x, b.y)).r, a11 = LOAD_TEXTURE2D(uWaveAtten, int2(b.x, b.y)).r;
    float r0 = a00 + (a10 - a00) * fr.x, r1 = a01 + (a11 - a01) * fr.x;
    return r0 + (r1 - r0) * fr.y;
}


// ---- Sea ---------------------------------------------------------------------------------------------------------------
bool FL_SeaOn() { return uSeaCfg2.w > 0.5; }

// SeaSpectrum.Shoaling: Green's law with Eckart's kh
float FL_Shoal(float k0, float h)
{
    float x = k0 * h;
    if (x >= 10.0) return 1.0;
    if (!(x > 1e-6)) return 1e6;
    float kh = x / sqrt(tanh(x));
    float n = 0.5 + kh / sinh(2.0 * kh);
    return 1.0 / sqrt(2.0 * n * tanh(kh));
}

// ShelterGrid.Fields: the three fields, manual bilinear in the CPU's blend order; open water (1, 1, ref depth) off the grid
// refDepth: the depth reported off the grid (ShelterGrid.Fields' refDepth argument)
void FL_ShelterFields(float2 p, float refDepth, out float wind, out float swell, out float depth)
{
    wind = 1.0; swell = 1.0; depth = refDepth;
    float n = uWaveAttenXf.w, size = n * uWaveAttenXf.z;
    if (uWaveAttenOn < 0.5 || p.x < uWaveAttenXf.x || p.y < uWaveAttenXf.y || p.x > uWaveAttenXf.x + size || p.y > uWaveAttenXf.y + size) return;
    float2 g = (p - uWaveAttenXf.xy) / uWaveAttenXf.z - 0.5;
    float2 i0 = floor(g), fr = g - i0;
    int2 a = clamp(int2(i0), 0, int(n) - 1), b = clamp(int2(i0) + 1, 0, int(n) - 1);
    float3 a00 = LOAD_TEXTURE2D(uWaveAtten, int2(a.x, a.y)).rgb, a10 = LOAD_TEXTURE2D(uWaveAtten, int2(b.x, a.y)).rgb;
    float3 a01 = LOAD_TEXTURE2D(uWaveAtten, int2(a.x, b.y)).rgb, a11 = LOAD_TEXTURE2D(uWaveAtten, int2(b.x, b.y)).rgb;
    float3 r0 = a00 + (a10 - a00) * fr.x, r1 = a01 + (a11 - a01) * fr.x;
    float3 r = r0 + (r1 - r0) * fr.y;
    wind = r.x; swell = r.y; depth = r.z;
}

void FL_SeaFields(float2 p, out float wind, out float swell, out float depth) { FL_ShelterFields(p, uSeaCfg0.z, wind, swell, depth); }

// SeaField.GroupFactors: E = N + a·N·cos θ0 + a·N·cos θ1 with N = sqrt(1 − (a·N)²) = 1 / sqrt(1 + a²), θ = k·local + φ'
float FL_SeaGroup(float2 local, int e)
{
    float4 a = uSeaEnv[e], b = uSeaEnv[e + 1];
    return sqrt(max(1.0 - a.w * a.w, 0.0)) + a.w * cos(dot(a.xy, local) + a.z) + b.w * cos(dot(b.xy, local) + b.z);
}

// SeaField.Factors: per-band shore / fetch attenuation × shoaling, under the depth-limited breaking cap, × the wave groups
void FL_SeaFactors(float2 p, out float fw, out float fs, out float depth)
{
    float aw, asw;
    FL_SeaFields(p, aw, asw, depth);
    float hs = min(max(depth, 0.0), uSeaCfg0.z), cap = uSeaCfg0.w * hs;   // deeper than the reference depth = factor 1
    fw = aw * min(clamp(FL_Shoal(uSeaCfg1.x, hs) * uSeaCfg1.z, 0.0, 2.0), cap);
    fs = asw * min(clamp(FL_Shoal(uSeaCfg1.y, hs) * uSeaCfg1.w, 0.0, 2.0), cap);
    float2 local = p - uSeaCfg2.xy;
    fw *= FL_SeaGroup(local, 0);
    fs *= FL_SeaGroup(local, 2);
}

// SeaField displacement of the undisplaced point: `local` = p − origin (θ = k·d·local + φ'), `p` absolute (for the grid),
// `spacing` drops waves the mesh cannot carry (0 = all). The factors fw / fs come from FL_SeaFactors(p).
float3 FL_SeaDispF(float2 local, float fw, float fs, float spacing)
{
    float3 d = 0;
    int n = (int)uSeaCfg0.x;
    [loop] for (int i = 0; i < n; i++)
    {
        float4 A = uSeaA[i];
        float4 B = uSeaB[i];
        float f = (A.w > 0.5 ? fs : fw) * (1.0 - smoothstep(0.22 * B.w, 0.45 * B.w, spacing));
        float th = A.z * dot(A.xy, local) + B.z;
        float s = sin(th);
        float c = cos(th);
        d.x -= f * B.y * A.x * s;
        d.z -= f * B.y * A.y * s;
        d.y += f * B.x * c;
    }
    return d;
}

float3 FL_SeaDisp(float2 local, float2 p, float spacing)
{
    float fw, fs, h;
    FL_SeaFactors(p, fw, fs, h);
    return FL_SeaDispF(local, fw, fs, spacing);
}

#endif
