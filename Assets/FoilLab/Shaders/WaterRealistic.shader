// WaterRealistic.shader — a clean, physically-motivated HDRP (forward, hand-written) water surface that is a DROP-IN for FoilLab/Water.
//
// Physics sync: the vertex stage evaluates Include/FoilLabGerstner.hlsl, the one GPU copy of WaveModel: for the Sea spectrum
// SeaField's swell + wind-sea slots with per-band shore damping and shoaling (uniforms from SeaField.FillGpu, the shelter grid
// from WaveFieldUpload), so the boat and foils ride exactly the surface that is drawn (GerstnerGpuParityTests holds the two
// within 2 cm). The normal-only detail band, cat's-paws and the boat's own wake (_FL_WAKE) shade and decorate the surface but
// are not part of that sync: the detail band never displaces it, and the wake is the boat's own disturbance.
//
// Look: Beer-Lambert absorption from the scene depth, Schlick Fresnel with probe + planar reflections, GGX sun glints,
// backlit crest subsurface scatter, Jacobian whitecaps, depth-intersection foam, two scrolling world-space detail
// layers that fade with pixel footprint (no horizon shimmer), fog blended horizon.
// Output is tone-mapped in-shader (uTM / uAtmExposure) exactly like the rest of this project's materials, because the
// URP Volume tonemapper is deliberately None here. Needs Depth Texture + Opaque Texture on the URP asset (already on).
Shader "FoilLab/WaterRealistic"
{
    Properties
    {
        [Header(Colour and depth)]
        _ShallowColor ("Shallow tint", Color) = (0.12, 0.62, 0.58, 1)
        _DeepColor ("Deep tint", Color) = (0.008, 0.07, 0.115, 1)
        _Clarity ("Clarity (m): bigger = clearer", Range(0.5, 40)) = 7
        _AbsorbRGB ("Absorption RGB (per m at clarity 1)", Vector) = (1.6, 0.32, 0.2, 0)
        _Turbidity ("Turbidity: extinction per m on every colour (murky bay ~1.8, clear lake ~0.3)", Range(0, 4)) = 0.9
        _RefractStrength ("Refraction strength", Range(0, 0.25)) = 0.07

        [Header(Reflection and glint)]
        _ReflStrength ("Reflection strength", Range(0, 1.5)) = 1
        _GlintSharpness ("Sun glint sharpness", Range(0, 1)) = 0.8
        _GlintIntensity ("Sun glint intensity", Range(0, 8)) = 1.6

        [Header(Subsurface scattering)]
        _SSSColor ("SSS colour", Color) = (0.02, 0.62, 0.45, 1)
        _SSSIntensity ("SSS intensity", Range(0, 4)) = 1.2
        _SSSPower ("SSS lobe tightness", Range(1, 12)) = 4

        [Header(Fresnel)]
        _FresnelF0 ("Schlick F0", Range(0.01, 0.08)) = 0.02
        _FresnelPower ("Schlick exponent", Range(2, 8)) = 5
        _ArtFresnelFloor ("Art: Fresnel floor (reflectivity looking straight down; 0 = off)", Range(0, 0.25)) = 0.13
        _ArtFresnelPower ("Art: Fresnel exponent for the art floor curve (lower = reflective sooner)", Range(1.5, 6)) = 3.5
        _SunSheenStrength ("Art: broad sun-tinted wave sheen (0 = off)", Range(0, 3)) = 1
        _DeepWaterDesat ("Art: deepen + desaturate the water body (0 = off)", Range(0, 1)) = 0.35
        _SkyHorizonBias ("Art: pull the sky reflection toward the horizon glow (0 = off)", Range(0, 1)) = 0.4

        [Header(Micro detail)]
        _DetailStrength ("Detail normal strength", Range(0, 2)) = 0.7
        _DetailScale ("Detail scale", Range(0.2, 4)) = 1
        _DetailFadeDist ("Detail fade distance (m): crisp ripples end here, macro normals take over", Range(40, 2000)) = 120
        _CapillaryStrength ("Capillary ripples (grow with the wind)", Range(0, 2)) = 1
        _SubPixelRough ("Sub-pixel wave roughness", Range(0, 2)) = 1
        _SpecularAA ("Specular AA: ripple normal variance widens the sun glint (0 = off)", Range(0, 2)) = 1
        _HiddenFacetFix ("Hidden ripple facets: no full-mirror pixels where a ripple faces away (0 = off)", Range(0, 1)) = 1
        _FoldSafe ("Folding crests: no upside-down normals where a choppy crest folds over (0 = off)", Range(0, 1)) = 1
        [Header(LEAN statistics and real ripple cascades)]
        _LeanK ("LEAN slope statistics: anisotropic roughness measured from the cascades (0 = old isotropic estimate)", Range(0, 1)) = 1
        _LeanGlitter ("Anisotropic Gaussian sun glitter with Smith masking (0 = GGX glint)", Range(0, 1)) = 1
        _LeanUnres ("Unresolved capillary slope variance per axis", Range(0, 0.01)) = 0.0024
        _ReflTilt ("Grazing-angle reflection tilt toward the viewer (0 = off)", Range(0, 2)) = 1
        _RealDetail ("Real ripple cascades replace the procedural ripple layers (0 = procedural only)", Range(0, 1)) = 1
        _FoamStreak ("Aging foam stretches into wind streaks (0 = off)", Range(0, 2)) = 1
        _DistRough ("Distance roughness: far water diffuses into wind-swept sheen", Range(0, 2)) = 1
        _GrazeReflect ("Grazing-angle Fresnel scale (1 = textbook Schlick)", Range(0.2, 1)) = 0.6
        _TroughShade ("Trough body shade", Range(0.4, 1)) = 0.78

        [Header(Sailing texture and whitecaps)]
        _WVCapStrength ("Capillary ripple strength", Range(0, 3)) = 1
        _WVCapTiling ("Capillary tiling (features per metre)", Range(0.3, 3)) = 1.2
        _WVCapScroll ("Capillary scroll speed (m/s)", Range(0, 3)) = 0.6
        _WVCapFade ("Capillary fade distance (m)", Range(40, 300)) = 110
        _WVPawStrength ("Cat's-paw strength", Range(0, 2)) = 1
        _WVPawScale ("Cat's-paw scale (m)", Range(15, 80)) = 40
        _WVMinSmooth ("Smoothness inside gust patches", Range(0.5, 1)) = 0.78
        _WVMaxSmooth ("Smoothness in lulls", Range(0.5, 1)) = 0.92
        _WVSSSInt ("Crest backlit SSS intensity", Range(0, 6)) = 1.5
        _WVSSSPow ("Crest backlit SSS power", Range(1, 8)) = 3
        _WVSSSColor ("Crest SSS colour", Color) = (0.055, 0.353, 0.345, 1)
        _SkySSSInt ("Sky-lit crest scatter (any view direction)", Range(0, 4)) = 1.2
        _AwaySunReflCut ("Down-sun sky reflection cut", Range(0, 0.7)) = 0.4
        _AwaySunBodyLift ("Off-sun emerald body lift", Range(0, 4)) = 1.5
        _AwaySunFaceContrast ("Down-sun wave-face light contrast", Range(0, 1)) = 0.6
        _AwaySunSheen ("Down-sun sheen: 0 = white haze (old), 1 = water-coloured teal", Range(0, 1)) = 1
        _WVCapThr ("Whitecap threshold (σ of crest compression)", Range(0.5, 5)) = 1.8
        _WVCapCoverage ("Whitecap breakup coverage (0 sparse, 1 nearly all over-threshold crests)", Range(0, 1)) = 0.5
        _WVStreakLen ("Trailing foam streak length (x downwind)", Range(1, 12)) = 4
        _WVCapDebug ("Whitecap debug (0 off, 1 sigma heatmap, 2 final mask)", Range(0, 2)) = 0
        _WVWindCouple ("Micro-detail follows wind (0 = independent)", Range(0, 1)) = 0.25
        _WVSpecAA ("Specular AA / slope-variance roughness", Range(0, 2)) = 1
        _WVRoughFloor ("Distance roughness floor", Range(0, 0.01)) = 0.0035
        _WVTurbidity ("Water body turbidity multiplier (1 = current look)", Range(0.2, 3)) = 1
        _WVBreakScale ("Whitecap breakup scale (m)", Range(10, 120)) = 35
        _WVLaceContrast ("Whitecap lace contrast", Range(1, 8)) = 3
        _WVCapSmooth ("Whitecap smoothness", Range(0.1, 0.4)) = 0.22
        _WVTrailOpacity ("Trailing aerated foam opacity", Range(0, 0.6)) = 0.35

        [Header(Foam)]
        _FoamColor ("Foam colour", Color) = (0.93, 0.96, 0.97, 1)
        _FoamThreshold ("Whitecap threshold", Range(0, 1)) = 0.38
        _FoamSoftness ("Whitecap softness", Range(0.02, 0.5)) = 0.2
        _FoamAmount ("Foam amount", Range(0, 3)) = 1
        _FoamDepth ("Intersection foam depth (m)", Range(0.05, 2)) = 0.45
        _WhitecapOnsetKt ("Whitecaps start (kt)", Range(0, 20)) = 9
        _ShoreFoam ("Shore break foam", Range(0, 2)) = 1
        _StreakAmount ("Wind streaks (open ocean)", Range(0, 2)) = 0
        _CatsPaws ("Cat's-paws and gust patches", Range(0, 2)) = 1
        _SeaDetail ("Sea detail band strength", Range(0, 2)) = 1
        _WakeFoam ("Wake, bow wave and foil foam (GPU wake field)", Range(0, 3)) = 1.2
        _WakeAirStrength ("Wake bubble strength", Range(0, 1)) = 0.35
        [Enum(Composite,0,Off,1,Bubbles,2,Foam,3,Field,4)] _WakeDebug ("Wake comparison", Float) = 0
        [Enum(Off,0,Coverage,1,Youth,2,Bubbles,3,Age,4)] _WakeMaskDebug ("Wake mask channel", Float) = 0
        _ContactFoam ("Foam collar where hulls and foils pierce the surface", Range(0, 3)) = 1

        [Header(Output)]
        [Toggle] _ToneMap ("Tone-map in shader (project default)", Float) = 1
        _Brightness ("Brightness", Range(0.3, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FoilLabWaterRealistic"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            // UsePass shares this pass with Water. Select the live wake via grid uniforms.
            #pragma multi_compile_local _ _FL_REFR
            #pragma multi_compile_local _ _FL_PLANAR

            #include "Include/FoilLabSun.hlsl"
            #include "Include/FoilLabWaterPressure.hlsl"
            #if defined(_FL_REFR)
            #endif

            // ---- artist properties ------------------------------------------------------------------------------
            float4 _ShallowColor, _DeepColor, _AbsorbRGB, _SSSColor, _FoamColor;
            float _Clarity, _RefractStrength, _ReflStrength, _GlintSharpness, _GlintIntensity, _SSSIntensity;
            float _SSSPower, _FresnelF0, _FresnelPower, _DistRough, _GrazeReflect;
            float _ArtFresnelFloor, _ArtFresnelPower, _SunSheenStrength, _DeepWaterDesat, _SkyHorizonBias;
            float _DetailStrength, _DetailScale, _DetailFadeDist, _SubPixelRough, _TroughShade, _SpecularAA, _HiddenFacetFix, _FoldSafe;
            float _LeanK, _LeanGlitter, _LeanUnres, _ReflTilt, _RealDetail, _FoamStreak;
            float _FoamThreshold, _FoamSoftness, _FoamAmount, _FoamDepth, _ToneMap, _Brightness;
            float _WhitecapOnsetKt, _ShoreFoam, _StreakAmount, _CatsPaws, _SeaDetail;
            float _FlShoreFoamCut;   // global, per lake (ShoreBoulders): thins shore-side foam so the shoreline rock reads; 0 = unchanged
            float _Turbidity, _CapillaryStrength, _WakeFoam, _ContactFoam;
            float _WakeAirStrength, _WakeDebug, _WakeMaskDebug;
            float _WVCapStrength, _WVCapTiling, _WVCapScroll, _WVCapFade, _WVPawStrength, _WVPawScale, _WVMinSmooth, _WVMaxSmooth;
            float _WVSSSInt, _WVSSSPow, _WVCapThr, _WVBreakScale, _WVLaceContrast, _WVCapSmooth, _WVTrailOpacity;
            float _WVCapCoverage, _WVStreakLen, _WVCapDebug, _WVWindCouple, _WVSpecAA, _WVRoughFloor, _WVTurbidity;
            float4 _WVSSSColor;
            float _SkySSSInt, _AwaySunReflCut, _AwaySunFaceContrast, _AwaySunBodyLift, _AwaySunSheen;
            float4 _FLWakeHandover;    // global from WakeParticleView: x,y = trail-age span where baked grains hand the trail back to this lace, z = on
            float _WakeParticleMode;   // global (Shader.SetGlobalFloat), not a material property: 0/unset = legacy surface foam, 1 = wake particles carry the white foam

            // ---- uniforms the existing C# drivers already feed (same names as FoilLab/Water) ---------------------
            #include "Include/FoilLabGerstner.hlsl"   // uWaveA / uWaveB / uTime / uGridOffset, FL_WaveDisp, FL_WaveAtten
            #define FL_FOLD_SAFE_K _FoldSafe              // the "Folding crests" slider (FL_FoldSafeNormal)
            #define FL_LEAN_K _LeanK                      // the "LEAN slope statistics" slider (FL_FftShadeLean)
            #include "Include/FoilLabFft.hlsl"        // uFft, the spectral ocean's grids (FftOceanUpload), FL_FftDisp / FL_FftShade
            #include "Include/FoilLabWakeLayers.hlsl" // _FLPhysicalWake / _WakeLayerDebug globals, FL_PhysicalWake, FL_WakeLayerKeep
            #include "Include/FoilLabWake.hlsl"       // the trailing wake's two layers: world-space foam over submerged bubbles
            #include "Include/FoilLabKelvin.hlsl"     // the slow hull's wake: Kelvin wavelets, the calmed lane, foam flecks
            #include "Include/FoilLabHullFoam.hlsl"   // FL_HullFoam: textured whitewater along each wet hull (HullFoamBinder)
            uniform float2 uWindDir;
            uniform float uWindSpeed;    // knots
            uniform float uCrest;
            uniform float uFoldRms;      // rms of crest compression (1-J) for the current sea (set per material by C#); <= 0 = unset
            uniform float uCamUnder;
            uniform float uTM, uAtmExposure;
            uniform float uAtmEnvOn, uReflClamp;
            uniform float3 uAtmHor, uAtmZen;
            uniform float uPlanarOn, uPlanarStr;
            uniform float4x4 uPlanarMat;
            uniform float4 uLkRefl2;     // (.x,.y) planar fade distances
            uniform float uWakeTexel;
            uniform float4 uContacts[10];   // WaterUniformDriver.NC: hull / strut contact blobs (x, z web frame, radius, strength)
            uniform float4 uBoatFwd;        // xy: the boat's forward (web xz; EnvironmentView): the way hull froth is drawn out
            TEXTURE2D(_WakeFoamTex); SAMPLER(sampler_WakeFoamTex);

            float FL_LocalWakeSlope(float2 uv, float2 stepUV, float stepM)
            {
                float e = SAMPLE_TEXTURE2D_LOD(_FLLocalState, sampler_FLLocalState, saturate(uv + stepUV), 0.0).r;
                float w = SAMPLE_TEXTURE2D_LOD(_FLLocalState, sampler_FLLocalState, saturate(uv - stepUV), 0.0).r;
                return (e - w) / (2.0 * stepM);
            }

            TEXTURE2D(uPlanarTex); SAMPLER(sampler_uPlanarTex);
            // Catmull-Rom bicubic read of the wake field (5 bilinear taps). Plain bilinear is only C0: the slope taken from it is
            // constant per texel, which drew square blocks in the sun glints beside the hull, and its foam edge stair-stepped.
            float4 WakeBicubic(float2 uv)
            {
                float2 sz = rcp(uWakeTexel).xx, t = uv * sz, c = floor(t - 0.5) + 0.5, f = t - c;
                float2 f2 = f * f, f3 = f2 * f;
                float2 w0 = -0.5 * f3 + f2 - 0.5 * f, w1 = 1.5 * f3 - 2.5 * f2 + 1.0, w3 = 0.5 * f3 - 0.5 * f2, w2 = 1.0 - w0 - w1 - w3;
                float2 s12 = w1 + w2, o12 = w2 / s12, i = 1.0 / sz;
                float2 t0 = (c - 1.0) * i, t12 = (c + o12) * i, t3 = (c + 2.0) * i;
                float4 r = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, float2(t12.x, t0.y), 0.0) * (s12.x * w0.y)
                         + SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, float2(t0.x, t12.y), 0.0) * (w0.x * s12.y)
                         + SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, t12, 0.0) * (s12.x * s12.y)
                         + SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, float2(t3.x, t12.y), 0.0) * (w3.x * s12.y)
                         + SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, float2(t12.x, t3.y), 0.0) * (s12.x * w3.y);
                return r;
            }

            #include "Include/FoilLabWaterSurface.hlsl"   // ToWeb, the displaced surface position (shared with the depth prepass)

            // ---- vertex ------------------------------------------------------------------------------------------
            struct Attr { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };   // uv.x = grid spacing (WaterGridBuilder)
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 p : TEXCOORD1;           // xy = undisplaced web-frame xz, z = grid spacing
                float4 shoreAndFog : TEXCOORD2; // x = shore flatten k, y = fog factor, z = wave height
                float4 sea : TEXCOORD3;         // xy = p − sea origin (small, exact phases), z = swell factor, w = depth (m)
                                                // FFT ocean: xy = mesh-local position, z = cascade-0 factor (x of shoreAndFog = cascade 1's)
            };

            V2F Vert(Attr v)
            {
                V2F o;
                FLWaterSurface s = FL_WaterSurface(v.positionOS, v.uv.x, _WakeDebug);
                o.posWS = s.posWS;
                o.positionCS = TransformWorldToHClip(s.posWS);
                o.p = float3(s.p, v.uv.x);
                o.shoreAndFog = float4(s.k, ComputeFogFactor(o.positionCS.z), s.height, 0);
                o.sea = float4(s.seaXY, s.fs, s.depth);
                return o;
            }

            // ---- analytic Gerstner normal + Jacobian (per pixel, footprint-filtered) ------------------------------
            void waveShade(float2 p, float footprint, float shoreFlat, out float3 nWeb, out float jac)
            {
                float dxx = 0, dxz = 0, dzx = 0, dzz = 0, dyx = 0, dyz = 0;
                [loop] for (int i = 0; i < NW; i++)
                {
                    float4 A = uWaveA[i];
                    float4 B = uWaveB[i];
                    // drop waves the pixel cannot resolve: no aliasing, no horizon shimmer
                    float f = (1.0 - smoothstep(0.12 * B.w, 0.4 * B.w, footprint)) * shoreFlat;
                    float th = A.z * dot(A.xy, p) - A.w * uTime + B.z;
                    float s = sin(th), c = cos(th);
                    float hk = f * B.y * A.z * c;
                    dxx -= hk * A.x * A.x; dxz -= hk * A.x * A.y;
                    dzx -= hk * A.y * A.x; dzz -= hk * A.y * A.y;
                    float ak = f * B.x * A.z * s;
                    dyx -= ak * A.x; dyz -= ak * A.y;
                }
                float3 T = float3(1 + dxx, dyx, dzx);
                float3 Bv = float3(dxz, dyz, 1 + dzz);
                nWeb = FL_FoldSafeNormal(T, Bv, _FoldSafe);   // FoilLabFft.hlsl: no upside-down normal on a folding crest
                jac = (1 + dxx) * (1 + dzz) - dxz * dzx;
            }

            // ---- the same for the Sea: displaced bands (normal + Jacobian) and the normal-only detail band ------------
            // slopeVar: the slope variance of the waves the pixel cannot resolve. They are not drawn as normals (that aliases), but
            // their energy goes to the reflection / glint roughness, so far water stays a rough sea instead of turning to a mirror.
            // Each wave is filtered by the footprint along its own direction (how far its phase moves across one pixel), not by
            // the pixel's longest axis: at a grazing view a pixel is metres deep but centimetres wide, so waves running across the
            // view stay resolved out to the horizon (the streaky far sea) while waves running toward the camera are averaged away
            // into roughness. The isotropic footprint flattened every wave past ~60 m into a mirror.
            void seaShade(float2 local, float2 dpx, float2 dpy, float fw, float fs, float detailK, out float3 nWeb, out float jac, out float slopeVar)
            {
                float dxx = 0, dxz = 0, dzx = 0, dzz = 0, dyx = 0, dyz = 0;
                slopeVar = 0;
                int nd = (int)uSeaCfg0.x, n = (int)uSeaCfg0.y;
                [loop] for (int i = 0; i < n; i++)
                {
                    float4 A = uSeaA[i];
                    float4 B = uSeaB[i];
                    bool detail = i >= nd;
                    float band = detail ? fw * detailK : (A.w > 0.5 ? fs : fw);
                    float fpw = max(abs(dot(dpx, A.xy)), abs(dot(dpy, A.xy)));
                    float keep = 1.0 - smoothstep(0.12 * B.w, 0.4 * B.w, fpw);
                    float f = band * keep;
                    float ka = band * B.x * A.z;
                    slopeVar += (1.0 - keep) * 0.5 * ka * ka;
                    float th = A.z * dot(A.xy, local) + B.z;
                    float s = sin(th), c = cos(th);
                    if (!detail)
                    {
                        float hk = f * B.y * A.z * c;
                        dxx -= hk * A.x * A.x; dxz -= hk * A.x * A.y;
                        dzx -= hk * A.y * A.x; dzz -= hk * A.y * A.y;
                    }
                    float ak = f * B.x * A.z * s;
                    dyx -= ak * A.x; dyz -= ak * A.y;
                }
                float3 T = float3(1 + dxx, dyx, dzx);
                float3 Bv = float3(dxz, dyz, 1 + dzz);
                nWeb = FL_FoldSafeNormal(T, Bv, _FoldSafe);   // FoilLabFft.hlsl: no upside-down normal on a folding crest
                jac = (1 + dxx) * (1 + dzz) - dxz * dzx;
            }

            // ---- noise: value noise with analytic derivatives (iq) -------------------------------------------------
            // twinkling point glints, mean 1 over space and time (see the LEAN glitter): each cell holds one facet that flashes ~25 % of the time
            float FL_Sparkle(float2 q)
            {
                float2 c = floor(q), f = frac(q) - 0.5;
                float3 p3 = frac(float3(c.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33);
                float h = frac((p3.x + p3.y) * p3.z), h2 = frac((p3.x + p3.z) * p3.y);
                f += (float2(h, h2) - 0.5) * 0.5;
                float a = frac(h + _Time.y * (0.6 + 1.5 * h2));
                float pulse = saturate(1.0 - abs(a - 0.5) * 8.0);
                return saturate(1.0 - dot(f, f) * 7.0) * pulse * 35.0;
            }
            float hash12(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float3 noised(float2 x)
            {
                float2 i = floor(x), f = frac(x);
                float2 u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
                float a = hash12(i), b = hash12(i + float2(1, 0)), c = hash12(i + float2(0, 1)), d = hash12(i + 1);
                float k1 = b - a, k2 = c - a, k4 = a - b - c + d;
                return float3(a + k1 * u.x + k2 * u.y + k4 * u.x * u.y, du * (float2(k1, k2) + k4 * u.yx));
            }
            float2 Rot(float2 d, float a) { float c = cos(a), s = sin(a); return float2(c * d.x - s * d.y, s * d.x + c * d.y); }

            // wind-stretched fBm (3 octaves, each turned off the last so the value-noise lattice never lines up): long along the
            // crests (across the wind), short along the wind; drifts downwind
            float CrestPatches(float2 p, float2 wd)
            {
                float2 q = float2(dot(p, wd) * 0.11, dot(p, float2(-wd.y, wd.x)) * 0.043) - float2(_Time.y * 0.035, 0);
                float n = noised(q).x * 0.5;
                q = float2(0.8 * q.x - 0.6 * q.y, 0.6 * q.x + 0.8 * q.y) * 2.17 + 5.3;
                n += noised(q).x * 0.3;
                q = float2(0.8 * q.x + 0.6 * q.y, -0.6 * q.x + 0.8 * q.y) * 2.31 + 1.9;
                n += noised(q).x * 0.2;
                return n;
            }

            // Ripple slopes from one baked, seamlessly tileable ocean slope map (Resources/FoilLabOceanNormal; FoilLab > Bake Ocean Normal Map),
            // sampled twice per layer at non-commensurate scales (1x at 0 deg, 2.37x at 37 deg), panned at different speeds and blended with
            // Reoriented Normal Mapping. Replaces a sum of three cosines whose interference drew a hexagonal, quilted lattice in smooth reflections;
            // the map's random-phase spectrum has no lattice, and the two tiles never line up. Mip filtering is the footprint filter.
            TEXTURE2D(uOceanNormal); SAMPLER(sampler_uOceanNormal);
            float2 OceanSlope(float2 uv) { return (SAMPLE_TEXTURE2D(uOceanNormal, sampler_uOceanNormal, uv).rg * 2.0 - 1.0) * 4.0; }
            float2 RnmSlope(float2 s1, float2 s2)
            {
                float3 n1 = normalize(float3(-s1, 1.0)), n2 = normalize(float3(-s2, 1.0));
                float3 t = n1 + float3(0, 0, 1), u = n2 * float3(-1, -1, 1);
                float3 r = t * dot(t, u) / t.z - u;
                return -r.xy / r.z;
            }
            float2 detailLayer(float2 p, float2 dir, float scale, float speed, float amp, float footprint)
            {
                const float TILE = 0.17;          // map tiles per layer unit
                const float C37 = 0.79864, S37 = 0.60182;   // cos / sin 37 deg
                float2 perp = float2(-dir.y, dir.x);
                float2 q = float2(dot(p, dir), dot(p, perp)) * scale;
                float travel = _Time.y * speed * scale;
                float2 uv1 = (q - float2(travel, 0.0)) * TILE;
                float2 w2 = q - float2(travel * 0.71, 0.0);
                float2 uv2 = float2(C37 * w2.x - S37 * w2.y, S37 * w2.x + C37 * w2.y) * (TILE * 2.37) + float2(0.317, 0.719);
                float2 s1 = OceanSlope(uv1);
                float2 s2 = OceanSlope(uv2);
                s2 = float2(C37 * s2.x + S37 * s2.y, -S37 * s2.x + C37 * s2.y);     // back to the layer frame
                float2 keep = 1.0 - smoothstep(0.12, 0.40, footprint * scale * float2(1.3, 3.1));
                float2 slope = RnmSlope(s1 * (0.60 * keep.x), s2 * (0.36 * keep.y)) * (scale * amp);
                return slope.x * dir + slope.y * perp;
            }

            // ---- tone map (same curves as WaterFS atmTone) ---------------------------------------------------------
            // Physical mode (FoilLabHDRP.hlsl): the inputs are already pre-exposed and HDRP tonemaps the frame, so ToneMap
            // only applies _Brightness and Disp() keeps highlights above 1 for HDRP's bloom and tonemapper.
            float3 ToneMap(float3 e)
            {
                e *= _Brightness;
                if (FL_IsPhysical()) return e;
                if (_ToneMap < 0.5) return saturate(e);
                float ex = uAtmExposure > 0 ? uAtmExposure : 1.0;
                if (uTM > 1.5)
                {
                    const float3x3 S2R = float3x3(0.6274, 0.3293, 0.0433, 0.0691, 0.9195, 0.0113, 0.0164, 0.0880, 0.8956);
                    const float3x3 R2S = float3x3(1.6605, -0.5876, -0.0728, -0.1246, 1.1329, -0.0083, -0.0182, -0.1006, 1.1187);
                    const float3x3 AI = float3x3(0.856627153315983, 0.0951212405381588, 0.0482516061458583, 0.137318972929847, 0.761241990602591, 0.101439036467562, 0.11189821299995, 0.0767994186031903, 0.811302368396859);
                    const float3x3 AO = float3x3(1.1271005818144368, -0.11060664309660323, -0.016493938717834573, -0.1413297634984383, 1.157823702216272, -0.016493938717834257, -0.14132976349843826, -0.11060664309660294, 1.2519364065950405);
                    float3 a = mul(AI, mul(S2R, e) * ex);
                    a = clamp((log2(max(a, 1e-10)) + 12.47393) / 16.499999, 0.0, 1.0);
                    float3 a2 = a * a, a4 = a2 * a2;
                    a = 15.5 * a4 * a2 - 40.14 * a4 * a + 31.96 * a4 - 6.868 * a2 * a + 0.4298 * a2 + 0.1191 * a - 0.00232;
                    return saturate(mul(R2S, pow(max(mul(AO, a), 0.0), 2.2)));
                }
                const float3x3 ACESIn = float3x3(0.59719, 0.35458, 0.04823, 0.07600, 0.90834, 0.01566, 0.02840, 0.13383, 0.83777);
                const float3x3 ACESOut = float3x3(1.60475, -0.53108, -0.07367, -0.10208, 1.10813, -0.00605, -0.00327, -0.07276, 1.07602);
                float3 v = mul(ACESIn, e * ex / 0.6);
                v = (v * (v + 0.0245786) - 0.000090537) / (v * (0.983729 * v + 0.4329510) + 0.238081);
                return saturate(mul(ACESOut, v));
            }

            float3 Disp(float3 c) { return FL_IsPhysical() ? max(c, 0.0) : saturate(c); }

            float3 SampleProbe(float3 R, float perceptualRoughness)
            {
                float mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
                if (FL_IsPhysical()) return FL_SkyRadiance(R, mip);   // HDRP's physically based sky, pre-exposed
                float4 enc = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, R, mip);
                return DecodeHDREnvironment(enc, unity_SpecCube0_HDR);
            }

            float4 _FLHullTrack;
            float FL_WaterF(float cosTheta)
            {
                float x = 1.0 - saturate(cosTheta);
                return lerp(0.02037, 1.0, x*x*x*x*x);
            }
            float FL_WaterLobe(float nh, float nv, float nl, float a2)
            {
                float d = (1.0-nh*nh) + nh*nh*a2;
                float vis = 0.5 / max(nl*sqrt(nv*nv*(1-a2)+a2) + nv*sqrt(nl*nl*(1-a2)+a2), 1e-5);
                return nl * vis * a2 / max(PI*d*d, 1e-10);
            }
            float FL_KelvinAir(float2 pt, float seed)
            {
                float speed = max(length(_FLHullTrack.zw), 0.01);
                float2 dir = _FLHullTrack.zw / speed;
                float2 q = pt - _FLHullTrack.xy;
                float aft = -dot(q,dir);
                float beam = abs(dot(q,float2(-dir.y,dir.x)));
                float delta = (beam - 0.353553*max(aft,0.0))/(0.55+0.045*max(aft,0.0));
                return smoothstep(1.2,6.0,speed)*smoothstep(0.0,3.0,aft)*saturate(seed*5.0)
                    * exp2(-delta*delta - max(aft,0.0)/(speed*2.8));
            }

            // ---- sailing texture: cellular lace (Worley F2-F1 web) ------------------------------------------------
            float2 FLV_H2(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }
            // x = distance to the nearest feature point, y = F2 - F1 (0 on the cell borders: the sharp web, dark holes between)
            float2 FLV_Voro(float2 x)
            {
                float2 n = floor(x), f = frac(x);
                float d1 = 8.0, d2 = 8.0;
                [unroll] for (int j = -1; j <= 1; j++)
                [unroll] for (int k = -1; k <= 1; k++)
                {
                    float2 g = float2(k, j);
                    float2 o = 0.5 + 0.42 * sin(_Time.y * 0.5 + 6.2831 * FLV_H2(n + g));
                    float2 r = g + o - f;
                    float d = dot(r, r);
                    if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
                }
                return float2(sqrt(d1), sqrt(d2) - sqrt(d1));
            }
            // web coverage 0..1: thin bright ridges on the cell borders, holes between; averages to a flat value as the pixel outgrows the cells
            // ---- whitecap bubbles: Voronoi cells with random centres, three sizes -------------------------------------------------
            float FLW_Hash(float2 q) { q = frac(q * float2(123.34, 456.21)); q += dot(q, q + 45.32); return frac(q.x * q.y); }
            // signed distance to the nearest bubble's rim (negative inside): one jittered bubble per unit cell, each with its own radius
            // (0.35x .. 1.65x r, most near the small end), so the holes vary in size like real foam instead of a uniform honeycomb
            float FLW_BubbleSD(float2 q, float r)
            {
                float2 c = floor(q), f = q - c; float d = 8.0;
                [unroll] for (int oy = -1; oy <= 1; oy++)
                [unroll] for (int ox = -1; ox <= 1; ox++)
                {
                    float2 o = float2(ox, oy);
                    float3 h = float3(FLW_Hash(c + o), FLW_Hash(c + o + 17.31), FLW_Hash(c + o + 41.7));
                    float2 rr = o + 0.1 + 0.8 * h.xy - f;
                    d = min(d, length(rr) - r * (0.35 + 1.3 * h.z * h.z));
                }
                return d;
            }
            // foam with a hole at each bubble; fades to its mean coverage once a cell is under ~3 px
            float FLW_BubbleLayer(float2 q, float r, float soft, float cellsPerPixel)
            {
                return lerp(smoothstep(0.0, soft, FLW_BubbleSD(q, r)), saturate(1.0 - 1.6 * r), smoothstep(0.3, 0.8, cellsPerPixel));
            }
            // whitecap foam texture, 1 = solid foam: big open gaps (cells 7.5x the base), bubbles, fine bubbles (cells 1/2.6 of the base).
            // thin (0 dense, 1 thin) opens every hole, so a patch's edge and old foam fall apart into lace. The cells are warped by noise
            // (no lattice) and a slow clump field makes some stretches dense and others open.
            float FLW_Bubbles(float2 q, float thin, float cellsPerPixel)
            {
                float warpFade = 1.0 - smoothstep(0.3, 0.8, cellsPerPixel * 0.2);
                q += (float2(noised(q * 0.23).x, noised(q * 0.23 + 7.3).x) - 0.5) * 1.6 * warpFade;
                float clump = noised(q * 0.07 + 3.1).x * 0.65 + noised(q * 0.19 + 8.4).x * 0.35;
                thin = saturate(thin + (clump - 0.5) * 0.9 * warpFade);
                // big gaps: soft-edged thinning, not punched circles (half-metre round holes made every patch a doily)
                float gaps = lerp(1.0, FLW_BubbleLayer(q * 0.133 + 2.1, lerp(0.04, 0.34, thin), 0.30, cellsPerPixel * 0.133), 0.75);
                float mid = FLW_BubbleLayer(q, lerp(0.16, 0.44, thin), 0.08, cellsPerPixel);
                float fine = FLW_BubbleLayer(q * 2.6 + 5.3, lerp(0.18, 0.42, thin), 0.1, cellsPerPixel * 2.6);
                return gaps * mid * lerp(1.0, fine, 0.6);
            }
            // the bubbles carried along vel (m/s, wind frame) without stretching: two copies half a period apart, each reset at zero weight
            float FLW_FlowingBubbles(float2 pw, float2 vel, float scale, float thin, float cellsPerPixel)
            {
                const float period = 1.6;
                float ph0 = frac(_Time.y / period), ph1 = frac(_Time.y / period + 0.5);
                float b0 = FLW_Bubbles((pw - vel * ph0 * period) * scale, thin, cellsPerPixel);
                float b1 = FLW_Bubbles((pw - vel * ph1 * period) * scale + 31.7, thin, cellsPerPixel);
                return lerp(b1, b0, smoothstep(0.2, 0.8, 1.0 - abs(2.0 * ph0 - 1.0)));
            }

            float FLV_Lace(float2 q, float width, float contrast, float footprintCells)
            {
                float web = 1.0 - smoothstep(0.03 * width, 0.16 * width, FLV_Voro(q).y);
                web = saturate((web - 0.5) * contrast + 0.5);
                return lerp(web, 0.42, smoothstep(0.2, 0.7, footprintCells));
            }

            // ---- baked wake foam map: expanding open cells ----------------------------------------------------------------
            // _FLFoamMap (WakeParticleView + WakeFoamMap.compute): R = foam coverage 0..1, G = mean grain age / 16 s premultiplied by
            // A, A = 1 where the bake put foam. Window in world xz (Unity frame): xy = uv (0,0), z = 1 / window m, w = on.
            // Wanted: the foam as whole Voronoi cells: small and mostly closed (white, pinholes) where the foam is dense and young, opening
            // into thin white borders round dark holes toward the trail's edge and with age, the cell size growing from ~0.2 to ~0.95 m.
            float4 _FLFoamMapXf;
            TEXTURE2D(_FLFoamMap); SAMPLER(sampler_FLFoamMap);
            float4 FLFM_Sample(float2 xz)
            {
                float2 uv = (xz - _FLFoamMapXf.xy) * _FLFoamMapXf.z;
                float inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                return SAMPLE_TEXTURE2D_LOD(_FLFoamMap, sampler_FLFoamMap, saturate(uv), 0.0) * inside;
            }
            // One octave: warped Voronoi at cell size `scale` m. distM = ~distance to the nearest cell border in metres; off1/off2 = the
            // nearest and second-nearest sites as world offsets from the pixel (m), h1/h2 = their stable 0..1 ids.
            void FLFM_Octave(float2 q, float scale, float seed, out float distM, out float2 off1, out float h1, out float2 off2, out float h2)
            {
                float2 p = q / scale + seed * float2(13.7, 7.9);
                p += 0.8 * (float2(noised(p * 0.28).x, noised(p * 0.28 + 7.3).x) - 0.5);       // broad warp 0.4 cell: curved borders, no slivers
                p += 0.24 * (float2(noised(p * 0.9 + 19.1).x, noised(p * 0.9 + 31.7).x) - 0.5);  // finer warp 0.12 cell: curl
                float2 n = floor(p), f = p - n;
                float d1 = 8.0, d2 = 8.0; float2 s1 = 0.0, s2 = 0.0;
                [unroll] for (int j = -1; j <= 1; j++)
                [unroll] for (int k = -1; k <= 1; k++)
                {
                    float2 g = float2(k, j);
                    float2 site = g + 0.1 + 0.8 * FLV_H2(n + g + seed * 31.0);
                    float2 r = site - f;
                    float d = dot(r, r);
                    if (d < d1) { d2 = d1; s2 = s1; d1 = d; s1 = n + site; } else if (d < d2) { d2 = d; s2 = n + site; }
                }
                distM = 0.5 * (sqrt(d2) - sqrt(d1)) * scale;
                off1 = (s1 - p) * scale; off2 = (s2 - p) * scale;
                h1 = hash12(s1 + seed * 5.3); h2 = hash12(s2 + seed * 5.3);
            }
            // a cell stays when the map's coverage at its centre is past a per-cell threshold (the rim follows whole cells)
            float FLFM_Keep(float2 xz, float2 off, float h)
            {
                float c = FLFM_Sample(xz + off).r;
                float thr = 0.08 + 0.05 * (h - 0.5);
                return smoothstep(thr - 0.02, thr + 0.02, c);
            }
            // foam 0..1 at world xz; q = the same point in the water frame (drift removed). opacity / air are for the composite.
            float FL_FoamMap(float2 xz, float2 q, float footprint, float dist, out float opacity, out float air)
            {
                opacity = 1.0; air = 0.0;
                if (_FLFoamMapXf.w < 0.5 || dist > 260.0) return 0.0;
                float4 s = FLFM_Sample(xz);
                float ageS = 16.0 * s.g / max(s.a, 1e-3);
                float reach = s.a;
                [branch] if (s.a < 0.95)
                {   // a cell centre up to ~0.9 m away may keep this pixel's border: look around, and take the age from the best tap
                    float bestA = s.a, ageBest = ageS;
                    [unroll] for (int t = 0; t < 8; t++)
                    {
                        float a = 0.7853982 * t;
                        float4 u = FLFM_Sample(xz + float2(cos(a), sin(a)) * (t & 1 ? 0.65 : 0.9));
                        reach = max(reach, u.a);
                        if (u.a > bestA) { bestA = u.a; ageBest = 16.0 * u.g / max(u.a, 1e-3); }
                    }
                    if (reach < 0.5) return 0.0;
                    ageS = lerp(ageBest, ageS, saturate(s.a * 4.0));
                }
                float cov = s.r;
                // openness mostly by age (photo: strand loops across the whole trail from ~1.3 s), plus the thin outskirts
                float edgeO = 1.0 - smoothstep(0.25, 0.8, cov);
                float o = saturate(smoothstep(0.4, 1.9, ageS) + 0.45 * edgeO);   // 0 small closed cells .. 1 big open cells
                float c = lerp(0.20, 0.90, smoothstep(0.3, 4.0, ageS)) * lerp(1.0, 1.25, edgeO);
                // octaves 0.25, 0.5, 1.0 m, crossfaded in log2(cell size); the distance fields are blended, then thresholded once
                float t = clamp(log2(c), -2.0, -0.001) + 2.0;
                float ia = t >= 1.0 ? 1.0 : 0.0;
                float wB = smoothstep(0.0, 1.0, t - ia);
                float sA = ia > 0.5 ? 0.5 : 0.25;
                float dA, dB, hA1, hA2, hB1, hB2; float2 oA1, oA2, oB1, oB2;
                FLFM_Octave(q, sA, ia, dA, oA1, hA1, oA2, hA2);
                FLFM_Octave(q, sA * 2.0, ia + 1.0, dB, oB1, hB1, oB2, hB2);
                // per border (symmetric in the two cells' ids): open foam loses some borders, so holes merge into irregular
                // shapes instead of an even net, and each border gets its own thickness
                float bA = frac(sin((hA1 + hA2) * 91.7 + hA1 * hA2 * 13.1) * 43758.5);
                float bB = frac(sin((hB1 + hB2) * 91.7 + hB1 * hB2 * 13.1) * 43758.5);
                float dropF = 0.14 * o;
                dA += 9.0 * step(bA, dropF);
                dB += 9.0 * step(bB, dropF);
                float hw = lerp(0.28, 0.035, o);                                            // border half-width, cell units (never solid)
                float hwBase = max(max(hw * c, 0.015) * lerp(0.7, 1.3, noised(q * 2.0 + 5.1).x), 0.8 * footprint); // varies along the border; never under ~1.6 px wide (thin films vanished, leaving bare nodes)
                // signed foam distance per octave (< 0 = foam): the border band, plus the corners outside a round hole in each cell,
                // so junctions fill in (thick nodes, thin curved films between, rounder holes) instead of a polygon net
                float rA = sA * lerp(0.38, 0.55, o) * (0.85 + 0.3 * hA1);
                float rB = 2.0 * sA * lerp(0.38, 0.55, o) * (0.85 + 0.3 * hB1);
                float sdA = min(dA - hwBase * lerp(0.75, 1.3, bA), rA - length(oA1) + 9.0 * step(bA, dropF));
                float sdB = min(dB - hwBase * lerp(0.75, 1.3, bB), rB - length(oB1) + 9.0 * step(bB, dropF));
                float sd = lerp(sdA, sdB, wB);
                float aa = 0.5 * footprint + 0.002;
                float web = 1.0 - smoothstep(-aa, aa, sd);
                // the nearest cell decides (max with the neighbour left loose border stubs floating outside the trail)
                float keepA = FLFM_Keep(xz, oA1, hA1);
                float keepB = FLFM_Keep(xz, oB1, hB1);
                float foam = web * lerp(keepA, keepB, wB);
                // cells under ~3 px blur to their mean coverage (border share ~3.6 hw of the area)
                float cellPix = c / max(footprint, 1e-4);
                foam = lerp(foam, saturate(3.6 * hw) * saturate(cov * 4.0), 1.0 - smoothstep(1.0, 3.0, cellPix));
                foam *= 1.0 - smoothstep(140.0, 260.0, dist);
                float young = smoothstep(0.25, 0.6, ageS);   // none beside the hulls ahead of the transoms; the 3D grains carry the core
                opacity = lerp(1.0, 0.92, smoothstep(2.0, 8.0, ageS));
                air = cov * 0.25 * (1.0 - o) * young;
                return saturate(foam) * young;
            }

            // Particle mode only: the dark centre trough lane astern of each wet hull. The foam particles are born
            // on the shoulder lips and in the stern churn, so the water on the hull centreline behind the stern
            // should read as a smooth dark lane between them, not as residual surface foam and glint. Built purely
            // from the hull uniforms already fed for the bow ridge: _FLBowData rows per hull are (bow xz, fwd xz),
            // (run, beam, spread, width), (port height, starboard height, slam, station), and _FLHullSpan.x is the
            // wet bow-to-stern length. The lane ramps in over the aft quarter (mostly under the hull, full strength
            // just astern of the churn), widens slowly inside the Kelvin arms, and fades over ~3 wet lengths: it is
            // a straight ray astern of the current heading, so it must not run so far that a turn leaves it pointing
            // away from the particle trail it is meant to back. Strength follows the bow crest's steepness
            // (height/width, the same ratio FL_Bow uses for breaking), so a slow or barely wet hull gets no lane.
            // Returns 0..1; the caller gates it on _WakeParticleMode, so legacy mode never sees it.
            float FL_TroughLane(float2 pw, float footprint)
            {
                float lane = 0.0;
                [loop] for (int h = 0; h < (int)_FLBowCount; ++h)
                {
                    float4 pose = _FLBowData[3*h];
                    float4 shape = _FLBowData[3*h+1];
                    float4 heights = _FLBowData[3*h+2];
                    // wet length from the span; the station is 0.12 of it by construction (BowEntry.From), which
                    // covers the span being zeroed by the old-local-overlap diagnostic
                    float wet = _FLHullSpan[h].x > 0.3 ? _FLHullSpan[h].x : heights.w / 0.12;
                    if (shape.x <= 0.0 || wet < 0.3) continue;
                    float2 delta = pw - pose.xy;
                    float s = -dot(delta, pose.zw) - wet;              // metres astern of the wet stern
                    float laneLen = clamp(3.0 * wet, 7.0, 24.0);
                    if (s < -0.25 * wet || s > laneLen) continue;
                    float across = abs(dot(delta, float2(-pose.w, pose.z)));
                    float baseHalf = max(0.80 * shape.y + 0.55 * shape.w, 0.15);
                    // widening scales with the hull: an ama's lane must not spread like a monohull's
                    float widen = min(0.35 * shape.z, 0.12) * clamp(baseHalf / 0.3, 0.35, 1.0);
                    float halfW = min(baseHalf + widen * max(s, 0.0), baseHalf + min(1.25, 2.5 * baseHalf));
                    if (across > 1.3 * halfW) continue;
                    float profile = 1.0 - smoothstep(0.45, 1.05, across / halfW);
                    float along = smoothstep(-0.20 * wet, 0.30 * wet, s)
                                * (1.0 - smoothstep(0.5 * laneLen, laneLen, s));
                    float drive = smoothstep(0.04, 0.30, max(heights.x, heights.y) / max(shape.w, 1e-3));
                    // fade rather than shimmer once a pixel spans the lane
                    float resolved = 1.0 - smoothstep(0.6, 2.4, footprint / max(halfW, 0.2));
                    lane = max(lane, profile * along * drive * resolved);
                }
                // world-anchored breakup so the lane's edge is not a painted stripe; the wake is left behind in
                // the world, so the pattern stays put while the boat moves through it
                if (lane > 0.001) lane *= 0.82 + 0.18 * noised(pw * 0.4 + 13.7).x;
                return lane;
            }

            // Foam astern of each wet hull starts a transom wide and opens as a wedge, like the wave arms it
            // sits between. The wake field cannot do this by itself: its sources are at least 1.5 texels wide and
            // spread by diffusion, which reads as a rectangle off the stern. Returns the keep factor (1 = leave
            // the field alone) for the wake's foam / bubble layers; only acts within ~1.5 m either side of a hull
            // and 8 m astern, a straight ray on the current heading, so the older world-fixed trail is untouched.
            float FL_SternWedge(float2 pw)
            {
                float cut = 0.0;
                [loop] for (int h = 0; h < (int)_FLBowCount; ++h)
                {
                    float4 pose = _FLBowData[3*h];
                    float4 shape = _FLBowData[3*h+1];
                    float wet = _FLHullSpan[h].x > 0.3 ? _FLHullSpan[h].x : _FLBowData[3*h+2].w / 0.12;
                    if (shape.x <= 0.0 || wet < 0.3) continue;
                    float2 delta = pw - pose.xy;
                    float s = -dot(delta, pose.zw) - wet;              // metres astern of the wet stern
                    if (s < -0.4 || s > 8.0) continue;
                    float across = abs(dot(delta, float2(-pose.w, pose.z)));
                    if (across > 1.5) continue;
                    float halfW = max(0.5 * shape.y, 0.07) + 0.22 * max(s, 0.0);
                    float outside = smoothstep(halfW, 1.35 * halfW + 0.05, across);
                    float zone = smoothstep(-0.4, -0.1, s) * (1.0 - smoothstep(5.0, 8.0, s))
                               * (1.0 - smoothstep(1.0, 1.5, across));
                    cut = max(cut, outside * zone);
                }
                return 1.0 - cut;
            }

            // ---- fragment ----------------------------------------------------------------------------------------
            float4 Frag(V2F i) : SV_Target
            {
                float3 posWS = i.posWS;
                float3 camWS = _WorldSpaceCameraPos;
                float3 toCam = camWS - posWS;
                float dist = length(toCam);
                float3 V = toCam / max(dist, 1e-4);
                float2 p = i.p.xy;
                float footprint = max(length(ddx(p)), length(ddy(p)));
                float footLace = sqrt(length(ddx(p)) * length(ddy(p)));   // physical-wake lace only: the grazing axis alone no longer averages it away
                float fpNarrow = min(length(ddx(p)), length(ddy(p)));   // the pixel's width; its depth is handled per wave (slopeVar)

                // geometry: displaced-wave normal (web frame) + two world-space detail layers
                float3 nWeb; float jac;
                float2 wd = dot(uWindDir, uWindDir) > 1e-4 ? normalize(uWindDir) : float2(0.707, 0.707);
                bool fft = FL_FftOn();
                bool sea = fft || FL_SeaOn();
                // cat's-paws / gusts: patches of ripples drifting downwind; in light air the ripples live only in them
                float2 pq = float2(dot(p, wd), dot(p, float2(-wd.y, wd.x))) * 0.035 - float2(_Time.y * (0.25 + 0.02 * uWindSpeed), 0);
                float pawN = noised(pq).x * 0.65 + noised(pq * 2.3 + 5.1).x * 0.35;
                float paws = smoothstep(0.42, 0.78, pawN);
                float lightAir = 1.0 - saturate((uWindSpeed - 3.0) / 9.0);   // light-air boost only; gust lanes below work at any wind
                // gust lanes (web-ocean cat's paws): short-ripple slope amplitude is damped between gusts and lifted inside them, any wind
                float gustG = saturate(_WVPawStrength * 0.5);
                float gustSel = smoothstep(0.3, 0.72, pawN);
                float gustMod = sea ? lerp(1.0 - 0.6 * gustG, 1.0 + 0.25 * gustG, gustSel) : 1.0;
                float wCouple = saturate(_WVWindCouple);   // 0: ripple strength ignores wind speed, 1: the old wind ramps
                float detailK = _SeaDetail * lerp(1.0, 0.12 + 1.5 * paws, saturate(lightAir * _CatsPaws));
                float slopeVar = 0;
                float3 nRes = 0;   // the resolved wave normal (no fine detail): the planar mirror follows this
                float3 leanCov = 0;   // slope covariance (Sx², Sz², SxSz, web frame) of what the pixel cannot resolve
                if (fft) FL_FftShadeLean(i.sea.xy, ddx(p), ddy(p), i.sea.z, i.shoreAndFog.x, detailK, nWeb, nRes, jac, slopeVar, leanCov);
                else if (sea) seaShade(i.sea.xy, ddx(p), ddy(p), i.shoreAndFog.x, i.sea.z, detailK, nWeb, jac, slopeVar);
                else waveShade(p, footprint, 1.0, nWeb, jac);
                if (!fft) leanCov = float3(0.5 * slopeVar, 0.5 * slopeVar, 0.0);
                // the two fine normal-only cascades carry the 4 cm - 1.5 m ripples for real (every scale a random wave field, under the
                // gust patches): the procedural ripple layers below fade out as they come in
                float realK = (fft && FL_FftExtraOn() && uFft[6].y > 0.5) ? saturate(_RealDetail) : 0.0;
                float windK = lerp(1.0, lerp(0.35, 1.0, saturate(uWindSpeed / 16.0)), wCouple) * (sea ? lerp(1.0, 0.25 + 1.2 * paws, saturate(lightAir * _CatsPaws)) : 1.0);
                float detailFade = 1.0 - smoothstep(0.35 * _DetailFadeDist, _DetailFadeDist, dist);
                // ripple layers at non-harmonic scales (ratios 3.6, 2.6, 1.8) and odd angles off the wind (+11°, −47°, +29°,
                // +71°), so no two share an axis or a period and a top-down view shows no lattice
                float2 slope = detailLayer(p, Rot(wd, 0.19), 0.93 * _DetailScale, 0.45, 0.075, footprint)
                             + detailLayer(p, Rot(wd, -0.82), 3.37 * _DetailScale, 0.8, 0.032, footprint);
                slope *= _DetailStrength * windK * gustMod * detailFade * i.shoreAndFog.x * (1.0 - realK);
                // far field: the crisp ripples end by _DetailFadeDist (full strength inside a third of it), so larger macro octaves
                // take over. Non-harmonic scales (wavelengths ~7 m and ~19 m, not multiples of the near layers) over a domain
                // warped by slow noise, so the far water never repeats on a grid or shows moire. Normal-only: never displaces.
                float distK = smoothstep(30.0, 700.0, dist);
                float macroK = smoothstep(0.3 * _DetailFadeDist, _DetailFadeDist, dist) * (1.0 - smoothstep(1200.0, 4000.0, dist));
                float2 warp = float2(noised(p * 0.0071 + 3.1).x, noised(p * 0.0089 + 9.7).x) - 0.5;
                float2 pm = p + warp * 70.0;
                float2 macroS = detailLayer(pm, Rot(wd, 0.33), 0.137, 0.22, 0.30, footprint)
                             + detailLayer(pm, Rot(wd, -1.07), 0.0517, 0.15, 0.50, footprint);
                slope += macroS * (_DetailStrength * windK * macroK * i.shoreAndFog.x * (1.0 - realK));
                // capillary ripples: a fine third band that grows with the wind (none at 2 kt, full by 15 kt). Near the boat it
                // breaks up the mirror image of the hull and sail as real 1-3 cm ripples do; further out, where the footprint fades
                // it, the same ripples come back as reflection roughness (below), so the sky reflection widens with the wind.
                float capK = lerp(1.0, saturate((uWindSpeed - 2.0) / 13.0), wCouple) * _CapillaryStrength;
                // Couple fine glints to the same moving wind patches as the larger ripples: light-air boost inside patches, plus the
                // any-wind gust lanes (gustMod) between and inside gusts.
                float patchGain = lerp(1.0 - 0.50 * lightAir, 1.0, paws);
                capK *= sea ? lerp(1.0, patchGain, saturate(_CatsPaws)) * gustMod : 1.0;
                // These fast, fine slopes amplified the water grid in grazing reflections and
                // glints. Fade the capillary octaves before they approach the pixel size.
                float capFootprint = 2.0 * max(footprint, 0.0015 * dist);
                float2 capSlope = detailLayer(p, Rot(wd, 0.51), 8.71 * _DetailScale, 0.3, 0.006, capFootprint)
                                + detailLayer(p, Rot(wd, 1.24), 15.3 * _DetailScale, 0.36, 0.003, capFootprint);
                capSlope *= capK * detailFade * i.shoreAndFog.x * (1.0 - realK);
                // cat's paws: a 20-60 m noise drifting downwind. In its patches the surface is rougher and the capillaries stronger.
                float2 wdP = float2(-wd.y, wd.x);
                float pawRaw = 0.0;
                if (sea)
                {
                    float2 pqW = float2(dot(p, wd) - _Time.y * (0.5 + 0.04 * uWindSpeed), dot(p, wdP)) / max(_WVPawScale, 1.0);
                    pawRaw = smoothstep(0.38, 0.72, noised(pqW).x * 0.65 + noised(pqW * 2.3 + 5.1).x * 0.35);
                }
                float pawMix = saturate(pawRaw * _WVPawStrength);
                float smoothCP = lerp(_WVMaxSmooth, _WVMinSmooth, pawMix);
                float roughCP = sea ? 1.0 - smoothCP : 0.0;
                // dual-scroll capillary ripples: two tight value-noise normals ~18 deg apart about the wind, scrolling at different
                // speeds and blended with reoriented normal mapping; fades with distance so the horizon does not shimmer
                {
                    float tl = _WVCapTiling;
                    float2 dA = Rot(wd, 0.16), dB = Rot(wd, -0.16);
                    float2 qA = float2(dot(p, dA), dot(p, float2(-dA.y, dA.x))) * tl - float2(_Time.y * _WVCapScroll * tl, 0.0);
                    float2 qB = float2(dot(p, dB), dot(p, float2(-dB.y, dB.x))) * tl * 1.31 - float2(_Time.y * _WVCapScroll * 0.78 * tl * 1.31, 0.0) + 17.3;
                    float2 gA = (noised(qA).yz + 0.45 * 2.13 * noised(qA * 2.13 + 3.7).yz) * tl;
                    float2 gB = (noised(qB).yz + 0.45 * 2.13 * noised(qB * 2.13 + 8.1).yz) * tl * 1.31;
                    float2 sAw = (gA.x * dA + gA.y * float2(-dA.y, dA.x)) * 0.03;
                    float2 sBw = (gB.x * dB + gB.y * float2(-dB.y, dB.x)) * 0.03;
                    float fadeW = (1.0 - smoothstep(0.5 * _WVCapFade, _WVCapFade, dist)) * i.shoreAndFog.x;
                    float keepW = 1.0 - smoothstep(0.12, 0.45, footprint * tl * 2.0);
                    float windW = lerp(1.0, lerp(0.35, 1.0, saturate(uWindSpeed / 14.0)), wCouple);
                    // with the real FFT capillary cascades on, the value-noise ripples only fill in (their round cells read as rings in the glitter)
                    capSlope += RnmSlope(sAw, sBw) * (_WVCapStrength * windW * gustMod * (1.0 + 0.8 * pawMix) * fadeW * keepW * (1.0 - 0.65 * realK));
                }
                // the boat's GPU wake field: R = height (its slope shades the surface), B = foam, A = entrained bubbles
                float4 wk = 0;
                float2 wg = 0;
                float2 wgR = 0;   // the wake's slope for the mirror warp: a wide, smooth stencil (the 1-texel one prints the wake grid as facets)
                float wakeYouth = -1.0;
                float wakeCrest = 0.0;
                float wakeAgit = 0.0;   // physical wake: the field's agitation (A) here, 0..1
                float hullFoam = 0.0;   // the near-hull grid's foam alone (waterline band, bow): FL_HullFroth resolves its bubbles
                float2 wakeWebXZ = float2(posWS.x, -posWS.z);
                FLPressureMix pressure = FL_PressureMix(wakeWebXZ, i.p.z, _WakeDebug);
                float wideHeight = 0.0, localHeight = 0.0;
                if (_WakeDebug != 1.0 && FL_WaveWakeOn())
                {   // the wave-equation wake: 4-neighbour slope bends the normal (so the reflection and the sun glints follow the
                    // wake's crests and troughs); foam and bubbles from its own buffer
                    float2 wuv;
                    float wm = FL_WaveWakeUv(wakeWebXZ, wuv);
                    float texM = max(_WakeGridParams.w, 1e-3), tx = texM / _WakeGridParams.z;
                    float h0 = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv, 0.0).r;
                    float hE = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(tx, 0.0), 0.0).r;
                    float hW = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(tx, 0.0), 0.0).r;
                    float hN = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(0.0, tx), 0.0).r;
                    float hS = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(0.0, tx), 0.0).r;
                    float4 wf = max(SAMPLE_TEXTURE2D_LOD(_WakeFoamTex, sampler_WakeFoamTex, wuv, 0.0), 0.0);
                    wk = float4(h0, 0.0, wf.r * FL_WakeLayerKeep(1), wf.g * FL_WakeLayerKeep(2)) * wm;
                    wakeYouth = wf.b;
                    wakeAgit = wf.a * wm;
                    // Positive, convex wave tops scatter more light than the troughs.
                    // Use the same height samples as the surface normal, in metres.
                    float curvature = (4.0*h0 - hE - hW - hN - hS) / (texM*texM);
                    float farK = 1.0;   // physical wake: far-wake fade and patchiness in a wind sea (look: FL_PhysFarFade)
                    if (FL_PhysicalWake())
                        farK = FL_PhysFarFade(length(wakeWebXZ - _FLWakeBoat.xy), uWindSpeed,
                                              noised((wakeWebXZ - uWakeMaskDrift * uTime) * FLWL_FAR_PATCH_FREQ).x);
                    wakeCrest = (FL_PhysicalWake() ? FL_PhysWakeCrest(h0 * _WakeHeightScale, curvature * _WakeHeightScale)
                                                   : smoothstep(0.004, 0.042, h0 * _WakeHeightScale)
                                                     * smoothstep(0.012, 0.19, curvature * _WakeHeightScale))
                        * wm * (1.0 - smoothstep(texM, 4.0*texM, footprint)) * farK;
                    // far off, where a pixel spans several texels, the slope averages out instead of aliasing
                    float wideLOD = FL_WidePressureLOD(i.p.z);
                    wideHeight = h0 * _WakeHeightScale * wm * wideLOD;
                    float fadeW = (_WakeHeightScale * wm * wideLOD * (FL_PhysicalWake() ? farK : 1.65)) * (1.0 - smoothstep(6.0 * texM, 24.0 * texM, footprint));
                    wg = float2(hE - hW, hN - hS) / (2.0 * texM) * fadeW;
                    // mirror: bilinear taps 2.5 texels out on the axes and the diagonals average the grid's texel-scale content away
                    float t2 = 2.5 * tx, d2 = 1.8 * tx;
                    float gE = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(t2, 0.0), 0.0).r
                             + 0.5 * (SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(d2, d2), 0.0).r + SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(d2, -d2), 0.0).r);
                    float gW = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(t2, 0.0), 0.0).r
                             + 0.5 * (SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(-d2, d2), 0.0).r + SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(d2, d2), 0.0).r);
                    float gN = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(0.0, t2), 0.0).r
                             + 0.5 * (SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(d2, d2), 0.0).r + SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(-d2, d2), 0.0).r);
                    float gS = SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(0.0, t2), 0.0).r
                             + 0.5 * (SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv + float2(d2, -d2), 0.0).r + SAMPLE_TEXTURE2D_LOD(_WakeHeightTex, sampler_WakeHeightTex, wuv - float2(d2, d2), 0.0).r);
                    wgR = float2(gE - gW, gN - gS) / (8.6 * texM) * fadeW;
                    float churn = wf.a * wm * (1.0 - smoothstep(0.025, 0.16, footprint));
                    [branch] if (churn > 0.001)
                    {
                        float2 qWake = float2(posWS.x, -posWS.z) - uWakeMaskDrift * uTime;
                        float2 ripple = noised(qWake * 5.8 + float2(0.31, -0.45) * uTime).yz;
                        ripple += 0.52 * noised(qWake * 13.7 - 0.61 * uTime).yz
                                * (1.0 - smoothstep(0.012, 0.06, footprint));
                        wg += ripple * (0.047 * churn);
                        wgR += ripple * (0.024 * churn);
                    }
                }
                else if (_WakeDebug != 1.0 && uWakeOn > 0.5)
                {
                    float2 wuv = (float2(posWS.x, -posWS.z) - uWakeOrigin) / uWakeSize;
                    float2 we = min(wuv, 1.0 - wuv);
                    float wm = smoothstep(0.0, 0.15, min(we.x, we.y));
                    float2 cuv = saturate(wuv);
                    float tx = uWakeTexel, texM = max(uWakeTexel * uWakeSize, 1e-3);
                    wk = WakeBicubic(cuv) * wm;
                    float hE = WakeBicubic(cuv + float2(tx, 0.0)).r;
                    float hW = WakeBicubic(cuv - float2(tx, 0.0)).r;
                    float hN = WakeBicubic(cuv + float2(0.0, tx)).r;
                    float hS = WakeBicubic(cuv - float2(0.0, tx)).r;
                    wk.ba = max(wk.ba, 0.0);   // Catmull-Rom can ring slightly negative at a foam edge
                    wg = float2(hE - hW, hN - hS) / (2.0 * texM) * wm * (1.0 - smoothstep(1.5 * texM, 6.0 * texM, footprint));
                    wgR = wg;
                }
                [branch] if (pressure.localFade > 0.0)
                {
                    float dx = max(_FLLocalGrid.w, 0.001);
                    float du = dx / _FLLocalGrid.z;
                    float4 state = SAMPLE_TEXTURE2D_LOD(_FLLocalState, sampler_FLLocalState, pressure.localUv, 0.0);
                    localHeight = state.r;
                    hullFoam = saturate(state.a) * pressure.localFade * FL_WakeLayerKeep(8);
                    wk.b = max(wk.b, hullFoam);
                    [branch] if (pressure.localWeight > 0.0)
                    {
                        float weight = pressure.localWeight * (1.0 - smoothstep(2.0 * dx, 8.0 * dx, footprint));
                        float2 slopeNear = float2(FL_LocalWakeSlope(pressure.localUv, float2(du, 0.0), dx),
                                                  FL_LocalWakeSlope(pressure.localUv, float2(0.0, du), dx));
                        float2 slopeMirror = float2(FL_LocalWakeSlope(pressure.localUv, float2(2.5 * du, 0.0), 2.5 * dx),
                                                    FL_LocalWakeSlope(pressure.localUv, float2(0.0, 2.5 * du), 2.5 * dx));
                        wg = wg * pressure.wideWeight + slopeNear * weight;
                        wgR = wgR * pressure.wideWeight + slopeMirror * weight;
                    }
                    wakeCrest *= pressure.wideWeight;
                }
                {   // a slow hull's wake is ripples: no white water, bubbles or lit crests from the fields
                    float whiteWater = FL_KelvinWhiteWater();
                    wk.ba *= whiteWater;
                    hullFoam *= whiteWater;
                    wakeCrest *= whiteWater;
                }
                float4 bowWave = pressure.bowWeight > 0.0 ? FL_Bow(wakeWebXZ) : 0.0;
                float4 collarWave = pressure.bowWeight > 0.0 ? FL_Collar(wakeWebXZ) : 0.0;
                float4 bow = pressure.bowWeight * bowWave;
                float bowFade = 1.0 - smoothstep(0.06, 0.35, footprint);
                float bowShape = FL_PhysicalWake() ? 0.0 : 1.0;   // physical wake: the bow wave's shape is in the field; its breaker foam (bow.w) stays
                // Product rule: sloping weights also tilt the pressure surface at the handoff.
                float2 screenSlope = localHeight * float2(ddx(pressure.localWeight), ddy(pressure.localWeight))
                    + wideHeight * float2(ddx(pressure.wideWeight), ddy(pressure.wideWeight))
                    + (bowWave.x + collarWave.x) * bowShape * float2(ddx(pressure.bowWeight), ddy(pressure.bowWeight));
                float2 dpdx = ddx(wakeWebXZ), dpdy = ddy(wakeWebXZ);
                float determinant = dpdx.x * dpdy.y - dpdx.y * dpdy.x;
                float2 blendSlope = 0.0;
                if (abs(determinant) > 1e-10)
                    blendSlope = (screenSlope.x * float2(dpdy.y, -dpdy.x) + screenSlope.y * float2(-dpdx.y, dpdx.x))
                        * (1.0 - smoothstep(0.18, 0.75, footprint)) / determinant;
                float2 attachedSlope = (bowWave.yz + collarWave.yz) * bowShape * pressure.bowWeight * bowFade + blendSlope;
                wg += attachedSlope;
                wgR += attachedSlope;
                // the slow hull's wake (KelvinWakeView): fine diverging wavelets, a lane of calmed, gently boiling water, flecks
                FLKelvin kelvin = (FLKelvin)0;
                if (_WakeDebug != 1.0)
                {
                    kelvin = FL_Kelvin(wakeWebXZ, uWakeMaskDrift, uTime, footprint);
                    if (FL_PhysicalWake()) kelvin.lane *= 1.0 - saturate(wakeAgit);   // stirred water is not calm: the lane calms only once the turbulence has decayed
                    capSlope *= lerp(1.0, 0.6, kelvin.lane) * lerp(1.0, 0.25, kelvin.slick);
                    slope *= lerp(1.0, 0.75, kelvin.lane) * lerp(1.0, 0.35, kelvin.slick);
                    float2 qLane = wakeWebXZ - uWakeMaskDrift * uTime;
                    float2 boil = noised(qLane * 1.9 + float2(0.11, -0.07) * uTime).yz * (1.0 - smoothstep(0.08, 0.4, footprint));
                    float2 kSlope = kelvin.slope + boil * (0.035 * kelvin.lane);
                    wg += kSlope;
                    wgR += 0.8 * kSlope;
                }
                // churned water carries small ripples fixed in the WORLD (not the boat): two value-noise octaves, drifting slowly,
                // so the stirred wake reads as moving water, not a standing pattern
                [branch] if (FL_PhysicalWake() && wakeAgit > 0.0)
                {
                    float2 rq = wakeWebXZ + float2(0.8, 0.6) * (0.4 * uTime);
                    float2 r1 = rq / 0.35, r2 = rq / 0.13 + 17.3;
                    const float2 e = float2(0.05, 0.0);
                    float n1 = FLW_VNoise(r1), n2 = FLW_VNoise(r2);
                    float2 g1 = float2(FLW_VNoise(r1 + e.xy) - n1, FLW_VNoise(r1 + e.yx) - n1) / e.x;   // slope in noise-cell units
                    float2 g2 = float2(FLW_VNoise(r2 + e.xy) - n2, FLW_VNoise(r2 + e.yx) - n2) / e.x;
                    float2 rip = (g1 + 0.6 * g2) * (FLWL_RIPPLE_SLOPE * smoothstep(0.1, 0.7, wakeAgit))
                               * (1.0 - smoothstep(0.08, 0.4, footprint));
                    wg += rip;
                    wgR += 0.8 * rip;
                }
                if (!fft) nRes = nWeb;
                // reflection normal: resolved waves + footprint-filtered ripples (a quarter: the mirror cannot resolve them) + the wake
                float3 nReflWeb = normalize(nRes + float3(-(0.38 + 0.2*saturate(uWindSpeed/18.0)) * (slope.x + capSlope.x) - wgR.x, 0, -(0.38 + 0.2*saturate(uWindSpeed/18.0)) * (slope.y + capSlope.y) - wgR.y));
                nWeb = normalize(nWeb + float3(-slope.x - capSlope.x - wg.x, 0, -slope.y - capSlope.y - wg.y));
                float3 N = float3(nWeb.x, nWeb.y, -nWeb.z);          // to Unity world
                if (uCamUnder > 0.5) N = -N;
                // hidden facets: at a low camera the ripple normal often tilts away from the viewer (N.V <= 0). Such a facet is behind its
                // own crest and can't be seen, but it still drew Fresnel 1 (full sky mirror) and a glint with a near-zero view term, a
                // lone bright pixel on dark water. Hand those pixels to the gentler reflection normal (resolved waves + a share of the
                // ripples), then keep any normal from facing away. Facets turned toward the camera are unchanged.
                {
                    float3 nSoft = float3(nReflWeb.x, nReflWeb.y, -nReflWeb.z);
                    if (uCamUnder > 0.5) nSoft = -nSoft;
                    // thresholds follow the flat sea's own N.V (|V.y|), so the far water at the horizon, edge-on by nature, keeps its sheen
                    float flatNV = abs(V.y);
                    float hidden = (1.0 - smoothstep(0.0, max(min(0.15, 0.5 * flatNV), 0.005), dot(N, V))) * saturate(_HiddenFacetFix);
                    N = normalize(lerp(N, nSoft, hidden));
                    N = normalize(N + V * (max(0.0, min(0.05, 0.25 * flatNV) - dot(N, V)) * saturate(_HiddenFacetFix)));
                }
                // specular anti-aliasing: the ripple, capillary and wake slopes can swing the normal a long way inside one pixel, so a
                // single pixel that lands on the sun's exact mirror angle spiked to the glint's peak and read as a white dot on dark
                // water. The normal's screen-space variance widens the glint and probe lobes (Kaplanyan 2016, Tokuyoshi and
                // Kaplanyan 2019): the energy spreads over the neighbouring pixels, so the glitter path stays and the stray dots go.
                float3 dNdx = ddx(N), dNdy = ddy(N);
                // plus the slope-variance form (LEAN-style): the total ripple/capillary/wake slope's screen-space variance, so ripples glint
                // crisply near the boat and settle into a smooth sheen far off (the distance floor is added separately below)
                float2 slopeTot = slope + capSlope + wg;
                float aaVar = min(0.5 * (dot(ddx(slopeTot), ddx(slopeTot)) + dot(ddy(slopeTot), ddy(slopeTot))) * _WVSpecAA, 0.03);
                float rFloor = _WVRoughFloor * smoothstep(30.0, 500.0, dist);
                float specAA = min(2.0 * 0.15915494 * (dot(dNdx, dNdx) + dot(dNdy, dNdy)) * _SpecularAA + aaVar, 0.18);   // GGX alpha² added

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(posWS));
                float3 L = mainLight.direction;
                // boat / sail shadow on the water: light scatters in the water column, so the edge is soft. One tap showed the shadow
                // map's texels as hard blocks on the surface; average a 0.35 m rotated cross instead.
                {
                    float sa = hash12(i.positionCS.xy) * 6.2831853;
                    float2 so = float2(cos(sa), sin(sa)) * 0.35;
                    float vis = FL_SunVisibility(i.positionCS, posWS, float3(0, 1, 0)) * 0.34;
                    vis += 0.165 * FL_SunVisibility(i.positionCS, posWS + float3(so.x, 0, so.y), float3(0, 1, 0));
                    vis += 0.165 * FL_SunVisibility(i.positionCS, posWS - float3(so.x, 0, so.y), float3(0, 1, 0));
                    vis += 0.165 * FL_SunVisibility(i.positionCS, posWS + float3(-so.y, 0, so.x), float3(0, 1, 0));
                    vis += 0.165 * FL_SunVisibility(i.positionCS, posWS - float3(-so.y, 0, so.x), float3(0, 1, 0));
                    mainLight.shadowAttenuation *= vis;
                }
                float3 sunCol = mainLight.color * mainLight.shadowAttenuation;
                float NdotV = max(dot(N, V), 0.03);
                float3 amb = SampleSH(float3(0, 1, 0));
                float floorLight = FL_IsPhysical() ? 0.0 : 1.0;   // display-referred light floors would glow at night once exposed

                // ---- depth / Beer-Lambert -----
                float eyeZ = i.positionCS.w;
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float thick = 400.0;
                float3 sceneCol = 0;
                bool haveScene = false;
                #if defined(_FL_REFR)
                {
                    float rawZ = SampleSceneDepth(suv);
                    float scaleToRay = dist / max(eyeZ, 1e-3);
                    thick = max(LinearEyeDepth(rawZ, _ZBufferParams) - eyeZ, 0.0) * scaleToRay;
                    float2 ruv = suv + N.xz * float2(1, 1) * _RefractStrength * saturate(thick * 0.5) / max(eyeZ * 0.15, 1.0);
                    float rz = SampleSceneDepth(ruv);
                    if (LinearEyeDepth(rz, _ZBufferParams) < eyeZ + 0.02) { ruv = suv; rz = rawZ; }   // never refract something that is in front
                    thick = max(LinearEyeDepth(rz, _ZBufferParams) - eyeZ, 0.0) * scaleToRay;
                    sceneCol = SampleSceneColor(ruv);
                    haveScene = true;
                }
                #endif
                float clarity = max(_Clarity, 0.1);
                // absorption (per colour, scaled by clarity) plus turbidity: suspended sediment and plankton scatter every colour
                // alike, so a foil a metre down fades into the water's colour instead of showing through as if the water were glass
                float turb = max(_Turbidity, 0.0) * max(_WVTurbidity, 0.0);   // _WVTurbidity: per-material multiplier (1 = unchanged); turbid = greener/brighter body, clear = deeper blue
                float3 ext = _AbsorbRGB.rgb / clarity + turb;
                // Preserve spectral extinction. The turbidity term already accounts for suspended solids.
                float3 Tr = exp(-ext * max(0.0,thick));
                float depthK = 1.0 - exp(-max(0.0,thick) * (0.6 / clarity + 0.5 * turb));
                // V points toward the eye. Positive horizontal alignment puts the
                // sun behind the viewer. Keep the whole sun-facing half unchanged.
                // Unnormalized projections fade naturally at noon and looking down.
                float awaySun = smoothstep(0.0, 0.62, dot(V.xz, L.xz))
                              * smoothstep(0.01, 0.18, L.y) * (1.0 - saturate(uCamUnder));
                float artFloor = lerp(_ArtFresnelFloor, min(_ArtFresnelFloor, 0.05), awaySun);
                float horizonBias = lerp(_SkyHorizonBias, min(_SkyHorizonBias, 0.15), awaySun);
                float desaturation = lerp(_DeepWaterDesat, min(_DeepWaterDesat, 0.12), awaySun);
                float troughShade = lerp(_TroughShade, min(_TroughShade, 0.68), awaySun);
                float lightIn = saturate(L.y) * 0.65 + 0.35;
                float3 inscatter;
                if (FL_IsPhysical())
                {
                    // upwelling light (what a top-down view sees through the ~2 % Fresnel): body albedo × downwelling irradiance.
                    // The profile tints are authored as sRGB colours; in a linear project the deep tint lands near 1 % reflectance
                    // and the open water read as black from above. Keep the map's hue, but give the deep column a physical
                    // irradiance reflectance: ~2 % clear ocean, rising with suspended sediment to ~6 % in a turbid bay.
                    float3 deepLin = max(_DeepColor.rgb, 1e-5);
                    float deepLum = dot(deepLin, float3(0.2126, 0.7152, 0.0722));
                    // clear 2.8 %, default (turb 0.9) 4.5 %, murky bay 7 %: 0.032 + 0.03 t read as a swimming pool looking down-sun,
                    // where the 2 % Fresnel leaves nothing but the body; under ~2 % it crushes to navy-black under ACES
                    float rDeep = clamp(0.02 + 0.028 * turb, 0.024, 0.09);
                    float3 deepAlb = min(deepLin * (rDeep / deepLum), 0.25);
                    // art direction: deeper, slightly desaturated slate-teal troughs so the warm sunlit crests and reflections carry the contrast
                    deepAlb = lerp(deepAlb, dot(deepAlb, float3(0.2126, 0.7152, 0.0722)).xxx, 0.5 * desaturation) * lerp(1.0, 0.62, desaturation);
                    float3 alb = lerp(lerp(deepAlb,max(_ShallowColor.rgb,deepAlb),exp(-0.48*turb)), deepAlb, depthK);
                    // sun into the water (cos θ / π: radiance from irradiance) + the sky's ambient probe (already irradiance / π);
                    // both pre-exposed, so noon reads blue-green, golden hour warm and dim, night dark
                    inscatter = alb * (amb + sunCol * saturate(L.y) * INV_PI);
                }
                else inscatter = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthK) * (max(amb, 0.25 * floorLight) + sunCol * lightIn * 0.4);
                // off-sun body lift: anywhere not looking into the sun (side-lit and down-sun), the sun-lit upper water column
                // sends emerald light back up through the whole surface, not just the crests. Zero looking into the sun.
                float offSun = smoothstep(-0.25, 0.45, dot(V.xz, L.xz)) * smoothstep(0.01, 0.15, L.y) * (1.0 - saturate(uCamUnder));
                float3 liftHue = _SSSColor.rgb / max(max(_SSSColor.r, max(_SSSColor.g, _SSSColor.b)), 1e-3);
                inscatter += liftHue * (amb + sunCol * saturate(L.y) * INV_PI) * (0.06 * _AwaySunBodyLift * offSun * exp(-0.2 * turb));

                // ---- subsurface scatter through thin crests, looking toward the sun -----
                float crestH = saturate(i.shoreAndFog.z / max(uCrest, 0.05) * 0.5 + 0.5);
                // troughs read darker than the crests (the wave's height at a glance), never darker than 60 %
                // Keep the venue's hue. Use the filtered wave normal so the
                // facets remain legible without amplifying subpixel sparkle.
                float faceLight = clamp(dot(nReflWeb.xz, float2(L.x, -L.z)), -0.45, 0.45);
                inscatter *= lerp(max(troughShade, 0.6), 1.0, crestH);
                inscatter *= 1.0 + awaySun * _AwaySunFaceContrast * faceLight * (1.0 - smoothstep(120.0, 600.0, dist));
                float steep = saturate(1.0 - jac);
                float3 Hs = normalize(L + N * 0.35);
                float sss = pow(saturate(dot(V, -Hs)), _SSSPower) * (0.25 + 0.75 * crestH) * (0.4 + 1.6 * steep);
                // thin steep crests glow emerald when the sun is behind them: a wide lobe on the crest's height and its folding (Jacobian / crest foam source)
                float thin = smoothstep(0.45, 0.95, crestH) * saturate(steep * 3.0 + (fft ? FL_FftFoam(i.sea.xy, ddx(p), ddy(p)).y * 0.6 : 0.0));
                sss += pow(saturate(dot(V, -L)), 2.5) * thin * (0.7 + 0.8 * (1.0 - NdotV)) * exp(-0.35 * turb);
                sss *= smoothstep(-0.02, 0.12, L.y) * (1.0 - smoothstep(180.0, 1500.0, dist));
                inscatter += _SSSColor.rgb * sunCol * sss * _SSSIntensity;
                // backlit emerald crest: thin peaks glow from within when the camera looks toward a low sun
                // (V points at the camera, so looking into the sun is dot(V, -L) -> 1)
                // web-ocean shape: glows where the facet turns away from the sun (thin backlit crest), not on flat water; weight 0.5
                float thinWeb = pow(saturate(0.5 - 0.5 * dot(L, N)), 3.0);
                float thinShape = lerp(1.0, saturate(thinWeb * 6.0), 0.5);
                inscatter += _WVSSSColor.rgb * sunCol * (crestH * thinShape * pow(saturate(dot(V, -L)), _WVSSSPow) * _WVSSSInt
                           * smoothstep(-0.02, 0.12, L.y) * (1.0 - smoothstep(180.0, 1500.0, dist)));
                // sky-lit scatter: light scattered in the upper water column leaves through thin crests toward every viewer, not
                // only into the sun. Faded out looking into the sun so the backlit look above stays exactly as it was.
                float towardSun = saturate(dot(V, -L));
                float skyFill = 1.0 - towardSun * towardSun;
                float crestThin = crestH * (0.35 + 0.65 * steep) * (0.6 + 0.4 * (1.0 - NdotV));
                float3 skyIrr = amb + sunCol * saturate(L.y) * (INV_PI * 0.6);
                inscatter += _SSSColor.rgb * skyIrr * (0.15 * _SkySSSInt * crestThin * skyFill * (0.5 + 0.5 * offSun)
                           * exp(-0.25 * turb) * (1.0 - smoothstep(180.0, 1500.0, dist)));

                // ---- Fresnel reflection -----
                // gusts roughen the patch at any wind (the wind-speed ramp is only blended in by _WVWindCouple)
                float gust = sea ? gustSel * saturate(_CatsPaws) * lerp(1.0, saturate(uWindSpeed / 10.0), wCouple) * saturate(_WVPawStrength) : 0.0;
                float wakeRough2 = FL_PhysicalWake() ? FL_PhysWakeRough2(wakeAgit) : 0.0;   // stirred wake water: unresolved roughness (alpha^2)
                float rough = clamp(sqrt(0.0022 + fpNarrow * fpNarrow * 0.5 + (1.0 - detailFade) * 0.02 + gust * 0.004 + capK * 0.0035), 0.03, 0.55);
                float varAlpha = sqrt(2.0 * slopeVar) * _SubPixelRough;   // GGX alpha of the unresolved waves (alpha² = 2σ²)
                // distance roughness: the footprint grows, so ever more unresolved chop sits in each pixel; far water reads as
                // diffused, wind-swept water (calmer air = glassier) instead of a mirror
                float distAlpha = distK * 0.12 * _DistRough * lerp(1.0, lerp(0.5, 1.0, saturate(uWindSpeed / 12.0)), wCouple);
                varAlpha = sqrt(varAlpha * varAlpha + distAlpha * distAlpha);
                rough = clamp(sqrt(rough * rough + varAlpha + aaVar + rFloor + wakeRough2), 0.03, 0.65);   // Kaplanyan-style variance addition
                rough = max(rough, roughCP);   // cat's-paw smoothness (lull ~0.92, gust ~0.78)
                float F = FL_IsPhysical() ? FL_WaterF(dot(N,V)) :
                    (_FresnelF0 + (1.0-_FresnelF0)*pow(1.0-NdotV,_FresnelPower)*_GrazeReflect)*lerp(1.0,0.65,saturate(rough*1.5));
                // art direction: a higher floor and softer curve, so steep / top-down views still pick up sky and sun instead of flat body blue
                F = max(F, (artFloor + (1.0 - artFloor) * pow(1.0 - NdotV, _ArtFresnelPower) * _GrazeReflect) * lerp(1.0, 0.8, saturate(rough * 1.5)) * step(0.001, artFloor));
                F *= 1.0 - _AwaySunReflCut * offSun;   // down-sun: less grey-blue sky mirror, more of the turquoise body shows
                float windOpt = smoothstep(2.0, 22.0, uWindSpeed);
                // grazing-angle tilt (web-ocean): the facets a low viewer can see lean toward it (projected-area weighting and masking), so the
                // effective reflector tilts up and mirrors higher, greyer sky. Only the sky direction moves; Fresnel, glint and foam keep N.
                float3 Nr = N;
                if (fft && uCamUnder < 0.5)
                {
                    float3 vh = float3(V.x, 0.0, V.z); vh /= max(length(vh), 1e-4);
                    float sigV = sqrt(max(vh.x * vh.x * leanCov.x + vh.z * vh.z * leanCov.y - 2.0 * vh.x * vh.z * leanCov.z, 1e-6));   // Unity z = −web z
                    float aV = max(V.y, 1e-3) / max(sqrt(1.0 - V.y * V.y), 1e-3) / (1.4142 * sigV);
                    Nr = normalize(N + vh * (0.32 * sigV * (1.0 - smoothstep(0.0, 2.5, aV)) * _ReflTilt));
                }
                float3 R = reflect(-V, Nr);
                R.y = abs(R.y);
                R.y *= 1.0 - horizonBias * 0.55 * smoothstep(0.25, 1.0, R.y);   // compress zenith lookups toward the horizon glow
                R = normalize(R);
                // sky: the baked reflection probe when the project feeds one (uAtmEnvOn), else the project's horizon->zenith gradient
                // the probe holds the sun disc too: sample it with the specular-AA width as well (alpha² + specAA, back to perceptual)
                float3 reflProbe = SampleProbe(R, min(sqrt(sqrt(rough * rough * rough * rough + specAA)), 0.65));
                float3 reflTone = lerp(uAtmHor, uAtmZen, smoothstep(0.0, 0.6, R.y));
                if (FL_IsPhysical())
                {
                    reflTone = ToneMap(reflProbe);   // the sky itself: no gradient fallback
                    // soft shoulder: the probe holds the sun's own disc, thousands of times the sky; mirrored at a grazing angle it
                    // flooded the whole sun path with gold. Pre-exposed, so ~1 is white; unchanged below ~2, bounded near 20
                    reflTone /= 1.0 + max(reflTone.r, max(reflTone.g, reflTone.b)) * 0.05;
                }
                else if (uAtmEnvOn > 0.5 && dot(reflProbe, 1.0) > 1e-3)
                    reflTone = ToneMap(min(reflProbe, uReflClamp > 0.0 ? uReflClamp : 1e4));
                #if defined(_FL_PLANAR)
                if (uPlanarOn > 0.5)
                {
                    float4 pc = mul(uPlanarMat, float4(posWS.x, 0.0, -posWS.z, 1.0));
                    float2 uv = pc.xy / max(pc.w, 1e-4);
                    // warp from the reflection normal (resolved waves, little fine ripple): the sub-pixel ripples tore the reflected
                    // silhouettes into jittering slices, while the swell's own slopes carry the visible crests. Half of its slope keeps the
                    // old amplitude; the warp dies out toward grazing view (the horizon / shoreline) and with distance.
                    float2 nsm = float2(nReflWeb.x, -nReflWeb.z) * (uCamUnder > 0.5 ? -0.5 : 0.5);
                    float3 nv = mul((float3x3)UNITY_MATRIX_V, float3(nsm.x, 0, nsm.y));
                    float warpK = lerp(0.4, 1.0, smoothstep(0.05, 0.4, NdotV)) * lerp(0.4, 1.0, 1.0 - smoothstep(300.0, 1500.0, dist));   // never below 40 %: far reflections keep breaking up across the waves
                    float2 uv0 = uv;
                    uv += float2(nv.x, nv.y * 2.2) * uPlanarStr * (0.36 + 0.20 * windOpt) * (1.0 + 0.6 * capK) * warpK;
                    float2 e = min(uv, 1.0 - uv);
                    float edge = smoothstep(0.0, 0.115, min(e.x, e.y));
                    // filtering in mirror texels: the mip follows the pixel's footprint in the mirror; the unresolved roughness (varAlpha,
                    // already wind + distance) adds a bounded symmetric 1-2-1 blur along the mirror's vertical, where a rough surface
                    // stretches a reflection. No jitter; offsets never exceed 6 texels (the old 5-tap pattern spanned ~66 at 810p).
                    float2 mSize = max(_ScreenParams.xy * 0.75, 64.0);
                    float2 fpT = max(abs(ddx(uv0)), abs(ddy(uv0))) * mSize;
                    float fpTex = max(max(fpT.x, fpT.y), 1.0);
                    float blurTex = min(mSize.y * (varAlpha + 0.009 * windOpt) * 0.16 * (0.4 + 0.6 * (1.0 - NdotV)), 12.0);
                    float pmip = clamp(log2(fpTex) + 0.5 * log2(1.0 + 0.5 * blurTex), 0.0, 3.0);
                    float2 cu = clamp(uv, 0.002, 0.998);
                    float dv = 0.5 * blurTex / mSize.y;
                    float4 r = 2.0 * SAMPLE_TEXTURE2D_LOD(uPlanarTex, sampler_uPlanarTex, cu, pmip)
                             + SAMPLE_TEXTURE2D_LOD(uPlanarTex, sampler_uPlanarTex, clamp(cu + float2(0.0, dv), 0.002, 0.998), pmip)
                             + SAMPLE_TEXTURE2D_LOD(uPlanarTex, sampler_uPlanarTex, clamp(cu - float2(0.0, dv), 0.002, 0.998), pmip);
                    r *= 0.25;   // premultiplied RGB and coverage filtered together; normalized once below
                    float fade = 1.0 - smoothstep(uLkRefl2.x, max(uLkRefl2.y, uLkRefl2.x + 1.0), dist);
                    float3 rc = r.rgb / max(r.a, 1e-3);
                    // the mirror was rendered at a fixed exposure (_FlMirrorExposure); bring it to the main camera's live one
                    if (FL_IsPhysical() && _FlMirrorExposure > 0.0) rc *= GetCurrentExposureMultiplier() / _FlMirrorExposure;
                    // alpha is the mirror's coverage (ARGBHalf, premultiplied by the filtering above): used as is, with no luminance test, since
                    // the old 'empty texel' test cut a hard outline around every dark building against the bright sky
                    float cov = saturate(r.a);
                    reflTone = lerp(reflTone, rc, cov * edge * fade * 0.85);
                }
                #endif

                // Particle mode's dark centre trough lane astern of each hull (FL_TroughLane). Exactly 0 in legacy
                // mode and in the wake debug views, so every scale below is a multiplication by 1.0 there and mode 0
                // stays bit-identical. The reflection (probe and planar alike, both folded into reflTone) is dimmed
                // here; the body is dimmed at the composite, before the cyan bubble layer is drawn over it.
                float troughLane = 0.0;
                [branch] if (_WakeParticleMode > 0.0 && _WakeDebug == 0.0)
                    troughLane = FL_TroughLane(float2(posWS.x, -posWS.z), footprint) * saturate(_WakeParticleMode);
                reflTone *= 1.0 - 0.30 * troughLane;

                // ---- GGX sun glint -----
                float rs = lerp(0.2, 0.012, _GlintSharpness);
                rs = clamp(sqrt(rs * rs + fpNarrow * fpNarrow * 0.15), 0.01, 0.5);
                float3 H = SafeNormalize(L + V);
                float NdotL = saturate(dot(N, L));
                float nh = saturate(dot(N,H));
                float a2 = max(0.000022, pow(rs,4.0) + varAlpha*varAlpha + 0.00085*windOpt + specAA + 2.0 * rFloor + pow(roughCP, 4.0) + wakeRough2);
                float wide = 0.048 + 0.105*windOpt;
                float spec = FL_WaterF(dot(V,H)) * lerp(FL_WaterLobe(nh,NdotV,NdotL,a2),
                    FL_WaterLobe(nh,NdotV,NdotL,a2+wide*wide),0.16+0.30*windOpt);
                spec *= smoothstep(-0.01,0.06,L.y);
                // anisotropic Gaussian sun glitter (web-ocean): the slope pdf of the pixel's footprint is a 2D Gaussian about the resolved slope
                // with the LEAN covariance; Smith masking from the same covariance. Frames: Unity (x, y, z) = web (x, y, −z).
                if (fft && _LeanGlitter > 0.001 && uCamUnder < 0.5)
                {
                    float3 Vw = float3(V.x, V.y, -V.z), Lw = float3(L.x, L.y, -L.z);
                    float3 Hw = normalize(Vw + Lw);
                    float2 hs = -Hw.xz / max(Hw.y, 1e-3);
                    float2 sl = -nWeb.xz / max(nWeb.y, 1e-3);
                    float2 dsl = hs - sl;
                    float un = _LeanUnres + rFloor + 0.5 * specAA + 5.4e-6 + 0.5 * wakeRough2;   // + sun disc (0.27°), specular AA, stirred wake (sigma^2 = alpha^2 / 2)
                    float3 cv = leanCov + float3(un, un, 0.0);
                    float det = max(cv.x * cv.y - cv.z * cv.z, 1e-10);
                    float e = (dsl.x * dsl.x * cv.y + dsl.y * dsl.y * cv.x - 2.0 * dsl.x * dsl.y * cv.z) / det;
                    float hy2 = Hw.y * Hw.y;
                    float Dm = exp(-0.5 * e) / (2.0 * PI * sqrt(det)) / max(hy2 * hy2, 1e-6);
                    float lamV, lamL;
                    {   // Smith Λ from the covariance along the direction's azimuth (Beckmann-style, as web-ocean)
                        float2 az = Vw.xz * rsqrt(max(dot(Vw.xz, Vw.xz), 1e-8));
                        float s2 = az.x * az.x * cv.x + az.y * az.y * cv.y + 2.0 * az.x * az.y * cv.z;
                        float a = max(Vw.y * rsqrt(max(dot(Vw.xz, Vw.xz), 1e-8)), 1e-3) / sqrt(2.0 * max(s2, 1e-7));
                        lamV = a >= 1.6 ? 0.0 : (1.0 - 1.259 * a + 0.396 * a * a) / (3.535 * a + 2.181 * a * a);
                        az = Lw.xz * rsqrt(max(dot(Lw.xz, Lw.xz), 1e-8));
                        s2 = az.x * az.x * cv.x + az.y * az.y * cv.y + 2.0 * az.x * az.y * cv.z;
                        a = max(Lw.y * rsqrt(max(dot(Lw.xz, Lw.xz), 1e-8)), 1e-3) / sqrt(2.0 * max(s2, 1e-7));
                        lamL = a >= 1.6 ? 0.0 : (1.0 - 1.259 * a + 0.396 * a * a) / (3.535 * a + 2.181 * a * a);
                    }
                    float Gs = 1.0 / (1.0 + lamV + lamL);
                    float specL = FL_WaterF(dot(V, H)) * Dm * Gs / (4.0 * max(Vw.y, 0.02)) * smoothstep(-0.01, 0.06, L.y);
                    spec = lerp(spec, specL, saturate(_LeanGlitter));
                    // discrete glints: the lobe above is the pixel's MEAN radiance, which near the camera paints a smooth molten sheet.
                    // Real glitter is that same energy in a few facets, so redistribute it (mean-preserving) into twinkling points
                    // sized ~2.5 px in world space; fades out where the sheet is the right answer (far field).
                    {
                        float lf = log2(max(footprint * 2.5, 0.01));
                        float l0 = floor(lf);
                        float c0 = exp2(l0);
                        float sp = lerp(FL_Sparkle(p / c0), FL_Sparkle(p / (2.0 * c0) + 31.7), lf - l0);
                        float spK = 0.72 * saturate(_LeanGlitter) * (1.0 - smoothstep(120.0, 700.0, dist));
                        spec *= lerp(1.0, sp, spK);
                    }
                }
                 // Compress bright highlights before applying visibility so a partial sail
                // shadow still dims a glint that would otherwise saturate the shoulder.
                float3 glint = mainLight.color * spec * _GlintIntensity;
                glint /= 1.0 + glint * 0.125;   // shoulder: only the tightest glints reach HDRP's bloom, a lit sheet never does (peak 5 sun units)

                glint *= mainLight.shadowAttenuation;
                glint *= 1.0 - 0.75 * troughLane;   // the trough is smooth water: no sun sparkle competing with the foam particles

                // ---- foam: Jacobian whitecaps + soft intersection foam, noise broken -----
                float2 fq = p * 1.7 + float2(_Time.y * 0.18, -_Time.y * 0.12);
                float fn = noised(fq).x * 0.6 + noised(fq * 2.7 + 11.0).x * 0.4;
                float comp = 1.0 - jac;
                // whitecaps: the Jacobian threshold moves with slow wind-stretched patches, so the foam breaks on some crests and
                // stretches of others instead of every crossing of two trains (the even grid of dots)
                float2 pfoam = fft ? FL_FftFoam(i.sea.xy, ddx(p), ddy(p)) : 0.0;
                // whitecaps come from crest folding / steepness (Jacobian compression plus the FFT's accumulated fold), never height,
                // gated by a slow downwind breakup mask so only a fraction of steep crests break at once
                // crest compression in standard deviations of this sea (uFoldRms from C#; unset -> 0.1), so the threshold means the same
                // thing in a gentle swell and a gale; the persistent foam texture applies the same sigma threshold on the C# side
                float foldRms = uFoldRms > 0.0 ? max(uFoldRms, 0.02) : 0.1;
                float foldN = max(comp, 0.0) / foldRms;
                float2 bq = float2(dot(p, wd) - _Time.y * 1.2, dot(p, wdP * 1.0)) / max(_WVBreakScale, 1.0);
                float breakN = noised(bq).x * 0.6 + noised(bq * 2.3 + 4.4).x * 0.4;
                // coverage 0 -> sparse patches (edge ~0.7), 1 -> nearly every over-threshold crest (edge ~0.25)
                float covLo = lerp(0.62, 0.05, saturate(_WVCapCoverage));
                float breakMask = smoothstep(covLo, covLo + 0.18, breakN);
                // large-scale cellular patches (cells ~_WVBreakScale/1.5 m): breaks the noise blobs into cell-shaped patches; fades to its mean as the pixel outgrows a cell
                if (sea)
                {
                    float bigCells = footprint * 1.5 / max(_WVBreakScale, 1.0);
                    float patchCell = lerp(smoothstep(0.02, 0.30, FLV_Voro(bq * 1.5 + 7.3).y), 0.7, smoothstep(0.2, 0.7, bigCells));
                    breakMask *= lerp(1.0, patchCell, 0.35);
                }
                float steepA = smoothstep(_WVCapThr - 0.6, _WVCapThr + 0.4, foldN + (fn - 0.5) * 0.4);
                float maskSrc = max(steepA, saturate(pfoam.x) * 0.85);
                float windGate = smoothstep(_WhitecapOnsetKt, _WhitecapOnsetKt + 5.0, uWindSpeed);
                float maskA = sea ? maskSrc * breakMask * windGate : 0.0;
                if (_WVCapDebug > 0.5)
                {   // 1 = sigma-normalised compression heatmap (white above the threshold); 2 = the final whitecap mask. Raw colour: no fog, no tone-map.
                    float3 dbg = _WVCapDebug > 1.5 ? maskA.xxx
                        : (foldN > _WVCapThr ? float3(1, 1, 1) : lerp(float3(0.05, 0.1, 0.9), float3(0.9, 0.05, 0.05), saturate(foldN / (2.0 * _WVCapThr))));
                    return float4(dbg, 1.0);
                }
                float fpCells = footprint * 3.0;
                float laceA = 0.0, capA = 0.0;
                float3 foamN = float3(0, 1, 0);
                // aging foam (web-ocean): the persistent foam's fade tells its age. Old, thin foam stretches along the wind and breaks into
                // streaks; a fresh crest stays dense and round (foamAge 0 = the old isotropic lace)
                float foamAge = fft ? (1.0 - smoothstep(0.3, 0.95, pfoam.x)) * saturate(_FoamStreak) : 0.0;
                float2 pw = float2(dot(p, wd), dot(p, wdP));
                [branch] if (maskA > 0.003)
                {
                    float2 lq = float2(pw.x / lerp(1.0, 3.5, foamAge), pw.y) * 3.0;
                    // solid foam patches: an fbm field eroded by the mask (more compression = more of the patch is foam), soft
                    // edges, then a faint cell texture for bubbles. The old cell-edge lace alone drew thin stick shapes.
                    float fade = smoothstep(0.2, 0.7, fpCells);
                    float nA = noised(lq * 0.35).x * 0.55 + noised(lq * 0.9 + 3.7).x * 0.3 + noised(lq * 2.1 + 9.2).x * 0.15;
                    // ragged rim: a fine octave (~20 cm) on the eroded field and a sharper edge, so the patch boundary frays instead of blurring
                    nA += (noised(lq * 5.3 + 13.1).x - 0.5) * 0.16 * (1.0 - smoothstep(0.2, 0.7, fpCells * 5.3));
                    nA = lerp(nA, 0.5, fade);
                    float thrA = 1.0 - saturate(maskA * 1.3);
                    float blob = smoothstep(thrA - 0.09, thrA + 0.10, nA);   // feathered rim: the hard edge read as a decal
                    laceA = FLV_Lace(lq * 0.5, 1.0, 1.0, fpCells * 0.5);
                    float eps = 0.06;
                    float lx = FLV_Lace(lq * 0.5 + float2(eps, 0), 1.0, 1.0, fpCells * 0.5);
                    float lz = FLV_Lace(lq * 0.5 + float2(0, eps), 1.0, 1.0, fpCells * 0.5);
                    foamN = normalize(float3(-(lx - laceA), 1.0 / 0.2, (lz - laceA)));
                    // the foam tumbles down the front face and drifts downwind: the bubbles flow along the wind (about 45 % of it, the
                    // speed of a spilling crest's foam) and down the local slope (the normal's tilt points downhill)
                    float2 nw = float2(dot(nWeb.xz, wd), dot(nWeb.xz, wdP));   // web frame, like wd and p
                    float slope = length(nw) / max(nWeb.y, 0.2);
                    float2 vel = float2(0.3 + 0.1 * uWindSpeed * 0.514444, 0.0)   // ~1 m/s downwind at 15 kt
                               + (slope > 1e-3 ? nw / length(nw) : float2(0.0, 0.0)) * 1.5 * saturate(slope * 4.0);
                    // dense in the patch's middle, holes opening toward its edge; foam texture in world metres: base cells ~13 cm
                    // density: thin over a wide band inside the rim (holes open toward the edge), dense only deep in the patch
                    float dense = smoothstep(thrA - 0.02, thrA + 0.3, nA);
                    float bub = FLW_FlowingBubbles(pw, vel, 7.5, 1.0 - dense, footprint * 7.5);
                    capA = saturate(blob * bub) * lerp(0.5, 1.0, dense);   // thin, see-through foam at the rim; opaque only in the core
                    float2 sq2 = float2(pw.x * 0.035, pw.y * 0.11);
                    float streakM = saturate(smoothstep(0.25, 0.75, noised(sq2).x * 0.65 + noised(sq2 * 2.3 + 7.7).x * 0.35) * 1.5);
                    capA *= lerp(1.0, streakM, foamAge);
                }
                // layer B: trailing aerated foam, a lower threshold on the breakup mask sampled behind the crest, finer laceA stretched along the wind
                // lower sigma threshold than layer A, plus the fading (older) persistent foam; the breakup noise and lace are sampled in wind-aligned
                // coordinates with the along-wind axis compressed by 1/_WVStreakLen (features stretch downwind into streaks) and drift downwind
                float steepB = max(smoothstep(_WVCapThr - 1.2, _WVCapThr - 0.2, foldN + (fn - 0.5) * 0.2),
                                   smoothstep(0.05, 0.35, pfoam.x) * 0.7);
                float streakLen = max(_WVStreakLen, 1.0);
                float alongB = dot(p, wd) - _Time.y * 0.35;   // slow downwind drift (m/s)
                float2 bqB = float2((alongB + 2.2 - _Time.y * 0.85) / lerp(1.0, streakLen, 0.5), dot(p, wdP)) / max(_WVBreakScale, 1.0);
                float maskB = sea ? steepB * smoothstep(covLo - 0.08, covLo + 0.12, noised(bqB).x * 0.6 + noised(bqB * 2.3 + 4.4).x * 0.4) * windGate : 0.0;
                float laceB = 0.0;
                [branch] if (maskB > 0.003)
                {   // thin, streaky residual foam: the same eroded-noise patches in downwind-stretched coordinates, lower opacity
                    float2 qB = float2(alongB / streakLen, dot(p, wdP)) * 1.2 + 3.1;
                    float nB = noised(qB).x * 0.6 + noised(qB * 2.4 + 5.3).x * 0.4;
                    nB = lerp(nB, 0.5, smoothstep(0.2, 0.7, fpCells * 0.4));
                    float thrB = 1.0 - saturate(maskB * 1.1);
                    float regionB = smoothstep(thrB - 0.18, thrB + 0.12, nB);
                    // old foam: open lace of bubbles drifting downwind
                    float2 qr = float2(alongB / lerp(1.0, streakLen, 0.5), dot(p, wdP));
                    // sparse regions used to open into isolated cell walls (thin white rings on open water): keep the lace less open and fade it out there
                    laceB = regionB * smoothstep(0.12, 0.6, regionB) * FLW_Bubbles(qr * 6.0 + 9.1, lerp(0.5, 0.72, 1.0 - regionB), footprint * 6.0) * 0.8;
                }
                float trailB = saturate(laceB) * (1.0 - capA) * FL_WakeLayerKeep(10);
                capA *= FL_WakeLayerKeep(10);
                float cap = 0.0;   // the old soft crest foam is replaced by the two laceA layers above; they composite separately
                float streak = 0, shoreFoam = 0;
                if (sea)
                {
                    // whitecaps only once the wind is up (Beaufort 3: scattered whitecaps from ~8-10 kt)
                    // wind streaks: foam drawn out along the wind on a strong open sea (Beaufort 7+)
                    float2 sq = float2(dot(p, wd) * 0.05, dot(p, float2(-wd.y, wd.x)) * 0.9) - float2(_Time.y * 0.08, 0);
                    streak = smoothstep(0.62, 0.85, noised(sq).x * 0.7 + noised(sq * 3.1 + 2.7).x * 0.3)
                           * saturate((uWindSpeed - 16.0) / 14.0) * _StreakAmount * _FoamAmount;
                    // shore break: shallow water under a raised crest
                    float depthW = i.sea.w;
                    float surf = (1.0 - smoothstep(0.15, 0.6 + uSeaCfg2.z * 0.8, depthW)) * smoothstep(0.0, 0.08, depthW);
                    float crestUp = saturate(i.shoreAndFog.z / max(uSeaCfg2.z * 0.5, 0.05) * 0.5 + 0.5);
                    shoreFoam = surf * smoothstep(0.35, 0.85, fn * 0.6 + crestUp * 0.7) * _ShoreFoam * _FoamAmount;
                    shoreFoam *= (1.0 - smoothstep(250.0, 900.0, dist)) * (1.0 - _FlShoreFoamCut);
                }
                float2 wakePos = float2(posWS.x, -posWS.z);
                if (_WakeMaskDebug > 0.5)
                {
                    float4 mask = uWakeMaskXf.w > 0.5 ? FLW_Mask(wakePos) : 0.0;
                    float channel = _WakeMaskDebug < 1.5 ? mask.r : _WakeMaskDebug < 2.5 ? mask.g
                                  : _WakeMaskDebug < 3.5 ? mask.b : (mask.a > 0.0 ? 1.0 - mask.a : 0.0);
                    return float4(channel.xxx, 1.0);
                }
                float aeration = 0;
                aeration = FL_WaveWakeOn() ? 0.0 : FL_KelvinAir(wakePos, wk.a + wk.b);
                bool fieldOnly = _WakeDebug > 3.5;
                FLWakeLayers wl = (FLWakeLayers)0;
                if (_WakeDebug != 1.0)
                    wl = FL_WakeEvalDirO(wakePos, wk.b, wk.a, fieldOnly ? 0.0 : aeration,
                        uTime, dist, footprint, wakeYouth, !fieldOnly, kelvin.track, wakePos - i.p.xy, footLace, footprint);
                float sternWedge = FL_SternWedge(wakePos);
                wl.foam *= sternWedge; wl.air *= sternWedge; wl.density *= sternWedge;
                float wakeFoam = wl.foam * saturate(_WakeFoam);
                float wakeAir = wl.air * saturate(_WakeFoam);
                float contactFroth = 0.0;
                // the froth at the hull's own waterline: the near-hull foam as centimetre bubbles, a raft that opens into streaks
                // along the hull's path as it ages (the lace above carries the same foam on at the wake's scale)
                [branch] if (_WakeDebug != 1.0 && hullFoam > 0.03)
                {
                    float2 frothAlong = kelvin.track + float2(uBoatFwd.x, uBoatFwd.y) * 0.05 + float2(1e-4, 0.0);
                    float2 froth = FL_HullFroth(wakePos, hullFoam, frothAlong, uTime, footprint);
                    froth.x *= saturate(_WakeFoam) * (1.0 - smoothstep(60.0, 160.0, dist));
                    contactFroth = froth.x;
                    if (froth.x > wakeFoam)
                    {
                        wl.foamTexture = lerp(wl.foamTexture, froth.y, saturate(froth.x * 2.0));
                        wl.youth = max(wl.youth, saturate(hullFoam * 1.5));
                        wakeFoam = froth.x;
                    }
                    wakeAir = max(wakeAir, 0.35 * hullFoam * saturate(_WakeFoam));
                }
                // without the wake field the driver sends hull and strut contact blobs instead (env.js contactList)
                // Breaking water is intermittent. Keep the attached ridge out of
                // the saturated wake texture response so reflections survive in the gaps.
                float breaker = saturate(bow.w * bowFade) * FL_WakeLayerKeep(7);
                float breakerFoam = 0.0;   // the bow wave's own white water, kept at full strength in particle mode
                [branch] if (!fieldOnly && breaker > 0.002)
                {
                    float2 localFoam = float2(posWS.x, -posWS.z);
                    // Include elevation to avoid stretching the foam down steep faces.
                    float2 cells = localFoam * 7.5 + float2(0.34, -0.21) * uTime;
                    cells += float2(3.0, -6.0) * posWS.y;
                    float coarse = noised(cells).x;
                    float2 warped = Rot(cells,0.73) + float2(coarse, noised(cells + 9.7).x) * 0.68;
                    float mid = noised(warped * 2.5 + posWS.y * 5.0).x;
                    float fine = noised(warped * 6.2 - posWS.y * 9.0).x;
                    float strand = abs(0.66*mid + 0.34*coarse + 0.15*(fine-0.5) - 0.5);
                    float bk = smoothstep(0.05, 0.30, breaker);   // a faint breaker drew its lace contours as thin closed loops all round the boat
                    float lace = 1.0 - smoothstep(0.012, 0.074 * lerp(0.7, 1.7, bk), strand);
                    float flecks = smoothstep(0.51, 0.78, 0.38*coarse + 0.46*fine + 0.16*fn);
                    float cover = lerp(max(flecks, lace * (0.44 + 0.56*fine)), 0.30, smoothstep(0.006, 0.05, footprint));
                    breakerFoam = saturate(0.92 * breaker * bk * cover * _WakeFoam);
                    wakeFoam = max(wakeFoam, breakerFoam);
                    wakeAir = max(wakeAir, saturate(0.20 * breaker * (0.5+coarse) * _WakeFoam));
                }
                float contact = 0;
                [unroll] for (int ci = 0; ci < 10; ci++)
                {
                    float4 c = uContacts[ci];
                    if (c.w > 0.0) contact += c.w * (1.0 - smoothstep(0.25, 1.0, length(float2(posWS.x, -posWS.z) - c.xy) / max(c.z, 1e-3)));
                }
                contact = saturate(contact) * smoothstep(0.32, 0.62, fn + 0.35 * saturate(contact)) * _WakeFoam * FL_WakeLayerKeep(9);
                if (_WakeDebug == 1.0 || _WakeDebug == 2.0) wakeFoam = 0.0;
                if (_WakeDebug == 1.0 || _WakeDebug == 3.0) wakeAir = 0.0;
                if (_WakeDebug != 0.0) contact = 0.0;
                wakeFoam = max(wakeFoam, kelvin.foam * saturate(_WakeFoam) * FL_WakeLayerKeep(5));
                // The bake supplies grain-scale foam. Preserve the local blade,
                // hull and landing froth that an isolated hull bake cannot see.
                float particleMode = saturate(_WakeParticleMode);
                float freshFoam = smoothstep(0.12, 0.78, wl.youth);
                float churnKeep = 0.10 + 0.24 * freshFoam * smoothstep(0.04, 0.60, wl.density);
                // Baked wake: grains carry only the churned zone behind the transom; further back the lace returns.
                float laceBack = _FLWakeHandover.z > 0.5 ? smoothstep(_FLWakeHandover.x, _FLWakeHandover.y, 1.0 - wl.youth) : 0.0;
                churnKeep = lerp(churnKeep, 1.0, laceBack);
                wakeFoam *= lerp(1.0, churnKeep, particleMode) * (1.0 - 0.65 * troughLane);
                if (_WakeDebug == 0.0)
                    wakeFoam = max(wakeFoam, max(breakerFoam, 0.64 * contactFroth));
                float laceDark = 0.0;
                // Pockets of entrained air are visible through the gaps in the
                // foam. The local froth falls away before the detached wake.
                float airKeep = 0.10 + 0.31 * smoothstep(0.12, 0.78, wl.density);
                wakeAir *= lerp(1.0, lerp(airKeep, 1.0, laceBack), particleMode);
                if (_WakeDebug == 0.0)
                    wakeAir = max(wakeAir, particleMode * (0.09 * contactFroth + 0.12 * breakerFoam));
                // Baked wake: expanding open cells from the foam map (WakeFoamMap.compute); the 3D grains only carry the young core
                float mapOpacity = 1.0, mapW = 0.0;
                [branch] if (_FLFoamMapXf.w > 0.5 && _WakeDebug == 0.0)
                {
                    float mapAir;
                    float2 qMap = posWS.xz - float2(uWakeMaskDrift.x, -uWakeMaskDrift.y) * uTime;   // water frame (drift is in the web frame)
                    float mapFoam = FL_FoamMap(posWS.xz, qMap, footprint, dist, mapOpacity, mapAir) * saturate(_WakeFoam);
                    wakeFoam = max(wakeFoam, mapFoam);
                    wakeAir = max(wakeAir, mapAir * saturate(_WakeFoam));
                    mapW = saturate(mapFoam / max(wakeFoam, 1e-4));
                }
                // intersection foam fades out much sooner than the rest (and at grazing angles): along a gently shelving far shore a
                // long run of shallow water drew it as one bright line at the waterline
                float interFade = (1.0 - smoothstep(80.0, 400.0, dist)) * smoothstep(0.02, 0.15, NdotV);
                float inter = 0, collar = 0;
                #if defined(_FL_REFR)
                    inter = (1.0 - smoothstep(0.0, _FoamDepth, thick)) * smoothstep(0.0, 0.03, thick + 0.02);
                    inter *= smoothstep(0.30, 0.75, fn + (1.0 - saturate(thick / _FoamDepth)) * 0.45) * _FoamAmount * interFade;
                    // contact collar: a thin, broken ring of white water hugging every hull, strut and foil that breaks the surface,
                    // wider and denser where the wake field holds churned water
                    collar = (1.0 - smoothstep(0.02, 0.10 + 0.25 * wakeAir, thick)) * smoothstep(-0.01, 0.045 + 0.03 * fn, thick + 0.01);   // soft, noise-modulated start: scene depth is per screen pixel
                    collar *= smoothstep(0.25, 0.6, fn + 0.3) * saturate(0.45 + 1.5 * wakeAir + contact) * _ContactFoam * interFade;
                    float cutK = 1.0 - _FlShoreFoamCut * (1.0 - saturate(3.0 * wakeAir + 2.0 * contact));   // hulls keep their collar; a bare shallow shelf loses it
                    inter *= 1.0 - _FlShoreFoamCut; collar *= cutK;
                #endif
                if (_WakeDebug != 0.0) collar = 0.0;
                collar *= FL_WakeLayerKeep(9);
                // foam discipline: glassy contact is the default; the collar and contact blobs only show where the contact line is breaking
                {
                    float glassy = collarWave.w * pressure.bowWeight * bowFade;
                    collar *= 1.0 - glassy; contact *= 1.0 - glassy;
                }
                // whitewater on the surface along each wet hull, streaming aft (FoilLabHullFoam.hlsl); zero when the texture is missing
                FLHullFoam hullTex = FL_HullFoam(wakeWebXZ, footprint);
                if (_WakeDebug != 0.0) hullTex.cover = 0.0;
                float foam = saturate(max(max(max(cap, inter), max(streak, shoreFoam)), max(max(max(wakeFoam, contact), collar), hullTex.cover)))
                           * (1.0 - smoothstep(300.0, 1200.0, dist));

                // ---- composite (display space, like the rest of this project) -----
                // the opaque texture already holds display-referred colour, so the bed is blended in display space
                float3 inscTone = ToneMap(inscatter);
                float3 bodyTone = haveScene ? sceneCol * Tr + inscTone * (1.0 - Tr) : inscTone;
                bodyTone *= 1.0 - 0.35 * troughLane;   // dark trough body; the cyan bubble layer below is drawn over it untouched
                // Bubbles scatter local incident light below the interface. Water filters
                // their contribution before Fresnel reflection and sun glitter are applied.
                float bubbleCoverage = wakeAir * _WakeAirStrength * (1.0 - smoothstep(160.0, 520.0, dist));
                float3 bubbleLight = (0.52 * amb + 0.32 * sunCol * lightIn + 0.06 * floorLight)
                                   * exp(-ext * wl.airDepth / max(0.4, NdotV));
                bodyTone = lerp(bodyTone, ToneMap(bubbleLight * (FL_PhysicalWake() ? FLWL_SUB_TINT : float3(1.0, 1.0, 1.0)) + 0.20 * inscatter), saturate(bubbleCoverage));
                bodyTone *= 1.0 - 0.18 * saturate(contact + collar);
                {   // the slow wake under the surface: a short smear of fine bubbles behind each transom, and each wavelet's face
                    // letting a little more or less of the water's own light up to a camera overhead
                    float3 kAir = (0.52 * amb + 0.32 * sunCol * lightIn + 0.06 * floorLight) * exp(-ext * 0.45 / max(0.4, NdotV));
                    bodyTone = lerp(bodyTone, ToneMap(kAir + 0.20 * inscatter), saturate(0.22 * kelvin.air) * (1.0 - smoothstep(160.0, 520.0, dist)));
                    // a wavelet face tilted toward the sun takes in more light than the one tilted away: the relief an overhead
                    // camera reads (the mirror alone shows almost nothing straight down)
                    float kFace = -dot(kelvin.slope, float2(L.x, -L.z)) / max(L.y, 0.3);
                    // only for a camera looking down: at a low angle the mirror carries the relief and this drew dark stains
                    float overK = smoothstep(0.35, 0.8, V.y);
                    bodyTone *= 1.0 + overK * _FLKelvinLook2.z * 4.0 * clamp(kFace, -0.6, 0.6);
                    // the ambient ripples get the same relief, or from overhead the sea around the wake is a flat sheet of colour
                    float aFace = -dot(slope + capSlope, float2(L.x, -L.z)) / max(L.y, 0.3);
                    bodyTone *= 1.0 + 2.0 * _FLKelvinLook2.z * clamp(aFace, -0.3, 0.3) * overK * (1.0 - smoothstep(60.0, 200.0, dist));
                    // the stirred lane: water from a little deeper, a touch greener and clearer than the surface around it
                    bodyTone = lerp(bodyTone, bodyTone * float3(0.86, 1.10, 1.04), 0.8 * kelvin.lane);
                    // the glassy slick mirrors the sky evenly: paler and greyer than the rippled water round it, seen from above
                    bodyTone = lerp(bodyTone, bodyTone * float3(1.30, 1.20, 1.14), 0.8 * overK * kelvin.slick);
                }
                float3 col = lerp(bodyTone, reflTone, saturate(F * _ReflStrength));   // the one place _ReflStrength applies (probe and planar alike)
                {   // art direction: broad wrap-diffuse sun sheen on wave faces turned toward the sun, tinted by the live sun colour (works down-sun too)
                    float wrapL = saturate(dot(N, L) * 0.5 + 0.5);
                    float slopeK = lerp(0.35, 1.0, saturate(length(slopeTot) * 3.0));
                    // Down-sun nearly every visible face is sun-facing, so a white sheen (~0.11 sun, ~8x the body) covered the whole sea
                    // in pale haze. Light leaving the water there is the column's own colour: tint it teal and drop it below the body.
                    float awaySheen = saturate(_AwaySunSheen) * offSun;
                    float3 sheenTint = lerp(1.0.xxx, liftHue * 0.55, awaySheen) * lerp(1.0, 0.5, awaySheen * awaySun);
                    float3 sheen = sunCol * sheenTint * (wrapL * wrapL * wrapL) * slopeK * INV_PI * 0.35 * _SunSheenStrength
                                 * smoothstep(0.0, 0.18, L.y) * (1.0 - smoothstep(600.0, 3000.0, dist));
                    col += ToneMap(sheen) * (1.0 - saturate(F * _ReflStrength) * 0.5);
                }
                if (_WakeDebug == 0.0)
                {
                    float3 crestLight = (amb * 0.65 + sunCol * NdotL * 0.35 + 0.09 * floorLight)
                        * lerp(_ShallowColor.rgb, _FoamColor.rgb, 0.32);
                    col = lerp(col, ToneMap(crestLight), 0.16 * wakeCrest * (0.65 + 0.7 * fn));
                }
                col *= 1.0 - 0.07 * gust;   // a gust patch reads darker: its ripples mirror less of the bright sky
                col += Disp(ToneMap(glint + 1e-5)) * step(0.0001, spec);
                float3 foamLit = _FoamColor.rgb * (amb * 0.9 + sunCol * NdotL * 0.55 + 0.12 * floorLight);
                // wake foam is matte aerated bubbles (roughness ~0.9): a broad, faint sun lobe instead of the water's sharp glint,
                // tinted by the sun (warm at sunset), slightly brighter while fresh
                float wakeShare = saturate(wakeFoam / max(foam, 1e-4));
                float roughSun = FL_WaterF(dot(V, H)) * FL_WaterLobe(nh, NdotV, NdotL, 0.656) * smoothstep(-0.01, 0.06, L.y);
                float foamDiffuse = lerp(lerp(0.70, 1.12, wl.foamTexture) * lerp(0.77, 1.0, wl.youth), 1.12, mapW);
                foamLit *= lerp(1.0, foamDiffuse, wakeShare);
                foamLit += sunCol * roughSun * 0.5 * wakeShare;
                {   // hull foam: bright bubble walls, darker hollows, and fine specks catching the sun
                    float hullShare = saturate(hullTex.cover / max(foam, 1e-4));
                    float hc = max(hullTex.cover, 1e-4);
                    float hullDiffuse = (0.70 + 0.45 * hullTex.albedo / hc) * (0.80 + 0.35 * hullTex.height / hc);
                    foamLit *= lerp(1.0, hullDiffuse, hullShare);
                    foamLit += sunCol * (roughSun * 0.5 + 0.25 * NdotL * hullTex.sparkle / hc) * hullShare;
                }
                // Wet strands retain some water reflection. Newly churned clumps cover more of it.
                float wakeOpacity = lerp(lerp(0.70, 0.94, saturate(0.65 * wl.youth + 0.35 * wl.foamTexture)), mapOpacity, mapW);
                col *= 1.0 - 0.38 * laceDark;   // dark Voronoi pore centres (particle mode; x1.0 in legacy mode)
                col = lerp(col, ToneMap(foamLit), foam * lerp(0.92, wakeOpacity, wakeShare));
                // whitecaps: matte lit lace (warm in sun, cool slate in shade through the sun and sky terms, never flat white)
                float distCap = 1.0 - smoothstep(300.0, 1200.0, dist);
                [branch] if (capA > 0.002 || trailB > 0.002)
                {
                    // foam shading normal: the lace gradient tilts the water normal modestly (strands catch the light)
                    float3 Nf = normalize(N + float3(foamN.x, 0.0, foamN.z) * 0.6);
                    float NdLf = saturate(dot(Nf, L));
                    float aF = pow(1.0 - _WVCapSmooth, 4.0);
                    float roughLobe = FL_WaterF(dot(V, H)) * FL_WaterLobe(nh, max(dot(Nf, V), 0.03), NdLf, aF) * smoothstep(-0.01, 0.06, L.y);
                    // sun (N.L, already times the sail / cloud shadow terms in sunCol) + the sky's ambient probe: in shadow only the sky
                    // term is left, so the foam reads cool slate-blue; no unlit constant outside the display-referred fallback (floorLight)
                    float3 lit = amb * 0.95 + sunCol * NdLf * 0.62 + 0.12 * floorLight;
                    float3 capLit = _FoamColor.rgb * lit + sunCol * roughLobe * 0.35;
                    col = lerp(col, ToneMap(capLit), capA * 0.93 * distCap);
                    float3 trailLit = _FoamColor.rgb * 0.75 * lit;   // same lit foam, lower albedo
                    col = lerp(col, ToneMap(trailLit), trailB * _WVTrailOpacity * distCap);
                }

                if (uCamUnder > 0.5)    // below the surface: attenuate toward the deep tint (cheap, no mirror)
                    col = lerp(col, ToneMap(_DeepColor.rgb * (amb + 0.1 * floorLight)), 1.0 - exp(-dist * 0.1));

                col = MixFog(col, i.shoreAndFog.y);   // legacy fog (passes through in physical mode)
                col = FL_HdrpFog(col, posWS);         // HDRP's height fog (physical mode only)

                // soft shoreline edge so the water never leaves a hard line against the bank
                float alpha = haveScene ? saturate(thick / 0.04) : 1.0;
                return float4(col * alpha, alpha);
            }
            ENDHLSL
        }

        // Depth + motion-vector prepass, drawn by FoilLabCustomPasses.WaterDepthPass (BeforeTransparent, after the scene copy, so the
        // refraction still reads the depth without the water). The colour pass above keeps ZWrite Off / ZTest LEqual: it passes only on the
        // nearest surface layer, the depth written here sits FL_WATER_DEPTH_BIAS behind it. HDRP never draws this LightMode itself.
        Pass
        {
            Name "FoilLabWaterPrepass"
            Tags { "LightMode" = "FoilLabWaterPrepass" }
            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertPre
            #pragma fragment FragPre

            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabWaterPressure.hlsl"
            #include "Include/FoilLabGerstner.hlsl"
            #include "Include/FoilLabFft.hlsl"
            #include "Include/FoilLabWaterSurface.hlsl"

            float _WakeDebug;   // the colour pass's material property: the pressure height follows its wake comparison mode
            #define FL_WATER_DEPTH_BIAS 0.05      // m behind the surface (spray / foam quads that sit on it keep drawing)
            #define FL_WATER_DEPTH_BIAS_REL 2e-5  // plus this fraction of the distance: far water, and the depth precision there

            struct PreAttr { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct PreV2F
            {
                float4 positionCS : SV_POSITION;
                float3 cur : TEXCOORD0;    // unjittered clip xyw of the surface point now ...
                float3 prev : TEXCOORD1;   // ... and the same world point through last frame's view-projection
            };

            PreV2F VertPre(PreAttr v)
            {
                FLWaterSurface s = FL_WaterSurface(v.positionOS, v.uv.x, _WakeDebug);
                float3 toP = s.posWS - _WorldSpaceCameraPos;
                float3 biased = s.posWS + toP * (FL_WATER_DEPTH_BIAS_REL + FL_WATER_DEPTH_BIAS * rsqrt(max(dot(toP, toP), 1e-6)));   // along the view ray: same pixel, deeper z
                float3 rel = GetCameraRelativePositionWS(s.posWS);
                PreV2F o;
                o.positionCS = TransformWorldToHClip(biased);
                float4 c = mul(UNITY_MATRIX_UNJITTERED_VP, float4(rel, 1.0));
                float4 q = mul(UNITY_MATRIX_PREV_VP, float4(rel, 1.0));   // HDRP's previous VP already takes this frame's camera-relative positions
                o.cur = c.xyw;
                o.prev = q.xyw;
                return o;
            }

            // HDRP's object motion vector: NDC delta of the unjittered clip positions, y flipped where uv starts at the top, halved (BuiltinData.hlsl)
            float4 FragPre(PreV2F i) : SV_Target0
            {
                float2 mv = 0;
                if (i.cur.z > 1e-5 && i.prev.z > 1e-5) mv = i.cur.xy / i.cur.z - i.prev.xy / i.prev.z;
                mv = clamp(mv, -1.99, 1.99);
                #if UNITY_UV_STARTS_AT_TOP
                    mv.y = -mv.y;
                #endif
                return float4(mv * 0.5, 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
