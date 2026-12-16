// FoilLabClothTex.hlsl — real sail-fabric texture (Resources/SailCloth/cloth-*.png: RG tangent normal (OpenGL), B height, A ambient occlusion) laid
// on a sail in metres, with depth: a derivative-built tangent frame, a one-step parallax offset by the weave height (threads stand proud of the
// gaps), the fabric's normal on the shading normal, and its cavity occlusion. P = x tiles per m (0 = off), y normal strength, z occlusion strength, w relief depth (m).
#ifndef FL_CLOTH_TEX_INCLUDED
#define FL_CLOTH_TEX_INCLUDED

// puv: the sail's plane in metres; n: the shading normal facing the viewer; returns the occlusion (1 = open) and the height (0..1) after parallax.
void FL_ClothTex(TEXTURE2D_PARAM(tex, smp), float2 plane, float3 positionWS, float3 viewWS, float4 P, inout float3 n, out float occ, out float hgt)
{
    occ = 1.0; hgt = 0.5;
    if (P.x <= 0.0) return;
    float2 uv = plane * P.x;
    float3 dp1 = ddx(positionWS), dp2 = ddy(positionWS);
    float2 du1 = ddx(uv), du2 = ddy(uv);
    float3 p2 = cross(dp2, n), p1 = cross(n, dp1);
    float3 T = p2 * du1.x + p1 * du2.x, B = p2 * du1.y + p1 * du2.y;
    float inv = rsqrt(max(max(dot(T, T), dot(B, B)), 1e-20));
    T *= inv; B *= inv;
    // parallax: the eye's lean over the surface (tangent space) shifts the lookup by the height above the base
    float3 V = float3(dot(viewWS, normalize(T)), dot(viewWS, normalize(B)), dot(viewWS, n));
    float h0 = SAMPLE_TEXTURE2D(tex, smp, uv).b;
    uv -= V.xy / max(V.z, 0.25) * ((h0 - 0.5) * P.w * P.x);
    float4 c = SAMPLE_TEXTURE2D(tex, smp, uv);
    float2 nt = (c.rg * 2.0 - 1.0) * P.y;
    float nz = sqrt(saturate(1.0 - dot(nt, nt)));
    float3 Tn = normalize(T), Bn = normalize(B);
    n = normalize(Tn * nt.x + Bn * nt.y + n * nz);
    occ = lerp(1.0, c.a, P.z);
    hgt = c.b;
}
#endif
