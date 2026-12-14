// BowSheet.shader — the thin curling sheet of water a displacement bow throws (BowSheetView builds the mesh): glossy wet
// water with Fresnel sky reflection and a tight sun highlight, backlit translucency where the sun shines through the thin
// sheet, and aerated foam streaming aft (scrolled along the sheet at the hull's speed), densest at the breaking lip and the
// churned root. Soft-faded at the stem, the trailing end, the waterline root and the lip, so it melts into the displaced
// water with no polygon edge. Premultiplied alpha, no depth write, drawn after the water and before the fine spray.
// Lighting follows WaterRealistic: FoilLabHDRP.hlsl's main light / SH / sky (pre-exposed in physical mode), the water's own
// tone map in the legacy look (uTM, uAtmExposure, _Brightness copied from the water material each frame).
Shader "FoilLab/BowSheet"
{
    Properties
    {
        _ShallowColor ("Sheet tint", Color) = (0.12, 0.62, 0.58, 1)
        _FoamColor ("Foam colour", Color) = (0.93, 0.96, 0.97, 1)
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Opacity ("Opacity", Range(0, 1)) = 0.85
        _FoamAmount ("Foam", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+5" "IgnoreProjector" = "True" }
        Pass
        {
            Name "FoilLabBowSheet"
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

            float4 _ShallowColor, _FoamColor;
            float _Brightness, _Opacity, _FoamAmount;
            uniform float uTime, uTM, uAtmExposure;

            struct Attr { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                float4 uv0 : TEXCOORD2;   // u along the sheet, v root → lip, metres along, metres up the arc
                float4 uv1 : TEXCOORD3;   // amplitude 0…1, arc length (m), hull speed (m/s), seed
                float fog : TEXCOORD4;
            };

            V2F Vert(Attr v)
            {
                V2F o;
                o.posWS = TransformObjectToWorld(v.positionOS);   // absolute world (FoilLabHDRP.hlsl)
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

            float4 Frag(V2F i, bool front : SV_IsFrontFace) : SV_Target
            {
                float u = i.uv0.x, v = i.uv0.y, amp = i.uv1.x, arc = max(i.uv1.y, 1e-3), spd = i.uv1.z, seed = i.uv1.w;
                if (amp <= 0.0) discard;
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float3 N = normalize(i.nWS);
                if (dot(N, V) < 0.0) N = -N;   // a thin sheet: shade the face toward the eye

                // aerated streaks streaming aft along the sheet (u) at a share of the hull's speed, broken up across it (v)
                float2 sp = float2(i.uv0.z * 3.2 - uTime * (0.6 + 0.45 * spd), i.uv0.w * 9.0 / max(arc, 0.1) * 0.35 + seed * 17.0);
                float streak = fbm(float2(sp.x * 1.1, sp.y * 3.5));
                float lipBreak = fbm(float2(i.uv0.z * 6.0 - uTime * (0.9 + 0.5 * spd), seed * 31.0 + uTime * 0.7));
                float lip = smoothstep(0.45, 0.95, v + 0.35 * (lipBreak - 0.5));
                float root = 1.0 - smoothstep(0.0, 0.28, v);
                float foam = saturate(lip * 1.15 + root * 0.7 + smoothstep(0.55, 0.85, streak) * 0.55 * (0.4 + 0.6 * v)) * _FoamAmount;
                foam *= 0.55 + 0.45 * saturate(amp);

                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float3 amb = SampleSH(N);
                float NdotL = saturate(dot(N, L)), NdotV = saturate(dot(N, V));
                float F = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);
                float3 H = normalize(L + V);
                float rough = 0.10;
                float a2 = rough * rough * rough * rough, nh = saturate(dot(N, H));
                float D = a2 / (PI * pow(nh * nh * (a2 - 1.0) + 1.0, 2.0));
                float3 spec = sun * D * F * 0.25 * NdotL;
                float3 refl = SkyAt(reflect(-V, N), rough) * F;
                // thin-sheet translucency: sun seen through the water, plus light wrapped round it
                float back = pow(saturate(dot(V, -L)), 6.0) * 1.8 + 0.35 * saturate(dot(-N, L));
                float3 tint = _ShallowColor.rgb;
                float3 body = tint * (amb * 0.55 + sun * (0.18 * (NdotL * 0.5 + 0.5) + 0.55 * back));
                float3 foamLit = _FoamColor.rgb * (amb * 0.9 + sun * (0.55 * NdotL + 0.25 * back + 0.1));

                float3 col = lerp(body * (1.0 - F) + refl + spec, foamLit, foam);

                // soft edges everywhere: stem, trailing end, waterline root, lip (dissolved by the breaking noise)
                float edge = smoothstep(0.0, 0.10, u) * (1.0 - smoothstep(0.72, 1.0, u));
                float rootFade = smoothstep(0.0, 0.22, v);
                float lipFade = 1.0 - smoothstep(0.78, 1.0, v + 0.25 * (lipBreak - 0.5));
                float alpha = saturate((_Opacity * (0.35 + 0.65 * F) + foam * 0.85)) * edge * rootFade * lipFade * saturate(amp);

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
