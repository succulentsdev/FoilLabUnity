// Spray sheets thrown off the wetted hull sides, built by ChineSprayView. The fragment follows chine.js in Sierra Water
// (rehan, MIT; Docs/THIRD_PARTY_NOTICES.md) with procedural noise in place of its bubble atlas and density textures,
// plus centimetre bubble detail from the baked FoilLabSprayFoam map (Include/FoilLabSprayFoam.hlsl).
// HDRP lights and environment are pre-exposed in physical mode.
Shader "FoilLab/ChineSpray"
{
    Properties
    {
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Opacity ("Opacity", Range(0, 2)) = 1
        _Scale ("Bubble scale (per m)", Range(0.5, 12)) = 4
        [NoScaleOffset] _FoamDetail ("Foam detail (FoilLabSprayFoam)", 2D) = "gray" {}
        _FoamDetailTile ("Foam detail tile (m)", Range(0.2, 3)) = 0.8
        _FoamDetailAmount ("Foam detail amount", Range(0, 1.5)) = 1
        [HideInInspector] _FoamDetailOn ("Foam detail bound", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+6" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabChineSpray"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Stencil { WriteMask 2 Ref 2 Comp Always Pass Replace }   // HDRP ExcludeFromTUAndAA: no TAA history, so no ghost trails
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabWaterPressure.hlsl"
            #include "Include/FoilLabSprayFoam.hlsl"

            float _Brightness, _Opacity, _Scale;
            uniform float uTime, uTM, uAtmExposure;
            float _FLUseRealisticPressure, _WakeDebug;

            struct Attr
            {
                float3 positionOS : POSITION;
                float4 uv0 : TEXCOORD0;   // id x, id y, v (-1 aft … 1 forward), life 0…1
                float4 uv1 : TEXCOORD1;   // opacity, vertical speed m/s, height above release m, side
                float4 rootWS : TEXCOORD2;   // absolute Unity position of the release point
            };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float4 uv0 : TEXCOORD1;
                float4 uv1 : TEXCOORD2;
                float2 parcel : TEXCOORD3;
                float fog : TEXCOORD4;
            };

            V2F Vert(Attr v)
            {
                V2F o;
                o.posWS = TransformObjectToWorld(v.positionOS);   // absolute world (FoilLabHDRP.hlsl)
                [branch] if (v.uv1.x > 0.0)
                {
                    // Lift the whole parcel with the bow-pressure surface at its release point, as BowSheet does.
                    float2 root = float2(v.rootWS.x, -v.rootWS.z);
                    const float spacing = 0.25;
                    o.posWS.y += _FLUseRealisticPressure > 0.5 ? FL_PressureHeight(root, spacing, _WakeDebug)
                        : FL_Bow(root).x + FL_LegacyPressureHeight(root, spacing);
                    float2 fromCamera = v.rootWS.xz - _WorldSpaceCameraPos.xz;
                    o.posWS.y -= dot(fromCamera, fromCamera) * 9.76e-8;
                }
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv0 = v.uv0; o.uv1 = v.uv1;
                // Small holes take a scale in metres, partway between the release point and the flying water.
                float2 away = o.posWS.xz - v.rootWS.xz;
                o.parcel = lerp(v.rootWS.xz, o.posWS.xz, 0.62) + 0.54 * v.uv1.z * away * rsqrt(max(1e-6, dot(away, away)));
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float hash12(float2 p) { float3 q = frac(float3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p), u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash12(i), hash12(i + float2(1, 0)), u.x), lerp(hash12(i + float2(0, 1)), hash12(i + float2(1, 1)), u.x), u.y);
            }
            float fbm(float2 p) { return 0.55 * vnoise(p) + 0.3 * vnoise(p * 2.13 + 7.1) + 0.15 * vnoise(p * 4.37 + 3.3); }
            // Stand-ins for chine.js's bubble atlas (rgba) and density map.
            float4 Bubbles(float2 p)
            {
                p *= _Scale;
                return float4(fbm(p * 1.7), fbm(p + 11.7), vnoise(p * 3.1 + 3.1), vnoise(p * 2.4 - 5.3));
            }
            float Density(float2 p) { p *= _Scale; return 0.6 * vnoise(p * 2.2) + 0.4 * vnoise(p * 5.1 + 1.7); }

            float3 ToneMap(float3 e)
            {
                e *= _Brightness;
                if (FL_IsPhysical()) return e;
                float ex = uAtmExposure > 0 ? uAtmExposure : 1.0;
                const float3x3 ACESIn = float3x3(0.59719, 0.35458, 0.04823, 0.07600, 0.90834, 0.01566, 0.02840, 0.13383, 0.83777);
                const float3x3 ACESOut = float3x3(1.60475, -0.53108, -0.07367, -0.10208, 1.10813, -0.00605, -0.00327, -0.07276, 1.07602);
                float3 c = mul(ACESIn, e * ex / 0.6);
                c = (c * (c + 0.0245786) - 0.000090537) / (c * (0.983729 * c + 0.4329510) + 0.238081);
                return saturate(mul(ACESOut, c));
            }

            float4 Frag(V2F i) : SV_Target
            {
                float2 uv = i.uv0.xy;
                float t = i.uv0.w, edge = abs(i.uv0.z);
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float back = 0.5 - 0.5 * dot(V, L);

                float2 crest = 0.73 * i.parcel + 0.077 * uv;
                float4 bubbles = Bubbles(crest);
                float mist = Density(uv * float2(1.18, 0.266) + 0.08 * bubbles.rg);
                float beads = Density(i.parcel * 3.36 + 0.084 * bubbles.rg);
                float body = 1.0 - smoothstep(0.55, 0.99, edge);
                float billow = 0.48 * bubbles.g + 0.24 * bubbles.r + 0.18 * mist + 0.10 * beads;
                float foam = smoothstep(0.16, 0.75, billow);
                float broken = smoothstep(0.05, 0.56, 1.36 * billow + 0.12 * beads - 0.24 - 0.21 * t + 0.16 * body);
                // Keep the low ridge attached to the wetted side.
                // The forward shoulder (positive v) carries the strongest fan.
                float coverage = smoothstep(-1.0, -0.48, i.uv0.z) * (1.0 - smoothstep(0.81, 1.0, i.uv0.z));
                coverage *= smoothstep(0.0, 0.012, i.uv1.z) * (1.0 - smoothstep(0.56, 0.99, t));
                // Fragment SV_Position.w is reciprocal clip depth, not metres.
                coverage *= smoothstep(0.39, 1.05, distance(_WorldSpaceCameraPos, i.posWS));
                float opacity = clamp(i.uv1.x * coverage * broken * (0.19 + 0.614 * foam), 0.0, 0.86);

                // The base is blue from dissolved light. Crest windows and torn edges return warmer backlight.
                float3 base = lerp(float3(0.074, 0.16, 0.183), float3(0.56, 0.67, 0.7), foam);
                float exposure = 0.36 + 0.17 * clamp(i.uv1.y, -1.5, 3.0) + 0.5 * beads + 0.25 * mist;
                float3 amb = SampleSH(float3(0, 1, 0));
                float3 col = base * (exposure * (amb + 0.3 * sun) + 0.51 * back * back * sun) + 0.37 * foam * back * sun * 0.25;

                // Thin the stretched parts and bound the denser folds. The uv area is a span of hull times a release
                // interval; its ratio to the sheet's area does not depend on the camera's foreshortening.
                float2 dx = ddx(uv), dy = ddy(uv);
                float3 area = cross(ddx(i.posWS), ddy(i.posWS));
                float source = abs(dx.x * dy.y - dx.y * dy.x);
                float layer = smoothstep(0.083, 0.48, source * rsqrt(max(1e-16, dot(area, area))));
                float thin = smoothstep(0.068, 0.72, t + 0.144 * edge);
                float pores = 0.38 * bubbles.r + 0.21 * mist + 0.41 * beads + 0.201 * (1.0 - bubbles.a);
                float fragments = smoothstep(0.29, 0.67, pores + 0.08 * body - 0.33 * thin);
                float torn = smoothstep(0.31, 0.66, 0.43 * bubbles.g + 0.44 * mist + 0.34 * beads - 0.17 * thin + 0.084 * (0.5 - bubbles.a));
                float breaking = smoothstep(0.235, 0.722, t + 0.143 * edge + 0.339 * (0.51 - mist) + 0.19 * (0.5 - beads));
                opacity *= lerp(0.17 + 0.99 * torn, 1.0, 0.33 * body * (1.0 - thin));
                // Roll off gradually so overlapping fragments keep internal detail.
                // Keep narrow ligaments between the holes as the leading rim frays.
                float thread = smoothstep(0.43, 0.68, mist * 0.56 + beads * 0.44);
                float membrane = lerp(1.0, 0.72 * thread, breaking);
                float tau = opacity * lerp(fragments, thread, 0.4 * thin) * membrane * (0.65 + 0.78 * layer);
                // Centimetre bubble detail from the baked foam map, advected with the parcel: the noise above sets
                // where the sheet tears, the lace mask gives those tears crisp bubble-wall edges, and the walls,
                // specks and cavities shade the foam instead of a flat white.
                float4 fd = FL_FoamDetail(i.parcel);
                tau *= FL_FoamLace(fd.g, lerp(0.18, 0.56, saturate(0.7 * thin + 0.3 * breaking)));
                opacity = saturate(_Opacity * tau / (1.0 + 0.38 * tau));
                col *= (0.78 + 0.27 * foam) * (0.5 + 1.024 * beads);
                col *= (0.62 + 0.76 * fd.r) * lerp(1.0, 0.72 + 0.56 * fd.a, 0.6);
                col += sun * smoothstep(0.72, 0.95, fd.b) * (0.12 + 0.5 * back * back) * foam;

                float3 outC = ToneMap(col);
                outC = MixFog(outC, i.fog);
                outC = FL_HdrpFog(outC, i.posWS);
                return float4(outC * opacity, opacity);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
