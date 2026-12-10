// FoilLabGerstner.hlsl — the ONE GPU copy of the wave field the physics rides: WaveModel's 14 slots (uWaveA / uWaveB from
// WaveModel.FillUniforms, every frame) and the shelter attenuation grid (ShelterGrid.Atten, uploaded by WaveFieldUpload).
// Mirrors WaveModel.DispJ / ShelterGrid.Attenuation term for term; the EditMode test GerstnerGpuParityTests runs this file in
// a compute shader and checks WaveModel.SampleWave against it (< 2 cm). Web frame: +y up, z mirrored from Unity's.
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
TEXTURE2D_FLOAT(uWaveAtten);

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

#endif
