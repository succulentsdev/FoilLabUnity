// SprayClump.shader — draws the SprayClumpParticles.compute pool (5..30 cm clumps, blobs and ligaments of whitewater)
// as camera-facing flipbook quads with six-way lighting (the HDRP smoke technique).
//
// Textures (Resources/, 2048 or 4096 square (any size, derived from _TexelSize), 8x8 = 64 frames, row-major from the top-left, LINEAR not sRGB, clamp):
//   FoilLabSprayClumps_RLT  R = lit from right,  G = lit from left, B = lit from top,   A = alpha / coverage
//   FoilLabSprayClumps_BBF  R = lit from bottom, G = lit from back (transmission, light behind the clump
//                           looking at the camera), B = lit from front (light on the camera side), A = foam thickness
// The quad is rotated (and for torn ligaments stretched) along the screen-projected velocity; the sun direction is
// projected onto that quad frame (right, up, toward camera) and the six lit channels are mixed by the squared
// components, plus a strong back-lit transmission term and SampleSH ambient. Missing textures (_HasTex = 0): a procedural
// soft lumpy blob stands in so the layer still runs (SprayClumpView logs one warning).
//
// Host contract: bind the compute's pool as "_Particles" (6144 x 48 B, layout below must match SprayClumpParticles.compute)
// and draw procedurally, 6 vertices per particle. Queue Transparent+8: after BowSheet (+5) / ChineSpray (+6), before
// BowSplashPoint (+12). Premultiplied (Blend One OneMinusSrcAlpha), no depth write, soft against scene depth (_FlSceneDepth)
// and against the sea (the compute's per-particle kill level), fog as BowSplashPoint's affine form.
Shader "FoilLab/SprayClump"
{
    Properties
    {
        _Opacity ("Opacity", Range(0, 1.5)) = 0.95
        _SunGain ("Sun gain", Range(0, 3)) = 1.0
        _AmbientGain ("Ambient gain", Range(0, 2)) = 0.85
        _Transmission ("Back-lit transmission", Range(0, 6)) = 2.6
        _PlayFrames ("Flipbook frames played over life", Range(1, 64)) = 40
        _SoftDepth ("Soft depth (x diameter)", Range(0.05, 2)) = 0.55
        _OceanY ("Ocean Y (world)", Float) = 0
        _OceanAmp ("Ocean amp (m)", Float) = 0.3
        _HasTex ("Textures present", Float) = 0
        _HasNCM ("Normal/clear-mask atlas present", Float) = 0
        _ClearGain ("Clear-water share (0 = old white foam)", Range(0, 1)) = 1
        _GlintStrength ("Clear-water sun glint", Range(0, 4)) = 1
        _GlintRoughness ("Clear-water glint roughness", Range(0.02, 0.5)) = 0.05
        _HasMV ("Motion-vector atlas present", Float) = 0
        _FlowStrength ("Flow-guided frame blend (0 = plain crossfade)", Range(0, 1)) = 1
        _DetailStrength ("Close-up bubble detail (0 = off)", Range(0, 2)) = 1
        _DetailScale ("Bubble detail cell scale", Range(0.25, 4)) = 1
        [HideInInspector][NoScaleOffset] _ClumpRLT ("RLT atlas", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _ClumpBBF ("BBF atlas", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _NCM ("NCM atlas", 2D) = "gray" {}
        [HideInInspector][NoScaleOffset] _MV ("MV atlas", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+8" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabSprayClump"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ClumpVert
            #pragma fragment ClumpFrag

            #include "Include/FoilLabHDRP.hlsl"

            struct ClumpParticle
            {
                float4 posAge;   // xyz: world position, w: age s
                float4 velLife;  // xyz: world velocity, w: life s
                float4 misc;     // x: diameter m, y: flipbook start 0..64, z: seed, w: ligament 0..1
            };
            StructuredBuffer<ClumpParticle> _Particles;

            TEXTURE2D(_ClumpRLT); SAMPLER(sampler_ClumpRLT);
            TEXTURE2D(_ClumpBBF); SAMPLER(sampler_ClumpBBF);
            TEXTURE2D(_NCM); SAMPLER(sampler_NCM);   // FoilLabSprayClumps_NCM: rg = card-front normal, b = clear-water mask

            TEXTURE2D(_MV); SAMPLER(sampler_MV);     // FoilLabSprayClumps_MV: rg = 0.5 + flow/0.25 (cell uv, f -> f+1), a = coverage
            float4 _ClumpRLT_TexelSize;              // atlas size (any square size, 8x8 cells): xy = 1/size, zw = size

            float _Opacity, _SunGain, _AmbientGain, _Transmission, _PlayFrames, _SoftDepth;
            float _OceanY, _OceanAmp, _HasTex, _HasNCM, _ClearGain, _GlintStrength, _GlintRoughness;
            float _HasMV, _FlowStrength, _DetailStrength, _DetailScale;

            struct ClumpVaryings
            {
                float4 positionCS : SV_Position;
                float2 uv : TEXCOORD0;                       // local quad uv, 0..1, v up
                float4 shade : TEXCOORD1;                    // x: alpha, y: seed, z: lifeFrac, w: eroded-away fraction
                float3 lightQ : TEXCOORD2;                   // sun direction in the quad frame (right, up, toward camera)
                nointerpolation float4 frames : TEXCOORD3;   // x: f0, y: f1, z: blend, w: soft-depth distance (m)
                float3 fogA : TEXCOORD4;
                float3 fogB : TEXCOORD5;
                nointerpolation float3 axR : TEXCOORD6;      // quad frame in world space (right, up, toward camera)
                nointerpolation float3 axU : TEXCOORD7;
                nointerpolation float3 axT : TEXCOORD8;
                nointerpolation float3 viewV : TEXCOORD9;    // unit vector from the clump to the camera
                nointerpolation float4 info : TEXCOORD10;    // x: quad size along (m), y: across (m), z: camera distance (m)
            };

            float ClHash21(float2 p)
            {
                float3 h = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }

            ClumpVaryings ClumpVert(uint vertexID : SV_VertexID)
            {
                ClumpVaryings o = (ClumpVaryings)0;
                ClumpParticle p = _Particles[vertexID / 6u];
                uint v = vertexID % 6u;
                float2 corner = float2((v == 1u || v == 4u || v == 5u) ? 1.0 : -1.0,
                                       (v == 2u || v == 3u || v == 5u) ? 1.0 : -1.0);

                float age = p.posAge.w, life = p.velLife.w;
                float3 posWS = p.posAge.xyz;
                float3 vel = p.velLife.xyz;
                float4 clip0 = FL_WorldAbsToHClip(posWS);
                float camDist = length(posWS - _WorldSpaceCameraPos);
                o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                if (age < 0.0 || age >= life || clip0.w <= 0.05 || camDist >= 90.0) return o;

                float lifeFrac = saturate(age / max(life, 1e-4));
                float seed = p.misc.z;
                float lig = p.misc.w;

                // Grow as it flies, thin out late (alpha / erosion below).
                float size = p.misc.x * (0.62 + 0.80 * sqrt(lifeFrac));

                // Quad frame from the camera axes. Rotate toward the screen-projected velocity (fully for a ligament,
                // partly for a lump, which only leans), never past +-90 degrees so the texture's "up" stays upward-ish.
                float3 camR = UNITY_MATRIX_V[0].xyz, camU = UNITY_MATRIX_V[1].xyz, toCam = UNITY_MATRIX_V[2].xyz;
                float2 vs = float2(dot(vel, camR), dot(vel, camU));
                float sp2 = length(vs);
                float2 ax = sp2 > 0.1 ? vs / sp2 : float2(1.0, 0.0);
                ax *= (ax.x < 0.0 ? -1.0 : 1.0);
                float lean = saturate(0.30 + 0.70 * lig) * saturate(sp2 * 0.5);
                ax = normalize(lerp(float2(1.0, 0.0), ax, lean) + float2(0.0, 1e-4));
                float flip = seed > 0.5 ? -1.0 : 1.0;
                float3 xq = (ax.x * camR + ax.y * camU) * flip;     // quad "right"
                float3 yq = -ax.y * camR + ax.x * camU;             // quad "up"

                // Torn ligaments are long and thin; speed lengthens them.
                float along = size * (1.0 + lig * (0.9 + 0.5 * saturate(sp2 / 6.0)));
                float across = size * (1.0 - 0.38 * lig);
                float3 offset = xq * (corner.x * along * 0.5) + yq * (corner.y * across * 0.5) + toCam * (0.25 * size);
                float4 clip = FL_WorldAbsToHClip(posWS + offset);
                o.positionCS = clip;
                o.uv = float2(corner.x * 0.5 + 0.5, corner.y * 0.5 + 0.5);
                if (flip < 0.0) o.uv.x = 1.0 - o.uv.x;

                // Sun in the quad frame; the signs of x / y / z pick which of the six lit channels the fragment reads.
                float3 sunDir = GetMainLight().direction;
                o.lightQ = float3(dot(sunDir, xq), dot(sunDir, yq), dot(sunDir, toCam));
                o.axR = xq; o.axU = yq; o.axT = toCam;
                o.viewV = (_WorldSpaceCameraPos - posWS) / max(camDist, 1e-4);
                o.info = float4(along, across, camDist, 0.0);

                // Flipbook: random start, played over life, blended between frames.
                float fpos = p.misc.y + lifeFrac * _PlayFrames;
                float f0 = floor(fpos);
                o.frames = float4(fmod(f0, 64.0), fmod(f0 + 1.0, 64.0), frac(fpos), max(0.05, _SoftDepth * size));

                float alpha = _Opacity;
                alpha *= smoothstep(0.0, 0.05, age);                    // appears off the film
                alpha *= 1.0 - smoothstep(0.55, 1.0, lifeFrac);          // thins out
                alpha *= smoothstep(0.35, 1.6, camDist);                 // near fade: no white-out on deck
                alpha *= 1.0 - smoothstep(55.0, 90.0, camDist);          // far fade into the cull
                if (vel.y < 0.0)
                {   // soften into the sea against the compute's kill level (seed-spread, raised by radius)
                    float killY = _OceanY + (seed - 0.5) * 0.8 * _OceanAmp + 0.25 * p.misc.x;
                    alpha *= smoothstep(0.0, max(0.04, 0.5 * size + 0.15 * _OceanAmp), posWS.y - killY);
                }
                o.shade = float4(alpha, seed, lifeFrac, smoothstep(0.30, 1.0, lifeFrac));

                float fogFactor = ComputeFogFactor(clip.z);
                o.fogB = FL_HdrpFog(MixFog(float3(0.0, 0.0, 0.0), fogFactor), posWS);
                o.fogA = FL_HdrpFog(MixFog(float3(1.0, 1.0, 1.0), fogFactor), posWS) - o.fogB;
                return o;
            }

            // Procedural stand-in for one flipbook frame: a soft lumpy blob with analytic six-way lighting, so the layer
            // is usable before the Blender frames exist. rlt / bbf follow the texture contract.
            float ClNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(ClHash21(i), ClHash21(i + float2(1, 0)), f.x),
                            lerp(ClHash21(i + float2(0, 1)), ClHash21(i + float2(1, 1)), f.x), f.y);
            }
            void ClFallback(float2 uv, float seed, float frame, out float4 rlt, out float4 bbf)
            {
                float2 q = (uv - 0.5) * 2.0;
                float2 o = float2(seed * 37.0 + frame * 0.11, seed * 11.0 - frame * 0.07);
                float n = ClNoise(q * 2.4 + o) * 0.55 + ClNoise(q * 5.3 + o * 1.7) * 0.30 + ClNoise(q * 11.0 + o * 2.3) * 0.15;
                float r = length(q) + 0.55 * (n - 0.5);
                float a = smoothstep(1.0, 0.35, r);
                float3 nrm = normalize(float3(q + 0.35 * (n - 0.5), sqrt(max(0.06, 1.0 - dot(q, q)))));
                float thick = saturate(1.0 - r) * a;
                rlt = float4(saturate(dot(nrm, normalize(float3( 1, 0, 0.35))) * 0.65 + 0.35),
                             saturate(dot(nrm, normalize(float3(-1, 0, 0.35))) * 0.65 + 0.35),
                             saturate(dot(nrm, normalize(float3( 0, 1, 0.35))) * 0.65 + 0.35), a);
                bbf = float4(saturate(dot(nrm, normalize(float3(0, -1, 0.35))) * 0.65 + 0.35),
                             0.25 + 0.75 * thick,
                             saturate(dot(nrm, float3(0, 0, 1)) * 0.7 + 0.3), thick);
            }

            // Cell size in texels and the half-texel inset (in cell uv), derived from the atlas so 2048 and 4096 both work.
            float ClCellTexels() { return (_ClumpRLT_TexelSize.z >= 512.0 ? _ClumpRLT_TexelSize.z : 4096.0) * 0.125; }   // unset size: assume the 4096 atlas, never a 1 px cell
            float2 ClAtlasUV(float f, float2 uv)
            {
                float inset = 0.5 / ClCellTexels();
                float2 luv = lerp(float2(inset, inset), float2(1.0 - inset, 1.0 - inset), saturate(uv));
                float col = fmod(f, 8.0), row = floor(f / 8.0);           // row 0 is the top of the sheet
                return (float2(col, 7.0 - row) + luv) * 0.125;
            }

            // Forward flow of frame f at cell uv (cell uv units per frame step, x right, y up).
            float2 ClFlow(float f, float2 uv)
            {
                float4 m = SAMPLE_TEXTURE2D_LOD(_MV, sampler_MV, ClAtlasUV(f, uv), 0);
                return (m.rg - 0.5) * 0.25 * _FlowStrength;
            }

            void ClSampleFrame(float f, float2 uv, float2 dx, float2 dy, float seed, out float4 rlt, out float4 bbf)
            {
                if (_HasTex < 0.5) { ClFallback(uv, seed, f, rlt, bbf); return; }
                float2 auv = ClAtlasUV(f, uv);
                rlt = SAMPLE_TEXTURE2D_GRAD(_ClumpRLT, sampler_ClumpRLT, auv, dx * 0.125, dy * 0.125);
                bbf = SAMPLE_TEXTURE2D_GRAD(_ClumpBBF, sampler_ClumpBBF, auv, dx * 0.125, dy * 0.125);
            }

            float4 ClSampleNcm(float f, float2 uv, float2 dx, float2 dy)
            {
                float2 auv = ClAtlasUV(f, uv);
                return SAMPLE_TEXTURE2D_GRAD(_NCM, sampler_NCM, auv, dx * 0.125, dy * 0.125);
            }

            // Clear-water shading for the NCM mask: Schlick Fresnel (F0 0.02) over a sky reflection, a GGX sun glint (energy
            // capped) and a faint teal in-scatter. Returns the STRAIGHT colour in rgb and the clear layer's alpha factor
            // (F + (1-F)*0.12, the share of the background it hides at full coverage) in a. No scene colour is sampled.
            float4 ClClearWater(float3 N, float3 V)
            {
                float NdV = saturate(dot(N, V));
                float F = 0.02 + 0.98 * pow(1.0 - NdV, 5.0);
                float3 sky = SampleSH(reflect(-V, N));
                float3 amb = SampleSH(float3(0.0, 1.0, 0.0));
                Light sun = GetMainLight();
                float3 H = normalize(sun.direction + V);
                float NdH = saturate(dot(N, H)), NdL = saturate(dot(N, sun.direction)), VdH = saturate(dot(V, H));
                float a = max(_GlintRoughness, 0.02); a *= a;
                float a2 = a * a;
                float dd = NdH * NdH * (a2 - 1.0) + 1.0;
                float D = a2 / (PI * dd * dd);
                float Fh = 0.02 + 0.98 * pow(1.0 - VdH, 5.0);
                float spec = min(D * Fh * 0.25 / max(NdV, 0.05), 8.0) * saturate(NdL * 4.0);
                float3 glint = sun.color * spec * _GlintStrength;
                float3 teal = float3(0.02, 0.10, 0.09) * amb * 0.3;
                float af = F + (1.0 - F) * 0.12;
                return float4((F * sky + glint + (1.0 - F) * teal) / af, af);
            }

            // ---- Close-up bubble micro-detail (procedural, anchored to the card's own uv * physical size) ----
            float2 PFX_Hash22(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xx + p3.yz) * p3.zy);
            }
            // x: F1, y: F2 - F1 (cell-border distance), zw: vector from the nearest feature point to p (cell units)
            float4 PFX_Worley(float2 p)
            {
                float2 ip = floor(p), fp = frac(p);
                float f1 = 8.0, f2 = 8.0;
                float2 gv = float2(0.0, 0.0);
                [unroll] for (int j = -1; j <= 1; j++)
                {
                    [unroll] for (int i = -1; i <= 1; i++)
                    {
                        float2 g = float2(i, j);
                        float2 r = g + 0.15 + 0.70 * PFX_Hash22(ip + g) - fp;
                        float d = length(r);
                        if (d < f1) { f2 = f1; f1 = d; gv = -r; }
                        else if (d < f2) f2 = d;
                    }
                }
                return float4(f1, f2 - f1, gv);
            }
            // rim: bubble-wall mask (cell borders); tilt: dome normal tilt in the card frame (x, y); bite: small-bubble
            // centres (nibble the silhouette). Two octaves: ~6 mm and ~2 cm cells, times _DetailScale.
            void PFX_Bubbles(float2 pm, float seed, out float rim, out float2 tilt, out float bite)
            {
                float sc = max(_DetailScale, 0.05);
                float4 w1 = PFX_Worley(pm / (0.006 * sc) + seed * 57.3);
                float4 w2 = PFX_Worley(pm / (0.020 * sc) + seed * 31.7 + 11.0);
                float r1 = 1.0 - smoothstep(0.0, 0.14, w1.y);
                float r2 = 1.0 - smoothstep(0.0, 0.10, w2.y);
                rim = saturate(max(r1, 0.7 * r2));
                tilt = clamp(w1.zw * (0.35 / 0.62) + w2.zw * (0.20 / 0.62), -0.4, 0.4);
                bite = 1.0 - smoothstep(0.10, 0.35, w1.x);
            }

            float4 ClumpFrag(ClumpVaryings i) : SV_Target
            {
                float2 dx = ddx(i.uv), dy = ddy(i.uv);
                float bl = i.frames.z;

                // Flow-guided frame blend: f0 is pushed forward along the flow by bl, f1 pulled back by (1 - bl), so the
                // foam travels between the baked frames instead of cross-dissolving. Every atlas shares the warped uvs.
                float2 uv0 = i.uv, uv1 = i.uv;
                if (_HasMV > 0.5 && _HasTex > 0.5)
                {
                    float2 fl = ClFlow(i.frames.x, i.uv);
                    uv0 = i.uv - bl * fl;
                    uv1 = i.uv + (1.0 - bl) * fl;
                }
                float4 rlt0, bbf0, rlt1, bbf1;
                ClSampleFrame(i.frames.x, uv0, dx, dy, i.shade.y, rlt0, bbf0);
                ClSampleFrame(i.frames.y, uv1, dx, dy, i.shade.y, rlt1, bbf1);
                float4 rlt = lerp(rlt0, rlt1, bl);
                float4 bbf = lerp(bbf0, bbf1, bl);

                // Clear-water mask (NCM) first: the bubble detail only touches the white foam part.
                float4 nc = float4(0.5, 0.5, 0.0, 0.0);
                float k = 0.0;
                bool useClear = _HasNCM > 0.5 && _HasTex > 0.5 && _ClearGain > 0.0;
                if (useClear)
                {
                    nc = lerp(ClSampleNcm(i.frames.x, uv0, dx, dy), ClSampleNcm(i.frames.y, uv1, dx, dy), bl);
                    k = saturate(nc.b) * _ClearGain;
                }

                // Close-up bubble detail: texels per pixel < 1 means the clump is magnified past its texture.
                float dF = 0.0, dRim = 0.0, dBite = 0.0;
                float2 dTilt = float2(0.0, 0.0);
                if (_HasTex > 0.5 && _DetailStrength > 0.0)
                {
                    float cellTex = ClCellTexels();
                    float tpp = max(length(dx * cellTex), length(dy * cellTex));
                    dF = _DetailStrength * smoothstep(1.0, 0.35, tpp) * (1.0 - smoothstep(15.0, 25.0, i.info.z));
                    if (dF > 0.002) PFX_Bubbles(i.uv * i.info.xy, i.shade.y, dRim, dTilt, dBite);
                    else dF = 0.0;
                }
                float dW = saturate(dF) * (1.0 - k);     // white-foam weight of the detail

                // Six-way light: the squared quad-frame components of the sun weight the lit channel of each side.
                // Bubble domes tilt the effective normal, i.e. rotate the light the other way in the quad frame.
                float3 L0 = i.lightQ;
                float3 L = normalize(L0 - float3(dTilt * dW, 0.0));
                float3 w = L * L;
                float litX = L.x > 0.0 ? rlt.r : rlt.g;
                float litY = L.y > 0.0 ? rlt.b : bbf.r;
                float litZ = L.z > 0.0 ? bbf.b : bbf.g;
                float lit = dot(w, float3(litX, litY, litZ));

                Light sun = GetMainLight();
                float3 sky = SampleSH(float3(0.0, 1.0, 0.0));
                float3 skyHorizon = SampleSH(float3(0.0, 0.0, 1.0));
                float ambTex = 0.2 * (rlt.r + rlt.g) + 0.4 * rlt.b + 0.1 * bbf.r + 0.1 * bbf.b;

                // Back-lit transmission: sun behind the clump seen from the camera shines through the thin parts and
                // lights the foam from inside, strongest looking toward the sun, thick foam less so.
                float thick = bbf.a;
                float back = saturate(-L0.z);
                float3 transTint = float3(0.88, 0.97, 1.0);
                float3 trans = sun.color * transTint * bbf.g * back * back * _Transmission * (1.0 - 0.45 * thick);

                float3 albedo = lerp(float3(0.96, 0.98, 1.0), float3(0.78, 0.90, 0.98), saturate(thick * 0.5));
                float3 colour = albedo * (sun.color * lit * _SunGain + lerp(skyHorizon, sky, 0.7) * ambTex * _AmbientGain) + trans;
                // Bubble interiors darker (x0.82..1), rims brighter.
                colour *= lerp(1.0, lerp(0.82, 1.0, dRim) * (1.0 + 0.22 * dRim), dW);

                // Thin out late: erode the edge by dither against a per-clump threshold instead of just fading.
                float a = rlt.a;
                float erode = i.shade.w * 0.55;
                a = saturate((a - erode) / max(1.0 - erode, 0.05));
                // Fizzy edge: small bubbles bite the silhouette where coverage is between 0.2 and 0.8.
                float edgeBand = smoothstep(0.2, 0.35, a) * (1.0 - smoothstep(0.65, 0.8, a));
                a = saturate(a - 0.35 * edgeBand * dBite * dW);

                // Soft against scene depth: fade as the quad plane approaches the opaque surface behind it.
                float2 suv = i.positionCS.xy * _ScreenSize.zw;
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float soft = saturate((sceneEye - i.positionCS.w) / i.frames.w);

                float alpha = saturate(a * i.shade.x * soft);
                colour = colour * i.fogA + i.fogB;

                if (useClear)
                {
                    float2 nxy = nc.rg * 2.0 - 1.0;
                    nxy += dTilt * 0.12 * saturate(dF) * k;   // tiny ripple on the clear water
                    float3 nq = float3(nxy, sqrt(saturate(1.0 - dot(nxy, nxy))));
                    float3 N = normalize(i.axR * nq.x + i.axU * nq.y + i.axT * nq.z);
                    float4 cw = ClClearWater(N, normalize(i.viewV));
                    float3 clearCol = cw.rgb * i.fogA + i.fogB;
                    float alphaC = alpha * cw.a;
                    return float4(lerp(colour * alpha, clearCol * alphaC, k), lerp(alpha, alphaC, k));
                }
                return float4(colour * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
