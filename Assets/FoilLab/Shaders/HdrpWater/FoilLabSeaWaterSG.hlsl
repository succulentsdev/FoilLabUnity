// FoilLabSeaWaterSG.hlsl: Shader Graph Custom Function file for the HDRP Water ocean (HdrpOceanSwitch, Docs/HDRP_WATER_TOGGLE.md).
// Resources/FoilLabSeaWater.shadergraph is HDRP's default Water graph rewired to these two functions, so nobody
// wires anything by hand:
//   vertex:   FoilLabSeaDisplacement replaces "Evaluate Simulation Displacement" (feeds the Displacement and LowFrequencyHeight blocks);
//   fragment: FoilLabSeaNormal supplies sea normals, surface foam and subsurface air to native HDRP lighting.
// The waves are the ones the boat rides: SpectralOcean's FFT grids (FoilLabFft.hlsl) when that ocean is on, else SeaField's
// wave array (FoilLabGerstner.hlsl), the same terms WaterRealistic draws. On top: the wave-equation wake (WakeWaveSimulator's
// globals) and the attached bow ridge (FoilLabBow.hlsl). HdrpOceanSwitch copies the per-material uniforms every frame from
// EnvironmentView.WaterMaterial onto this graph's material.
// Frames: the WaterSurface sits at the origin with no rotation, so HDRP's water object space is Unity world space (absolute).
// FoilLab's web frame mirrors z: web (x, z) = (x, -z).
#ifndef FOILLAB_SEA_WATER_SG_INCLUDED
#define FOILLAB_SEA_WATER_SG_INCLUDED

#ifndef SHADERGRAPH_PREVIEW
#include "Assets/FoilLab/Shaders/Include/FoilLabGerstner.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabFft.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabBow.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabWake.hlsl"
#undef NW
#undef NS

// the wave-equation wake (WakeWaveSimulator publishes these as globals): height (m), window (xy corner web xz, z size m, w texel m)
TEXTURE2D(_WakeHeightTex); SAMPLER(sampler_WakeHeightTex);
TEXTURE2D(_WakeFoamTex); SAMPLER(sampler_WakeFoamTex);
float4 _WakeGridParams;
float _WakeHeightScale;

float FLSG_WakeUv(float2 pw, out float2 uv)
{
    uv = (pw - _WakeGridParams.xy) / _WakeGridParams.z;
    float2 e = min(uv, 1.0 - uv);
    float fade = smoothstep(0.0, 0.1, min(e.x, e.y)) * (1.0 - smoothstep(0.36, 0.5, length(uv - 0.5)));
    uv = saturate(uv);
    return fade;
}

// SeaField's analytic normal (web frame) at local = p - origin; detail slots fade by the pixel footprint
void FLSG_SeaNormal(float2 local, float fw, float fs, float footprint, out float3 nWeb, out float3 lWeb)
{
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
    nWeb = normalize(cross(float3(dxz, dyz, 1 + dzz), float3(1 + dxx, dyx, dzx)));
    lWeb = normalize(cross(float3(dxz, lz, 1 + dzz), float3(1 + dxx, lx, dzx)));
}

// tilts a web-frame normal by a height gradient (d height / d web x, d height / d web z)
float3 FLSG_Tilt(float3 n, float2 g) { return normalize(float3(n.x - g.x * n.y, n.y, n.z - g.y * n.y)); }
#endif

// Vertex. PositionOS: the undisplaced vertex (a Position node, object space). Displacement in Unity axes.
// LowFrequencyHeight: the swell height, 0..1 over the sea's Hs (HDRP's scattering uses it for crests).
void FoilLabSeaDisplacement_float(float3 PositionOS, out float3 Displacement, out float LowFrequencyHeight)
{
#ifdef SHADERGRAPH_PREVIEW
    Displacement = 0; LowFrequencyHeight = 0.5;
#else
    float2 p = float2(PositionOS.x, -PositionOS.z);
    float2 cam = float2(_WorldSpaceCameraPos.x, -_WorldSpaceCameraPos.z);
    float spacing = length(p - cam) * 0.004;   // ~0.23 deg of view: drops waves the far mesh cannot carry, keeps every wave near the boat
    float3 d = 0;
    if (FL_FftOn())
    {
        float f0, f1, depth;
        FL_FftFactors(p, f0, f1, depth);
        d = FL_FftDisp(p - uGridOffset, f0, f1, spacing);
    }
    else if (FL_SeaOn())
    {
        float fw, fs, depth;
        FL_SeaFactors(p, fw, fs, depth);
        d = FL_SeaDispF(p - uSeaCfg2.xy, fw, fs, spacing);
    }
    LowFrequencyHeight = saturate(d.y / max(uSeaCfg2.z, 0.05) * 0.5 + 0.5);
    float2 w = p + d.xz;
    if (_WakeGridParams.z > 0.0)
    {
        float2 wuv;
        float wf = FLSG_WakeUv(w, wuv);
        float wh = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv, 0.0).r;
        d.y += wh * _WakeHeightScale * wf * (1.0 - smoothstep(3.0, 8.0, spacing));
    }
    d.y += FL_Bow(w).x * (1.0 - smoothstep(0.25, 0.8, spacing));
    Displacement = float3(d.x, d.y, -d.z);
