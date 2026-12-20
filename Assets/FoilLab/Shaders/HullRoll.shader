// HullRoll.shader - draws HullRollView's hull-attached strip: overlapping quads lying in each wet hull's side plane just
// above the waterline, each playing a six-way-lit flipbook of a low churning roll of whitewater.
//
// Textures (Resources/, 2048 or 4096 square (size from _TexelSize), 8x8 = 64 frames, row-major from the top-left, LINEAR, clamp), the same packing as
// FoilLabSprayClumps_*:  FoilLabHullRoll_RLT  R lit from right, G from left, B from top, A alpha
//                        FoilLabHullRoll_BBF  R lit from bottom, G lit from back (transmission), B lit from front, A thickness
// Each frame is a side-on view of foam heaped against the hull, flow toward the cell's +X, the still water line 12% above
// the cell bottom. The mesh (HullRollView) gives every quad uv u increasing AFTER along the hull on both sides, so the
// flow runs aft on both sides (seen from outboard the starboard side is the mirror image of the port side, as it should be).
//
// Mesh contract (all absolute world space, identity transform): POSITION, NORMAL = outward face normal, TANGENT.xyz = aft
// direction along the hull, TEXCOORD0 = (u, v, flipbook phase 0..1, quad alpha), TEXCOORD1 = (seed, cell height m, 0, 0).
// Queue Transparent+7. Premultiplied, no depth write, soft against scene depth, fog as SprayClump / BowSplashPoint.
//
// Lighting matches the baked wake grains (WakeFoamPoint.shader, bake mode): sun through the six-way weights, ambient
// = SH sample lerped between toward-camera and up by the surface normal's world y, the same cyan-leaning ambient tint.
// GetMainLight()/SampleSH() already carry exposure (FoilLabHDRP.hlsl): do not apply it again.
Shader "FoilLab/HullRoll"
{
    Properties
    {
        _Opacity ("Opacity", Range(0, 1.5)) = 0.95
        _SunGain ("Sun gain", Range(0, 3)) = 1.0
        _AmbientGain ("Sky ambient gain (1 = as the baked grains)", Range(0, 2)) = 1.0
        _Transmission ("Back-lit transmission", Range(0, 6)) = 2.6
        _WaterLine ("Atlas water line (fraction of cell height)", Range(0, 0.4)) = 0.12
        _EdgeTaper ("Horizontal alpha taper (share of the quad each end)", Range(0.05, 0.5)) = 0.5
        _SoftDepth ("Soft depth (m)", Range(0.01, 0.6)) = 0.12
        _BaseFade ("Base fade (uv height)", Range(0, 0.3)) = 0.10
        _MaxDist ("Cull distance (m)", Float) = 70
        _HasTex ("Textures present", Float) = 0
        _HasNCM ("Normal/clear-mask atlas present", Float) = 0
        _ClearGain ("Clear-water share (0 = old white foam)", Range(0, 1)) = 1
        _GlintStrength ("Clear-water sun glint", Range(0, 4)) = 1
        _GlintRoughness ("Clear-water glint roughness", Range(0.02, 0.5)) = 0.05
        _HasMV ("Motion-vector atlas present", Float) = 0
        _FlowStrength ("Flow-guided frame blend (0 = plain crossfade)", Range(0, 1)) = 1
        _DetailStrength ("Close-up bubble detail (0 = off)", Range(0, 2)) = 1
        _DetailScale ("Bubble detail cell scale", Range(0.25, 4)) = 1
        [HideInInspector][NoScaleOffset] _RollRLT ("RLT atlas", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _RollBBF ("BBF atlas", 2D) = "white" {}
        [HideInInspector][NoScaleOffset] _NCM ("NCM atlas", 2D) = "gray" {}
        [HideInInspector][NoScaleOffset] _MV ("MV atlas", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+7" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabHullRoll"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex RollVert
            #pragma fragment RollFrag

            #include "Include/FoilLabHDRP.hlsl"

            TEXTURE2D(_RollRLT); SAMPLER(sampler_RollRLT);
            TEXTURE2D(_RollBBF); SAMPLER(sampler_RollBBF);
            TEXTURE2D(_NCM); SAMPLER(sampler_NCM);   // FoilLabHullRoll_NCM: rg = card-front normal, b = clear-water mask

            TEXTURE2D(_MV); SAMPLER(sampler_MV);     // FoilLabHullRoll_MV: rg = 0.5 + flow/0.25 (cell uv, f -> f+1), a = coverage
            float4 _RollRLT_TexelSize;               // atlas size (any square size, 8x8 cells): xy = 1/size, zw = size

            float _Opacity, _SunGain, _AmbientGain, _Transmission, _WaterLine, _EdgeTaper, _SoftDepth, _BaseFade, _MaxDist, _HasTex, _HasNCM, _ClearGain, _GlintStrength, _GlintRoughness;
            float _HasMV, _FlowStrength, _DetailStrength, _DetailScale;

            struct RollAttributes
            {
                float3 positionWS : POSITION;   // absolute world
                float3 normalWS : NORMAL;       // outward face normal
                float4 tangentWS : TANGENT;     // xyz: aft direction along the hull
                float4 uv0 : TEXCOORD0;         // u (aft), v (up), flipbook phase 0..1, quad alpha
                float4 uv1 : TEXCOORD1;         // seed, cell height m
            };

            struct RollVaryings
            {
                float4 positionCS : SV_Position;
                float2 uv : TEXCOORD0;
                float3 shade : TEXCOORD1;                    // x: alpha, y: seed, z: cloud shadow on the sun
                float3 lightQ : TEXCOORD2;                   // sun in the card frame (aft, up, toward camera)
                nointerpolation float4 frames : TEXCOORD3;   // x: f0, y: f1, z: blend, w: soft-depth distance (m)
                float3 fogA : TEXCOORD4;
                float3 fogB : TEXCOORD5;
                nointerpolation float3 axR : TEXCOORD6;      // card frame in world space (aft, up, toward camera)
                nointerpolation float3 axU : TEXCOORD7;
                nointerpolation float3 axT : TEXCOORD8;
                nointerpolation float3 viewV : TEXCOORD9;    // unit vector from the card to the camera
                nointerpolation float4 info : TEXCOORD10;    // x: card width (m), y: card height (m), z: camera distance (m)
            };

            RollVaryings RollVert(RollAttributes v)
            {
                RollVaryings o = (RollVaryings)0;
                float3 posWS = v.positionWS;
                float3 toCamV = _WorldSpaceCameraPos - posWS;
                float camDist = length(toCamV);
                o.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                float quadAlpha = v.uv0.w;
                if (quadAlpha <= 0.002 || camDist >= _MaxDist) return o;
                float4 clip = FL_WorldAbsToHClip(posWS);
                if (clip.w <= 0.05) return o;
                o.positionCS = clip;
                o.uv = v.uv0.xy;

                // Card frame: right = aft along the hull (the cell's +X), up = in-plane up, toward = the face we see.
                float3 xq = normalize(v.tangentWS.xyz);
                float3 nrm = normalize(v.normalWS);
                float3 yq = cross(nrm, xq);
                yq = yq.y < 0.0 ? -yq : yq;
                yq = normalize(yq);
                float3 viewV = toCamV / max(camDist, 1e-4);
                if (dot(nrm, viewV) < 0.0) nrm = -nrm;          // seen from inboard: the back face, flip the card normal
                float3 sunDir = GetMainLight().direction;
                o.lightQ = float3(dot(sunDir, xq), dot(sunDir, yq), dot(sunDir, nrm));
                o.axR = xq; o.axU = yq; o.axT = nrm;
                o.viewV = viewV;
                o.info = float4(v.uv1.y, v.uv1.y, camDist, 0.0);

                // Flipbook: the host gives the phase (random offset + time + the aft scroll); blend two frames.
                float fpos = frac(v.uv0.z) * 64.0;
                float f0 = floor(fpos);
                float cellH = v.uv1.y;
                o.frames = float4(fmod(f0, 64.0), fmod(f0 + 1.0, 64.0), frac(fpos), max(0.02, _SoftDepth * saturate(cellH / 0.25)));

                float alpha = _Opacity * quadAlpha;
                alpha *= smoothstep(0.35, 1.2, camDist);
                alpha *= 1.0 - smoothstep(0.6 * _MaxDist, _MaxDist, camDist);
                o.shade = float3(alpha, v.uv1.x, FL_CloudShadow(posWS));

                float fogFactor = ComputeFogFactor(clip.z);
                o.fogB = FL_HdrpFog(MixFog(float3(0.0, 0.0, 0.0), fogFactor), posWS);
                o.fogA = FL_HdrpFog(MixFog(float3(1.0, 1.0, 1.0), fogFactor), posWS) - o.fogB;
                return o;
            }

            // Cell size in texels and the half-texel inset (in cell uv), derived from the atlas so 2048 and 4096 both work.
            float RlCellTexels() { return (_RollRLT_TexelSize.z >= 512.0 ? _RollRLT_TexelSize.z : 4096.0) * 0.125; }   // unset size: assume the 4096 atlas, never a 1 px cell
            float2 RlAtlasUV(float f, float2 uv)
            {
                float inset = 0.5 / RlCellTexels();
                float2 luv = lerp(float2(inset, inset), float2(1.0 - inset, 1.0 - inset), saturate(uv));
                float col = fmod(f, 8.0), row = floor(f / 8.0);           // row 0 is the top of the sheet
                return (float2(col, 7.0 - row) + luv) * 0.125;
            }

            // Forward flow of frame f at cell uv (cell uv units per frame step, x right, y up).
            float2 RlFlow(float f, float2 uv)
            {
                float4 m = SAMPLE_TEXTURE2D_LOD(_MV, sampler_MV, RlAtlasUV(f, uv), 0);
                return (m.rg - 0.5) * 0.25 * _FlowStrength;
            }

            void RlSampleFrame(float f, float2 uv, float2 dx, float2 dy, out float4 rlt, out float4 bbf)
            {
                float2 auv = RlAtlasUV(f, uv);
                rlt = SAMPLE_TEXTURE2D_GRAD(_RollRLT, sampler_RollRLT, auv, dx * 0.125, dy * 0.125);
                bbf = SAMPLE_TEXTURE2D_GRAD(_RollBBF, sampler_RollBBF, auv, dx * 0.125, dy * 0.125);
            }

            float4 RlSampleNcm(float f, float2 uv, float2 dx, float2 dy)
            {
                float2 auv = RlAtlasUV(f, uv);
                return SAMPLE_TEXTURE2D_GRAD(_NCM, sampler_NCM, auv, dx * 0.125, dy * 0.125);
            }

            // Clear-water shading for the NCM mask: Schlick Fresnel (F0 0.02) over a sky reflection, a GGX sun glint (energy
            // capped) and a faint teal in-scatter. Returns the STRAIGHT colour in rgb and the clear layer's alpha factor
            // (F + (1-F)*0.12, the share of the background it hides at full coverage) in a. No scene colour is sampled.
            float4 RlClearWater(float3 N, float3 V)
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

            float4 RollFrag(RollVaryings i) : SV_Target
            {
                float2 dx = ddx(i.uv), dy = ddy(i.uv);
                float bl = i.frames.z;

                // Flow-guided frame blend (see SprayClump.shader): shared warped uvs for RLT, BBF and NCM.
                float2 uv0 = i.uv, uv1 = i.uv;
                if (_HasMV > 0.5)
                {
                    float2 fl = RlFlow(i.frames.x, i.uv);
                    uv0 = i.uv - bl * fl;
                    uv1 = i.uv + (1.0 - bl) * fl;
                }
                float4 rlt0, bbf0, rlt1, bbf1;
                RlSampleFrame(i.frames.x, uv0, dx, dy, rlt0, bbf0);
                RlSampleFrame(i.frames.y, uv1, dx, dy, rlt1, bbf1);
                float4 rlt = lerp(rlt0, rlt1, bl);
                float4 bbf = lerp(bbf0, bbf1, bl);

                float4 nc = float4(0.5, 0.5, 0.0, 0.0);
                float k = 0.0;
                bool useClear = _HasNCM > 0.5 && _ClearGain > 0.0;
                if (useClear)
                {
                    nc = lerp(RlSampleNcm(i.frames.x, uv0, dx, dy), RlSampleNcm(i.frames.y, uv1, dx, dy), bl);
                    k = saturate(nc.b) * _ClearGain;
                }

                // Close-up bubble detail: texels per pixel < 1 means the card is magnified past its texture.
                float dF = 0.0, dRim = 0.0, dBite = 0.0;
                float2 dTilt = float2(0.0, 0.0);
                if (_DetailStrength > 0.0)
                {
                    float cellTex = RlCellTexels();
                    float tpp = max(length(dx * cellTex), length(dy * cellTex));
                    dF = _DetailStrength * smoothstep(1.0, 0.35, tpp) * (1.0 - smoothstep(15.0, 25.0, i.info.z));
                    if (dF > 0.002) PFX_Bubbles(i.uv * i.info.xy, i.shade.y, dRim, dTilt, dBite);
                    else dF = 0.0;
                }
                float dW = saturate(dF) * (1.0 - k);     // white-foam weight of the detail

                // Sun: six-way light, as SprayClump: the squared card-frame components of the sun weight each side's lit channel.
                // Bubble domes tilt the effective normal, i.e. rotate the light the other way in the card frame.
                float3 L0 = i.lightQ;
                float3 L = normalize(L0 - float3(dTilt * dW, 0.0));
                float3 w = L * L;
                float litX = L.x > 0.0 ? rlt.r : rlt.g;
                float litY = L.y > 0.0 ? rlt.b : bbf.r;
                float litZ = L.z > 0.0 ? bbf.b : bbf.g;
                float lit = dot(w, float3(litX, litY, litZ));

                Light sun = GetMainLight();
                float3 sunCol = sun.color * i.shade.z;

                // Ambient: the bake grains' model. SH sample lerped between toward-camera and up by the world y of the foam
                // surface (the card normal plus the upward bias of a heap), the same cyan-leaning tint. The atlas
                // occlusion only dims it a little: the grains carry no per-pixel occlusion either.
                float3 nW = normalize(i.axT + float3(0.0, 0.6, 0.0));
                float ambT = saturate(0.5 + 0.5 * nW.y);
                float3 ambTint = lerp(float3(1.0, 1.0, 1.0), float3(0.35, 0.72, 0.78) * 1.6, 0.45);
                float3 amb = lerp(SampleSH(normalize(i.viewV)), SampleSH(float3(0.0, 1.0, 0.0)), ambT) * ambTint * _AmbientGain;
                float ambTex = 0.2 * (rlt.r + rlt.g) + 0.4 * rlt.b + 0.1 * bbf.r + 0.1 * bbf.b;
                float ambOcc = lerp(0.65, 1.0, saturate(ambTex));

                float thick = bbf.a;
                float back = saturate(-L0.z);
                float3 transTint = float3(0.88, 0.97, 1.0);
                float3 trans = sunCol * transTint * bbf.g * back * back * _Transmission * (1.0 - 0.45 * thick);

                // White foam albedo ~0.9, a touch cooler where thick (as the grains' foam white / cyan mix).
                float3 albedo = lerp(float3(0.92, 0.95, 0.96), float3(0.76, 0.88, 0.94), saturate(thick * 0.5));
                float3 colour = albedo * (sunCol * lit * _SunGain + amb * ambOcc) + trans;
                // Bubble interiors darker (x0.82..1), rims brighter.
                colour *= lerp(1.0, lerp(0.82, 1.0, dRim) * (1.0 + 0.22 * dRim), dW);

                // Horizontal taper so overlapping neighbours cross-fade into one continuous band.
                float tp = max(_EdgeTaper, 0.02);
                float a = rlt.a;
                // Fizzy edge: small bubbles bite the silhouette where coverage is between 0.2 and 0.8.
                float edgeBand = smoothstep(0.2, 0.35, a) * (1.0 - smoothstep(0.65, 0.8, a));
                a = saturate(a - 0.35 * edgeBand * dBite * dW);
                a *= smoothstep(0.0, tp, i.uv.x) * smoothstep(0.0, tp, 1.0 - i.uv.x);
                // The base melts into the sea: uv height fade, plus soft depth against the surface behind the card.
                a *= smoothstep(_WaterLine - _BaseFade, _WaterLine + _BaseFade, i.uv.y);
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
                    float4 cw = RlClearWater(N, normalize(i.viewV));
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
