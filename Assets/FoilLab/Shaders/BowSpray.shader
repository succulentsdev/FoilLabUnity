// BowSpray.shader — Layer 3 of the bow wave: the droplets and the mist thrown off the breaking crest.
// BowWaveCore spawns them (spawn rate scaled by boat speed, spiking when the bow slams into a swell, 0.4 … 0.7 of the hull's
// velocity inherited); BowWaveView gives each four vertices. The flight runs here: gravity, drag toward the moving air (which
// blows backward past the boat), and high-frequency turbulence that grows with age, then the particle dies at the water.
// Droplets (kind 0): tiny camera-facing quads stretched along their motion, never thinner than ~1.25 px (alpha takes the rest),
// lit as water beads: smoothness 0.9, a sharp sun glint, and a golden forward-scatter lobe when backlit by a low sun, with
// a per-drop twinkle. Mist (kind 1): soft, low-opacity, long-lived quads that grow and billow as they drift aft, lit with a
// forward-scattering phase so dense clusters catch soft light. Both fade softly into hulls and the water (depth fade).
// Premultiplied alpha (glints add on top), no depth write, unsorted (each particle is faint).
Shader "FoilLab/BowSpray"
{
    Properties
    {
        _DropDrag ("Droplet drag (1/s)", Range(0, 3)) = 0.35
        _MistDrag ("Mist drag (1/s)", Range(0, 6)) = 1.8
        _Turbulence ("Turbulence (m at 1 s)", Range(0, 2)) = 0.45
        _TurbFreq ("Turbulence frequency (1/m)", Range(0.5, 20)) = 7
        _DropOpacity ("Droplet opacity", Range(0, 1)) = 0.85
        _MistOpacity ("Mist opacity", Range(0, 0.5)) = 0.12
        _DropSmoothness ("Droplet smoothness", Range(0, 1)) = 0.9
        _Glint ("Glint strength", Range(0, 4)) = 1.6
        _GlintGold ("Backlit glint colour", Color) = (1.0, 0.78, 0.42, 1)
        _MistTint ("Mist colour", Color) = (0.92, 0.95, 0.96, 1)
        _MinPixels ("Smallest drawn width (px)", Range(0.5, 3)) = 1.25
        _Brightness ("Brightness", Range(0.3, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+8" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowSpray"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabBowWave.hlsl"

            float _DropDrag, _MistDrag, _Turbulence, _TurbFreq, _DropOpacity, _MistOpacity, _DropSmoothness, _Glint, _MinPixels, _Brightness;
            float4 _GlintGold, _MistTint;
            uniform float uTime, uAtmExposure;
            float4 _FlBowAir;   // xyz: the air's velocity over the ground (Unity world, m/s)

            struct Attr
            {
                float3 positionOS : POSITION;   // spawn point (Unity world)
                float4 a : TEXCOORD0;           // velocity xyz (m/s), birth time
                float4 b : TEXCOORD1;           // life (s), size (m), seed, kind (0 droplet, 1 mist)
                float4 d : TEXCOORD3;           // unused, unused, corner ±1
            };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 q : TEXCOORD1;   // corner xy, age 0…1, seed
                float4 m : TEXCOORD2;   // fade (incl. sub-pixel alpha), kind, eye depth, stretch (quad length / width)
                float3 vel : TEXCOORD3; // world velocity now
                float fog : TEXCOORD4;
            };

            // turbulent offset: three decorrelated noise lookups, growing as age^1.5 (eddies the particle has wandered through)
            float3 Turb(float3 p, float age, float seed)
            {
                float3 s = p * _TurbFreq + seed * 31.0;
                float tt = uTime * 1.7;
                float3 n = float3(FLB_Noise3(s + float3(0, tt, 0)), FLB_Noise3(s + float3(17.1, 3.3, tt)), FLB_Noise3(s + float3(tt, 41.7, 9.2))) - 0.5;
                return n * 2.0 * _Turbulence * pow(age, 1.5);
            }

            V2F Vert(Attr v)
            {
                V2F o = (V2F)0;
                float age = uTime - v.a.w, life = max(v.b.x, 1e-3);
                float kind = v.b.w;
                if (age < 0.0 || age > life) { o.positionCS = float4(0, 0, -1, 1); return o; }
                bool mist = kind > 0.5;
                float k = max(mist ? _MistDrag : _DropDrag, 1e-3), ek = exp(-k * age), g = mist ? 0.6 : 9.81;
                float3 air = _FlBowAir.xyz;
                float3 p = v.positionOS + air * age + (v.a.xyz - air) * (1.0 - ek) / k;
                p.y = v.positionOS.y + (v.a.y + g / k) * (1.0 - ek) / k - g * age / k;
                float3 vel = air + (v.a.xyz - air) * ek;
                vel.y = (v.a.y + g / k) * ek - g / k;
                p += Turb(v.positionOS, age, v.b.z) * (mist ? 1.6 : 0.6);

                float wy = FLB_WaterHeight(p.xz);
                float under = saturate((wy - p.y) / (mist ? 0.25 : 0.03));
                if (!mist && under >= 1.0) { o.positionCS = float4(0, 0, -1, 1); return o; }   // a droplet back in the sea
                if (mist) p.y = max(p.y, wy + 0.05);

                float a01 = age / life;
                float3 camR = UNITY_MATRIX_V[0].xyz, camU = UNITY_MATRIX_V[1].xyz;
                float3 V = normalize(_WorldSpaceCameraPos - p);
                float4 cc = TransformWorldToHClip(p);
                float eye = max(cc.w, 0.05);
                float pxPerM = 0.5 * _ScreenSize.y * UNITY_MATRIX_P[1][1] / eye;
                float2 cn = v.d.zw;
                float3 pw;
                float fade, stretch = 1.0;
                if (mist)
                {
                    float s = v.b.y * (1.0 + 2.6 * sqrt(a01));
                    float ang = v.b.z * 6.2831 + age * (v.b.z - 0.5) * 0.8;
                    float2 rc = float2(cn.x * cos(ang) - cn.y * sin(ang), cn.x * sin(ang) + cn.y * cos(ang));
                    pw = p + (camR * rc.x + camU * rc.y) * s;
                    fade = smoothstep(0.0, 0.15, a01) * (1.0 - smoothstep(0.45, 1.0, a01)) * (1.0 - under);
                    fade *= saturate(s * pxPerM / 2.0);   // a puff smaller than two pixels adds nothing
                }
                else
                {
                    // stretch along the screen-space motion (about one frame of travel), never thinner than _MinPixels
                    float r = v.b.y * 0.5;
                    float wpx = 2.0 * r * pxPerM;
                    float w = max(r, 0.5 * _MinPixels / pxPerM);
                    float3 vp = vel - V * dot(vel, V);
                    float vlen = length(vp);
                    float3 ax = vlen > 1e-3 ? vp / vlen : camU;
                    float3 side = normalize(cross(ax, V));
                    float halfLen = w + 0.5 * vlen / 60.0;
                    stretch = halfLen / w;
                    pw = p + ax * (cn.y * halfLen) + side * (cn.x * w);
                    float cover = saturate(wpx / _MinPixels);
                    fade = cover * cover / stretch * 1.6;   // sub-pixel drops: less coverage, not a fat speck
                    fade = min(fade, 1.0) * smoothstep(0.0, 0.04, age) * (1.0 - smoothstep(0.7, 1.0, a01)) * (1.0 - under);
                }
                o.posWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.q = float4(cn, a01, v.b.z);
                o.m = float4(fade, kind, o.positionCS.w, stretch);
                o.vel = vel;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float fade = i.m.x;
                if (fade <= 0.001) discard;
                bool mist = i.m.y > 0.5;
                float2 cn = i.q.xy;
                float a01 = i.q.z, seed = i.q.w;
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float cosT = dot(-V, L);   // 1: looking into the sun through the spray
                float3 col = 0; float alpha = 0;
                if (mist)
                {
                    float r = length(cn);
                    float puff = FLB_Fbm2(cn * 1.6 + seed * 13.0 + float2(uTime * 0.15, a01 * 1.3));
                    float shape = saturate(exp(-3.2 * r * r) * (0.55 + 0.9 * puff) - 0.08);
                    alpha = shape * _MistOpacity * fade * FLB_SceneFade(i.positionCS, i.m.z, 0.6);
                    float phase = FLB_Phase(cosT, 0.6);   // 1 when isotropic: ~10 looking into the sun, ~0.16 with it behind you
                    float3 amb = SampleSH(float3(0, 1, 0));
                    col = _MistTint.rgb * (amb * 0.9 + sun * (0.25 + 0.12 * phase)) + _GlintGold.rgb * sun * 0.12 * phase;
                }
                else
                {
                    // a bead: round across, soft along its streak; a sphere normal for the glint
                    float r2 = saturate(cn.x * cn.x + pow(saturate(abs(cn.y) * i.m.w - (i.m.w - 1.0)), 2.0));
                    float disc = 1.0 - smoothstep(0.55, 1.0, r2);
                    float3 camR = UNITY_MATRIX_V[0].xyz, camU = UNITY_MATRIX_V[1].xyz;
                    float3 N = normalize(V * sqrt(saturate(1.0 - r2)) + (camR * cn.x + camU * cn.y * 0.3));
                    float3 amb = SampleSH(N);
                    float3 spec = FLB_Spec(sun, N, V, L, _DropSmoothness, 0.02);
                    float back = pow(saturate(cosT), 10.0);   // light refracted through the drop toward the eye
                    float twinkle = 0.55 + 0.45 * sin(uTime * (9.0 + 14.0 * seed) + seed * 40.0);
                    float3 sky = FLB_Sky(reflect(-V, N), 1.0 - _DropSmoothness);
                    col = amb * 0.25 + sky * 0.12 + (spec * 1.0 + _GlintGold.rgb * sun * back * 2.4) * _Glint * twinkle;
                    alpha = disc * _DropOpacity * fade * FLB_SceneFade(i.positionCS, i.m.z, 0.04) * 0.35;
                    // a glint adds light beyond the bead's own coverage (premultiplied: colour may exceed alpha)
                    col = col * disc * fade;
                    float3 outG = FLB_ToneMap(col, _Brightness, uAtmExposure);
                    outG = MixFog(outG, i.fog);
                    outG = FL_HdrpFog(outG, i.posWS);
                    return float4(outG * FLB_SceneFade(i.positionCS, i.m.z, 0.04), alpha);
                }
                float3 outC = FLB_ToneMap(col, _Brightness, uAtmExposure);
                outC = MixFog(outC, i.fog);
                outC = FL_HdrpFog(outC, i.posWS);
                return float4(outC * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
