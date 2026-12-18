#ifndef FOILLAB_WATER_PRESSURE_INCLUDED
#define FOILLAB_WATER_PRESSURE_INCLUDED

#include "FoilLabBow.hlsl"
#include "FoilLabWakeLayers.hlsl"

float uWakeOn, uWakeSize, uWakeHeight;
uniform float2 uWakeOrigin;
TEXTURE2D(uWake); SAMPLER(sampler_uWake);
// the wave-equation wake (WakeWaveSimulator, globals): height (m) and the window
// (xy: web-frame xz of texel (0, 0)'s corner, z: size m (0 = off), w: texel m)
TEXTURE2D(_WakeHeightTex); SAMPLER(sampler_WakeHeightTex);
uniform float4 _WakeGridParams;
uniform float _WakeHeightScale;
bool FL_WaveWakeOn() { return _WakeGridParams.z > 0.0; }
// uv in the window and its fade: the sponge already brings the field to zero at the border, and the round fade inside
// the square means no edge or corner of the window ever reads on the water
float FL_WaveWakeUv(float2 pw, out float2 uv)
{
    uv = (pw - _WakeGridParams.xy) / _WakeGridParams.z;
    float2 e = min(uv, 1.0 - uv);
    float fade = smoothstep(0.0, 0.1, min(e.x, e.y)) * (1.0 - smoothstep(0.36, 0.5, length(uv - 0.5)));
    uv = saturate(uv);
    return fade;
}
TEXTURE2D(_FLLocalState); SAMPLER(sampler_FLLocalState);
float4 _FLLocalGrid; // web-frame corner xz, window width in metres, texel in metres
// WakeDiagnostics.localComposite - 1 (EnvironmentView sets it every frame; unset or 0 = no change). The gain g scales the
// local height and slope; min(g, 1) is how much of the wide wake the local field replaces.
float _FLLocalComposeDelta;

float FL_LocalWakeUv(float2 pw, out float2 uv)
{
    uv = 0.0;
    if (_FLLocalGrid.z <= 0.0) return 0.0;
    uv = (pw - _FLLocalGrid.xy) / _FLLocalGrid.z;
    float2 edge = min(uv, 1.0 - uv);
    return smoothstep(0.0, 0.15, min(edge.x, edge.y));
}

// Wide and local grids are driven by the same displaced volume, so near a hull only one may carry it: the local
// field replaces the wide one from the stem to the wet stern and fades out over a handover length behind it
// (_FLHullSpan: wet length, handover). Beyond that the wide field carries the detached wake alone. Heights and
// slopes use the same partition. The attached analytic lip stays dominant at the spray entry.
// C# mirror: LocalWideHandover.Envelope (keep in step).
float4 _FLHullSpan[3];
float _FLLocalOverlap;   // WakeDiagnostics.oldLocalOverlap: 1 = the older sum (local everywhere), 0 = the partition
float2 FL_LocalHullBlend(float2 pw)
{
    float2 blend = 0.0;
    [loop] for (int h = 0; h < (int)_FLBowCount; ++h)
    {
        float4 pose = _FLBowData[3*h];
        float4 shape = _FLBowData[3*h+1];
        float4 load = _FLBowData[3*h+2];
        float2 span = _FLHullSpan[h].xy;
        float2 delta = pw - pose.xy;
        float aft = -dot(delta, pose.zw);
        float cross = abs(dot(delta, float2(-pose.w, pose.z)));
        float corridor = shape.y + shape.z * max(aft, 0.0) + 2.0 * shape.w;
        float hull = (1.0 - smoothstep(corridor, corridor + 1.5, cross))
            * smoothstep(-2.0, -0.25, aft)
            * (1.0 - smoothstep(max(0.5 * shape.x, span.x), max(shape.x + 3.0, span.x + span.y), aft));
        float lip = shape.x > 0.0 && max(load.x, load.y) > 0.0
            ? (1.0 - smoothstep(shape.y + shape.w, shape.y + 3.0 * shape.w, cross))
            * smoothstep(-2.0 * shape.w, -0.5 * shape.w, aft)
            * (1.0 - smoothstep(load.w, max(load.w + max(0.6, 2.0 * shape.w), 0.73 * shape.x), aft)) : 0.0;
        blend = max(blend, float2(hull, lip));
    }
    return blend;
}

