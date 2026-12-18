// BoatSail.shader — boat.js's patched sail cloth (makeSailMaterial / patchSailShader) in URP, for the Hobie's mainsail bands and jib:
// cross-cut panel seams and luff / leech / foot tapes (double cloth: darker, opaque), the woven 2.8 cm micro-grid as a bump on the shading
// normal, back-lit transmission through the dyed cloth (tint = colour^1.35, warm), the sunset rim, the "RTX" glow and the look-07 per-stripe
// back-light, the night floor, and the vertex motion (camber breathing with the pressure, a leech flutter). Per-vertex cloth coordinates
// (v along the luff, f along the chord, chord at rest) come in UV1 (HobieSails.MainCoord / JibCoord). Lit like BoatLit (URP PBR for the sun,
// SH environment, HemisphereLight fill, boat.js's bounce / rim / nav-light patch, three's tone mapping). Globals from BoatLookDriver.
// Differences: no shadow normal-offset turned toward the light (URP's own bias stays), and the transmission / back-light gate uses URP's main light.
// HDRP: SSAO darkens the ambient and (by directLightingStrength) the sun; the depth prepass writes HDRP's normal buffer for SSAO.
Shader "FoilLab/BoatSail"
{
    Properties
    {
        _BaseColor ("Cloth colour (linear)", Color) = (1, 1, 1, 1)
        _Roughness ("Roughness", Range(0, 1)) = 0.8
        _EnvIntensity ("Env map intensity", Range(0, 2)) = 1
        _SailBand ("Band from, to (luff fraction), panels, chord scale", Vector) = (0, 1, 1, 1)
        _SailGeo ("Luff height m, seam slope, seam half width m", Vector) = (1, 0.03, 0.009, 0)
        _SailTape ("Luff sleeve, leech tape, foot tape (m)", Vector) = (0.045, 0.025, 0.025, 0)
        _SailMotion ("Pressure, leech flutter, phase, luff", Vector) = (0.5, 0.3, 0, 0)
        _SailTrans ("Transmission (RIG.cloth.trans, scaled by daylight)", Float) = 0.30
        _SailLobe ("Forward scatter (RIG.cloth.transLobe)", Float) = 1.6
        _SailBack ("Back-light strength, power", Vector) = (1.35, 2.5, 0, 0)
        _SailFilm ("Film / scrim panel (0 woven Dacron, 1 monofilm: smoother, diagonal scrim grid)", Range(0, 1)) = 0
        _SailTension ("Sheet tension 0..1, wrinkle strength, battens on (1 mainsail), twist strength", Vector) = (0.5, 1, 0, 1)
        _SailWindow ("Jib window: u0, u1, v0, v1 (chord / luff fractions; u1 <= u0 = none)", Vector) = (0, 0, 0, 0)
        _SailWindowB ("Jib window: x frame width (luff lengths), y 1 = this material is the clear pane, w corner radius", Vector) = (0, 0, 1, 0)
        [HideInInspector] _SrcBlend ("Src blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst blend", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
        [NoScaleOffset] _ClothTex ("Sail fabric (linear): RG normal, B height, A occlusion", 2D) = "gray" {}
        _ClothTexP ("Sail fabric: x tiles per m (0 = off), y normal strength, z occlusion strength, w relief depth (m)", Vector) = (0, 1, 0.6, 0.0008)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        // Shared by both passes: the material buffer (identical in every pass for the SRP batcher) and the cloth motion,
        // so the depth prepass puts the sail exactly where the lit pass draws it.
        HLSLINCLUDE
        #include "Include/FoilLabSun.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _SailBand, _SailGeo, _SailTape, _SailMotion, _SailBack, _SailTension, _ClothTexP, _SailWindow, _SailWindowB;
            float _Roughness, _EnvIntensity, _SailTrans, _SailLobe, _Cull, _SailFilm, _SrcBlend, _DstBlend, _ZWrite;
        CBUFFER_END
        #include "Include/FoilLabSailWindow.hlsl"
        float _FlSailTime, _FlSailTimePrev;
        // the window in the sail's own coordinates (x = height fraction, y = chord fraction, z = chord m); aspect = chord m / luff m
        float4 FL_WindowB(float3 sail) { float4 b = _SailWindowB; b.z = max(sail.z * _SailBand.w, 1e-3) / max(_SailGeo.x, 1e-3); return b; }

        // Breathing, leech flutter and luffing share displacement across colour, depth and shadow passes.
        float3 FL_SailDisplaceAt(float3 positionOS, float3 normalOS, float3 sail, float time)
        {
            float sv = sail.x, sf = saturate(sail.y), ch = sail.z;
            float P = _SailMotion.x, tt = time + _SailMotion.z;
            float belly = sin(3.14159265 * sf) * (0.35 + 0.65 * sv * (1.0 - 0.4 * sv));
            float br = P * (0.55 * sin(tt * 1.7 + sv * 1.3) + 0.3 * sin(tt * 2.9 + 0.7) + 0.15 * sin(tt * 5.3 + sf * 2.0));
            float lm = smoothstep(0.8, 1.0, sf) * (0.4 + 0.6 * sv);
            float fl = _SailMotion.y * lm * (0.65 * sin(tt * 19.0 - sv * 26.0) + 0.35 * sin(tt * 31.0 - sv * 47.0 + 1.3));
            float3 sn = normalOS / max(length(normalOS), 1e-6);
            // The luff stays attached while wind spills into a traveling ripple in the forward panel.
            float luffEnvelope = smoothstep(0.02, 0.16, sf) * (1.0 - smoothstep(0.16, 0.45, sf));
            float luff = _SailMotion.w * luffEnvelope * sin(tt * 13.0 - sv * 21.0 - sf * 12.0);
            // Sheet tension flattens the belly; an eased sheet lets the upper leech twist off to leeward (shared by every pass).
            float T = _SailTension.x;
            belly *= lerp(1.0, 0.72, T);
            float twist = _SailTension.w * (1.0 - T) * smoothstep(0.4, 1.0, sv) * smoothstep(0.45, 1.0, sf) * ch * 0.03;
            float displacement = ch * 0.011 * belly * br + 0.016 * fl + ch * 0.014 * luff + twist;
            return positionOS + sn * displacement * smoothstep(0.0, 0.15, sf);
        }
        float3 FL_SailDisplace(float3 positionOS, float3 normalOS, float3 sail) { return FL_SailDisplaceAt(positionOS, normalOS, sail, _FlSailTime); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "ForwardOnly" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #define FL_NO_BOAT_CUBE   // sails would reflect a blurred copy of themselves from the boat's own cube
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabBoatSurface.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Include/FoilLabBoatPatch.hlsl"
            #include "Include/FoilLabClothTex.hlsl"
            TEXTURE2D(_ClothTex); SAMPLER(sampler_ClothTex);

            float3 _FlHemiSky, _FlHemiGround, _FlSailSun;
            float _FlSailDay;
            static const float BattenV[8] = { 0.12, 0.25, 0.38, 0.51, 0.63, 0.75, 0.86, 0.94 };   // HobieSails.BattenV (luff fraction)

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float3 sail : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 sail : TEXCOORD2; };

            Varyings Vert(Attributes IN)
            {
                float3 pos = FL_SailDisplace(IN.positionOS, IN.normalOS, IN.sail);
                Varyings o;
                o.positionWS = TransformObjectToWorld(pos);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.sail = IN.sail;
                return o;
            }

            float4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float4 winB = FL_WindowB(i.sail); bool pane = winB.y > 0.5;
                float2 win = FL_SailWindow(float2(i.sail.y, i.sail.x), _SailWindow, winB);
                clip(FL_SailWindowKeep(float2(i.sail.y, i.sail.x), _SailWindow, winB));   // open where the clear window is; the pane keeps only that
                float3 clothNormal = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                float3 n = clothNormal;
                float3 albedo = _BaseColor.rgb;
                float rough = _Roughness;
                // ---- panel seams, luff sleeve, leech and foot tapes (SAIL_FS_MAIN)
                float sv = i.sail.x, sf = i.sail.y, sc = i.sail.z * _SailBand.w;
                float bandLen = max(_SailBand.y - _SailBand.x, 1e-3);
                float panelM = max(_SailGeo.x * bandLen / max(_SailBand.z, 1.0), 0.05);
                float s = (sv + (1.0 - sf) * _SailGeo.y - _SailBand.x) / bandLen * _SailBand.z;
                float ds = max(fwidth(s), 1e-4);
                float hw = _SailGeo.z / panelM;
                float d = abs(frac(s + 0.5) - 0.5);
                float seam = saturate((hw - d) / ds + 0.5) * saturate(2.0 * hw / ds);
                float dL = sf * sc, dE = (1.0 - sf) * sc, dF = sv * _SailGeo.x;
                float aL = max(fwidth(dL), 1e-4), aE = max(fwidth(dE), 1e-4), aF = max(fwidth(dF), 1e-4);
                float tape = max(max(1.0 - smoothstep(_SailTape.x - aL, _SailTape.x + aL, dL), 1.0 - smoothstep(_SailTape.y - aE, _SailTape.y + aE, dE)),
                                 1.0 - smoothstep(_SailTape.z - aF, _SailTape.z + aF, dF));
                tape = max(tape, win.y);   // the window's border is double cloth: a reinforced frame
                float seamT = (1.0 - 0.68 * seam) * (1.0 - 0.78 * tape);
                albedo *= 1.0 - 0.055 * seam - 0.075 * tape;
                // ---- construction detail (metres from the corners): batten pockets, reinforced corner patches with cringles, zig-zag stitching
                float H = _SailGeo.x;
                float dHead = (1.0 - sv) * H;
                float pocket = 0.0, pocketEdge = 0.0;
                if (_SailTension.z > 0.5)
                {
                    [unroll] for (int bi = 0; bi < 8; bi++)
                    {
                        float dv = abs(sv - BattenV[bi]) * H, a = max(fwidth(dv), 1e-4);
                        float inLen = 1.0 - smoothstep(0.55 - a, 0.55 + a, dE);
                        pocket = max(pocket, (1.0 - smoothstep(0.034 - a, 0.034 + a, dv)) * inLen);
                        pocketEdge = max(pocketEdge, saturate(1.0 - abs(dv - 0.04) / (a + 0.0012)) * inLen);
                    }
                }
                float rTack = length(float2(dF, dL)), rClew = length(float2(dF, dE)), rHead = length(float2(dHead, dL));
                float rP = min(min(rTack, rClew), rHead * 1.35);
                float aP = max(fwidth(rP), 1e-4);
                float cpatch = 1.0 - smoothstep(0.20 - aP, 0.20 + aP, rP);
                float patchEdge = saturate(1.0 - abs(rP - 0.185) / (aP + 0.0012));
                float gT = length(float2(dF - 0.055, dL - 0.055)), gC = length(float2(dF - 0.055, dE - 0.055)), gH = length(float2(dHead - 0.05, dL - 0.045));
                float gr = min(min(gT, gC), gH), gA = max(fwidth(gr), 1e-4);
                float hole = 1.0 - smoothstep(0.0125 - gA, 0.0125 + gA, gr);
                float ring = (1.0 - smoothstep(0.024 - gA, 0.024 + gA, gr)) - hole;
                // zig-zag thread: a seam-centred sine of stitches runs along the chord (w), fading out when the stitches fall under a pixel
                float w = dL, sm = (frac(s + 0.5) - 0.5) * panelM;
                float zz = 0.0055 * (abs(frac(w / 0.018) * 2.0 - 1.0) * 2.0 - 1.0);
                float stFade = 1.0 - smoothstep(0.25, 0.6, fwidth(w) / 0.018);
                float thread = stFade * (1.0 - smoothstep(0.0009, 0.0017 + fwidth(sm), abs(sm - zz)));
                float dashA = stFade * step(frac(rP / 0.0105), 0.55);
                thread = max(thread, max(patchEdge * dashA, pocketEdge * step(frac(dL / 0.012), 0.55) * stFade));
                albedo *= 1.0 - 0.18 * cpatch - 0.07 * pocket;
                albedo = lerp(albedo, float3(0.78, 0.76, 0.70) * (0.35 + 0.65 * saturate(dot(albedo, 0.33))), 0.55 * thread);
                albedo = lerp(albedo, float3(0.55, 0.53, 0.5), ring);   // stainless cringle
                albedo = lerp(albedo, 0.0, hole * 0.9);
                seamT *= (1.0 - 0.88 * pocket) * (1.0 - 0.85 * cpatch) * (1.0 - 0.95 * saturate(ring + hole));
                // ---- woven cloth: warp along the chord, weft up the luff (2.8 cm) as a pillow bump on the shading normal, faded below a pixel
                {
                    float wu = dL / 0.028, wv = dF / 0.028;
                    float fw = 1.0 - smoothstep(0.18, 0.45, max(max(fwidth(wu), fwidth(wv)), 1e-5));
                    float pil = sin(6.2831853 * wu) * sin(6.2831853 * wv);
                    float hgt = fw * 0.0006 * pil + 0.0010 * seam + 0.0007 * tape + 0.0009 * pocket + 0.0006 * cpatch + 0.0004 * thread + 0.0011 * ring;
                    // film panels: a fine diagonal scrim grid instead of the woven pillow
                    float gu = (dL + dF) / 0.014, gv = (dL - dF) / 0.014;
                    float gfw = 1.0 - smoothstep(0.25, 0.6, max(fwidth(gu), fwidth(gv)));
                    float scrim = gfw * _SailFilm * (smoothstep(0.42, 0.5, abs(frac(gu) - 0.5)) + smoothstep(0.42, 0.5, abs(frac(gv) - 0.5)));
                    hgt += 0.00045 * scrim;
                    albedo *= 1.0 - 0.05 * scrim;   // monofilm scrim grid reads at distance, not just close up
                    // tension wrinkles: creases fan out of the tack and clew when sheeted hard, relaxed when eased
                    {
                        float aC = atan2(dF, max(dE, 1e-3)), aT = atan2(dF, max(dL, 1e-3));
                        float phC = aC * 16.0 + sin(aC * 5.0) * 1.4, phT = aT * 13.0 + sin(aT * 4.0 + 1.0) * 1.2;
                        float wf = 1.0 - smoothstep(0.8, 2.0, max(fwidth(phC), fwidth(phT)));
                        float fanC = (1.0 - smoothstep(0.3, 1.9, rClew)) * smoothstep(0.1, 0.35, rClew);
                        float fanT = (1.0 - smoothstep(0.3, 1.5, rTack)) * smoothstep(0.1, 0.35, rTack);
                        hgt += wf * _SailTension.x * _SailTension.y * 0.0020 * (fanC * sin(phC) + fanT * sin(phT));
                    }
                    float3 dpx = ddx(i.positionWS), dpy = ddy(i.positionWS);
                    float3 r1 = cross(dpy, n), r2 = cross(n, dpx);
                    float det = dot(dpx, r1);
                    float3 grad = sign(det) * (ddx(hgt) * r1 + ddy(hgt) * r2);
                    n = normalize(abs(det) * n - grad);
                    albedo *= 1.0 + fw * 0.055 * pil;   // weave contrast survives to trapezed-out distance
                    rough = clamp(rough + fw * 0.14 * pil + 0.05 * seam, 0.04, 1.0);
                    if (_ClothTexP.x > 0.0)
                    {   // the real fabric over the woven micro-grid's place: normal, parallax depth, cavity occlusion; tapes and patches (double cloth) keep it, seams crease through it
                        float fOcc, fH;
                        FL_ClothTex(TEXTURE2D_ARGS(_ClothTex, sampler_ClothTex), float2(dL, dF), i.positionWS, GetWorldSpaceNormalizeViewDir(i.positionWS), _ClothTexP, n, fOcc, fH);
                        albedo *= lerp(0.8, 1.04, fH) * fOcc;
                        rough = clamp(rough + 0.12 * (1.0 - fOcc) - 0.05 * (fH - 0.5), 0.04, 1.0);
                    }
                    // film panels are glossy plastic (smoothness 0.65-0.8), Dacron and the luff sleeve stay matte (0.2-0.35); patches, pockets and tapes are rougher still
                    rough = lerp(rough, 0.28, _SailFilm * (1.0 - saturate(tape + cpatch + pocket)));
                    rough = lerp(rough, 0.74, saturate(0.8 * tape + 0.7 * cpatch + 0.4 * pocket));
                    rough = lerp(rough, 0.34, saturate(ring));
                }
                if (pane) { albedo = 0.03 * _BaseColor.rgb; rough = 0.05; n = clothNormal; }   // clear plastic: a sheen and a trace of tint
                float3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                InputData dd = (InputData)0;
                dd.positionWS = i.positionWS; dd.positionCS = i.positionCS; dd.normalWS = n; dd.viewDirectionWS = v;
                dd.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                dd.bakedGI = SampleSH(n);
                dd.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                dd.shadowMask = 1;
                SurfaceData sd = (SurfaceData)0;
                float2 ao = float2(1.0, 1.0);   // no SSAO on cloth: its un-accumulated noise and blur drew dark specks and smudges on the sail (the AO is of whatever lies behind it)
                sd.albedo = albedo; sd.metallic = 0; sd.smoothness = 1 - rough; sd.occlusion = _EnvIntensity * ao.x; sd.alpha = 1;
                sd.emission = _BaseColor.rgb * 0.05 * _FlSailDay;   // emissive = colour × 0.05 × daylight (glowMats)
                Light L = GetMainLight(dd.shadowCoord);
                // Bias toward the illuminated side even when viewing the transmitting side of the cloth.
                float3 shadowNormal = dot(clothNormal, L.direction) < 0.0 ? -clothNormal : clothNormal;
                // look the shadow up just off the cloth on the sun's side: sampled on the (displaced, double-sided) sheet itself it shadowed
                // itself in crawling, texel-blocky streaks that morphed as the sail flexed; a few cm (more with distance, as cascade texels
                // grow) clears its own depth while the mast, the other sail and the crew still shadow it
                float shOff = 0.05 + 0.004 * length(GetWorldSpaceViewDir(i.positionWS));
                float visibility = FL_SunVisibility(i.positionCS, i.positionWS + (shadowNormal + L.direction) * (0.5 * shOff), shadowNormal);
                FL_DirectOcclusion = visibility * ao.y;
                float3 c = UniversalFragmentPBR(dd, sd).rgb;
                FL_DirectOcclusion = 1.0;
                if (pane) return float4(toneMapping(c) + float3(0.90, 0.95, 1.0) * 0.012, saturate(0.04 + 0.6 * pow(1.0 - saturate(dot(n, v)), 4.0)));   // polycarbonate: almost clear, a faint cool haze and the sheet's sheen (premultiplied)
                c += lerp(_FlHemiGround, _FlHemiSky, 0.5 * n.y + 0.5) * albedo * INV_PI * ao.x;
                // the sky (or the sea) behind thin cloth glows through it whatever the sun does, so the shaded side is not a flat wall; seams, tapes and pockets block it
                c += lerp(_FlHemiGround, _FlHemiSky, 0.5 - 0.5 * n.y) * albedo * INV_PI * ao.x * (1.3 * _SailTrans) * seamT;
                // ---- transmission, rim, glow and per-stripe back-light (SAIL_FS_RE), for the sun's light
                {
                    float3 Ld = L.direction;                                   // toward the light
                    float3 lc = L.color * visibility * L.shadowAttenuation;                 // three's colour / π, shadowed
                    float gate = smoothstep(0.80, 0.96, dot(Ld, _FlSailSun));
                    float back = saturate(-dot(clothNormal, Ld));
                    float vl = dot(-v, Ld);
                    float lobe = pow(saturate(vl), 8.0);
                    float3 tint = pow(max(albedo, 0.0), 1.35) * float3(1.0, 0.88, 0.72);
                    float trans = _SailTrans * (0.25 + 0.75 * _FlSailDay);
                    c += lc * tint * (trans * gate * seamT * back * (0.35 + _SailLobe * lobe));
                    float rim = pow(1.0 - abs(dot(n, v)), 3.0) * smoothstep(0.1, 0.7, vl);
                    c += lc * (tint * 0.5 + float3(0.16, 0.10, 0.05)) * (trans * gate * rim * seamT * 0.65);
                    float3 warpAxis = cross(n,float3(0,1,0));
                    float3 halfDir = SafeNormalize(v+Ld);
                    float fiber = dot(SafeNormalize(warpAxis),halfDir);
                    float sheen = exp2(-22.0*fiber*fiber)*pow(1.0-saturate(dot(n,v)),3.0);
                    c += lc * 0.055 * sheen * seamT * saturate(dot(n,Ld));
                    float glow = pow(saturate(vl), 5.0)*0.38;
                    c += lc * (tint * float3(1.0, 0.84, 0.6)) * (trans * gate * seamT * seamT * back * glow * 0.65);
                    float bk = pow(saturate(vl), _SailBack.y) * back;
                    c += lc * albedo * (_SailBack.x * _FlSailDay * gate * seamT * seamT * bk);
                }
                c += albedo * ((1.0 - _FlSailDay) * 0.08);                     // look 09: night floor (LOOK.night.sailFloor)
                float wk; c += BoatPatchAdd(i.positionWS, n, v, albedo, lerp(0.04.xxx, albedo, 0), float2(1, 1), wk) * ao.x;
                return float4(toneMapping(c), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            ZClip [_ZClip]
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertDepth
            #pragma fragment FragDepth
            #include "Include/FoilLabBoatSurface.hlsl"

            struct DepthAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float3 sail : TEXCOORD1; };
            struct ShadowVaryings { float4 positionCS : SV_POSITION; float3 sail : TEXCOORD0; };
            ShadowVaryings VertDepth(DepthAttributes IN)
            {
                float3 pos = FL_SailDisplace(IN.positionOS, IN.normalOS, IN.sail);
                ShadowVaryings o; o.positionCS = TransformWorldToHClip(TransformObjectToWorld(pos)); o.sail = IN.sail; return o;
            }

            half4 FragDepth(ShadowVaryings i) : SV_Target { clip(FL_SailWindowKeep(float2(i.sail.y, i.sail.x), _SailWindow, FL_WindowB(i.sail))); return 0; }
            ENDHLSL
        }

        // Populate HDRP depth and normals for fog, cloud compositing and SSAO.
        Pass
        {
            Name "DepthForwardOnly"
            Tags { "LightMode" = "DepthForwardOnly" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertDepth
            #pragma fragment FragDepth
            #include "Include/FoilLabBoatSurface.hlsl"

            struct DepthAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float3 sail : TEXCOORD1; };
            struct DepthVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float3 sail : TEXCOORD1; };
            DepthVaryings VertDepth(DepthAttributes IN)
            {
                DepthVaryings o; o.sail = IN.sail;
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(FL_SailDisplace(IN.positionOS, IN.normalOS, IN.sail)));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return o;
            }
            void FragDepth(DepthVaryings i, bool front : SV_IsFrontFace, out float4 outNormalBuffer : SV_Target0)
            {
                clip(FL_SailWindowKeep(float2(i.sail.y, i.sail.x), _SailWindow, FL_WindowB(i.sail)));
                float3 n = normalize(i.normalWS); n = front ? n : -n;
                FL_WriteNormalBuffer(n, _Roughness, outNormalBuffer);
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            // tags the pixels so HDRP skips its camera-only motion pass on them
            Stencil { WriteMask 32 Ref 32 Comp Always Pass Replace }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertMV
            #pragma fragment FragMV
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabMotionVectors.hlsl"
            struct MVAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float3 sail : TEXCOORD1; };
            // the flutter's own motion: the same displacement at last frame's sail time, so TAA reprojects the cloth instead of trailing it
            FL_MVVaryings VertMV(MVAttributes IN)
            {
                return FL_MVVertexMoved(FL_SailDisplace(IN.positionOS, IN.normalOS, IN.sail), FL_SailDisplaceAt(IN.positionOS, IN.normalOS, IN.sail, _FlSailTimePrev));
            }
            float4 FragMV(FL_MVVaryings i) : SV_Target0 { return FL_MVEncode(i); }
            ENDHLSL
        }
    }
    Fallback Off
}
