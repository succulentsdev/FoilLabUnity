// Offline harness for Include/FoilLabHullFoam.hlsl. Run: check-hlsl.ps1 -File harness_hullfoam.hlsl -Entry main -Target ps_5_0
#include "Assets/FoilLab/Shaders/Include/FoilLabBow.hlsl"
#include "Assets/FoilLab/Shaders/Include/FoilLabHullFoam.hlsl"

float4 main(float4 sv : SV_Position) : SV_Target
{
    FLHullFoam f = FL_HullFoam(sv.xy * 0.05, 0.02);
    return float4(f.cover, f.albedo, f.sparkle, f.height);
}