float FL_AttachedPressureLOD(float spacing)
{
    return 1.0 - smoothstep(0.25, 0.8, spacing);
}

float FL_WidePressureLOD(float spacing)
{
    return 1.0 - smoothstep(3.0, 8.0, spacing);
}

// The ocean passes its horizontally displaced web coordinates. The sheet already
// has those coordinates and the ambient sea height from WaveModel.HeightAt.
struct FLPressureMix
{
    float2 localUv;
    float localFade;
    float localWeight;
    float wideWeight;
    float bowWeight;
};

FLPressureMix FL_PressureMix(float2 pointXZ, float spacing, float wakeDebug)
{
    FLPressureMix mix = (FLPressureMix)0;
    mix.wideWeight = 1.0;
    mix.bowWeight = wakeDebug == 0.0 ? FL_AttachedPressureLOD(spacing) : 0.0;
    if (wakeDebug == 1.0) return mix;

    mix.localFade = FL_LocalWakeUv(pointXZ, mix.localUv);
    [branch] if (mix.localFade > 0.0)
    {
        float2 blend = FL_LocalHullBlend(pointXZ);
        float cell = max(0.1, _FLLocalGrid.w);
        float gain = max(0.0, 1.0 + _FLLocalComposeDelta);
        float resolved = mix.localFade * (1.0 - smoothstep(2.0 * cell, 6.0 * cell, spacing));
        float lip = wakeDebug == 0.0 ? blend.y : 0.0;
        float share = resolved * blend.x * (1.0 - lip);
        mix.localWeight = gain * (_FLLocalOverlap > 0.5 ? resolved * (1.0 - lip) : share);
        mix.wideWeight = 1.0 - saturate(gain) * share;
        mix.bowWeight *= 1.0 - saturate(gain) * share;
    }
    return mix;
}

float FL_LegacyPressureHeight(float2 pointXZ, float spacing)
{
    if (uWakeOn <= 0.5 || uWakeSize <= 0.0) return 0.0;
    float2 uv = (pointXZ - uWakeOrigin) / uWakeSize;
    float2 edge = min(uv, 1.0 - uv);
    float height = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, saturate(uv), 0.0).r;
    return height * uWakeHeight * uWakeOn * smoothstep(0.0, 0.15, min(edge.x, edge.y)) * FL_AttachedPressureLOD(spacing);
}

float FL_PressureHeight(float2 pointXZ, float spacing, float wakeDebug)
{
    FLPressureMix mix = FL_PressureMix(pointXZ, spacing, wakeDebug);
    float height = 0.0;
    [branch] if (mix.localWeight > 0.0)
        height += mix.localWeight * SAMPLE_TEXTURE2D_LOD(_FLLocalState, sampler_FLLocalState, mix.localUv, 0.0).r;
    if (wakeDebug != 1.0)
    {
        if (FL_WaveWakeOn())
        {
            float2 uv;
            float fade = FL_WaveWakeUv(pointXZ, uv);
            [branch] if (fade > 0.0)
                height += SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, uv, 0.0).r
                    * _WakeHeightScale * fade * FL_WidePressureLOD(spacing) * mix.wideWeight;
        }
        else height += FL_LegacyPressureHeight(pointXZ, spacing);
    }
    [branch] if (mix.bowWeight > 0.0 && !FL_PhysicalWake())   // physical wake: the field already holds the bow and stern waves
        height += mix.bowWeight * (FL_Bow(pointXZ).x + FL_Collar(pointXZ).x);
    return height;
}
#endif
