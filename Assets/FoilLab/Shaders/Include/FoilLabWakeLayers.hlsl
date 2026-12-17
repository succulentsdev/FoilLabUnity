// FoilLabWakeLayers.hlsl: the physical-wake switch and the wake layer isolator, both set as globals (Shader.SetGlobalFloat / SetGlobalInt),
// never material properties. Both 0 (unset reads 0) leaves every wake expression exactly as it was.
//   _FLPhysicalWake  > 0.5: the spectral wake field is the whole wake. The wake mask's foam and bubbles, the analytic Kelvin
//                    churn and rudder block are dropped, FL_KelvinWhiteWater() is 1, the analytic Kelvin wavelets fade out
//                    where the grid resolves the pattern. The look helpers at the end (FL_PhysWakeCrest, FL_PhysWakeRough2,
//                    FL_PhysFarFade) apply only then.
//   _WakeLayerDebug  0: every layer. N: only layer N of the list below is drawn (the layers that are gated at all).
#ifndef FOILLAB_WAKE_LAYERS_INCLUDED
#define FOILLAB_WAKE_LAYERS_INCLUDED

uniform float _FLPhysicalWake;
uniform int _WakeLayerDebug;

#define FLWL_FIELD_FOAM      1   // _WakeFoamTex R
#define FLWL_FIELD_BUBBLES   2   // _WakeFoamTex G
#define FLWL_MASK_FOAM       3   // wake mask R
#define FLWL_MASK_BUBBLES    4   // wake mask B
#define FLWL_KELVIN_FOAM     5   // Kelvin flecks and churn
#define FLWL_KELVIN_LANE     6   // Kelvin calmed lane
#define FLWL_BOW_BREAKER     7   // bow breaker lace
#define FLWL_HULL_FROTH      8   // near-hull foam and its froth
#define FLWL_CONTACTS        9   // contact blobs and the contact collar
#define FLWL_WHITECAPS      10   // Jacobian whitecaps and trailing foam
#define FLWL_RUDDER         11   // analytic Kelvin rudder block

float FL_WakeLayerKeep(int layer) { return (_WakeLayerDebug == 0 || _WakeLayerDebug == layer) ? 1.0 : 0.0; }
bool FL_PhysicalWake() { return _FLPhysicalWake > 0.5; }

// ---- physical-wake look (Docs/WAKE_LOOK_FIX_PLAN.md). Used only behind FL_PhysicalWake(). ----
uniform float4 _FLWakeBoat;              // xy: the boat's web-frame xz (WakeWaveSimulator.StepSpectral); unset reads 0, never read then

#define FLWL_CREST_STEEP_LO    0.22   // crest steepness kH where the lit crest starts (breaking onset is 0.30, WakeWhiteWater.BreakOnset)
#define FLWL_CREST_STEEP_HI    0.40   // ... and where it is full (Stokes limit 0.44)
#define FLWL_RIPPLE_SLOPE      0.18   // world-fixed ripple slope on churned water (WaterRealistic: two value-noise octaves, 0.35 m and 0.13 m)
#define FLWL_WAKE_ALPHA2       0.09   // (was 0.06) // GGX alpha^2 of a fully agitated wake: rms slope ~0.17 a side (alpha^2 = 2 sigma^2), a little
                                      // above a 15 kt wind sea (Cox-Munk: sigma^2 ~0.021 a side)
#define FLWL_ROUGH_AGIT_LO     0.15   // agitation where the stirred water starts to roughen ...
#define FLWL_ROUGH_AGIT_HI     0.70   // ... and is fully rough (9 kt: full to ~5 m behind the stern, gone by ~26 m)
#define FLWL_PHYS_FOAM_GAIN    0.9    // field foam to cover: 1 - exp(-0.9 f): f 1 -> 0.59, 2 -> 0.83, 0.47 (transom, 9 kt) -> 0.35 (refs: narrow streaks, not a sheet)
#define FLWL_PHYS_AIR_GAIN     0.9    // field bubbles to cover: 1 - exp(-0.9 b): b 0.86 (hull wake, 9 kt) -> 0.54, 2 -> 0.83
#define FLWL_PHYS_ERO          0.5    // the lace's age erosion, halved: the field's foam already decays with FoamLife
#define FLWL_PHYS_CLUMP        0.5    // the lace's clumping into ~11 m patches, halved: it cut 0.4 m trails into pieces
#define FLWL_PHYS_AIR_KEEP     0.75   // bubble layer strength; the field's bubbles carry their own age (BubbleLife), so no youth gate
#define FLWL_FAR_START_M       20.0   // far-wake fade (look): starts this far from the boat ...
#define FLWL_FAR_END_M         55.0   // ... and is complete here, before the window's own round fade (from ~31 m abeam)
#define FLWL_FAR_WIND_KT       12.0   // full fade from this wind; none in calm water, where a wake really does persist
#define FLWL_FAR_PATCH_FREQ    0.08   // 1/m: ~12 m patches fixed in the water, the scale of the wind sea that modulates the crests
#define FLWL_FAR_PATCH_LO      0.25   // patch strength runs 0.25 .. 1.75 (mean 1)

