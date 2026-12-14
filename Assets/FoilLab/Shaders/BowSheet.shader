// BowSheet.shader — Layer 1 of the bow wave: the slicing base and translucent curl (BowSheetView builds the mesh).
//   Vertex: two world-scale noise layers (gradient and cellular) scrolling aft along the sheet at the hull's speed and outward up
//     it, displaced along the normal and masked by vertex colour red (0 where the water clings to the hull, 1 at the breaking
//     crest), plus high-frequency jagged noise at the crest that also tears the lip outward. The normal is rebuilt from the
//     displaced surface (finite differences along the two tangents).
//   Light: a hand-written stand-in for an HDRP translucent material with a diffusion profile (HDRP's SSS pipeline does not serve
//     hand-written forward shaders): emerald (#0D5C53) where the water is thick, teal (#1EA896) where it thins toward the lip,
//     Beer-Lambert through the sheet and a forward lobe, so a low sun behind the wave lights the whole curl.
//   Foam: dual panning. A: dense churning froth; B: lacy cellular spume. Blended by smoothstep on the displacement height, the
//     red mask and the normal curvature (fwidth of the normal per metre): high and folded = opaque white foam (#F5F5F5,
//     smoothness 0.1), low or receding slope = lace with the green water showing through.
// Soft-faded at the stem, the trailing end, the root, the lip and where it meets the hull (scene depth). Premultiplied alpha,
// no depth write, drawn after the water and before the crest foam and spray.
Shader "FoilLab/BowSheet"
{
    Properties
    {
        _ShallowColor ("Water tint (copied from the water)", Color) = (0.12, 0.62, 0.58, 1)
        _TransThick ("Transmission, thick (emerald)", Color) = (0.051, 0.361, 0.325, 1)
        _TransThin ("Transmission, thin (teal)", Color) = (0.118, 0.659, 0.588, 1)
        _FoamWarm ("Foam transmission (warm cream)", Color) = (1.0, 0.88, 0.70, 1)
        _Brightness ("Brightness", Range(0.3, 2)) = 1
        _Opacity ("Water opacity", Range(0, 1)) = 0.85
        _FoamAmount ("Foam", Range(0, 2)) = 1
        _Transmission ("Transmission strength", Range(0, 3)) = 1.2
        _Displace ("Displacement (x share of sheet height: base, y jagged crest, z lip tear, w noise scale)", Vector) = (0.22, 0.12, 0.35, 1)
        _WaterSmoothness ("Water smoothness", Range(0, 1)) = 0.92
        _FoamSmoothness ("Dense foam smoothness", Range(0, 1)) = 0.1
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
            #include "Include/FoilLabBowWave.hlsl"

            float4 _ShallowColor, _TransThick, _TransThin, _FoamWarm, _Displace;
            float _Brightness, _Opacity, _FoamAmount, _Transmission, _WaterSmoothness, _FoamSmoothness;
            uniform float uTime, uTM, uAtmExposure;

            struct Attr
            {
                float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float4 color : COLOR;
                float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2;
            };
            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                float4 uv0 : TEXCOORD2;   // u along the sheet, v root → lip, metres along, metres up the arc
                float4 uv1 : TEXCOORD3;   // strength 0…1, sheet height (m), hull speed (m/s), seed
                float4 m : TEXCOORD4;     // x red mask, y displacement / sheet height, z thinness, w eye depth
                float fog : TEXCOORD5;
            };

            // The live surface: two noise layers scrolling aft (with the water streaming past the hull) and outward up the sheet,
            // and the jagged crest. In sheet coordinates (metres along, metres up the arc) so it rides with the boat.
            // Returns (displacement along the normal, lip tear along the sheet), both in metres.
            float2 Surface(float along, float arc, float mask, float H, float spd, float seed, float t)
            {
                float sc = _Displace.w;
                float flow = 0.55 + 0.35 * spd;   // water speed through the sheet, m/s (a share of the hull's)
                float n1 = FLB_Noise2(float2(along * 1.6 * sc - t * flow * 1.6 * sc, arc * 2.2 * sc - t * 0.6 + seed * 13.0));
                float2 vo = FLB_Voronoi(float2(along * 3.1 * sc - t * flow * 2.4 * sc, arc * 4.0 * sc - t * 1.4 + seed * 7.0));
                float n2 = (0.55 - vo.x) * 1.8;
                float base = (0.6 * n1 + 0.4 * n2) * _Displace.x * H;
                float crest = smoothstep(0.7, 1.0, mask);
                float jag = FLB_Noise2(float2(along * 9.0 - t * flow * 6.0, arc * 7.0 + seed * 3.0 + t * 2.0));
                float rid = 1.0 - abs(FLB_Noise2(float2(along * 17.0 - t * flow * 9.0, seed * 5.0 + t * 3.1)));
                float jagged = (0.35 * jag + 0.65 * (rid * rid - 0.45)) * _Displace.y * H * crest;
                float tear = max(0.0, rid - 0.35) * _Displace.z * H * crest;
                return float2(mask * base + jagged, tear);
            }

            V2F Vert(Attr v)
            {
                V2F o;
                float3 p = TransformObjectToWorld(v.positionOS);   // absolute world (FoilLabHDRP.hlsl); the object sits at the origin
                float3 N = normalize(v.normalOS), Tu = normalize(v.tangentOS.xyz), Tv = normalize(v.uv2.xyz);
                float along = v.uv0.z, arc = v.uv0.w, mask = v.color.r, H = max(v.uv1.y, 1e-3), spd = v.uv1.z, seed = v.uv1.w;
                float2 s0 = Surface(along, arc, mask, H, spd, seed, uTime);
                // the normal of the displaced surface: two more taps a few centimetres along each tangent
                const float e = 0.03;
                float maskV = saturate(mask + e / max(H, 0.05));
                float2 su = Surface(along + e, arc, mask, H, spd, seed, uTime);
                float2 sv = Surface(along, arc + e, maskV, H, spd, seed, uTime);
                float3 T1 = Tu * e + N * (su.x - s0.x) + Tv * (su.y - s0.y);
                float3 T2 = Tv * e + N * (sv.x - s0.x) + Tv * (sv.y - s0.y);
                float3 n2 = cross(T1, T2);
                n2 = dot(n2, n2) > 1e-12 ? normalize(n2) : N;
                if (dot(n2, N) < 0.0) n2 = -n2;
                o.posWS = p + N * s0.x + Tv * s0.y;
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.nWS = n2;
                o.uv0 = v.uv0; o.uv1 = v.uv1;
                o.m = float4(mask, s0.x / H, v.color.b, o.positionCS.w);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float4 Frag(V2F i) : SV_Target
            {
                float u = i.uv0.x, v = i.uv0.y, along = i.uv0.z, arc = i.uv0.w;
                float amp = i.uv1.x, H = max(i.uv1.y, 1e-3), spd = i.uv1.z, seed = i.uv1.w;
                if (amp <= 0.0) discard;
                float mask = i.m.x, dispH = i.m.y, thin = i.m.z;
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float3 Ng = normalize(i.nWS);
                // curvature: how fast the normal turns per metre on screen (folds, the curling lip, the jagged crest)
                float curv = length(fwidth(Ng)) / max(length(fwidth(i.posWS)), 1e-4);
                float3 N = dot(Ng, V) < 0.0 ? -Ng : Ng;   // a thin sheet: shade the face toward the eye

                // ---- dual panning foam
                float flow = 0.55 + 0.35 * spd;
                float2 pa = float2(along * 2.4 - uTime * flow * 0.9, arc * 5.0 + seed * 11.0);
                float2 pb = float2(along * 4.2 - uTime * flow * 0.6, arc * 6.5 - uTime * 0.35 + seed * 5.0);
                float dense = FLB_FoamDense(pa, uTime);
                float lace = FLB_FoamLace(pb, uTime);
                float heightK = saturate(dispH * 2.5 + 0.5);                 // above / below the undisplaced sheet
                float curvK = saturate(curv * H * 0.35);
                float root = 1.0 - smoothstep(0.0, 0.22, v);                  // churn where the sheet tears off the hull
                float drive = mask * (0.45 + 0.4 * heightK) + 0.35 * curvK + 0.55 * root;
                float denseW = smoothstep(0.58, 0.86, drive + 0.3 * (dense - 0.5));
                float laceW = smoothstep(0.18, 0.5, drive) * (1.0 - denseW);
                float foam = saturate(denseW * (0.75 + 0.25 * dense) + laceW * lace * 0.9) * _FoamAmount * (0.55 + 0.45 * saturate(amp));

                // ---- light
                Light ml = GetMainLight(TransformWorldToShadowCoord(i.posWS));
                float3 L = ml.direction, sun = ml.color * ml.shadowAttenuation;
                float3 amb = SampleSH(N);
                float NdotL = saturate(dot(N, L)), NdotV = saturate(dot(N, V));
                float F = 0.02 + 0.98 * pow(1.0 - NdotV, 5.0);

                // water: emerald where thick, teal where it thins toward the lip, lit through the sheet
                float thickness = lerp(0.45, 0.03, thin) * (1.0 - 0.4 * saturate(dispH + 0.5));
                float3 tint = lerp(_TransThick.rgb, _TransThin.rgb, smoothstep(0.15, 0.95, thin));
                float3 trans = FLB_Transmit(sun, tint, thickness, 3.0, N, V, L, 5.0) * _Transmission;
                float3 body = lerp(_ShallowColor.rgb, tint, 0.65) * (amb * 0.5 + sun * 0.12 * (NdotL * 0.5 + 0.5)) + trans;
                float3 refl = FLB_Sky(reflect(-V, N), 1.0 - _WaterSmoothness) * F;
                float3 spec = FLB_Spec(sun, N, V, L, _WaterSmoothness, 0.02);
                float3 water = body * (1.0 - F) + refl + spec;

                // foam: matte white, translucent at its thin edges (the warm glow of backlit froth), dense foam nearly opaque
                float3 foamTrans = FLB_Transmit(sun, _FoamWarm.rgb, 0.1, 4.0, N, V, L, 3.0) * (1.25 - 0.6 * denseW);
                float3 foamLit = FLB_FOAM * (amb * 0.9 + sun * (0.55 * NdotL + 0.1)) + FLB_Spec(sun, N, V, L, _FoamSmoothness, 0.02) + foamTrans * 0.6;
                float3 col = lerp(water, foamLit, foam);

                // soft edges everywhere: stem, trailing end, root, lip (dissolved by the breaking noise), and where it meets the hull
                float lipBreak = FLB_Noise2(float2(along * 6.0 - uTime * (0.9 + 0.5 * spd), seed * 31.0 + uTime * 0.7));
                float edge = smoothstep(0.0, 0.10, u) * (1.0 - smoothstep(0.72, 1.0, u));
                float rootFade = smoothstep(0.0, 0.16, v);
                float lipFade = 1.0 - smoothstep(0.80, 1.0, v + 0.18 * lipBreak);
                float hullFade = FLB_SceneFade(i.positionCS, i.m.w, 0.06);
                float alpha = saturate(_Opacity * (0.35 + 0.65 * F) + foam * 0.9) * edge * rootFade * lipFade * hullFade * saturate(amp);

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
