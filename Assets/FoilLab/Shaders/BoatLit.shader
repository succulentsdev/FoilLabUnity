// BoatLit.shader — three's MeshStandardMaterial as the web build lights the boats: URP PBR for the sun / moon (its
// intensity carries three's 1/π) and the environment (SH × envMapIntensity), plus env.js's HemisphereLight fill
// (getHemisphereLightIrradiance: mix(ground, sky, 0.5·n.y + 0.5) × intensity, through BRDF_Lambert = albedo / π), then
// three's per-material tone mapping (FoilLabGlslCompat toneMapping: AgX by day, ACES at night, as EnvironmentView sets).
// EnvironmentView sets the fill globally per mode (_FlHemiSky / _FlHemiGround, linear × intensity).
// Close-up surface (BoatMaterialDetails.cs sets it per material, Docs/HDRP_BOAT_MATERIALS.md): a tileable detail map (non-skid grit,
// carbon twill, gelcoat orange peel) bending the normal and varying the roughness, a clear coat over the base (gelcoat, varnished
// carbon), a cap on white albedo, light through dark laminate sails, and HDRP's SSAO (the depth prepass writes HDRP's normal buffer).
Shader "FoilLab/BoatLit"
{
    Properties
    {
        [MainColor] _BaseColor ("Colour (linear)", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Albedo (sRGB)", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission (linear, added before tone mapping)", Color) = (0, 0, 0, 0)
        _Roughness ("Roughness (three)", Range(0, 1)) = 0.5
        _Metalness ("Metalness", Range(0, 1)) = 0
        _EnvIntensity ("Env map intensity", Range(0, 2)) = 1
        [HideInInspector] _LiveHullWet ("Live hull wetness", Float) = 0
        [HideInInspector] _Wetness ("Spray / slam wetness 0..1 (DeckWetnessController, per-renderer MaterialPropertyBlock)", Range(0, 1)) = 0
        _Wet ("Waterline band (m), darkening (1 = none)", Vector) = (0.09, 1, 0, 0)
        [Toggle] _VertexColors ("Vertex colours (linear, multiply the albedo)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Header(Sail cloth (ClassBoatView sets it on sails))]
        _Cloth ("Cloth: x on, y weave cycles per m, z roughness floor, w backlit translucency", Vector) = (0, 90, 0.6, 0.25)
        _ClothB ("Cloth: x batten pockets (count, 0 = none), y crease shading, z panel seams (count, 0 = none), w seam half width (panel fraction)", Vector) = (0, 1, 0, 0)
        _SailWindow ("Jib window: u0, u1, v0, v1 in the cloth's chord / height fractions (u1 <= u0 = none)", Vector) = (0, 0, 0, 0)
        _SailWindowB ("Jib window: x frame width, y 1 = this material is the clear pane, z aspect (chord / luff), w corner radius", Vector) = (0, 0, 1, 0)
        [NoScaleOffset] _ClothTex ("Sail fabric (linear): RG normal, B height, A occlusion", 2D) = "gray" {}
        _ClothTexP ("Sail fabric: x tiles per m (0 = off), y normal strength, z occlusion strength, w relief depth (m)", Vector) = (0, 1, 0.6, 0.0008)
        [Header(Surface detail (BoatMaterialDetails sets these at runtime))]
        [NoScaleOffset] _DetailMap ("Detail map (linear: RG slope, B roughness, A cavity)", 2D) = "grey" {}
        _Detail ("Detail: x slope strength, y tiles per m (0 = off), z roughness amplitude, w cavity darkening", Vector) = (0, 0, 0, 0)
        _Coat ("Clear coat: x mask, y smoothness, z albedo cap (1 = none), w coat follows the detail (1) or lies smooth over it (0)", Vector) = (0, 0.95, 1, 0)
        [NoScaleOffset] _DeckMap ("Deck map (linear, as the detail map): non-skid for a decked hull", 2D) = "grey" {}
        _Macro ("Macro weathering: x roughness amp, y tiles per m, z albedo amp, w clear-coat smoothness amp", Vector) = (0, 1.2, 0, 0)
        [NoScaleOffset] _PeelMap ("Orange peel map (linear, as the detail map)", 2D) = "grey" {}
        _Peel ("Gelcoat orange peel: x slope in the coat, y tiles per m (0 = off), z scuff roughness amp, w share that reaches the base normal", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _PrintMap ("Laminate print-through map (linear, as the detail map)", 2D) = "grey" {}
        _Print ("Gelcoat laminate: x print-through slope, y tiles per m (0 = off), z subsurface wrap strength", Vector) = (0, 0, 0, 0)
        _Deck ("Decked hull: x on, y tiles per m, z slope strength, w albedo scale on upward-facing surfaces", Vector) = (0, 18, 0.4, 0.84)
        _Transmit ("Sail translucency: rgb tint floor (linear), w strength (0 = the older back-light)", Vector) = (0, 0, 0, 0)
        [Header(Glass and screens (GlbBoatView sets them by material name))]
        _Glass ("Clear glass: x on, y base alpha, z fresnel alpha boost", Vector) = (0, 0.1, 0.9, 0)
        _EmitBase ("Emission follows the albedo map (a lit screen)", Float) = 0
        [HideInInspector] _SrcBlend ("Src blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst blend", Float) = 0
        [HideInInspector] _ZWrite ("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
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
            #define FL_SAILLOAD_FRAGMENT
            #include "Include/FoilLabSun.hlsl"
            #include "Include/FoilLabBoatSurface.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Include/FoilLabBoatPatch.hlsl"
            #include "Include/FoilLabClothTex.hlsl"
            #include "Include/FoilLabSailWindow.hlsl"
            #include "Include/FoilLabSailLoad.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB, _ClothTexP, _SailWindow, _SailWindowB, _Detail, _Coat, _Transmit, _Deck, _Glass, _Macro, _Peel, _Print;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors, _EmitBase, _SrcBlend, _DstBlend, _ZWrite, _LiveHullWet, _Wetness;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_DetailMap); SAMPLER(sampler_DetailMap);
            TEXTURE2D(_ClothTex); SAMPLER(sampler_ClothTex);
            TEXTURE2D(_DeckMap); SAMPLER(sampler_DeckMap);
            TEXTURE2D(_PeelMap); TEXTURE2D(_PrintMap);   // sampled with the detail map's sampler
            float3 _FlHemiSky, _FlHemiGround;

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float3 vcol : TEXCOORD3; float3 positionOS : TEXCOORD4; float3 normalOS : TEXCOORD5; };

            float ClothHash(float2 p) { float3 p3 = frac(float3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float ClothNoise(float2 x)
            {
                float2 i = floor(x), f = frac(x), u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(ClothHash(i), ClothHash(i + float2(1, 0)), u.x), lerp(ClothHash(i + float2(0, 1)), ClothHash(i + 1), u.x), u.y);
            }

            float _FlWetTime;   // runoff scroll clock (DeckWetnessController sets it globally)
            float4 _FLWetStations[9];
            float4 _FLWetFrame, _FLWetAcross, _FLWetUp, _FLWetForward;
            float4 _FLWetRange;

            float LiveHullFilm(float3 positionWS)
            {
                float3 r = positionWS - _FLWetFrame.xyz;
                float x = dot(r, _FLWetForward.xyz);
                float z = dot(r, _FLWetAcross.xyz);
                float t = saturate((x - _FLWetRange.x) * _FLWetRange.y) * 8.0;
                int i = min(7, (int)t);
                float4 levels = lerp(_FLWetStations[i], _FLWetStations[i + 1], t - i);
                float across = smoothstep(-0.12, 0.12, abs(z) - _FLWetRange.z);
                float level = z < 0.0 ? lerp(levels.y, levels.x, across) : lerp(levels.z, levels.w, across);
                return 1.0 - smoothstep(-0.025, 0.022, dot(r, _FLWetUp.xyz) - level);
            }

            Varyings Vert(Attributes IN)
            {
                Varyings o;
                FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);   // wind load on a sail (SailLoadDriver); nothing on any other surface
                o.positionWS = TransformObjectToWorld(IN.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                o.vcol = _VertexColors > 0.5 ? IN.color.rgb : float3(1, 1, 1);
                o.positionOS = IN.positionOS;
                o.normalOS = IN.normalOS;
                return o;
            }

            float4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS); n = front ? n : -n;
                float3 nGeo = n;
                float2 winP = (i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4);
                float2 win = FL_SailWindow(winP, _SailWindow, _SailWindowB);
                bool pane = _SailWindowB.y > 0.5;
                clip(FL_SailWindowKeep(winP, _SailWindow, _SailWindowB));   // the sail cloth is open where the clear window is; the pane keeps only that
                float3 baseTex = pane ? float3(1, 1, 1) : SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float3 albedo = _BaseColor.rgb * i.vcol * baseTex;
                if (_Coat.z < 0.999)   // white paint reflects ~0.82-0.85 of the light, never 1: cap the brightest channel, keep the hue
                    albedo *= min(1.0, _Coat.z / max(Max3(albedo.r, albedo.g, albedo.b), 1e-4));
                float rough = _Roughness, pocket = 0.0, reinf = 0.0, wetFilm = 0.0, rod = 0.0, seam = 0.0;
                float fabH = 0.5;   // the fabric weave height under the pixel (0 gap .. 1 thread): thin cloth between threads passes more light
                float matteMask = 0.0, detailCav = 1.0;
                bool detailOn = _Detail.y > 0.0;
                if (_Cloth.x > 0.5)
                {
                    // Sail cloth (carbon / laminate): a woven micro-relief and roughness variation instead of one smooth sheen,
                    // batten pockets, soft creases. The sail lies in its node's x-y plane, so the weave is laid out in metres.
                    float2 q = i.positionOS.xy * _Cloth.y;
                    float weaveFade = 1.0 - smoothstep(0.18, 0.48, max(length(ddx(q)), length(ddy(q))));   // gone once a pixel spans a tow
                    float2 sw = sin(q * 6.2831853);
                    bool fabricOn = _ClothTexP.x > 0.0;
                    float weave = sw.x * sw.y * weaveFade * (fabricOn ? 0.0 : detailOn ? 0.5 : 1.0);   // crossing tows (the scanned fabric replaces them, the detail map's laminate halves them)
                    float nb = _ClothB.x;
                    float row = i.uv.y * nb;
                    float width = max(0.012, fwidth(row) * 0.55);
                    float offset = (frac(row) - 0.5) / width;
                    pocket = nb > 0.5 ? exp(-offset * offset) * (0.012 / width) : 0.0;          // uv.y: height on the sail
                    rod = nb > 0.5 ? exp(-12.0 * offset * offset) * (0.012 / width) : 0.0;      // the batten itself: an opaque rod in the middle of its pocket
                    float crease = smoothstep(0.55, 0.95, ClothNoise(i.positionOS.xy * float2(0.45, 1.3) + 7.1)) * _ClothB.y;
                    float h = weave * 0.0008 + pocket * 0.006 + rod * 0.004 + crease * 0.003;                            // relief (m)
                    h += FL_SailLoadRelief(winP, front);   // the wind-loaded shape the vertex stage drew: camber, pillow and ripple light as they move
                    float3 dpdx = ddx(i.positionWS), dpdy = ddy(i.positionWS);
                    float3 r1 = cross(dpdy, n), r2 = cross(n, dpdx);
                    float det = dot(dpdx, r1);
                    n = normalize(abs(det) * n - sign(det) * (ddx(h) * r1 + ddy(h) * r2));                  // bump from the relief
                    rough = saturate(max(_Roughness, _Cloth.z) + 0.12 * weave + 0.12 * pocket + 0.05 * crease);
                    if (fabricOn)
                    {   // the real fabric: normal, depth (parallax) and cavity occlusion; the gaps between threads are rougher and darker
                        float fOcc, fH;
                        FL_ClothTex(TEXTURE2D_ARGS(_ClothTex, sampler_ClothTex), i.positionOS.xy * FL_ObjectScale().xy, i.positionWS, GetWorldSpaceNormalizeViewDir(i.positionWS), _ClothTexP, n, fOcc, fH);
                        albedo *= lerp(0.8, 1.04, fH) * fOcc;
                        rough = saturate(rough + 0.12 * (1.0 - fOcc) - 0.05 * (fH - 0.5));
                        fabH = fH;
                    }
                    albedo *= 1.0 + 0.04 * weave - 0.14 * pocket - 0.07 * crease;
                    // reinforcement: luff / leech / foot tapes and the corner patches (the bake's u runs luff 0 -> leech 1, v foot 0 -> head 1)
                    float2 ruv = (i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4);
                    float tape = max(max(1.0 - smoothstep(0.015, 0.03, ruv.x), smoothstep(0.97, 0.985, ruv.x)), 1.0 - smoothstep(0.008, 0.02, ruv.y));
                    float corner = max(1.0 - smoothstep(0.12, 0.16, length(float2(ruv.x, ruv.y * 2.5))), 1.0 - smoothstep(0.12, 0.16, length(float2(1.0 - ruv.x, ruv.y * 2.5))));
                    reinf = max(max(max(tape, corner), smoothstep(0.92, 0.95, ruv.y)), win.y);   // the window's border is double cloth too
                    rough = saturate(rough + 0.05 * reinf);
                    if (_ClothB.z > 0.5)
                    {   // panel seams: overlapped, glued and stitched cloth between the battens, a darker line against the light
                        float sp = ruv.y * _ClothB.z + 0.12 * ruv.x, sfr = frac(sp), sa = max(fwidth(sp), 1e-5);
                        seam = (1.0 - smoothstep(_ClothB.w, _ClothB.w + sa, min(sfr, 1.0 - sfr))) * saturate(2.0 * _ClothB.w / sa) * (1.0 - reinf);
                        albedo *= 1.0 - 0.05 * seam; rough = saturate(rough + 0.04 * seam);
                    }
                }
                if (detailOn)
                {   // procedural micro-surface: non-skid grit, carbon twill / laminate scrim, gelcoat orange peel (BoatMaterialDetails)
                    float3 sc = FL_ObjectScale();
                    FLDetail dt;
                    if (_Cloth.x > 0.5) dt = FL_DetailPlanar(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), i.positionOS.xy * sc.xy, _Detail.y);
                    else dt = FL_DetailTriplanar(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), i.positionOS * sc, normalize(i.normalOS), _Detail.y);
                    // matte surfaces (non-skid pads, satin paint): a second, 4x coarser and 37-degree-rotated sample takes over from the fine grit with distance and
                    // at grazing angles, so the roughness / cavity breakup survives the mips instead of averaging to a flat sheet (the fine grit alone is gone by ~3 m)
                    matteMask = _Cloth.x > 0.5 ? 1.0 : saturate((_Roughness - 0.70) / 0.12);   // sail cloth takes the macro blend too: weave must read at trapezed-out distance (~2 m), not just arm's length
                    if (matteMask > 0.001)
                    {
                        float3 vdir = normalize(_WorldSpaceCameraPos - i.positionWS);
                        float camDist = distance(_WorldSpaceCameraPos, i.positionWS);
                        float wMacro = matteMask * saturate(max(saturate((camDist - 1.5) / 6.0), 0.65 * (1.0 - saturate(dot(nGeo, vdir)))));
                        FLDetail dm;
                        if (_Cloth.x > 0.5)
                        {
                            float2 pm2 = i.positionOS.xy * sc.xy; pm2 = float2(0.7986 * pm2.x - 0.6018 * pm2.y, 0.6018 * pm2.x + 0.7986 * pm2.y);   // 37 degrees in the sail plane
                            dm = FL_DetailPlanar(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), pm2, _Detail.y * 0.24);
                        }
                        else
                        {
                            float3 pm = i.positionOS * sc; pm = float3(0.7986 * pm.x - 0.6018 * pm.z, pm.y, 0.6018 * pm.x + 0.7986 * pm.z);   // 37 degrees about the deck normal
                            dm = FL_DetailTriplanar(TEXTURE2D_ARGS(_DetailMap, sampler_DetailMap), pm, normalize(i.normalOS), _Detail.y * 0.24);
                        }
                        dt.slopeOS = lerp(dt.slopeOS, dm.slopeOS * 0.8, wMacro);
                        dt.rough = lerp(dt.rough, dm.rough * 1.25, wMacro);
                        dt.cavity = lerp(dt.cavity, saturate(0.5 + (dm.cavity - 0.5) * 1.4), wMacro);
                    }
                    n = FL_DetailBend(n, dt.slopeOS, _Detail.x);
                    rough = saturate(rough + _Detail.z * dt.rough);
                    albedo *= lerp(1.0, dt.cavity, _Detail.w);
                    detailCav = dt.cavity;
                }
                float coatVar = 0.0;   // macro noise, -1..1: also breaks up the clear coat's smoothness (_Macro.w amplitude) so reflections aren't a uniform mirror
                if (_Macro.x > 0.0)
                {   // broad weathering (dried salt film, foot-traffic scuffs, hand-laid variation): two octaves of world-metre noise in roughness and a little albedo
                    float3 mp = i.positionOS * FL_ObjectScale();
                    float mn = ClothNoise(mp.xz * _Macro.y * 0.4) * 0.4 + ClothNoise(mp.xz * _Macro.y * 1.1 + 13.0) * 0.3 + ClothNoise(float2(mp.x * _Macro.y * 0.5, mp.z * _Macro.y * 6.0) + 5.0) * 0.3;   // patches, finer patches, fore-aft wipe streaks
                    float mv = (mn - 0.5) * 2.0;
                    coatVar = mv;
                    rough = saturate(rough + _Macro.x * mv);
                    albedo *= 1.0 + _Macro.z * mv;
                }
                float deckUp = 0.0;
                if (_Deck.x > 0.5)
                {   // a decked hull in one mesh (the glb boats): upward-facing surfaces (deck, coachroof top) take a matte non-skid over the gloss topsides
                    deckUp = smoothstep(0.80, 0.92, normalize(i.normalOS).y);
                    if (deckUp > 0.001)
                    {
                        FLDetail dk = FL_DetailTriplanar(TEXTURE2D_ARGS(_DeckMap, sampler_DeckMap), i.positionOS * FL_ObjectScale(), normalize(i.normalOS), _Deck.y);
                        n = FL_DetailBend(n, dk.slopeOS, _Deck.z * deckUp);
                        rough = saturate(lerp(rough, 0.74, deckUp) + 0.22 * dk.rough * deckUp);
                        albedo *= lerp(1.0, _Deck.w, deckUp) * lerp(1.0, lerp(1.0, dk.cavity, 0.4), deckUp);
                    }
                }
                float wetK = saturate(_Wetness);
                if (wetK > 0.002 && _Cloth.x < 0.5)
                {   // spray / slam wetness: porous surfaces darken, then thin rivulets slide down sloped faces (world-space streaks scrolling down, fading as it dries)
                    float porous = saturate((rough - 0.35) / 0.5) * (1.0 - _Metalness);
                    albedo *= 1.0 - 0.30 * wetK * porous;
                    float sloped = 1.0 - smoothstep(0.90, 0.985, abs(nGeo.y));   // not on flat horizontals, where water pools instead
                    float3 wp = i.positionOS * FL_ObjectScale();   // metres on the part, so the water stays on the boat as it and the camera move
                    float lateral = wp.x * 7.3 + wp.z * 5.9;
                    float down = wp.y * 2.2 + _FlWetTime * 0.45;      // features slide toward -y as time advances
                    float r0 = ClothNoise(float2(lateral, down * 0.35));
                    float r1 = ClothNoise(float2(lateral + 0.17, down * 0.35));
                    float streak = smoothstep(0.58, 0.82, r0);
                    float runoff = streak * sloped * smoothstep(0.15, 0.65, wetK);
                    n = normalize(n + float3(r1 - r0, 0.0, (r1 - r0) * 0.6) * (1.6 * runoff));
                    wetFilm = saturate(wetK * 0.85 + runoff * 0.5);
                    // as it dries, the film on smooth, waxed surfaces breaks into standing beads (3-5 mm), each a small lens with its own glint of the sun
                    float2 bq = wp.xz * 140.0 + wp.y * float2(61.0, 47.0);
                    float beadFade = (1.0 - smoothstep(0.35, 0.9, length(fwidth(bq)))) * (1.0 - porous) * smoothstep(0.05, 0.3, wetK) * (1.0 - smoothstep(0.55, 0.9, wetK));
                    if (beadFade > 0.01)
                    {
                        float b0 = ClothNoise(bq), bx = ClothNoise(bq + float2(0.35, 0.0)), bz = ClothNoise(bq + float2(0.0, 0.35));
                        float bead = smoothstep(0.62, 0.74, b0) * beadFade * (1.0 - 0.7 * sloped);
                        // a bead is a lens that shows the sky: tilting one into reflecting the water / hull below the horizon read as black specks on the mirror-wet gelcoat
                        float3 nb = FL_DetailBend(n, float3(bx - b0, 0.0, bz - b0) * bead, 0.8);
                        n = normalize(lerp(n, nb, smoothstep(0.0, 0.15, reflect(-GetWorldSpaceNormalizeViewDir(i.positionWS), nb).y)));
                        wetFilm = max(wetFilm, bead);
                    }
                }
                if (pane) { albedo = 0.03 * _BaseColor.rgb; rough = 0.05; n = nGeo; }   // clear plastic: a sheen and a trace of tint, no diffuse
                float3 nCoat = n; float peelRough = 0.0;
                if (_Peel.y > 0.0)
                {   // gelcoat close up: the sprayed coat's orange peel (4 mm dimples) and the woven roving printing through from under it wobble the coat's
                    // reflections, so the sun and the horizon break up on the hull instead of sitting on a porcelain glaze; fine scuffs dull it in patches. Fades by 10 m.
                    float3 pOS = i.positionOS * FL_ObjectScale(), pN = normalize(i.normalOS);
                    float peelNear = (1.0 - smoothstep(3.0, 10.0, distance(_WorldSpaceCameraPos, i.positionWS))) * (1.0 - deckUp);
                    FLDetail pl = FL_DetailTriplanar(TEXTURE2D_ARGS(_PeelMap, sampler_DetailMap), pOS, pN, _Peel.y);
                    float3 peelSlope = pl.slopeOS * _Peel.x;
                    if (_Print.y > 0.0) peelSlope += FL_DetailTriplanar(TEXTURE2D_ARGS(_PrintMap, sampler_DetailMap), pOS, pN, _Print.y).slopeOS * _Print.x;
                    nCoat = FL_DetailBend(n, peelSlope, peelNear);
                    n = FL_DetailBend(n, peelSlope, peelNear * _Peel.w);
                    peelRough = pl.rough * peelNear;
                    rough = saturate(rough + 0.5 * _Peel.z * peelRough);
                }
                bool clothOn = _Cloth.x > 0.5;
                // sail cloth takes no screen-space AO or contact shadow and looks its sun shadow up a few cm sunward of the sheet: on a thin,
                // double-sided, flexing sail all three shaded it with itself, blotchy patches and lines that crawled as the camera moved (as BoatSail)
                float2 ao = clothOn ? float2(1.0, 1.0) : FL_ScreenAO(i.positionCS);   // HDRP SSAO: x ambient, y direct
                float3 shN = n;
                float3 shP = i.positionWS;
                if (clothOn)
                {
                    float3 sunL = GetMainLight().direction;
                    shN = dot(nGeo, sunL) < 0.0 ? -nGeo : nGeo;
                    shP += (shN + sunL) * (0.5 * (0.05 + 0.004 * length(GetWorldSpaceViewDir(i.positionWS))));
                }
                float visibility = FL_SunVisibility(i.positionCS, shP, shN);
                FL_DirectOcclusion = visibility * ao.y * (clothOn ? 1.0 : FL_SunContactShadow(i.positionCS));
                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.bakedGI = SampleSH(n);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo; s.metallic = _Metalness; s.smoothness = 1 - rough; s.occlusion = _EnvIntensity * lerp(1.0, ao.x, 1.0 - 0.5 * _Coat.x);   // clear-coated gloss keeps half of SSAO's pull on its sky reflection (the diffuse fill below still takes all of it), so shaded gelcoat stays glossy; image-based light (sky reflection, SH ambient) scales with SSAO; lost in ef241db
                if (matteMask > 0.001)
                {   // a rough surface gets more diffuse, not shinier, at grazing angles: roughen toward smoothness ~0.08 and let the grit cavity shadow the indirect / specular light
                    float gz = pow(1.0 - saturate(dot(n, d.viewDirectionWS)), 2.5);
                    s.smoothness = lerp(s.smoothness, 0.08, 0.8 * matteMask * gz);
                    s.occlusion *= lerp(1.0, saturate(detailCav * 1.15), 0.7 * matteMask) * (1.0 - 0.4 * matteMask * gz);
                }
                s.alpha = 1;
                if (wetFilm > 0.0)
                {   // wet: smoothness toward 0.88-0.95 (metals keep their own sheen), a clear-coat-like water film
                    s.smoothness = lerp(s.smoothness, lerp(0.88, 0.95, wetFilm), wetFilm * (1.0 - 0.5 * _Metalness));
                    s.albedo = albedo;
                }
                float film = (1.0-smoothstep(0.02,max(0.12,_Wet.x*2.0),i.positionWS.y))*saturate(_Coat.x*5.0);
                if (_LiveHullWet > 0.5 && _FLWetFrame.w > 0.5)
                {
                    film = LiveHullFilm(i.positionWS);
                    albedo *= 1.0 - 0.045 * film;
                    s.albedo = albedo;
                }
                else if (_Coat.x > 0.5 && _Coat.z < 0.999)
                {   // gelcoat only: a faint darker wet / mineral line over the lowest ~0.35 m, smoother coat above the waterline
                    float band = 1.0 - smoothstep(0.03, 0.35, i.positionWS.y);
                    s.albedo *= 1.0 - 0.12 * band;
                    film = max(film, 0.5 * band);
                }
                film = max(film, wetFilm);
                s.clearCoatMask = lerp(_Coat.x,1.0,film * (_LiveHullWet > 0.5 ? 0.75 : 1.0)) * (1.0-deckUp);
                float coatS = saturate(_Coat.y - _Macro.w * coatVar - _Peel.z * peelRough);   // + noise = rougher (salt-dulled), - = freshly waxed
                s.clearCoatSmoothness = lerp(coatS,max(coatS,0.975),film); s.clearCoatNormalWS = _Coat.w > 0.5 ? nCoat : nGeo;
                float3 c = UniversalFragmentPBR(d, s).rgb;
                FL_DirectOcclusion = 1.0;
                if (_Print.z > 0.0)
                {   // gelcoat is a translucent polyester skin over the laminate: the sun wraps a little past the terminator, warm, instead of a hard Lambert edge
                    Light gl = GetMainLight(d.shadowCoord);
                    float ndl = dot(nGeo, gl.direction), ndlSat = saturate(ndl);
                    float wrap = (saturate((ndl + 0.4) / 1.4) - ndlSat) * (1.0 - ndlSat);
                    c += gl.color * (visibility * ao.y * gl.shadowAttenuation * _Print.z * wrap) * albedo * float3(1.0, 0.80, 0.62);
                }
                if (_Cloth.x > 0.5)
                {   // sun behind the sail: light through the cloth, brightest looking toward the sun, blocked by the batten pockets
                    Light fiberLight = GetMainLight(d.shadowCoord);
                    // what the cloth lets through: less at the double cloth of pockets, tapes, patches and seams, nothing at the batten rod. The far side's shadow test
                    // is taken just sunward of the cloth, so the sail doesn't shadow its own glow but the mast, the jib and the crew still draw on it.
                    float thru = (1.0 - 0.7 * pocket) * (1.0 - 0.65 * reinf) * (1.0 - 0.9 * saturate(rod)) * (1.0 - 0.45 * seam);
                    float visT = dot(nGeo, fiberLight.direction) < 0.0 ? FL_SunVisibility(i.positionCS, i.positionWS + fiberLight.direction * 0.06, -nGeo) : visibility;
                    float3 warmThru = float3(1.0, 0.93, 0.80);   // light through polyester comes out warmer
                    float3 tow = TransformObjectToWorldDir(float3(1,0,0));
                    tow = SafeNormalize(tow-n*dot(n,tow));
                    float fiberDot = dot(tow,SafeNormalize(d.viewDirectionWS+fiberLight.direction));
                    float sheen = exp2(-22.0*fiberDot*fiberDot)*pow(1.0-saturate(dot(n,d.viewDirectionWS)),3.0);
                    c += 0.055*sheen*fiberLight.color*visibility*fiberLight.shadowAttenuation
                        * saturate(dot(n,fiberLight.direction))*(1.0-0.65*reinf);
                    if (_Transmit.w > 0.0)
                    {   // laminate: a tint floor so even black film glows when the low sun is behind it, a forward-scatter lobe toward
                        // the sun, less through the tapes, corner patches and batten pockets (double cloth); cloud shadow included
                        Light sun = GetMainLight(d.shadowCoord);
                        float back = saturate(-dot(nGeo, sun.direction));
                        float fwd = pow(saturate(dot(d.viewDirectionWS, -sun.direction)), 6.0);
                        float block = thru;
                        c += sun.color * visT * sun.shadowAttenuation * max(albedo, _Transmit.rgb) * warmThru * (_Transmit.w * back * (0.35 + 1.65 * fwd) * block * lerp(1.4, 0.7, fabH));
                    }
                    else
                    {
                        Light sun = GetMainLight(d.shadowCoord);
                        float back = saturate(-dot(n, sun.direction)) * (0.5 + 0.5 * pow(saturate(dot(d.viewDirectionWS, -sun.direction)), 3.0));
                        c += sun.color * visT * sun.shadowAttenuation * back * (albedo * 0.8 + 0.015) * warmThru * _Cloth.w * thru * lerp(1.4, 0.7, fabH);
                    }
                    // light through the cloth from the far side, whatever the sun does: the sky (or the sea) behind a thin sail glows through it, so the shaded
                    // side and a front-lit sail are not a flat white wall; blocked by the double cloth of the pockets, tapes and corner patches
                    float3 behind = lerp(_FlHemiGround, _FlHemiSky, 0.5 * (-n.y) + 0.5);
                    c += behind * albedo * INV_PI * ao.x * (0.9 * _Cloth.w) * lerp(1.4, 0.7, fabH) * thru;
                }
                float3 hemi = lerp(_FlHemiGround, _FlHemiSky, 0.5 * n.y + 0.5);    // getHemisphereLightIrradiance
                c += hemi * albedo * (1.0 - _Metalness) * INV_PI * ao.x;            // RE_IndirectDiffuse: × BRDF_Lambert (× SSAO)
                float wk; float3 dif = albedo * (1.0 - _Metalness), spc = lerp(0.04.xxx, albedo, _Metalness);
                c += BoatPatchAdd(i.positionWS, n, d.viewDirectionWS, dif, spc, _Wet.xy, wk) * ao.x;   // boat.js patchBounce
                if (_Cloth.x < 0.5) { Light sb = GetMainLight(); c += FL_SailBounce(i.positionWS, n, dif, sb.direction, sb.color) * ao.x; }   // warm light off the sunlit sails (BoatLookDriver); the cloth itself doesn't take it
                c *= wk;
                c += _EmissionColor.rgb * lerp(float3(1, 1, 1), baseTex, _EmitBase);   // _EmitBase: a lit screen shows its own map
                float glassA = 1.0;
                if (_Glass.x > 0.5)   // clear acrylic: mostly see-through, reflections and a Fresnel rim (premultiplied: Blend One OneMinusSrcAlpha)
                    glassA = saturate(_Glass.y + _Glass.z * pow(1.0 - saturate(dot(n, d.viewDirectionWS)), 4.0));
                if (pane) return float4(toneMapping(c) + float3(0.90, 0.95, 1.0) * 0.012, saturate(0.04 + 0.6 * pow(1.0 - saturate(dot(n, d.viewDirectionWS)), 4.0)));   // polycarbonate: almost clear, a faint cool haze and the sheet's sheen (premultiplied)
                return float4(toneMapping(c), glassA);
            }
            ENDHLSL
        }

        // Depth prepass. Without it HDRP's prepass and depth pyramid miss the hull, and volumetric clouds, fog and
        // screen-space effects composite over it as if it were sky. DepthForwardOnly: under forward rendering the prepass's colour
        // target is HDRP's normal buffer, which SSAO reads, so the pass writes the boat's normal and roughness into it.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            ZClip [_ZClip]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertDepth
            #pragma fragment FragDepth
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabBoatSurface.hlsl"
            #include "Include/FoilLabSailWindow.hlsl"
            #include "Include/FoilLabSailLoad.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB, _ClothTexP, _SailWindow, _SailWindowB, _Detail, _Coat, _Transmit, _Deck, _Glass, _Macro, _Peel, _Print;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors, _EmitBase, _SrcBlend, _DstBlend, _ZWrite, _LiveHullWet, _Wetness;
            CBUFFER_END

            struct DepthAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; };
            struct DepthVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            DepthVaryings VertDepth(DepthAttributes IN)
            {
                DepthVaryings o;
                FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(IN.positionOS));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            half4 FragDepth(DepthVaryings i) : SV_Target { clip(FL_SailWindowKeep((i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4), _SailWindow, _SailWindowB)); return 0; }
            ENDHLSL
        }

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
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabBoatSurface.hlsl"
            #include "Include/FoilLabSailWindow.hlsl"
            #include "Include/FoilLabSailLoad.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB, _ClothTexP, _SailWindow, _SailWindowB, _Detail, _Coat, _Transmit, _Deck, _Glass, _Macro, _Peel, _Print;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors, _EmitBase, _SrcBlend, _DstBlend, _ZWrite, _LiveHullWet, _Wetness;
            CBUFFER_END

            struct DepthAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; };
            struct DepthVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            DepthVaryings VertDepth(DepthAttributes IN)
            {
                DepthVaryings o;
                FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(IN.positionOS));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            void FragDepth(DepthVaryings i, bool front : SV_IsFrontFace, out float4 outNormalBuffer : SV_Target0)
            {
                clip(FL_SailWindowKeep((i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4), _SailWindow, _SailWindowB));
                float3 n = normalize(i.normalWS); n = front ? n : -n;
                FL_WriteNormalBuffer(n, _Cloth.x > 0.5 ? max(_Roughness, _Cloth.z) : _Roughness, outNormalBuffer);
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
            #include "Include/FoilLabSailWindow.hlsl"
            #include "Include/FoilLabSailLoad.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB, _ClothTexP, _SailWindow, _SailWindowB, _Detail, _Coat, _Transmit, _Deck, _Glass, _Macro, _Peel, _Print;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors, _EmitBase, _SrcBlend, _DstBlend, _ZWrite, _LiveHullWet, _Wetness;
            CBUFFER_END
            struct MVAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; };
            struct MVVaryings { float4 positionCS : SV_POSITION; float4 curCS : TEXCOORD0; float4 prevCS : TEXCOORD1; float2 uv : TEXCOORD2; };
            MVVaryings VertMV(MVAttributes IN)
            {
                float3 previousOS = FL_SailLoadPrevious(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);   // the flutter's own motion, so TAA does not smear it
                FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
                FL_MVVaryings m = FL_MVVertexMoved(IN.positionOS, previousOS);
                MVVaryings o; o.positionCS = m.positionCS; o.curCS = m.curCS; o.prevCS = m.prevCS; o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            float4 FragMV(MVVaryings i) : SV_Target0
            {   // the sail window is open here too: this pass writes depth, and an uncut window hid everything behind it
                clip(FL_SailWindowKeep((i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4), _SailWindow, _SailWindowB));
                FL_MVVaryings m; m.positionCS = i.positionCS; m.curCS = i.curCS; m.prevCS = i.prevCS;
                return FL_MVEncode(m);
            }
            ENDHLSL
        }

        // The sail window's clear vinyl (SailWindowPass, FoilLabCustomPasses, before post): the scene behind it, softened and gently warped.
        // HDRP never draws this LightMode itself. Only a pane material (_SailWindowB.y = 1) draws; every other BoatLit surface discards.
        Pass
        {
            Name "SailWindow"
            Tags { "LightMode" = "FoilLabSailWindow" }
            ZTest LEqual ZWrite Off Cull Off
            Blend One Zero

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertWin
            #pragma fragment FragWin
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabSailWindow.hlsl"
            #include "Include/FoilLabSailLoad.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor, _BaseMap_ST, _Wet, _EmissionColor, _Cloth, _ClothB, _ClothTexP, _SailWindow, _SailWindowB, _Detail, _Coat, _Transmit, _Deck, _Glass, _Macro, _Peel, _Print;
                float _Roughness, _Metalness, _EnvIntensity, _Cull, _VertexColors, _EmitBase, _SrcBlend, _DstBlend, _ZWrite, _LiveHullWet, _Wetness;
            CBUFFER_END
            TEXTURE2D(_FlWindowSrc);   // the camera colour at half resolution, after the transparents (the pane's own sheen included)
            float4 _FlWindowParams;    // x blur radius, y warp (both in screen-height fractions), z haze 0..1

            struct WinAttributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 sailAux : TEXCOORD1; };
            struct WinVaryings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };

            WinVaryings VertWin(WinAttributes IN)
            {
                WinVaryings o;
                FL_SailLoadVertex(IN.uv, IN.sailAux, IN.positionOS, IN.normalOS);
                o.positionCS = TransformWorldToHClip(TransformObjectToWorld(IN.positionOS));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }

            float4 FragWin(WinVaryings i) : SV_Target
            {
                if (_SailWindowB.y < 0.5) discard;
                float2 winP = (i.uv - _BaseMap_ST.zw) / max(abs(_BaseMap_ST.xy), 1e-4);
                clip(FL_SailWindowKeep(winP, _SailWindow, _SailWindowB));
                float2 suv = i.positionCS.xy * _ScreenSize.zw;
                float aspect = _ScreenSize.y * _ScreenSize.z;   // height / width: radii in screen-height fractions stay round
                // the vinyl is never quite flat: a slow ripple in the sheet, and the sail's own curvature, bend the view through it
                float3 nV = mul((float3x3)UNITY_MATRIX_V, normalize(i.normalWS));
                float2 ripple = float2(sin(winP.x * 53.0 + winP.y * 210.0), sin(winP.y * 170.0 - winP.x * 41.0));
                float2 warp = (ripple * 0.6 + nV.xy * 0.4) * _FlWindowParams.y;
                float2 c = suv + float2(warp.x * aspect, warp.y);
                float2 r = float2(_FlWindowParams.x * aspect, _FlWindowParams.x);
                // 9 taps: centre and two rings (the half-res copy's bilinear filter fills between them)
                float3 col = SAMPLE_TEXTURE2D_LOD(_FlWindowSrc, s_linear_clamp_sampler, c, 0).rgb * 0.2;
                [unroll] for (int k = 0; k < 8; k++)
                {
                    float a = k * 0.785398 + 0.39;
                    float2 o = float2(cos(a), sin(a)) * ((k & 1) ? 1.0 : 0.5);
                    col += SAMPLE_TEXTURE2D_LOD(_FlWindowSrc, s_linear_clamp_sampler, c + o * r, 0).rgb * 0.1;
                }
                // haze: the vinyl scatters a little, so the view through it loses some contrast and colour toward a milky average
                float lum = dot(col, float3(0.2126, 0.7152, 0.0722));
                col = lerp(col, lum * float3(0.96, 0.99, 1.02) + 0.02 * lum, _FlWindowParams.z) * (1.0 - 0.05 * _FlWindowParams.z);
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