#endif
}

// Fragment. UV0 / UV1: HDRP's packed water data; uv0.xy is the undisplaced object-space xz, (uv0.w, uv1.w) the horizontal
// displacement (the water target packs them: PackWaterVertexData). NormalWS: waves with the normal-only detail, plus wake and bow slopes.
// LowFrequencyNormalWS: the ridden waves alone (HDRP uses it for refraction and scattering).
void FoilLabSeaNormal_float(float4 UV0, float4 UV1, out float3 NormalWS, out float3 LowFrequencyNormalWS,
    out float Foam, out float Smoothness, out float DeepFoam)
{
    Foam = 0.0; Smoothness = 0.95; DeepFoam = 0.0;
    NormalWS = float3(0, 1, 0); LowFrequencyNormalWS = float3(0, 1, 0);
#ifndef SHADERGRAPH_PREVIEW
    float2 p = float2(UV0.x, -UV0.y);
    float2 w = p + float2(UV0.w, -UV1.w);           // the displaced point, web frame
    float2 dpx = ddx(p), dpy = ddy(p);
    float footprint = max(length(dpx), length(dpy));
    float3 nWeb = float3(0, 1, 0), lWeb = float3(0, 1, 0);
    if (FL_FftOn())
    {
        float f0, f1, depth, jac, slopeVar;
        FL_FftFactors(p, f0, f1, depth);
        FL_FftShadeEx(p - uGridOffset, dpx, dpy, f0, f1, 1.0, nWeb, lWeb, jac, slopeVar);
    }
    else if (FL_SeaOn())
    {
        float fw, fs, depth;
        FL_SeaFactors(p, fw, fs, depth);
        FLSG_SeaNormal(p - uSeaCfg2.xy, fw, fs, footprint, nWeb, lWeb);
    }
    float2 g = 0;
    float3 churn = float3(0.0, 0.0, -1.0);
    if (_WakeGridParams.z > 0.0)
    {
        float2 wuv;
        float wf = FLSG_WakeUv(w, wuv);
        float texM = max(_WakeGridParams.w, 1e-3), tx = texM / _WakeGridParams.z;
        float hE = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(tx, 0.0), 0.0).r;
        float hW = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(tx, 0.0), 0.0).r;
        float hN = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(0.0, tx), 0.0).r;
        float hS = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(0.0, tx), 0.0).r;
        float k = _WakeHeightScale * wf * (1.0 - smoothstep(6.0 * texM, 24.0 * texM, footprint)) / (2.0 * texM);
        g += float2(hE - hW, hN - hS) * k;
        float3 wake = max(SAMPLE_TEXTURE2D_LOD(_WakeFoamTex, sampler_WakeFoamTex, wuv, 0.0).rgb, 0.0);
        churn = float3(wake.rg * wf, wake.b);
    }
    g += FL_Bow(w).yz * (1.0 - smoothstep(0.06, 0.35, footprint));
    nWeb = FLSG_Tilt(nWeb, g);
    lWeb = FLSG_Tilt(lWeb, g);
    NormalWS = float3(nWeb.x, nWeb.y, -nWeb.z);
    LowFrequencyNormalWS = float3(lWeb.x, lWeb.y, -lWeb.z);

    float2 cameraXZ = float2(_WorldSpaceCameraPos.x, -_WorldSpaceCameraPos.z);
    float dist = length(w - cameraXZ);
    FLWakeLayers layers = FL_WakeEval(w, churn.x, churn.y, 0.0, uTime, dist, footprint, churn.z, true);
    float wakeOpacity = lerp(0.70, 0.94, saturate(0.65 * layers.youth + 0.35 * layers.foamTexture));
    Foam = layers.foam * wakeOpacity * (1.0 - smoothstep(300.0, 1200.0, dist));
    Smoothness = lerp(_WaterSmoothness, _WaterFoamSmoothness, Foam);
    DeepFoam = layers.air * exp(-3.0 * layers.airDepth) * (1.0 - smoothstep(160.0, 520.0, dist));
#endif
}

#endif
