// FoilLabBoatSurface.hlsl — the shared bits of FoilLab/BoatLit and FoilLab/BoatSail that tie them into HDRP's screen-space
// passes, plus BoatLit's procedural detail maps (BoatMaterialDetails.cs builds and assigns them).
//   - FL_ScreenAO: HDRP's SSAO for this pixel, read as HDRP's own forward materials read it (GetScreenSpaceDiffuseOcclusion):
//     the texture holds 1 - AO, and is black (no occlusion) when SSAO is off or the camera is a capture camera.
//   - FL_WriteNormalBuffer: the depth prepass's colour target is HDRP's normal buffer (forward rendering), which SSAO reads; a pass
//     that leaves it unwritten hands SSAO garbage normals.
//   - FL_DetailTriplanar / FL_DetailPlanar: the 256² tileable detail maps (RG height slope, B roughness offset, all 0.5-centred;
//     A cavity, 1 = open), laid out in metres on the object so the grain stays on the boat as it moves.
#ifndef FOILLAB_BOAT_SURFACE_INCLUDED
#define FOILLAB_BOAT_SURFACE_INCLUDED

#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/NormalBuffer.hlsl"

// x: indirect (ambient) occlusion, y: direct occlusion (HDRP's directLightingStrength), both 1 = open
float2 FL_ScreenAO(float4 positionCS)
{
    float ao = 1.0 - LOAD_TEXTURE2D_X(_AmbientOcclusionTexture, uint2(positionCS.xy)).x;
    return float2(ao, lerp(1.0, ao, _AmbientOcclusionParam.w));
}

void FL_WriteNormalBuffer(float3 normalWS, float perceptualRoughness, out float4 outNormalBuffer)
{
    NormalData nd;
    nd.normalWS = normalize(normalWS);
    nd.perceptualRoughness = saturate(perceptualRoughness);
    EncodeIntoNormalBuffer(nd, outNormalBuffer);
}

// HDRP's contact shadows for the sun (the first contact-shadow light, mask bit 0): 1 = lit. The buffer is a 1x1 black / unbound texture when
// contact shadows are off or the camera is a capture camera (StripForCapture), which reads as 'no occluder', so the fallback is 1.
// Applied to the direct sun term only (via FL_DirectOcclusion); sky, reflections and fill stay unshadowed.
float FL_SunContactShadow(float4 positionCS)
{
    uint packed = LOAD_TEXTURE2D_X(_ContactShadowTexture, uint2(positionCS.xy)).x;
    float fade = float(packed >> 24) / 255.0;   // CONTACT_SHADOW_MASK_BITS = 24, 8 fade bits (LightLoopDef.hlsl UnpackContactShadowData)
    return 1.0 - ((packed & 1u) != 0u ? fade * _ContactShadowOpacity : 0.0);
}

struct FLDetail
{
    float3 slopeOS;   // height gradient (object space, already tangent to the surface), × strength
    float rough;      // roughness offset, -1..1 (× amplitude by the caller)
    float cavity;     // 1 open, < 1 in grooves / between tows
};

float4 FL_DetailFetch(TEXTURE2D_PARAM(tex, smp), float2 uv) { return SAMPLE_TEXTURE2D(tex, smp, uv) * 2.0 - 1.0; }

// Triplanar in (scaled) object space, the slopes carried onto the surface as a gradient (UDN-style), blend sharpened by the normal.
FLDetail FL_DetailTriplanar(TEXTURE2D_PARAM(tex, smp), float3 p, float3 nOS, float tilesPerM)
{
    float3 w = pow(abs(nOS), 4.0); w /= max(w.x + w.y + w.z, 1e-5);
    p *= tilesPerM;
    float4 x = FL_DetailFetch(TEXTURE2D_ARGS(tex, smp), p.zy);
    float4 y = FL_DetailFetch(TEXTURE2D_ARGS(tex, smp), p.xz + 0.37);
    float4 z = FL_DetailFetch(TEXTURE2D_ARGS(tex, smp), p.xy + 0.71);
    FLDetail d;
    d.slopeOS = float3(0.0, x.y, x.x) * w.x + float3(y.x, 0.0, y.y) * w.y + float3(z.x, z.y, 0.0) * w.z;
    d.rough = x.z * w.x + y.z * w.y + z.z * w.z;
    d.cavity = 0.5 + 0.5 * (x.w * w.x + y.w * w.y + z.w * w.z);
    return d;
}

// One projection in the object's x-y plane (the sails lie in their node's x-y plane).
FLDetail FL_DetailPlanar(TEXTURE2D_PARAM(tex, smp), float2 p, float tilesPerM)
{
    float4 s = FL_DetailFetch(TEXTURE2D_ARGS(tex, smp), p * tilesPerM);
    FLDetail d;
    d.slopeOS = float3(s.x, s.y, 0.0);
    d.rough = s.z;
    d.cavity = 0.5 + 0.5 * s.w;
    return d;
}

float3 FL_ObjectScale()
{
    float3x3 m = (float3x3)FL_MATRIX_M_ABS;
    return max(float3(length(float3(m[0][0], m[1][0], m[2][0])), length(float3(m[0][1], m[1][1], m[2][1])), length(float3(m[0][2], m[1][2], m[2][2]))), 1e-5);
}

// Tilt the world normal n by the detail's slope, given in scaled object space (object position × FL_ObjectScale, so metres);
// strength = the slope a texel value of 1 stands for. M = R·S, so the rotation alone is M·(g / S).
float3 FL_DetailBend(float3 n, float3 slopeOS, float strength)
{
    float3 g = mul((float3x3)FL_MATRIX_M_ABS, slopeOS / FL_ObjectScale());
    g -= dot(g, n) * n;
    return normalize(n - strength * g);
}

#endif // FOILLAB_BOAT_SURFACE_INCLUDED
