// BowCrestFoam.shader — Layer 2 of the bow wave: the tumbling, aerated white water that breaks over the top of the curl.
// BowWaveView gives each crest foam sheet four vertices (the corner in TEXCOORD3.zw); BowWaveCore spawns them along the breaking
// lip in noise-gated bursts with size, life and spin varied along the bow. This shader flies them: drag toward the air, gravity,
// a tumble about the crest line, landing flat on the water (BowWaveView's height grid) and fading there. Each sheet is an
// oriented quad stretched along the crest; its foam is two panned, time-animated patterns (dense froth that ages into lace)
// inside a ragged outline, so the sheets read as broken crest foam rather than cards.
// Light: matte white (smoothness 0.1) over a translucent body. Like BowSheet, a hand-written stand-in for HDRP's translucent
// material: a warm cream diffusion colour at thickness 0.1 m, strongest at the thin ragged edges, so backlit foam glows warm
// gold instead of reading as grey card. Soft depth fade against hulls. Premultiplied alpha, no depth write. BowWaveView sorts
// the sheets back to front each frame.
Shader "FoilLab/BowCrestFoam"
{
    Properties
    {
        _FoamWarm ("Diffusion colour (warm cream)", Color) = (1.0, 0.88, 0.70, 1)
        _Thickness ("Thickness (m)", Range(0.01, 1)) = 0.1
        _Transmission ("Transmission strength", Range(0, 3)) = 1.3
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Drag ("Drag toward the air (1/s)", Range(0, 6)) = 1.4
        _Opacity ("Opacity", Range(0, 1)) = 0.95
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+7" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowCrestFoam"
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

            float4 _FoamWarm;
            float _Thickness, _Transmission, _Brightness, _Drag, _Opacity;
            uniform float uTime, uAtmExposure;
            float4 _FlBowAir;   // xyz: the air's velocity over the ground (Unity world, m/s)

            struct Attr
            {
                float3 positionOS : POSITION;   // spawn point (Unity world)
                float4 a : TEXCOORD0;           // velocity xyz (m/s), birth time
                float4 b : TEXCOORD1;           // life (s), size (m), seed, spin (rad/s)
                float4 c : TEXCOORD2;           // crest tangent xyz (unit), unused
                float4 d : TEXCOORD3;           // unused, unused, corner ±1
            };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                float4 q : TEXCOORD2;   // corner xy, age 0…1, seed
                float4 m : TEXCOORD3;   // fade, landed 0…1, eye depth, age (s)
                float fog : TEXCOORD4;
            };

            V2F Vert(Attr v)
            {
                V2F o = (V2F)0;
                float age = uTime - v.a.w, life = max(v.b.x, 1e-3);
                if (age < 0.0 || age > life)
                {   // dead: a degenerate quad behind the camera
                    o.positionCS = float4(0, 0, -1, 1);
                    return o;
                }
                float k = max(_Drag, 1e-3), ek = exp(-k * age), g = 9.81;
                float3 air = _FlBowAir.xyz;
                float3 p = v.positionOS + air * age + (v.a.xyz - air) * (1.0 - ek) / k;
                p.y = v.positionOS.y + (v.a.y + g / k) * (1.0 - ek) / k - g * age / k;
                float wy = FLB_WaterHeight(p.xz) + 0.015;
                float landed = saturate((wy - p.y) / 0.08);
                p.y = max(p.y, wy);

                // orientation: along the crest line, across it toward up-and-out, tumbling about the crest line; flat once landed
                float3 e1 = normalize(v.c.xyz);
                // away from the hull: BowWaveCore signs the tangent so tangent × up points outward in the web frame, which the
                // mirror into Unity's frame turns into up × tangent
                float3 outw = cross(float3(0, 1, 0), e1); outw = normalize(float3(outw.x, 0.0, outw.z) + 1e-5);
                float3 e2 = normalize(float3(0, 0.6, 0) + outw * 0.8);
                e2 = normalize(e2 - e1 * dot(e2, e1));
                float th = v.b.z * 6.2831 + v.b.w * age;
                float3 e2t = e2 * cos(th) + cross(e1, e2) * sin(th);
                float3 flat = normalize(cross(float3(0, 1, 0), e1));
                e2 = normalize(lerp(e2t, flat, landed));
                float a01 = age / life;
                float s = v.b.y * (1.0 + 1.4 * a01);
                float2 cn = v.d.zw;
                float3 pw = p + e1 * (cn.x * s * 0.9) + e2 * (cn.y * s * 0.5);
                if (landed > 0.0) pw.y = max(pw.y, FLB_WaterHeight(pw.xz) + 0.015);
                o.posWS = pw;
                o.positionCS = TransformWorldToHClip(pw);
                o.nWS = cross(e1, e2);
                float fade = smoothstep(0.0, 0.08, age) * (1.0 - smoothstep(0.55, 1.0, a01)) * (1.0 - 0.5 * landed);
                o.q = float4(cn, a01, v.b.z);
                o.m = float4(fade, landed, o.positionCS.w, age);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float fade = i.m.x;
                if (fade <= 0.001) discard;
                float2 cn = i.q.xy;
                float a01 = i.q.z, seed = i.q.w, age = i.m.w;
                // texture space: the corner, turned by the sheet's own angle, offset by its seed
                float ang = seed * 6.2831;
                float2 uv = float2(cn.x * cos(ang) - cn.y * sin(ang), cn.x * sin(ang) + cn.y * cos(ang));
                float2 p = uv * 1.6 + seed * 17.0;
                // two panned, boiling patterns: dense froth while young, ageing into lace
                float dense = FLB_FoamDense(p * 1.3 + float2(0.0, -age * 1.2), uTime + seed * 10.0);
                float lace = FLB_FoamLace(p * 2.2 + age * 0.8, uTime + seed * 4.0);
                float densityK = saturate(1.0 - a01 * 1.3);
                float body = lerp(lace * 0.85, dense, densityK);
                // ragged outline
                float r = length(cn * float2(0.95, 1.05));
                float rag = FLB_Noise2(p * 2.5 + age * 0.5) * 0.28 + FLB_Noise2(p * 6.1) * 0.1;
                float shape = 1.0 - smoothstep(0.45, 1.0, r + rag);
                float cov = saturate(shape * smoothstep(0.25, 0.7, body + 0.25 * densityK));

                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float3 N = normalize(i.nWS);
                if (dot(N, V) < 0.0) N = -N;
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float3 amb = SampleSH(N);
                float NdotL = dot(N, L);
                float3 diffuse = FLB_FOAM * (amb * 0.95 + sun * (0.45 * saturate(NdotL * 0.5 + 0.5) + 0.12));
                float3 trans = FLB_Transmit(sun, _FoamWarm.rgb, _Thickness, 4.0, N, V, L, 3.0) * _Transmission * (1.3 - 0.7 * cov);
                float3 spec = FLB_Spec(sun, N, V, L, 0.1, 0.02);
                float3 col = diffuse + trans + spec;

                float alpha = cov * fade * _Opacity * FLB_SceneFade(i.positionCS, i.m.z, 0.12);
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
