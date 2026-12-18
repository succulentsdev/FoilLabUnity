// FoilLabSprayFoam.hlsl - samples Resources/FoilLabSprayFoam.png (Tools/SprayFoam/make_spray_foam.py), the tiling
// whitewater detail map shared by BowSheet and ChineSpray. Channels are linear with mean 0.5:
//   r bubble walls (brightness), g lace density (coverage, burst holes), b fine specks, a foam height.
// SprayFoamBinder sets _FoamDetailOn = 1 once the texture is bound; with it 0 every channel returns 0.5 (no change).
#ifndef FOILLAB_SPRAY_FOAM_INCLUDED
#define FOILLAB_SPRAY_FOAM_INCLUDED

TEXTURE2D(_FoamDetail);
SAMPLER(sampler_FoamDetail);
float _FoamDetailOn, _FoamDetailTile, _FoamDetailAmount;

// p is in metres on the surface. A second, rotated and 2.3x larger sample varies the lace density so one tile's
// pattern does not repeat across a 2-3 m sheet.
float4 FL_FoamDetail(float2 p)
{
    float2 uv = p / max(_FoamDetailTile, 0.05);
    float4 a = SAMPLE_TEXTURE2D(_FoamDetail, sampler_FoamDetail, uv);
    float2 uv2 = float2(0.8 * uv.x - 0.6 * uv.y, 0.6 * uv.x + 0.8 * uv.y) * 0.43 + 0.37;
    float4 b = SAMPLE_TEXTURE2D(_FoamDetail, sampler_FoamDetail, uv2);
    float4 d = float4(a.r, 0.65 * a.g + 0.35 * b.g, a.b, 0.7 * a.a + 0.3 * b.a);
    return lerp(0.5, d, saturate(_FoamDetailOn) * _FoamDetailAmount);
}

// Coverage mask with crisp, pixel-antialiased edges along the lace: 1 where g is above the threshold. Threshold
// 0.2 keeps ~90 % of the surface, 0.55 tears it into ~40 % lace. Without the texture it is always 1.
float FL_FoamLace(float g, float threshold)
{
    float w = max(1.5 * fwidth(g), 0.04);
    return lerp(1.0, saturate((g - threshold) / w + 0.5), saturate(_FoamDetailOn));
}

#endif
