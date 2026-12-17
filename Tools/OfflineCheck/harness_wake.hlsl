// Offline harness: pulls in the wake includes exactly as WaterRealistic.shader does and calls the two entry points.
// Run: check-hlsl.ps1 -File harness_wake.hlsl -Entry main -Target ps_5_0 -Prelude unity_stubs.hlsl
// Anything the real shader declares before these includes (and the includes rely on) goes here.
uniform float4 _WakeGridParams;   // the water declares it (FoilLabWaterPressure.hlsl) before FoilLabKelvin.hlsl
#include "Assets/FoilLab/Shaders/Include/FoilLabWakeLayers.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabWake.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabKelvin.hlsl"

float4 main(float4 sv : SV_Position) : SV_Target
{
    float2 p = sv.xy * 0.05;
    FLKelvin k = FL_Kelvin(p, float2(0.1, 0.0), 3.0, 0.02);
    FLWakeLayers w = FL_WakeEvalDir(p, k.foam, k.air, k.air, 3.0, 10.0, 0.02, -1.0, true, k.track);
    FLWakeLayers w2 = FL_WakeEvalDirO(p, k.foam, k.air, 0.0, 3.0, 10.0, 0.02, 0.6, false, k.track, float2(0.3, -0.2), 0.01, 0.02);
    w.foam += w2.foam + w2.air + w2.airDepth + w2.foamTexture + FLW_Cell(p).x;
    float2 f = FL_HullFroth(p, k.foam, k.track, 3.0, 0.02);
    float keep = FL_WakeLayerKeep(3) + (FL_PhysicalWake() ? 1.0 : 0.0) + FL_KelvinWhiteWater();
    float phys = FL_PhysWakeCrest(0.05, 2.0) + FL_PhysWakeRough2(0.5) + FL_PhysFarFade(30.0, 15.0, 0.5) + _FLWakeBoat.x;
    return float4(k.slope + f, k.height + k.lane + k.slick, w.foam + w.air + w.airDepth + w.foamTexture + w.youth + k.foam + k.air + keep + phys);
}