// ---- physical-wake white water as two layers (Docs/WAKE_FOAM_LAYERS_PLAN.md). Used only behind FL_PhysicalWake(). ----
// Layer A, the subsurface bubble cloud: smooth, never white, a lighter turquoise in the water body
#define FLWL_SUB_BUB_K         0.75   // field bubbles (already 1 - exp(-0.9 b)) to cloud; the old FLWL_PHYS_AIR_KEEP
#define FLWL_SUB_FOAM_K        0.5  // field foam counts as entrained air under it: the white water sits on a bubble plume
#define FLWL_SUB_DEPTH_NEW     0.30   // m: fresh bubbles sit just under the surface (light, close to the foam's colour) ...
#define FLWL_SUB_DEPTH_OLD     1.2    // ... old ones deeper (was 0.9, more turquoise), so the water filters them green-blue
#define FLWL_SUB_TINT          float3(0.45, 0.90, 0.85)   // (was 0.62 red: stronger turquoise) bubble light times this: light turquoise, red cut the most (water absorbs red)
// Layer B, the surface lace: two world-space cellular patterns thresholded by the field's foam (dens 0..1)
#define FLWL_WEB_M             0.60   // m: web cells (photos: foam webs 0.3..1 m between the hulls of a Hobie 16 at 8 kt)
#define FLWL_WEB_WARP_M        1.0    // (was 1.7: tighter bends) m: scale of the warp that bends the straight Voronoi edges into veins
#define FLWL_WEB_WARP          0.9    // (was 0.65: more vein-like) warp amplitude, in web cells: enough that the cells stop reading as a honeycomb
#define FLWL_LACE_OPACITY_OLD  0.25   // (was 0.35) aged lace opacity: a translucent film, the water's greens and blues come through (ref: yacht wake interior)
#define FLWL_LACE_FRESH_K      1.0    // (was 1.6: less foam reads fresh white) youth to "fresh": youth above ~0.6 and dense foam read fully white (crest edges, transom churn)
#define FLWL_CLUMP_M          2.2    // m: patches of thick churn vs open water (refs: clumps 1..3 m, not an even net)
#define FLWL_CLUMP_LO          0.05   // density multiplier in the open patches: almost bare water
#define FLWL_CLUMP_HI          1.20   // (was 1.8) ... and in the thick patches: dense white with small holes
#define FLWL_WEB_DENS_LO       0.12   // below this density there are no veins, only specks
#define FLWL_WEB_W_MAX         0.35   // (was 0.7: thin threads, not solid tiles) vein half-width in F2-F1 cell units at dens 1: thick clumps go near-solid, thin ones veins (clumping keeps it off a sheet)
#define FLWL_WEB_PORE          0.50   // micro-bubble pores punched into the web by the speck pattern
#define FLWL_SPECK_M           0.07   // m: micro-bubble speckle cells (centimetre bubbles and clusters)
#define FLWL_SPECK_R           0.30   // speck radius, in speck cells
#define FLWL_SPECK_KEEP        0.55   // share of speck cells alive at full density (the rest stay bare water)
#define FLWL_SPECK_DENS_HI     0.35   // speck survival reaches full here; specks start at dens ~0.01, so they outlast the veins
#define FLWL_SPECK_GAIN        0.85   // specks are a little less opaque than webs (single bubbles, wet)

// A crest is lit only as it nears breaking. For one wave of height H and wavenumber k the curvature at the crest is k^2 H, so
// its steepness kH (= -a/g, the solver's breaking measure) is sqrt(H x curvature). Arguments in metres and 1/m, scale applied.
float FL_PhysWakeCrest(float height, float curvature)
{
    return smoothstep(FLWL_CREST_STEEP_LO, FLWL_CREST_STEEP_HI, sqrt(max(height, 0.0) * max(curvature, 0.0)));
}

// Unresolved roughness of stirred water, as a GGX alpha^2 increment, from the field's agitation (0..1).
float FL_PhysWakeRough2(float agitation)
{
    return FLWL_WAKE_ALPHA2 * smoothstep(FLWL_ROUGH_AGIT_LO, FLWL_ROUGH_AGIT_HI, agitation);
}

// Far wake (look, not physics): the linear field keeps every wave and nothing in it lets the ambient sea scramble them. In a wind
// sea a small boat's wake lines sink into the sea's own slopes within a few lengths and their crests come and go along their
// length; in calm water they persist. distBack: m from the boat; windKt: uWindSpeed; n: 0..1 noise fixed in the water.
float FL_PhysFarFade(float distBack, float windKt, float n)
{
    float sea = saturate(windKt / FLWL_FAR_WIND_KT);
    float far = smoothstep(FLWL_FAR_START_M, FLWL_FAR_END_M, distBack);
    float patches = lerp(1.0, FLWL_FAR_PATCH_LO + 2.0 * (1.0 - FLWL_FAR_PATCH_LO) * n,
                         sea * smoothstep(0.25 * FLWL_FAR_START_M, FLWL_FAR_START_M, distBack));
    return patches * (1.0 - sea * far);
}

#endif
