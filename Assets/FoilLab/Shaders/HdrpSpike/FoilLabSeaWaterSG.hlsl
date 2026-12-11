// FoilLabSeaWaterSG.hlsl — Shader Graph Custom Function file for the HDRP Water Master Stack test (Docs/HDRP_WATER_GRAPH_SPIKE.md).
// Drives a copy of HDRP's default Water.shadergraph with the SeaField wave array the physics rides, in place of HDRP's FFT bands:
//   vertex:   FoilLabSeaDisplacement replaces "Evaluate Simulation Displacement" (feeds Pack Water Vertex Data);
//   fragment: FoilLabSeaNormal replaces the normals from "Evaluate Simulation Additional Data".
// The waves are FoilLabGerstner.hlsl's FL_SeaFactors / FL_SeaDispF, the same terms WaterRealistic draws and SeaField.DispJ
// integrates, so the HDRP-lit surface is the ridden surface. The uniforms (uSeaA / uSeaB / uSeaCfg*, uWaveAtten) are shader
// globals while HdrpWaterGraphSpike is on (EnvironmentView.PublishSeaGlobals).
// HDRP's PositionWS is camera-relative: GetAbsolutePositionWS gives the absolute Unity position; the web frame mirrors z.
#ifndef FOILLAB_SEA_WATER_SG_INCLUDED
#define FOILLAB_SEA_WATER_SG_INCLUDED

#include "../Include/FoilLabGerstner.hlsl"

float2 FLSG_Web(float3 positionRWS)
{
    float3 a = GetAbsolutePositionWS(positionRWS);
    return float2(a.x, -a.z);
}

// Vertex. PositionWS: the undisplaced vertex (the "Compute Vertex Position Water" output). Displacement is in Unity world axes.
// Spacing (m) drops waves the far mesh cannot carry, as WaterRealistic's grid spacing does; near the boat every wave is kept.
void FoilLabSeaDisplacement_float(float3 PositionWS, out float3 Displacement, out float LowFrequencyHeight, out float SSSMask)
{
    float2 p = FLSG_Web(PositionWS);
    float3 d = 0;
    if (FL_SeaOn())
    {
        float fw, fs, h;
        FL_SeaFactors(p, fw, fs, h);
        float spacing = length(PositionWS) * 0.004;      // camera distance × ~0.23°: below the shortest ridden wave within ~200 m
        d = FL_SeaDispF(p - uSeaCfg2.xy, fw, fs, spacing);
    }
    Displacement = float3(d.x, d.y, -d.z);
    LowFrequencyHeight = d.y;
    SSSMask = saturate(d.y / max(uSeaCfg2.z * 0.5, 0.05) * 0.5 + 0.5);   // crests scatter, as WaterRealistic's crestUp
}

// Fragment. PositionWS: the displaced surface point. Finds the undisplaced point (three fixed-point steps on the horizontal
// displacement, as WaveModel.SampleWave's Newton start) and returns the analytic normals: NormalWS with the normal-only detail
// slots, LowFrequencyNormalWS with the ridden slots alone. Waves shorter than ~3 pixels fade out (no shimmer).
void FoilLabSeaNormal_float(float3 PositionWS, out float3 NormalWS, out float3 LowFrequencyNormalWS)
{
    NormalWS = float3(0, 1, 0); LowFrequencyNormalWS = float3(0, 1, 0);
    if (!FL_SeaOn()) return;
    float2 q = FLSG_Web(PositionWS), p = q;
    float fw, fs, h;
    [unroll] for (int it = 0; it < 3; it++)
    {
        FL_SeaFactors(p, fw, fs, h);
        float3 d = FL_SeaDispF(p - uSeaCfg2.xy, fw, fs, 0.0);
        p = q - d.xz;
    }
    FL_SeaFactors(p, fw, fs, h);
    float2 local = p - uSeaCfg2.xy;
    float footprint = max(length(ddx(q)), length(ddy(q)));
    float dxx = 0, dxz = 0, dzx = 0, dzz = 0, dyx = 0, dyz = 0, lx = 0, lz = 0;
    int nd = (int)uSeaCfg0.x, n = (int)uSeaCfg0.y;
    [loop] for (int i = 0; i < n; i++)
    {
        float4 A = uSeaA[i], B = uSeaB[i];
        bool detail = i >= nd;
        float f = (detail ? fw : (A.w > 0.5 ? fs : fw)) * (1.0 - smoothstep(0.12 * B.w, 0.4 * B.w, footprint));
        float th = A.z * dot(A.xy, local) + B.z;
        float s = sin(th), c = cos(th);
        if (!detail)
        {
            float hk = f * B.y * A.z * c;
            dxx -= hk * A.x * A.x; dxz -= hk * A.x * A.y; dzx -= hk * A.y * A.x; dzz -= hk * A.y * A.y;
        }
        float ak = f * B.x * A.z * s;
        dyx -= ak * A.x; dyz -= ak * A.y;
        if (!detail) { lx -= ak * A.x; lz -= ak * A.y; }
    }
    float3 nWeb = normalize(cross(float3(dxz, dyz, 1 + dzz), float3(1 + dxx, dyx, dzx)));
    float3 lWeb = normalize(cross(float3(dxz, lz, 1 + dzz), float3(1 + dxx, lx, dzx)));
    NormalWS = float3(nWeb.x, nWeb.y, -nWeb.z);
    LowFrequencyNormalWS = float3(lWeb.x, lWeb.y, -lWeb.z);
}

#endif
