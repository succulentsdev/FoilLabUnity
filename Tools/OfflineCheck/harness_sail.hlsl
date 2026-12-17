// Offline harness for FoilLabSailLoad.hlsl: the vertex entry every BoatLit pass calls and the lit pass's relief.
// Run: check-hlsl.ps1 -File Tools\OfflineCheck\harness_sail.hlsl -Entry vsmain -Target vs_5_0
//      check-hlsl.ps1 -File Tools\OfflineCheck\harness_sail.hlsl -Entry psmain -Target ps_5_0 -Defines FL_SAILLOAD_FRAGMENT
#include "Assets/FoilLab/Shaders/Include/FoilLabSailLoad.hlsl"

struct VIn { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; };

float4 vsmain(VIn IN, out float3 n : TEXCOORD0) : SV_Position
{
    float3 prev = FL_SailLoadPrevious(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
    FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
    n = IN.normalOS + prev;
    return float4(IN.positionOS, 1.0);
}

#ifdef FL_SAILLOAD_FRAGMENT
float4 psmain(float4 sv : SV_Position, float2 uv : TEXCOORD0, bool front : SV_IsFrontFace) : SV_Target
{
    return FL_SailLoadRelief(uv, front).xxxx;
}
#endif
