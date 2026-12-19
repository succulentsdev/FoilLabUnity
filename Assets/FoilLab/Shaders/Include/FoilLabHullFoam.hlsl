// FoilLabHullFoam.hlsl: bubbly whitewater on the water surface against the hull and trailing aft along it, so the
// airborne bow / chine spray sits on foam instead of clean water. Needs FoilLabBow.hlsl first (_FLBowCount, _FLBowData).
// Mask: per wet hull, in the hull frame (aft = metres behind the stem, across = metres off the centreline) a band from the
// hull side out to the bow ridge's crest line (the same ridge FL_Bow builds, plus a margin that grows with aft distance),
// full from the stem to the end of the wet length, fading out over the last third. The texture (FoilLabSprayFoam: R bubble
// walls, G lace coverage, B fine specks, A foam height) cuts holes in the band and gives it brightness. The pattern is
// laid in the hull frame and scrolled aft at the water's relative speed, so it streams with the flow.
// Optional: _FLHullFoamP.x = 0 (texture missing / feature off) returns zero, so the shader stays neutral.
#ifndef FOILLAB_HULL_FOAM_INCLUDED
#define FOILLAB_HULL_FOAM_INCLUDED

#ifndef FOILLAB_WATER_PRESSURE_INCLUDED
float4 _FLHullSpan[3];   // x: wet length (m)
#endif
float4 _FLHullFoamP;     // x: on, y: speed gate 0..1, z: flow phase (metres the water has streamed past the hull), w: tile metres
TEXTURE2D(_FoilLabSprayFoam); SAMPLER(sampler_FoilLabSprayFoam);

struct FLHullFoam
{
    float cover;     // 0..1 foam coverage (crisp, lace cut by the texture)
    float albedo;    // 0..1 brightness from the bubble walls
    float sparkle;   // fine specks
    float height;    // foam height 0..1 (for relief), already masked by cover
};

float2 FLHF_Rot(float2 p, float a) { float s = sin(a), c = cos(a); return float2(c * p.x - s * p.y, s * p.x + c * p.y); }

float4 FLHF_Tex(float2 q, float footprint)
{
    float tile = max(_FLHullFoamP.w, 0.1);
    // texel is tile/2048 m; sample the mip whose texel matches the pixel footprint, so far foam averages to its mean
    float lod = max(0.0, log2(max(footprint, 1e-4) * 2048.0 / tile));
    return SAMPLE_TEXTURE2D_LOD(_FoilLabSprayFoam, sampler_FoilLabSprayFoam, q / tile, lod);
}

FLHullFoam FL_HullFoam(float2 pw, float footprint)
{
    FLHullFoam r; r.cover = 0.0; r.albedo = 0.0; r.sparkle = 0.0; r.height = 0.0;
    [branch] if (_FLHullFoamP.x < 0.5 || _FLHullFoamP.y <= 0.001) return r;
    float gate = _FLHullFoamP.y;
    [loop] for (int h = 0; h < (int)_FLBowCount && h < 3; ++h)
    {
        float4 pose = _FLBowData[3*h];
        float4 shape = _FLBowData[3*h+1];
        float2 delta = pw - pose.xy;
        float2 rightDir = float2(-pose.w, pose.z);
        float aft = -dot(delta, pose.zw);
        float across = dot(delta, rightDir);
        float runM = shape.x, beam = shape.y, spread = shape.z, width = max(shape.w, 0.05);
        float wet = max(_FLHullSpan[h].x, runM);
        [branch] if (wet <= 0.2 || aft <= -width || aft >= wet * 3.6 + 2.0 || abs(across) > beam + spread * runM + 6.0 * width + 1.0) continue;

        // the bow ridge's crest line (FL_Bow's offset), carried on along the hull as a gently opening V
        float aftP = max(aft, 0.0);
        float station = _FLBowData[3*h+2].w;
        float rr = max(runM, 0.5);
        float freeRun = max(0.0, aftP - station);
        float crest = beam * (1.0 - exp(-4.0 * aftP / rr)) + spread * freeRun * (freeRun / max(aftP, 1e-4));
        float grow = saturate(aftP / max(wet, 0.5));
        // behind the hull the band becomes a trail: it keeps spreading and opens into lace out to ~3.5 wet lengths
        float trail = saturate((aftP - wet) / max(2.5 * wet, 0.5));
        // inner edge hidden by the hull; outer edge: crest + margin that widens aft (turbulent wake spreads)
        // narrow: about the ridge plus a modest margin that opens aft (was wide enough to sheet the whole water between hulls)
        float outer = max(0.85 * crest, 0.3 * beam) + width * (0.25 + 0.7 * grow + 2.2 * trail);
        float inner = 0.25 * beam;
        float d = abs(across);
        float band = 1.0 - smoothstep(outer - 0.9 * width * (0.6 + grow), outer + 0.25 * width, d);
        band *= smoothstep(inner - 0.1, inner + 0.15, d + 0.2 * beam);   // keep clear of the hull axis
        float alongFade = smoothstep(-0.5 * width, 0.4 * width, aft) * (1.0 - smoothstep(0.7, 1.0, aftP / max(3.5 * wet, 0.5)));
        // dense against the hull, thinning toward the band's outer edge and aft
        float outward = saturate((d - inner) / max(outer - inner, 0.05));
        float D = band * alongFade * gate * lerp(0.75 + 0.25 * saturate(_FLBowData[3*h+2].z), 1.0, 0.5)
                * lerp(1.0, 0.4, outward) * lerp(1.0, 0.6, grow) * lerp(1.0, 0.55, trail);
        [branch] if (D <= 0.01) continue;

        // hull frame, streaming aft: the water passes the hull at ~ the boat's speed; the pattern is carried with it
        float2 hf = float2(aft - _FLHullFoamP.z, across);
        float4 t1 = FLHF_Tex(FLHF_Rot(hf, 0.37), footprint);
        float4 t2 = FLHF_Tex(FLHF_Rot(hf, -0.83) * 2.7 + float2(0.31, 0.77), footprint * 2.7);
        // coarse lace sets the clumps, the fine scale breaks their edges (both mean 0.5)
        // the fine scale leads, so the coarse lace cells do not read as a cracked-ice net
        float lace = 0.45 * t1.g + 0.55 * t2.g;
        float bubble = 0.4 * t1.r + 0.6 * t2.r;
        float speck = 0.5 * t1.b + 0.5 * t2.b;
        float hgt = 0.6 * t1.a + 0.4 * t2.a;
        // dense at the hull, lacier out at the edge; never fully opaque so water shows through the pinholes
        float aa = 0.06 + clamp(footprint * 2.0, 0.0, 0.2);
        float thr = lerp(0.74, 0.44, saturate(D)) + 0.08 * trail;   // dense band: lower threshold; open lace elsewhere
        float cover = smoothstep(thr - aa, thr + aa, lace * 0.6 + D * 0.5 - 0.05) * saturate(D * 1.2) * 0.85;
        cover *= lerp(0.80, 1.0, smoothstep(0.35, 0.6, speck));
        r.cover = max(r.cover, cover);
        r.albedo = max(r.albedo, cover * saturate(0.7 + (bubble - 0.5) * 0.9));
        r.sparkle = max(r.sparkle, cover * saturate((speck - 0.5) * 3.0));
        r.height = max(r.height, cover * saturate(hgt));
    }
    return r;
}

#endif
