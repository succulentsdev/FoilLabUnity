// FoilLabWaterSurface.hlsl — where the water grid vertex ends up: the displaced, curved world position. One copy for every pass that
// draws the surface (WaterRealistic's colour pass and its depth / motion-vector prepass), so their depths agree.
// Include after FoilLabGerstner.hlsl, FoilLabFft.hlsl and FoilLabWaterPressure.hlsl.
#ifndef FOILLAB_WATER_SURFACE_INCLUDED
#define FOILLAB_WATER_SURFACE_INCLUDED

uniform float uShoreOn;
uniform float4 uShoreXf;
TEXTURE2D(uShore); SAMPLER(sampler_uShore);

// web frame (the sim's frame, z mirrored) <-> Unity world
float3 ToWeb(float3 p) { return float3(p.x, p.y, -p.z); }

// ---- shared wave model: Include/FoilLabGerstner.hlsl (the physics' WaveModel.SampleWave mirrors it) ---------------
float3 waveDisp(float2 p, float spacing) { return FL_WaveDisp(p, spacing); }

// shore depth fade: copy of WaterVS.hlsl (BC_3ZONE bathymetry), keeps the surface flat where the web build does
float bathyCurve(float d)
{
    d = max(d, 0.0);
    if (d <= 25.0) { float u = d / 25.0; return 2.0 * u * u * (3.0 - 2.0 * u); }
    if (d <= 120.0) { float u = (d - 25.0) / 95.0; return 2.0 + 2.6 * u * u * (3.0 - 2.0 * u); }
    float s = min((d - 120.0) / 180.0, 1.0);
    return 4.6 + (22.0 - 4.6) * s * s * (3.0 - 2.0 * s);
}
float shoreK(float2 q)
{
    float wa = FL_WaveAtten(q);   // outside the branch: FXC overflows its stack on this call under an early return
    if (uWaveAttenOn > 0.5)
    {   // the physics' shelter grid: the boat rides this exact fade. FL_WaveAtten snaps to 1 outside the grid, which drew a
        // hard blocky edge across open water; ease it back to 1 over the outer 8 % of the grid (render-only, the physics keeps its own)
        float gsize = uWaveAttenXf.w * uWaveAttenXf.z;
        float2 ge = min(q - uWaveAttenXf.xy, uWaveAttenXf.xy + gsize - q);
        return lerp(1.0, wa, smoothstep(0.0, 0.08 * gsize, min(ge.x, ge.y)));
    }
    if (uShoreOn < 0.5) return 1.0;
    float2 suv = (q - uShoreXf.xy) / uShoreXf.z + 0.5;
    float2 se = min(suv, 1.0 - suv);
    float inF = smoothstep(0.0, 0.1, min(se.x, se.y));
    float dn = SAMPLE_TEXTURE2D_LOD(uShore, sampler_uShore, clamp(suv, 0.0, 1.0), 0.0).r * uShoreXf.w;
    return lerp(1.0, smoothstep(0.0, 0.50, bathyCurve(dn)), inF);
}

struct FLWaterSurface
{
    float3 posWS;    // absolute world, displaced and earth-curved
    float2 p;        // undisplaced web-frame xz: the world point this vertex stands for (the grid follows the camera)
    float k;         // shore flatten (FFT: cascade 1's factor)
    float height;    // wave height before the curvature drop
    float2 seaXY;    // FFT: mesh-local position, else p - sea origin
    float fs;        // swell factor (FFT: cascade 0's)
    float depth;     // water depth (m)
};

FLWaterSurface FL_WaterSurface(float3 positionOS, float spacing, float wakeDebug)
{
    FLWaterSurface o;
    float3 pw = ToWeb(positionOS);
    float2 p = pw.xz + uGridOffset;
    float2 local = pw.xz + (uGridOffset - uSeaCfg2.xy);
    float k, fs = 1.0, depth = uSeaCfg0.z;
    float3 d;
    bool fft = FL_FftOn();
    if (fft)
    {   // SpectralOcean: the surface the boat rides (the same grids, the same blend, the same factors)
        FL_FftFactors(p, fs, k, depth);
        d = FL_FftDisp(pw.xz, fs, k, spacing);
    }
    else if (FL_SeaOn())
    {   // SeaField: the surface the boat rides (per-band factors at the undisplaced point, as the CPU)
        FL_SeaFactors(p, k, fs, depth);
        d = FL_SeaDispF(local, k, fs, spacing);
    }
    else
    {
        k = shoreK(p);
        d = waveDisp(p, spacing) * k;
    }
    float3 w = float3(p.x + d.x, d.y, p.y + d.z);
    w.y += FL_PressureHeight(w.xz, spacing, wakeDebug);
    float height = w.y;
    float2 dc = w.xz - ToWeb(_WorldSpaceCameraPos).xz;
    w.y -= dot(dc, dc) * 9.76e-8;                       // earth curvature, as the web build
    o.posWS = float3(w.x, w.y, -w.z);
    o.p = p;
    o.k = k;
    o.height = height;
    o.seaXY = fft ? pw.xz : local;
    o.fs = fs;
    o.depth = depth;
    return o;
}
#endif
