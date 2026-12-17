// WaterRealistic.shader — a clean, physically-motivated URP water surface that is a DROP-IN for FoilLab/Water.
//
// Physics sync: the vertex stage reads the very same uWaveA / uWaveB / uTime / uGridOffset uniforms that
// EnvironmentView feeds from WaveModel.FillUniforms, and evaluates the identical Gerstner sum (waveDisp below is
// a line-for-line copy of WaterVS.hlsl), including the shore depth fade, so the boat and foils ride exactly the
// surface that is drawn. Do not change waveDisp without changing WaveModel.Disp.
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
        _RefractStrength ("Refraction strength", Range(0, 0.25)) = 0.07

        [Header(Reflection and glint)]
        _ReflStrength ("Reflection strength", Range(0, 1.5)) = 1
        _GlintSharpness ("Sun glint sharpness", Range(0, 1)) = 0.8
        _GlintIntensity ("Sun glint intensity", Range(0, 8)) = 2.5

        [Header(Subsurface scattering)]
        _SSSColor ("SSS colour", Color) = (0.02, 0.62, 0.45, 1)
        _SSSIntensity ("SSS intensity", Range(0, 4)) = 1.2
        _SSSPower ("SSS lobe tightness", Range(1, 12)) = 4

        [Header(Fresnel)]
        _FresnelF0 ("Schlick F0", Range(0.01, 0.08)) = 0.02
        _FresnelPower ("Schlick exponent", Range(2, 8)) = 5

        [Header(Micro detail)]
        _DetailStrength ("Detail normal strength", Range(0, 2)) = 0.7
        _DetailScale ("Detail scale", Range(0.2, 4)) = 1
        _DetailFadeDist ("Detail fade distance (m)", Range(40, 2000)) = 380

        [Header(Foam)]
        _FoamColor ("Foam colour", Color) = (0.93, 0.96, 0.97, 1)
        _FoamThreshold ("Whitecap threshold", Range(0, 1)) = 0.38
        _FoamSoftness ("Whitecap softness", Range(0.02, 0.5)) = 0.2
        _FoamAmount ("Foam amount", Range(0, 3)) = 1
        _FoamDepth ("Intersection foam depth (m)", Range(0.05, 2)) = 0.45

        [Header(Output)]
        [Toggle] _ToneMap ("Tone-map in shader (project default)", Float) = 1
        _Brightness ("Brightness", Range(0.3, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FoilLabWaterRealistic"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma shader_feature_local _ _FL_WAKE
            #pragma multi_compile_local _ _FL_REFR
            #pragma multi_compile_local _ _FL_PLANAR

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(_FL_REFR)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #endif

            // ---- artist properties ------------------------------------------------------------------------------
            float4 _ShallowColor, _DeepColor, _AbsorbRGB, _SSSColor, _FoamColor;
            float _Clarity, _RefractStrength, _ReflStrength, _GlintSharpness, _GlintIntensity, _SSSIntensity;
            float _SSSPower, _FresnelF0, _FresnelPower;
            float _DetailStrength, _DetailScale, _DetailFadeDist;
            float _FoamThreshold, _FoamSoftness, _FoamAmount, _FoamDepth, _ToneMap, _Brightness;

            // ---- uniforms the existing C# drivers already feed (same names as FoilLab/Water) ---------------------
            #define NW 14
            uniform float4 uWaveA[NW];   // (dir.x, dir.z, k, omega)
            uniform float4 uWaveB[NW];   // (amp, horizontal amp, phase, wavelength)
            uniform float uTime;
            uniform float2 uGridOffset;
            uniform float2 uWindDir;
            uniform float uWindSpeed;    // knots
            uniform float uCrest;
            uniform float uCamUnder;
            uniform float uTM, uAtmExposure;
            uniform float uAtmEnvOn, uReflClamp;
            uniform float3 uAtmHor, uAtmZen;
            uniform float uPlanarOn, uPlanarStr;
            uniform float4x4 uPlanarMat;
            uniform float4 uLkRefl2;     // (.x,.y) planar fade distances
            uniform float uShoreOn;
            uniform float4 uShoreXf;
            uniform float uWakeOn, uWakeSize, uWakeHeight, uWakeTexel;
            uniform float2 uWakeOrigin;
            TEXTURE2D(uShore); SAMPLER(sampler_uShore);
            TEXTURE2D(uWake); SAMPLER(sampler_uWake);
            TEXTURE2D(uPlanarTex); SAMPLER(sampler_uPlanarTex);

            // web frame (the sim's frame, z mirrored) <-> Unity world
            float3 ToWeb(float3 p) { return float3(p.x, p.y, -p.z); }

            // ---- shared wave model: IDENTICAL to WaterVS.hlsl waveDisp / WaveModel.Disp ---------------------------
            float3 waveDisp(float2 p, float spacing)
            {
                float3 d = 0;
                [loop] for (int i = 0; i < NW; i++)
                {
                    float4 A = uWaveA[i];
                    float4 B = uWaveB[i];
                    float f = 1.0 - smoothstep(0.22 * B.w, 0.45 * B.w, spacing);
                    float th = A.z * dot(A.xy, p) - A.w * uTime + B.z;
                    float s = sin(th);
                    float c = cos(th);
                    d.x -= f * B.y * A.x * s;
                    d.z -= f * B.y * A.y * s;
                    d.y += f * B.x * c;
                }
                return d;
            }

            // shore depth fade: copy of WaterVS.hlsl (BC_3ZONE bathymetry), keeps the surface flat where the web build does
            float bathyCurve(float d)
            {
                d = max(d, 0.0);
                if (d <= 25.0) { float u = d / 25.0; return 2.0 * u * u * (3.0 - 2.0 * u); }
                if (d <= 120.0) { float u = (d - 25.0) / 95.0; return 2.0 + 2.6 * u * u * (3.0 - 2.0 * u); }
                float s = min((d - 120.0) / 180.0, 1.0);
                return 4.6 + (22.0 - 4.6) * s * s * (3.0 - 2.0 * s);
            }
            float shoreK(float2 q)
            {
                if (uShoreOn < 0.5) return 1.0;
                float2 suv = (q - uShoreXf.xy) / uShoreXf.z + 0.5;
                float2 se = min(suv, 1.0 - suv);
                float inF = smoothstep(0.0, 0.1, min(se.x, se.y));
                float dn = SAMPLE_TEXTURE2D_LOD(uShore, sampler_uShore, clamp(suv, 0.0, 1.0), 0.0).r * uShoreXf.w;
                return lerp(1.0, smoothstep(0.0, 0.50, bathyCurve(dn)), inF);
            }

            // ---- vertex ------------------------------------------------------------------------------------------
            struct Attr { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };   // uv.x = grid spacing (WaterGridBuilder)
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 p : TEXCOORD1;           // xy = undisplaced web-frame xz, z = grid spacing
                float4 shoreAndFog : TEXCOORD2; // x = shore flatten k, y = fog factor, z = wave height
            };

            V2F Vert(Attr v)
            {
                V2F o;
                float3 pw = ToWeb(v.positionOS);
                float2 p = pw.xz + uGridOffset;
                float k = shoreK(p);
                float3 d = waveDisp(p, v.uv.x) * k;
                float3 w = float3(p.x + d.x, d.y, p.y + d.z);
                #if defined(_FL_WAKE)
                    float2 wuv = (w.xz - uWakeOrigin) / uWakeSize;
                    float wh = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, clamp(wuv, 0.0, 1.0), 0.0).r;
                    float2 e = min(wuv, 1.0 - wuv);
                    wh = wh < 0.0 ? wh * 0.45 : wh;   // soft floor: the hull-pressure dip must not carve a flat-bottomed pit
                    w.y += wh * uWakeHeight * uWakeOn * smoothstep(0.0, 0.15, min(e.x, e.y)) * (1.0 - smoothstep(0.25, 0.8, v.uv.x));
                #endif
                float height = w.y;
                float2 dc = w.xz - ToWeb(_WorldSpaceCameraPos).xz;
                w.y -= dot(dc, dc) * 9.76e-8;                       // earth curvature, as the web build
                float3 ws = float3(w.x, w.y, -w.z);
                o.posWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.p = float3(p, v.uv.x);
                o.shoreAndFog = float4(k, ComputeFogFactor(o.positionCS.z), height, 0);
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
                nWeb = normalize(cross(Bv, T));
                jac = (1 + dxx) * (1 + dzz) - dxz * dzx;
            }

            // ---- noise: value noise with analytic derivatives (iq) -------------------------------------------------
            float hash12(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float3 noised(float2 x)
            {
                float2 i = floor(x), f = frac(x);
                float2 u = f * f * f * (f * (f * 6 - 15) + 10), du = 30 * f * f * (f * (f - 2) + 1);
                float a = hash12(i), b = hash12(i + float2(1, 0)), c = hash12(i + float2(0, 1)), d = hash12(i + 1);
                float k1 = b - a, k2 = c - a, k4 = a - b - c + d;
                return float3(a + k1 * u.x + k2 * u.y + k4 * u.x * u.y, du * (float2(k1, k2) + k4 * u.yx));
            }
            // slope of one scrolling layer; fades by cycles-per-pixel so it never aliases
            float2 detailLayer(float2 p, float2 dir, float scale, float speed, float amp, float footprint)
            {
                float2 perp = float2(-dir.y, dir.x);
                float2 q = float2(dot(p, dir), dot(p, perp)) * scale;
                float t = _Time.y * speed * scale;
                float3 a = noised(q - float2(t, 0));
                float3 b = noised(q * 2.13 + float2(-0.7 * t, 0.31 * t) + 17.3);
                float fade = 1.0 - smoothstep(0.25, 0.7, footprint * scale * 2.13);
                float2 g = (a.yz + 0.5 * b.yz * 2.13) * scale * amp * fade;
                return g.x * dir + g.y * perp;
            }

            // wind ripples: 8 directional octaves, no lattice. Directions are spread inside an asymmetric wind cone (max spread < 90 deg, no
            // mirrored pair), wavelengths shrink by the irrational 1.37, slope amplitude decays 0.72 per octave, every octave has its own
            // phase and a speed tied to its wavelength, and each octave samples a domain that the previous octaves have bent (plus a
            // low-frequency noise warp) so crests curve instead of forming straight intersecting lines. Octaves fade out by cycles per pixel
            // and the energy they drop is returned as extra variance, which the caller turns into roughness.
            float2 rippleSlope(float2 p, float2 wd, float footprint, out float lostVar)
            {
                float2 q = p + 3.0 * (float2(noised(p * 0.043 + 3.7).x, noised(p * 0.043 - 8.1).x) - 0.5);
                float2 g = 0;
                lostVar = 0;
                float lam = 6.0 / max(_DetailScale, 0.05);
                float amp = 0.05;
                [loop] for (int o = 0; o < 8; o++)
                {
                    float fo = (float)o;
                    float ang = (frac(0.13 + 0.618034 * fo) - 0.5) * 3.4;          // +-1.7 rad max, irregular
                    float sa, ca; sincos(ang, sa, ca);
                    float2 d = float2(wd.x * ca - wd.y * sa, wd.x * sa + wd.y * ca);
                    float k = 6.2831853 / lam;
                    float w = sqrt(9.81 * k) * 0.55;                                // speed tied to wavelength
                    float ph = 6.2831853 * frac(sin(fo * 12.9898 + 4.1) * 43758.5453);
                    float th = k * dot(d, q) - w * _Time.y + ph;
                    float s, c; sincos(th, s, c);
                    float fade = 1.0 - smoothstep(0.25, 0.6, footprint / lam);
                    g += d * (amp * c * fade);
                    lostVar += 0.5 * amp * amp * (1.0 - fade);
                    q += float2(-d.y, d.x) * (s * lam * 0.09) + d * (c * lam * 0.03);   // bend the next octave's domain
                    lam /= 1.37;
                    amp *= 0.72;
                }
                return g;
            }

            // ---- tone map (same curves as WaterFS atmTone) ---------------------------------------------------------
            float3 ToneMap(float3 e)
            {
                e *= _Brightness;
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

            float3 SampleProbe(float3 R, float perceptualRoughness)
            {
                float mip = PerceptualRoughnessToMipmapLevel(perceptualRoughness);
                float4 enc = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, R, mip);
                return DecodeHDREnvironment(enc, unity_SpecCube0_HDR);
            }

            float DGgx(float nh, float a2) { float d = nh * nh * (a2 - 1) + 1; return a2 / (PI * d * d + 1e-6); }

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

                // geometry: displaced-wave normal (web frame) + two world-space detail layers
                float3 nWeb; float jac;
                waveShade(p, footprint, 1.0, nWeb, jac);
                float2 wd = dot(uWindDir, uWindDir) > 1e-4 ? normalize(uWindDir) : float2(0.707, 0.707);
                float windK = lerp(0.35, 1.0, saturate(uWindSpeed / 16.0));
                float detailFade = 1.0 - smoothstep(0.35 * _DetailFadeDist, _DetailFadeDist, dist);
                float lostVar;
                float2 slope = rippleSlope(p, wd, footprint, lostVar);
                slope *= _DetailStrength * windK * detailFade * i.shoreAndFog.x;
                nWeb = normalize(nWeb + float3(-slope.x, 0, -slope.y));
                // ---- wake: height-field gradient bends the normal, foam channel + crest steepness drive foam -----
                float4 wk = 0; float wcr = 0;
                #if defined(_FL_WAKE)
                {
                    float2 wuv = (p - uWakeOrigin) / uWakeSize;
                    float2 cuv = clamp(wuv, 0.0, 1.0);
                    float tx = uWakeTexel;
                    float2 we = min(wuv, 1.0 - wuv);
                    float wm = uWakeOn * smoothstep(0.0, 0.15, min(we.x, we.y));
                    wk = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, cuv, 0.0);
                    float hE = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, cuv + float2(tx, 0), 0.0).r;
                    float hW = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, cuv - float2(tx, 0), 0.0).r;
                    float hN = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, cuv + float2(0, tx), 0.0).r;
                    float hS = SAMPLE_TEXTURE2D_LOD(uWake, sampler_uWake, cuv - float2(0, tx), 0.0).r;
                    float texM = tx * uWakeSize;
                    float wf = 1.0 - smoothstep(1.5 * texM, 6.0 * texM, footprint);
                    float2 wg = float2(hE - hW, hN - hS) / (2.0 * texM) * wm * 3.5 * wf;
                    nWeb = normalize(nWeb + float3(-wg.x, 0, -wg.y));
                    wcr = saturate(-(hE + hW + hN + hS - 4.0 * wk.r) * 40.0) * wm;
                    wk *= wm;
                }
                #endif
                float3 N = float3(nWeb.x, nWeb.y, -nWeb.z);          // to Unity world
                if (uCamUnder > 0.5) N = -N;

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(posWS));
                float3 L = mainLight.direction;
                float3 sunCol = mainLight.color * mainLight.shadowAttenuation;
                float NdotV = max(dot(N, V), 0.03);
                float3 amb = SampleSH(float3(0, 1, 0));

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
                float3 ext = _AbsorbRGB.rgb / clarity;
                float3 Tr = exp(-ext * thick);
                float depthK = 1.0 - exp(-thick / clarity * 0.6);
                float lightIn = saturate(L.y) * 0.65 + 0.35;
                float3 inscatter = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthK) * (max(amb, 0.25) + sunCol * lightIn * 0.4);

                // ---- subsurface scatter through thin crests, looking toward the sun -----
                float crestH = saturate(i.shoreAndFog.z / max(uCrest, 0.05) * 0.5 + 0.5);
                float steep = saturate(1.0 - jac);
                float3 Hs = normalize(L + N * 0.35);
                float sss = pow(saturate(dot(V, -Hs)), _SSSPower) * (0.25 + 0.75 * crestH) * (0.4 + 1.6 * steep);
                sss *= smoothstep(-0.02, 0.12, L.y) * (1.0 - smoothstep(120.0, 900.0, dist));
                inscatter += _SSSColor.rgb * sunCol * sss * _SSSIntensity;

                // ---- Fresnel reflection -----
                float rough = clamp(sqrt(0.0009 + footprint * footprint * 0.5 + (1.0 - detailFade) * 0.02 + lostVar * _DetailStrength * _DetailStrength * windK * windK), 0.03, 0.55);
                float F = _FresnelF0 + (1.0 - _FresnelF0) * pow(1.0 - NdotV, _FresnelPower);
                F *= lerp(1.0, 0.65, saturate(rough * 1.5));
                float3 R = reflect(-V, N);
                R.y = abs(R.y);
                // sky: the baked reflection probe when the project feeds one (uAtmEnvOn), else the project's horizon->zenith gradient
                float3 reflProbe = SampleProbe(R, rough);
                float3 reflTone = lerp(uAtmHor, uAtmZen, smoothstep(0.0, 0.6, R.y));
                if (uAtmEnvOn > 0.5 && dot(reflProbe, 1.0) > 1e-3)
                    reflTone = ToneMap(min(reflProbe, uReflClamp > 0.0 ? uReflClamp : 1e4));
                reflTone *= _ReflStrength;
                #if defined(_FL_PLANAR)
                if (uPlanarOn > 0.5)
                {
                    float4 pc = mul(uPlanarMat, float4(posWS.x, 0.0, -posWS.z, 1.0));
                    float2 uv = pc.xy / max(pc.w, 1e-4);
                    float3 nv = mul((float3x3)UNITY_MATRIX_V, float3(N.x, 0, N.z));
                    uv += float2(nv.x, nv.y * 2.2) * uPlanarStr * 0.35 * saturate(1.0 - dist / 200.0);
                    float2 e = min(uv, 1.0 - uv);
                    float edge = smoothstep(0.0, 0.03, min(e.x, e.y));
                    float4 r = SAMPLE_TEXTURE2D_LOD(uPlanarTex, sampler_uPlanarTex, clamp(uv, 0.002, 0.998), max(rough * 6.0, lerp(1.0, 3.0, saturate(dist / 300.0))));   // LOD floor: thin building edges in the half-res mirror shimmer as the ripple normals move
                    float fade = 1.0 - smoothstep(uLkRefl2.x, max(uLkRefl2.y, uLkRefl2.x + 1.0), dist);
                    reflTone = lerp(reflTone, r.rgb / max(r.a, 1e-3), saturate(r.a) * edge * fade * 0.85);
                }
                #endif

                // ---- GGX sun glint -----
                float rs = lerp(0.2, 0.012, _GlintSharpness);
                rs = clamp(sqrt(rs * rs + footprint * footprint * 0.15), 0.01, 0.5);
                float a2 = pow(rs, 4.0);
                float3 H = normalize(L + V);
                float NdotL = saturate(dot(N, L));
                float spec = DGgx(saturate(dot(N, H)), a2) * 0.25 / max(pow(saturate(dot(L, H)), 2.0), 0.1)
                           * (_FresnelF0 + (1.0 - _FresnelF0) * pow(1.0 - saturate(dot(V, H)), _FresnelPower)) * NdotL;
                spec = min(spec, 60.0) * smoothstep(-0.02, 0.08, L.y);
                float3 glint = sunCol * spec * _GlintIntensity;

                // ---- foam: Jacobian whitecaps + soft intersection foam, noise broken -----
                float2 fq = p * 1.7 + float2(_Time.y * 0.18, -_Time.y * 0.12);
                float fn = noised(fq).x * 0.6 + noised(fq * 2.7 + 11.0).x * 0.4;
                float comp = 1.0 - jac;
                float cap = smoothstep(_FoamThreshold, _FoamThreshold + _FoamSoftness, comp + (fn - 0.5) * 0.18) * _FoamAmount;
                float inter = 0;
                #if defined(_FL_REFR)
                    inter = (1.0 - smoothstep(0.0, _FoamDepth, thick)) * smoothstep(0.0, 0.03, thick + 0.02);
                    inter *= smoothstep(0.30, 0.75, fn + (1.0 - saturate(thick / _FoamDepth)) * 0.45) * _FoamAmount;
                #endif
                float foam = saturate(max(cap, inter)) * (1.0 - smoothstep(300.0, 1200.0, dist));
                float wAir = 0;
                if (wk.b + wk.a > 0.004)
                {
                    // sparse, domain-warped, physics-gated wake foam (no Voronoi)
                    float amt = saturate(wk.b * 0.4);
                    float2 wq = p * 2.5 - float2(_Time.y * 0.35, -_Time.y * 0.22);
                    float2 wrp = 0.65 * (float2(noised(wq).x, noised(wq + 7.7).x) - 0.5) + 0.35 * (float2(noised(wq * 2.13 + 3.3).x, noised(wq * 2.13 - 5.1).x) - 0.5);
                    float2 lpw = p * 1.7 + wrp * 3.2;
                    float medN = noised(lpw).x * 0.6 + noised(lpw * 2.3 + 9.1).x * 0.4;
                    float bubN = noised(lpw * 8.0 + wrp * 4.0 - _Time.y * 0.3).x * 0.55 + noised(lpw * 17.0 - 4.7).x * 0.45;
                    float drive = saturate(amt * (0.5 + 1.5 * wcr));
                    float thr = lerp(0.78, 0.42, drive);
                    float web = smoothstep(thr, thr + 0.14, medN + 0.3 * wcr) * lerp(0.45, 1.0, smoothstep(0.3, 0.72, bubN));
                    foam = max(foam, min(web * smoothstep(0.0, 0.06, amt), 0.6));
                    wAir = saturate(0.3 * wk.a + 0.1 * wk.b);
                }

                // ---- composite (display space, like the rest of this project) -----
                // the opaque texture already holds display-referred colour, so the bed is blended in display space
                float3 inscTone = ToneMap(inscatter);
                float3 bodyTone = haveScene ? sceneCol * Tr + inscTone * (1.0 - Tr) : inscTone;
                float3 col = lerp(bodyTone, reflTone, saturate(F * _ReflStrength));
                col += saturate(ToneMap(glint + 1e-5)) * step(0.0001, spec);
                float3 foamLit = _FoamColor.rgb * (amb * 0.9 + sunCol * NdotL * 0.55 + 0.12);
                col = lerp(col, ToneMap(_ShallowColor.rgb * 1.4 + 0.08), wAir * (1.0 - foam));   // turquoise aerated water
                col = lerp(col, ToneMap(foamLit), foam * 0.92);

                if (uCamUnder > 0.5)    // below the surface: attenuate toward the deep tint (cheap, no mirror)
                    col = lerp(col, ToneMap(_DeepColor.rgb * (amb + 0.1)), 1.0 - exp(-dist * 0.1));

                col = MixFog(col, i.shoreAndFog.y);

                // soft shoreline edge so the water never leaves a hard line against the bank
                float alpha = haveScene ? saturate(thick / 0.04) : 1.0;
                return float4(col * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
