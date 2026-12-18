// Rounded breaker built by BowSheetView, drawn between the water and the
// airborne spray. Bubble detail comes from the baked FoilLabSprayFoam map (Include/FoilLabSprayFoam.hlsl). HDRP lights and environment are pre-exposed in physical mode.
Shader "FoilLab/BowSheet"
{
    Properties
    {
        _ShallowColor ("Sheet tint", Color) = (0.12, 0.62, 0.58, 1)
        _FoamColor ("Foam colour", Color) = (0.93, 0.96, 0.97, 1)
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _FoamAmount ("Foam", Range(0, 2)) = 1
        [NoScaleOffset] _FoamDetail ("Foam detail (FoilLabSprayFoam)", 2D) = "gray" {}
        _FoamDetailTile ("Foam detail tile (m)", Range(0.2, 3)) = 0.8
        _FoamDetailAmount ("Foam detail amount", Range(0, 1.5)) = 1
        [HideInInspector] _FoamDetailOn ("Foam detail bound", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowSheet"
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

            float4 _ShallowColor, _FoamColor;
            float _Brightness, _Opacity, _FoamAmount;
            uniform float uTime, uTM, uAtmExposure;
            float _FLUseRealisticPressure, _WakeDebug;

            struct Attr
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 uv0 : TEXCOORD0;
                float4 uv1 : TEXCOORD1;
                float4 rootWS : TEXCOORD2;   // absolute Unity position of the sheet section's root
            };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                float4 uv0 : TEXCOORD2;   // u along the sheet, v root → lip, metres along, signed face coordinate
                float4 uv1 : TEXCOORD3;   // amplitude 0…1, base radius (m), hull speed (m/s), seed
                float fog : TEXCOORD4;
            };

            V2F Vert(Attr v)
            {
                V2F o;
                o.posWS = TransformObjectToWorld(v.positionOS);   // absolute world (FoilLabHDRP.hlsl)
                [branch] if (v.uv1.x > 0.0)
                {
                    float2 root = float2(v.rootWS.x, -v.rootWS.z);
                    // The foil-scale core fully resolves pressure at 25 cm and finer.
                    const float spacing = 0.25;
                    o.posWS.y += _FLUseRealisticPressure > 0.5 ? FL_PressureHeight(root, spacing, _WakeDebug)
                        : FL_Bow(root).x + FL_LegacyPressureHeight(root, spacing);
                    float2 fromCamera = v.rootWS.xz - _WorldSpaceCameraPos.xz;
                    o.posWS.y -= dot(fromCamera, fromCamera) * 9.76e-8;
                }
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.nWS = normalize(v.normalOS);                     // the object sits at the origin, unrotated
                o.uv0 = v.uv0; o.uv1 = v.uv1;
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

            float3 SkyAt(float3 R, float rough)
            {
                if (FL_IsPhysical()) return FL_SkyRadiance(R, PerceptualRoughnessToMipmapLevel(rough));
                return GlossyEnvironmentReflection(R, rough, 1.0);
            }

            float4 Frag(V2F i) : SV_Target
            {
                float u = i.uv0.x, v = i.uv0.y, amp = i.uv1.x, seed = i.uv1.w;
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                // The two sides have opposite winding on port and starboard.
                // Reject the far wall to avoid counting the same thickness twice.
                float3 outward = normalize(i.nWS);
                clip(dot(outward,V));
                float2 q = float2(i.uv0.z * 11 - uTime * min(17.0, 2.6 * i.uv1.z), v * 4 - 2 * uTime) + seed;
                float folds = fbm(q + 1.3 * vnoise(q * 0.57));
                float cell = fbm(q * float2(3.1, 2.8) + folds * 3.0);
                float grain = vnoise(q * 8 + cell * 2);
                // Baked bubble detail in metres on the sheet (along the hull x up the face), streaming up the
                // face toward the lip. Its lace density pulls the film's holes onto bubble walls.
                float2 sheetM = float2(i.uv0.z, v * max(0.1, 3.0 * i.uv1.y) - uTime * 0.35 * min(6.0, i.uv1.z)) + seed;
                float4 fd = FL_FoamDetail(sheetM);
                float film = 0.54 * folds + 0.34 * cell + 0.12 * grain - (0.15 + 0.44 * v*v + 0.10 * v * (1-grain))
                           + 0.12 * (fd.g - 0.5) * lerp(0.4, 1.0, v);
                float aa = clamp(fwidth(film), 0.012, 0.13);
                float rim = 1 - smoothstep(0.01, 0.047 + aa, abs(film));
                float coverage = smoothstep(-aa,aa,film);
                float edge = smoothstep(0,0.018,u) * (1-smoothstep(0.75,1,u)) * smoothstep(0.0,0.10,v);

                float3 N = normalize(outward + float3(cell-0.5, folds-0.5, 0.5-grain) * lerp(0.1, 0.36, v));
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float facing = saturate(dot(N,V));
                float fresnel = 0.02 + 0.98 * pow(1-facing,5);
                float3 R = reflect(-V,N);
                float shine = pow(saturate(dot(R,L)), 92) * 4.5;
                // Approximate the light path through the rolled edge. The belly
                // below the curl sees less sky than the sunlit outer ridge.
                float thickness = 2 * i.uv1.y * abs(i.uv0.w) * (1-0.42*v) / max(0.32,facing);
                float transmission = exp(-8 * thickness);
                float sky = saturate(0.5 + 0.5 * N.y);
                float3 amb = SampleSH(float3(0,1,0)) * lerp(0.32,1,sky);
                float back = pow(saturate(dot(-V,L)),4) * transmission;
                float3 light = amb + sun * (0.075 + 0.54*saturate(dot(N,L)) + 0.22*back);
                float crown = smoothstep(0.48,0.95,v + 0.39*(cell-0.5));
                float froth = saturate(crown * (0.58 * rim + 0.48 * smoothstep(0.48,0.77,cell)) * (0.55 + 0.9 * fd.r)) * _FoamAmount;
                // Whitewater where the sheet rises off the churned water at the hull: bubbly lace, not a clear film.
                float rootFoam = (1 - smoothstep(0.0, 0.28, v)) * smoothstep(0.42, 0.72, fd.g) * (0.35 + 0.65 * fd.r) * saturate(_FoamDetailOn);
                froth = max(froth, 0.75 * rootFoam * _FoamAmount);
                float3 tint = lerp(_ShallowColor.rgb * float3(0.52,0.69,0.83), _FoamColor.rgb,
                                   0.03 + 0.12 * transmission * transmission);   // a thin film is clear, not milky
                float3 glass = lerp(light * tint, SkyAt(R,0.13), fresnel);
                // Thin glass can have little diffuse opacity, but its grazing edge
                // still reflects the sky. Keep this narrow so the face stays clear.
                float edgeReflection = (0.18 + 0.22 * rim) * fresnel * smoothstep(0.48, 0.92, v);
                float3 col = lerp(glass, light * _FoamColor.rgb * 1.18 * (0.75 + 0.5 * fd.a), saturate(froth)) + sun * shine
                           + sun * saturate(froth) * smoothstep(0.75, 0.95, fd.b) * (0.15 + 0.45 * back);
                float body = 1 - smoothstep(0.10, 0.50, v);   // the film tears into holes sooner: a solid sheet to the lip read as a plastic sail
                float lip = 1 - 0.85 * smoothstep(0.62, 1.0, v + 0.45 * (folds - 0.5));   // ragged, thinning lip instead of the mesh's straight edge
                float alpha = edge * lip * saturate(amp) * lerp(coverage, 1, body) * _Opacity
                            * saturate(0.04 + 0.30*(1-transmission) + 0.10*body + 0.6*fresnel + 0.62*froth + 0.27*shine);
                alpha = max(alpha, edge * lip * sqrt(saturate(amp)) * coverage * edgeReflection * _Opacity);
                float3 outC = ToneMap(col);
                outC = MixFog(outC, i.fog);
                outC = FL_HdrpFog(outC, i.posWS);
                return float4(outC * alpha, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
