// Terrain.shader — terrain.js's tree material and underwaterLife.js's rock / kelp / bush materials (MeshStandardMaterial
// + their onBeforeCompile patches) on URP's PBR lighting, for the meshes TerrainView loads from the createTerrain() bake.
// Common: vertex × material × instance colour (linear, as three), roughness / metalness, the earth-curvature drop
// (GLSL_CURVATURE, after the model matrix as VS_PROJECT), sun shadows, three's per-material tone mapping.
//   _FL_TREE   patchMaterial(treeMat, 'tree') + patchConiferLight: TREE_FS_AO (base→tip gradient, ground AO from the unit
//              tree's local height), RE_Direct_Tree (wrapped diffuse × uTreeWrap), TREE_FS_RIM (back-lit rim), light scale,
//              then FS_HAZE / FS_FOG converted from terrain.js (Generated/TerrainTreeFS.hlsl)
//   _FL_KELP   swayMaterial: root-pinned current sway growing as aH^pw, root colour aKBase → tip instance colour
//   _FL_MOSS   the boulders: slope-driven two-tone moss (world normal up, world-space patch noise) and the world-space
//              Worley caustics gated by the direct sun (WATER_OPT 2 'sunGate')
// Firewatch (uFwOn, FirewatchView), as firewatchAtmosphere.js patches the terrain group: the tree material gets
// flattenTerrain(mat, 'tree') (roughness 1, envMapIntensity 0 with the hemisphere fill, then the palette height ramp, wrap
// light and sun rim mixed in by uP_treeFlat and fwFog: Generated/FwFlatTree.hlsl); every other material unifyMaterial
// (roughness 1, metalness 0, the indirect diffuse re-hued toward uP_shadowTint, fwFog in place of three's fog chunk:
// Generated/FwUnify.hlsl). Both run by night too, as on the web.
// Not here: env.js's underwater absorption wrapper on the underwater materials (the water's refraction pass, 3b-4).
// Landmarks and buoys (landmarks.js, buoys.js; TerrainView on the landmarks bake, BuoysView): the same MeshStandard port
// with the maps a bake may carry: map (sRGB), emissiveMap x emissive x intensity (by mode), roughness / metalness from
// the rm map (G / B), each with its own uv matrix; the shore drape's contact AO (indirect x ao, direct sun x mix(1, ao,
// uLmAODirect)); buoys.js's warm rim (_Rim: fresnel x albedo, indirect); scene fog (three's FogExp2 = URP's exp2 fog,
// after tone mapping, _SceneFog); no curvature drop (_Curve 0: three's plain materials have none). Under Firewatch every
// landmark material takes unifyMaterial, the pines too (_FwLandmark: fwFog and the matte settings, not flattenTerrain).
// Additional (point) lights: the landmarks' shoreline accents.
// Instanced meshes (_FL_INSTANCED): TerrainView draws them with Graphics.RenderMeshPrimitives; the instance's Unity-frame
// object-to-world matrix and colour come from _FlInstMatrix / _FlInstColor[SV_InstanceID] (the group transform folded
// in), and the kelp root colour from _FlInstBase.
Shader "FoilLab/Terrain"
{
    Properties
    {
        _BaseColor ("Colour (three material.color, linear)", Color) = (1, 1, 1, 1)
        _Roughness ("Roughness", Range(0, 1)) = 0.96
        _Metalness ("Metalness", Range(0, 1)) = 0
        _EnvIntensity ("Env map intensity", Range(0, 2)) = 0.5
        _LightScale ("Light scale (non-tree materials)", Float) = 1
        _VertexColors ("Use vertex colours", Float) = 1
        _AlphaClip ("Alpha clip on the map (0 = off)", Float) = 0
        _Map ("Map (sRGB)", 2D) = "white" {}
        _FoliageOn ("Foliage cards (no back-face normal flip, tree normal map)", Float) = 0
        _TreeNormal ("Tree normal map (linear RGB, flat = 0.5 0.5 1; bark on the trunk strip)", 2D) = "bump" {}
        _EmissiveMap ("Emissive map (sRGB)", 2D) = "white" {}
        _RMMap ("Roughness (G) / metalness (B) map", 2D) = "white" {}
        _AOTex ("Contact AO (R)", 2D) = "white" {}
        _MapUv0 ("map uv matrix row 0", Vector) = (1, 0, 0, 0)
        _MapUv1 ("map uv matrix row 1", Vector) = (0, 1, 0, 0)
        _EmUv0 ("emissiveMap uv row 0", Vector) = (1, 0, 0, 0)
        _EmUv1 ("emissiveMap uv row 1", Vector) = (0, 1, 0, 0)
        _RmUv0 ("roughnessMap uv row 0", Vector) = (1, 0, 0, 0)
        _RmUv1 ("roughnessMap uv row 1", Vector) = (0, 1, 0, 0)
        _Emissive ("Emissive x intensity (linear)", Vector) = (0, 0, 0, 0)
        _AOBox ("Contact AO box (x0, z0, 1/w, 1/h), web frame", Vector) = (0, 0, 0, 0)
        _AODirect ("Contact AO on the direct sun", Float) = 0.55
        _Rim ("Rim (rgb x strength, power)", Vector) = (0, 0, 0, 1)
        _SceneFog ("Scene fog (three fog: true)", Float) = 0
        _Curve ("Earth-curvature drop", Float) = 1
        _FwLandmark ("Firewatch: unifyMaterial even on the tree variant", Float) = 0
        _NoFw ("Never Firewatch-patched (the buoys)", Float) = 0
        _WindowGlass ("Window decal: dark pane pixels are glass (OSM2World window overlays)", Float) = 0
        _Sway ("Kelp sway (ax, az, pw)", Vector) = (0, 0, 1, 0)
        _FacadeAlbedo ("Facade colour (sRGB)", 2D) = "white" {}
        _FacadeNormal ("Facade normal (OpenGL)", 2D) = "bump" {}
        _FacadeMask ("Facade mask: R metal, G AO, A smoothness", 2D) = "white" {}
        _FacadeSize ("Facade tile size, world m", Float) = 10
        _FacadeGlassTint ("Facade glass tint (linear rgb, a = blend over the texture)", Color) = (0.07, 0.15, 0.22, 1)
        _FacadeStoneTint ("Facade stone tint (linear rgb, a = blend over the texture)", Color) = (0.6, 0.56, 0.48, 0)
        _GlassRefl ("Facade glass sky reflection", Float) = 0.8
        _FacadePbr ("Facade PBR override (x stone smoothness, y glass smoothness, z glass metallic, w 1 = on)", Vector) = (0, 0, 0, 0)
        _FacadeGlassRemap ("Facade glass mask remap (x mask value = stone, y = glass, z Fresnel floor, w sky fill on the pane); default is the packed mask as is", Vector) = (0, 1, 0.05, 0)
        _FacadeFlood ("Facade night floodlight (rgb warm colour, a strength; 0 = off)", Vector) = (1, 0.72, 0.36, 0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull (three FrontSide = Back)", Float) = 2
        [Toggle(_FL_INSTANCED)] _Instanced ("Instanced", Float) = 0
        [Toggle(_FL_FLAT)] _Flat ("Flat shading", Float) = 0
    }

    HLSLINCLUDE
    #include "Include/FoilLabSun.hlsl"
    #include "Include/FoilLabBoatSurface.hlsl"
    #include "Include/FoilLabDataTex.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseColor, _Sway;
        float _Roughness, _Metalness, _EnvIntensity, _LightScale, _VertexColors, _Cull;
        float4 _MapUv0, _MapUv1, _EmUv0, _EmUv1, _RmUv0, _RmUv1, _Emissive, _AOBox, _Rim;
        float _AODirect, _SceneFog, _Curve, _FwLandmark, _NoFw, _AlphaClip, _FacadeSize, _GlassRefl, _FoliageOn, _WindowGlass;
        float4 _FacadeGlassTint, _FacadeStoneTint, _FacadePbr, _FacadeGlassRemap, _FacadeFlood;
    CBUFFER_END

    #if defined(_FL_INSTANCED)
        TEXTURE2D(_FlInstMatrix);
        TEXTURE2D(_FlInstColor);
        TEXTURE2D(_FlInstBase);   // kelp / bush root colour (aKBase), else unused
    #endif

    // terrain.js GLSL_CURVATURE: EARTH_RADIUS_WORLD = 6371000 × WORLD_SCALE (0.7)
    float FL_CurvatureDrop(float3 worldPos, float3 camPos)
    {
        float2 d = worldPos.xz - camPos.xz;
        return dot(d, d) * (0.87 / (2.0 * 4459700.0)) * _Curve;
    }

    struct FL_TerrainAttributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float2 uv0 : TEXCOORD0;   // three's uv (landmark maps)
        float2 uv1 : TEXCOORD1;   // aH (kelp / bush height along the plant, 0 at the root)
        uint instanceID : SV_InstanceID;
    };

    float4x4 FL_ObjectToWorld(uint id)
    {
        #if defined(_FL_INSTANCED)
            return FL_LOAD_MATRIX(_FlInstMatrix, id);
        #else
            return FL_MATRIX_M_ABS;
        #endif
    }

    // object -> world (Unity frame) position and normal; kelp sway applied in object space first (web: transformed.x / z)
    void FL_TerrainWorld(FL_TerrainAttributes IN, out float3 posWS, out float3 nrmWS)
    {
        float4x4 M = FL_ObjectToWorld(IN.instanceID);
        float3 p = IN.positionOS;
        #if defined(_FL_KELP)
            float3 kbU = mul(M, float4(0, 0, 0, 1)).xyz;
            float3 kb = float3(kbU.x, kbU.y, -kbU.z);                          // the root, web world
            float sway = pow(max(IN.uv1.x, 0.0), _Sway.z), t = _Time.y;
            p.x += sin(t * 1.4 + kb.x * 0.4 + kb.z * 0.3) * _Sway.x * sway;
            p.z -= cos(t * 1.1 + kb.z * 0.5) * _Sway.y * sway;                // web +z = Unity -z (object frame mirrored)
        #endif
        posWS = mul(M, float4(p, 1)).xyz;
        float3x3 M3 = (float3x3)M;
        float3 s2 = float3(dot(M3._m00_m10_m20, M3._m00_m10_m20), dot(M3._m01_m11_m21, M3._m01_m11_m21), dot(M3._m02_m12_m22, M3._m02_m12_m22));
        nrmWS = normalize(mul(M3, IN.normalOS / max(s2, 1e-12)));   // inverse transpose of R·S
    }

    // Clip-space position for every pass that draws to the camera (the lit pass and its DepthForwardOnly prepass), after the
    // curvature drop. HDRP draws the ForwardOnly pass against the prepass's depth with ZTest LEqual, so both passes must produce
    // the same depth bit for bit: the lit pass did P·(V·p) and the prepass VP·p, which round differently. Wherever the lit pass
    // came out a hair farther it failed the depth test and left the cleared black, flickering with the camera on whole walls and
    // along shared edges, in the main view and the planar water reflection alike. drawn = the dropped world position, viewDepth = -view z.
    float4 FL_TerrainClip(float3 posWS, out float3 drawn, out float viewDepth)
    {
        drawn = posWS; drawn.y -= FL_CurvatureDrop(posWS, _WorldSpaceCameraPos);
        float3 vpos = TransformWorldToView(drawn);
        viewDepth = -vpos.z;
        return TransformWViewToHClip(vpos);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "FoilLabTerrainLit"
            Tags { "LightMode" = "ForwardOnly" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _FL_INSTANCED
            #pragma multi_compile_local _ _FL_FLAT
            #pragma multi_compile_local _ _FL_TREE _FL_KELP _FL_MOSS _FL_FACADE

            #include "Include/FoilLabGlslCompat.hlsl"   // toneMapping(), cameraPosition (web), FL_ToWeb

            // terrain.js varyings used by the converted haze / fog (web frame)
            static float3 vTerWorld;
            static float2 vTerLocal;
            static float vTerFogDepth, vTerDetail, vTerH, vTerSlope;
            #if defined(_FL_TREE) && !defined(SHADER_STAGE_VERTEX)
                #include "Generated/TerrainTreeFS.hlsl"
                // TREE_LIGHT (terrain.js; LOOK.firewatch / LOOK.forest), set by TerrainView
                float3 uTreeSun, uTreeRimCol, uTreeGrad, uTreeTip;
                float uTreeWrap;
                static float3 vTreeLoc;
                #include "Generated/FwFlatTree.hlsl"   // flattenTerrain 'tree': fw_flat(fwAlb)
            #elif !defined(SHADER_STAGE_VERTEX)
                #include "Generated/FwUnify.hlsl"      // fwFog + unifyMaterial's fw_shadowTint(ind)
            #endif
            float uFwOn;                               // FirewatchView: the Firewatch layer is on
            float3 _FlHemiSky, _FlHemiGround;          // env.js HemisphereLight (linear x intensity), as BoatLit
            #if defined(_FL_MOSS)
                float3 uMossA, uMossB, uCauT;
                float4 uCauS;
                float2 uMossRamp;
                float uMossCover;
                // underwaterLife.js RK_LACE
                float2 rkH(float2 p) { p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3))); return frac(sin(p) * 43758.5453); }
                float rkLace(float2 p, float t, float w)
                {
                    float2 i = floor(p), f = frac(p); float d1 = 8.0, d2 = 8.0;
                    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++)
                    {
                        float2 g = float2(x, y); float2 o = 0.5 + 0.5 * sin(t + 6.2831 * rkH(i + g)); float2 r = g + o - f; float d = dot(r, r);
                        if (d < d1) { d2 = d1; d1 = d; } else if (d < d2) d2 = d;
                    }
                    return 1.0 - smoothstep(0.0, w, sqrt(d2) - sqrt(d1));
                }
            #endif

            struct V2F
            {
                float4 positionCS : SV_POSITION;
                float3 posWS : TEXCOORD0;       // before the curvature drop (lighting and shadows use the true surface)
                float3 nrmWS : TEXCOORD1;
                float3 albedo : TEXCOORD2;      // material × vertex × instance colour (kelp: tip colour)
                float4 ter : TEXCOORD3;         // vTerWorld (web, dropped), vTerFogDepth
                float4 aux : TEXCOORD4;         // tree: unit-tree local position (vTreeLoc); kelp: root colour, aH
                float2 uv : TEXCOORD5;          // three's uv (landmark maps)
            };
            TEXTURE2D(_Map); SAMPLER(sampler_Map);
            TEXTURE2D(_TreeNormal); SAMPLER(sampler_TreeNormal);
            TEXTURE2D(_EmissiveMap); SAMPLER(sampler_EmissiveMap);
            TEXTURE2D(_RMMap); SAMPLER(sampler_RMMap);
            TEXTURE2D(_FacadeAlbedo); SAMPLER(sampler_FacadeAlbedo);
            TEXTURE2D(_FacadeNormal); SAMPLER(sampler_FacadeNormal);
            TEXTURE2D(_FacadeMask); SAMPLER(sampler_FacadeMask);
            TEXTURE2D(_AOTex); SAMPLER(sampler_AOTex);
            float2 FL_Uv(float2 uv, float4 r0, float4 r1) { float3 u = float3(uv, 1); return float2(dot(r0.xyz, u), dot(r1.xyz, u)); }   // three uvTransform

            #if defined(_FL_FACADE) && !defined(SHADER_STAGE_VERTEX)
                // ---- curtain-wall glass: one-step interior mapping behind the pane, per-pane warble, Fresnel-blended reflection --------------
                TEXTURECUBE(_FlHarborCube);
                SAMPLER(sampler_FlHarborCube);
                float _FlHarborActive;
                float4 _FlCityNight;   // SkyWeatherController: x dusk (sun < 12 deg), y deep night (sun < -1 .. -8 deg), z 1 = set (else the main light's height decides)
                // Rooms are FL_BAY wide x FL_FLOOR tall x FL_BAY deep (real 4.5 m x 3.8 m, world = real x 0.7), panes half a bay wide.
                #define FL_BAY 3.15
                #define FL_FLOOR 2.66
                float FL_Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
                float2 FL_Hash22(float2 p) { float a = FL_Hash21(p); return float2(a, FL_Hash21(p + a + 17.3)); }

                // wall = (u along the wall, height) world m; vT = surface -> eye in the wall frame (x along u, y up, z out of the wall).
                // Returns the room's radiance in the frame's units (HDRP pre-exposed in physical mode): daylight fill from amb, plus the
                // room's own lamps when its random light state is on (a few clusters at dusk, most of the tower by full night).
                float3 FL_Interior(float2 wall, float3 vT, float3 amb, float litK, float deepK, float lampL)
                {
                    float2 cellF = wall / float2(FL_BAY, FL_FLOOR), id = floor(cellF);
                    float3 o = float3(frac(cellF), 0.0);
                    float3 dr = float3(-vT.x / FL_BAY, -vT.y / FL_FLOOR, max(vT.z, 0.05) / FL_BAY);
                    dr.xy = (dr.xy >= 0.0 ? 1.0 : -1.0) * max(abs(dr.xy), 1e-4);   // a view square to the wall (or level with the eye) must not divide 0 / 0: NaN blooms white
                    float3 tt = (step(0.0, dr) - o) / dr;                     // the room box's three far planes
                    float t = min(min(tt.x, tt.y), tt.z); float3 h = o + dr * t;
                    float r0 = FL_Hash21(id), r1 = FL_Hash21(id + 31.7), r2 = FL_Hash21(id + 77.1);
                    float3 col; float lit;
                    if (t == tt.z)      { col = float3(0.34, 0.33, 0.31); lit = 0.55; }                                        // back wall
                    else if (t == tt.y) { if (dr.y > 0.0) { float2 g = abs(frac(h.xz * float2(2.0, 1.5)) - 0.5); col = float3(0.55, 0.55, 0.53); lit = 1.0 + 3.0 * step(max(g.x, g.y), 0.18); }   // ceiling, light panels
                                          else { col = float3(0.10, 0.10, 0.11); lit = 0.7; } }                                 // carpet
                    else                { col = float3(0.26, 0.25, 0.24) * (0.8 + 0.4 * r2); lit = 0.6; }                     // side walls
                    float depth = lerp(1.0, 0.45, h.z);
                    if (r2 < 0.22) { col = float3(0.42, 0.41, 0.38); lit = 0.8; depth = 1.0; }                                 // blinds down
                    // lit rooms come in clusters (3 bays x 2 storeys share a state): at dusk ~28 % of clusters x ~55 % of their rooms = ~15 % of the bays,
                    // by full night ~72 % x ~85 % = ~60 % (the San Diego night skyline: towers mostly lit); none by day.
                    // Lamps: mostly warm white (#FFC88A .. #FFE0B8), some amber, ~1 in 6 a cool office white; the night refs read warm overall
                    bool on = litK > 0.02 && FL_Hash21(floor(id / float2(3.0, 2.0)) + 11.3) < lerp(0.28, 0.72, deepK) && r0 < lerp(0.55, 0.85, deepK);
                    float3 lamp = r1 < 0.16 ? float3(0.78, 0.88, 1.0)
                                : r1 > 0.86 ? float3(1.0, 0.48, 0.15)
                                : lerp(float3(1.0, 0.60, 0.27), float3(1.0, 0.75, 0.47), (r1 - 0.16) / 0.70);
                    return col * depth * (amb * 0.07 + (on ? lamp * lampL * lit * litK : 0.0));
                }
            #endif

            V2F Vert(FL_TerrainAttributes IN)
            {
                V2F o;
                float3 posWS, nrmWS;
                FL_TerrainWorld(IN, posWS, nrmWS);
                float3 tint = 1;
                #if defined(_FL_INSTANCED)
                    tint = FL_LOAD_F4(_FlInstColor, IN.instanceID).rgb;
                #endif
                float3 vc = _VertexColors > 0.5 ? IN.color.rgb : 1;
                o.albedo = _BaseColor.rgb * vc * tint;
                o.aux = float4(IN.positionOS.x, IN.positionOS.y, -IN.positionOS.z, 0);   // three's position (web object frame)
                #if defined(_FL_KELP)
                    float3 kbase = 1;
                    #if defined(_FL_INSTANCED)
                        kbase = FL_LOAD_F4(_FlInstBase, IN.instanceID).rgb;
                    #endif
                    o.aux = float4(kbase, IN.uv1.x);
                #endif
                o.posWS = posWS; o.nrmWS = nrmWS;
                o.uv = IN.uv0;
                float3 drawn; float viewDepth;
                o.positionCS = FL_TerrainClip(posWS, drawn, viewDepth);   // the same depth as the DepthForwardOnly prepass
                o.ter = float4(FL_ToWeb(drawn), viewDepth);
                return o;
            }

            #if !defined(SHADER_STAGE_VERTEX)
            float4 Frag(V2F i, bool front : SV_IsFrontFace) : SV_Target
            {
                vTerWorld = i.ter.xyz; vTerFogDepth = i.ter.w;
                bool fw = uFwOn > 0.5 && _NoFw < 0.5;
                float4 rm = SAMPLE_TEXTURE2D(_RMMap, sampler_RMMap, FL_Uv(i.uv, _RmUv0, _RmUv1));   // roughnessmap / metalnessmap
                float metal = fw ? 0.0 : _Metalness * rm.b;   // flattenTerrain / unifyMaterial: metalness 0, roughness 1
                float rough = _Roughness * rm.g;
                float3 n = normalize(i.nrmWS);
                #if defined(_FL_FLAT)
                    n = normalize(cross(ddy(i.posWS), ddx(i.posWS)));
                #else
                    n = (front || _FoliageOn > 0.5) ? n : -n;   // three's DoubleSide flips back-face normals (foliage cards keep their crown-out normals both sides)
                #endif
                float4 mapC = SAMPLE_TEXTURE2D(_Map, sampler_Map, FL_Uv(i.uv, _MapUv0, _MapUv1));
                clip(mapC.a - _AlphaClip);   // 0: never (decal layers such as window overlays set it, with their depth / shadow passes off)
                float3 albedo = i.albedo * mapC.rgb;   // map_fragment
                if (_FoliageOn > 0.5)
                {   // ConiferKit's atlas normal map (bark relief on the trunk strip, flat elsewhere): a cotangent frame from the screen derivatives
                    float2 tuv = FL_Uv(i.uv, _MapUv0, _MapUv1);
                    float3 tn = SAMPLE_TEXTURE2D(_TreeNormal, sampler_TreeNormal, tuv).xyz * 2.0 - 1.0;
                    float3 dp1 = ddx(i.posWS), dp2 = ddy(i.posWS); float2 du1 = ddx(tuv), du2 = ddy(tuv);
                    float3 p2 = cross(dp2, n), p1 = cross(n, dp1);
                    float3 T = p2 * du1.x + p1 * du2.x, B = p2 * du1.y + p1 * du2.y;
                    float m = max(dot(T, T), dot(B, B));
                    if (m > 1e-20) { float k = rsqrt(m); float3 nb = T * k * tn.x + B * k * tn.y + n * tn.z; if (dot(nb, nb) > 1e-8) n = normalize(nb); }   // uv-less meshes (the bake's far cones) keep n
                }
                if (_WindowGlass > 0.5 && n.y < 0.5)
                {   // OSM2World window decals: the dark pane pixels are glass (smooth: sky reflection and the sun), the white frames stay matte. Each window
                    // tilts a little (~+-6 %) so a low sun glints on scattered windows instead of only on the one wall at the mirror angle.
                    float pane = 1.0 - smoothstep(0.15, 0.4, dot(mapC.rgb, float3(0.2126, 0.7152, 0.0722)));
                    float3 wc = floor(i.posWS / 1.8);
                    float2 wh = frac(sin(float2(dot(wc, float3(12.9898, 78.233, 37.719)), dot(wc, float3(39.346, 11.135, 83.155)))) * 43758.5453) - 0.5;
                    float3 wt = normalize(cross(float3(0, 1, 0), n) + 1e-5);
                    n = normalize(n + pane * 0.12 * (wh.x * wt + wh.y * float3(0, 1, 0)));
                    rough = lerp(rough, 0.2, pane);
                }
                float facadeAO = 1.0, facadeGlass = 0.0, facadeGlassRough = 0.12; float3 facadeSpec = 1.0, facadeTU = 0.0, facadeNGeo = 0.0, facadePaneN = 0.0;
                #if defined(_FL_FACADE)
                if (n.y < 0.5)
                {   // city walls: the facade set projected in world metres (u along the wall, v up), so a storey is a storey at any height or width;
                    // vertical faces only: roofs (n.y >= 0.5) keep their flat matte vertex colour. Vertex colour on walls is the +-10 % tint.
                    float2 h = normalize(n.xz + float2(1e-5, 0)); float3 tU = float3(-h.y, 0, h.x);
                    facadeTU = tU; facadeNGeo = n;
                    float2 fuv = float2(dot(i.posWS.xz, tU.xz), i.posWS.y) / max(_FacadeSize, 0.1);
                    float3 fa = SAMPLE_TEXTURE2D(_FacadeAlbedo, sampler_FacadeAlbedo, fuv).rgb;
                    float4 fm = SAMPLE_TEXTURE2D(_FacadeMask, sampler_FacadeMask, fuv);
                    float3 tn = UnpackNormal(SAMPLE_TEXTURE2D(_FacadeNormal, sampler_FacadeNormal, fuv));
                    tn.xy *= 1.0 - 0.9 * fm.b;   // glass panes are flat: a bumpy normal there turns the sun into a field of blown-out sparkles
                    tn.z = sqrt(saturate(1.0 - dot(tn.xy, tn.xy)));
                    n = normalize(tn.x * tU + tn.y * float3(0, 1, 0) + tn.z * n);
                    // palette: glass panes take the glass tint (keeping the pane-to-pane light / blind variation), stone the stone tint
                    float luma = dot(fa, float3(0.299, 0.587, 0.114));
                    float3 glassC = lerp(fa, _FacadeGlassTint.rgb * (0.6 + 1.4 * luma), _FacadeGlassTint.a);
                    float3 stoneC = lerp(fa * 1.15, _FacadeStoneTint.rgb * (0.55 + 0.3 * saturate(luma / 0.6)), _FacadeStoneTint.a);
                    facadeGlass = saturate((fm.b - _FacadeGlassRemap.x) / max(_FacadeGlassRemap.y - _FacadeGlassRemap.x, 1e-3));
                    albedo = i.albedo * lerp(stoneC, glassC, facadeGlass);
                    metal = fw ? 0.0 : fm.r; rough = 1.0 - fm.a; facadeAO = fm.g;
                    if (_FacadePbr.w > 0.5) { metal = fw ? 0.0 : _FacadePbr.z * facadeGlass; rough = 1.0 - lerp(_FacadePbr.x, _FacadePbr.y, facadeGlass); }   // a venue palette (CdaProps: matte stone, low-metal tinted glass)
                    albedo *= lerp(1.0, fm.g, 0.6);
                    float3 tintN = _FacadeGlassTint.rgb / max(max(_FacadeGlassTint.r, max(_FacadeGlassTint.g, _FacadeGlassTint.b)), 1e-4);
                    facadeSpec = lerp(1.0, tintN, 0.2);   // coated glass tints its reflection only slightly
                    // the glass is shaded on its own after the PBR term (reflection, glint, interior): the PBR pass sees it as dark matte so
                    // its sharp sun lobe can't clip; stone, mullions and spandrels keep the packed matte values (metal 0, smoothness ~0.2)
                    facadeGlassRough = max(rough, 0.06);
                    rough = lerp(rough, 0.8, facadeGlass); metal *= 1.0 - facadeGlass;
                    // per-pane warble: each pane (half a bay x a storey) tilts up to ~2 % so a wall breaks the sky into panes, not one slab
                    float2 wall = float2(dot(i.posWS.xz, tU.xz), i.posWS.y);
                    float2 pw = (FL_Hash22(floor(wall / float2(FL_BAY * 0.5, FL_FLOOR))) - 0.5) * 0.04;
                    facadePaneN = normalize(n + pw.x * tU + pw.y * float3(0, 1, 0));
                }
                else { albedo = i.albedo * float3(0.28, 0.27, 0.26); rough = 0.92; metal = 0.0; }   // roof: tar / gravel x the per-building tint
                #endif
                float3 webPos = FL_ToWeb(i.posWS);
                // landmarks.js FS_CONTACT_AO (the shore drape: group-frame x / z, web)
                float lmAO = 1.0;
                {
                    float2 lmUv = (webPos.xz - _AOBox.xy) * _AOBox.zw;
                    if (lmUv.x > 0.0 && lmUv.y > 0.0 && lmUv.x < 1.0 && lmUv.y < 1.0) lmAO = SAMPLE_TEXTURE2D(_AOTex, sampler_AOTex, lmUv).r;
                }

                #if defined(_FL_TREE)
                {   // TREE_FS_AO (vTreeLoc = the unit tree's position)
                    float3 tl = i.aux.xyz;
                    vTreeLoc = tl;
                    float tH = clamp(tl.y, 0.0, 1.0);
                    float tR = length(tl.xz);
                    float rMax = max(0.2 * (1.0 - 0.85 * tH), 0.03);
                    float ao = lerp(1.0 - uTreeGrad.z, 1.0, smoothstep(0.0, uTreeGrad.y, tH)) * lerp(0.8, 1.0, smoothstep(0.15, 0.85, tR / rMax));
                    float3 grad = lerp((float3)uTreeGrad.x, (float3)1.0, smoothstep(0.0, 0.55, tH)) * lerp((float3)1.0, uTreeTip, smoothstep(0.55, 1.0, tH));
                    albedo *= ao * grad;
                }
                #elif defined(_FL_KELP)
                {   // color_fragment replaced: root colour → tip (instance) colour along aH
                    float kh = i.aux.w;
                    albedo = _BaseColor.rgb * lerp(i.aux.rgb * (0.75 + 0.25 * smoothstep(0.0, 0.2, kh)), i.albedo / max(_BaseColor.rgb, 1e-5), smoothstep(0.05, 0.95, kh));
                }
                #elif defined(_FL_MOSS)
                {   // world-up faces take the moss (web world position for the patch noise)
                    float mUp = n.y;
                    float3 mWp = webPos;
                    float mN = 0.5 + 0.5 * sin(mWp.x * 3.1 + 1.7 * sin(mWp.z * 2.3)) * sin(mWp.z * 3.7 + 1.3 * sin(mWp.x * 1.9));
                    float mM = smoothstep(uMossRamp.x, uMossRamp.y, mUp) * smoothstep(1.0 - uMossCover - 0.25, 1.0 - uMossCover + 0.2, mN + 0.4 * mUp);
                    albedo = lerp(albedo, lerp(uMossB, uMossA, mN), 0.92 * mM);
                }
                #endif

                InputData d = (InputData)0;
                d.positionWS = i.posWS;
                d.normalWS = n;
                d.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(i.posWS));
                d.shadowCoord = TransformWorldToShadowCoord(i.posWS);
                d.bakedGI = SampleSH(n);
                #if !defined(_FL_TREE)
                    float3 fwSH = d.bakedGI;
                    if (fw) d.bakedGI = 0;   // unifyMaterial: the indirect diffuse is added below, re-hued
                #endif
                #if defined(_FL_FACADE)
                    if (n.y < 0.5 && _FacadeGlassRemap.w > 0.001) d.bakedGI *= float3(0.74, 0.86, 1.06);   // harbour palette: the shaded side of a tower is deeper and sky-blue, so it reads against the sunlit face
                #endif
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = metal;
                s.smoothness = fw ? 0.0 : 1 - rough;
                s.occlusion = _EnvIntensity * lmAO * facadeAO;   // URP's occlusion scales only the image-based light, as envMapIntensity
                #if defined(_FL_TREE)
                    if (fw && _FwLandmark < 0.5) s.occlusion = 0;   // flattenTerrain: envMapIntensity 0
                #endif
                s.alpha = 1;
                float2 ao = FL_ScreenAO(i.positionCS);
                s.occlusion *= ao.x;
                FL_DirectOcclusion = ao.y * FL_SunContactShadow(i.positionCS);
                FL_DirectOcclusion *= FL_SunVisibility(i.positionCS, i.posWS, i.nrmWS);
                float3 c = UniversalFragmentPBR(d, s).rgb;
                #if defined(_FL_FACADE)
                if (facadeGlass > 0.0 && n.y < 0.5 && !fw)
                {   // architectural glass, energy-conserving: the pane shows the sky by Fresnel and the lit office behind it by (1 - Fresnel),
                    // blended over (not added to) the dark PBR base.
                    float3 gV = d.viewDirectionWS, gn = facadePaneN;
                    gn = dot(gn, gV) < 0.0 ? reflect(gn, facadeNGeo) : gn;   // a pane seen from behind its normal (flipped export, grazing wall) must not turn into a chrome mirror
                    float NoV = max(saturate(dot(gn, gV)), 0.12);            // and Fresnel stops short of a full mirror at grazing: a wall seen nearly edge-on keeps its stone and windows
                    float gF = _FacadeGlassRemap.z + (1.0 - _FacadeGlassRemap.z) * pow(1.0 - NoV, 5.0);
                    float gDist = distance(_WorldSpaceCameraPos, i.posWS), gDf = saturate((gDist - 150.0) / 900.0);   // 0 close .. 1 across the bay
                    Light gL = GetMainLight(d.shadowCoord);
                    gL.shadowAttenuation *= FL_DirectOcclusion;
                    float shadeK = step(0.001, _FacadeGlassRemap.w);   // the harbour palette (CityFacades / VenueHeroes set a sky fill): lit faces warm, shaded faces deeper and cool
                    // sky reflection along reflect(-V, N): a vertical gradient. Lower floors mirror the pale horizon; the reflected ray is bent up with height (the
                    // pane tilt a curtain wall really has), so the upper floors see the deeper zenith. Blurred with distance, never the probe's low-poly scene.
                    float3 rV = reflect(-gV, gn), rB = normalize(rV + float3(0.0, 0.55 * saturate(i.posWS.y / 150.0), 0.0));
                    // weathered glass: every pane carries its own film of grime (a third of the panes hazier, most near-clean) and some bays a
                    // rain streak that is dirtiest low in the storey, so the sky reflection breaks up into panes of different gloss. Fades out
                    // with distance, where the reflection is blurred anyway.
                    float2 pnl = float2(dot(i.posWS.xz, facadeTU.xz), i.posWS.y);
                    float2 pHash = FL_Hash22(floor(pnl / float2(FL_BAY * 0.5, FL_FLOOR)));
                    float streakCol = FL_Hash22(float2(floor(pnl.x / (FL_BAY * 0.25)), 7.0)).x;
                    float streak = step(0.8, streakCol) * (1.0 - smoothstep(0.0, 0.7, frac(pnl.y / FL_FLOOR)));
                    float glassGrime = (0.10 * pHash.x * pHash.x * pHash.x + 0.12 * streak) * (1.0 - gDf);
                    float3 env = GlossyEnvironmentReflection(rB, lerp(facadeGlassRough + glassGrime, 0.28, gDf), 1.0);
                    env = lerp(env, SampleSH(rB) * 1.6, 0.25 * gDf);   // the ambient probe's own gradient steadies the far reflection
                    if (_FlHarborActive > 0.5 && FL_IsPhysical())
                    {
                        // The waterfront probe supplies neighbouring buildings and the waterline.
                        // Above the skyline retain the higher resolution atmospheric reflection.
                        float3 ray = normalize(rV + float3(0, 0.0013 * (i.posWS.y - 24.0), 0));
                        float mip = 0.7 + 2.4 * glassGrime + 0.75 * gDf;
                        float3 local = SAMPLE_TEXTURECUBE_LOD(_FlHarborCube, sampler_FlHarborCube, ray, mip).rgb * FL_Exposure();
                        float horizon = 1.0 - smoothstep(0.06, 0.36, ray.y);
                        // Avoid repeating the captured solar disc on top of the analytic sun lobe.
                        float peak = max(local.r, max(local.g, local.b));
                        local /= 1.0 + peak * 0.45;
                        env = lerp(env, local, 0.54 * horizon);
                        gF = max(gF, 0.25 + 0.09 * pHash.y);
                    }
                    env *= facadeSpec;
                    float3 gH = normalize(gL.direction + gV);
                    // the sun glint sees a stronger per-pane tilt (~+-8 %) than the sky reflection: real curtain-wall panes are set and bowed a little off true, so
                    // a wall that is not quite at the mirror angle still catches the sun on scattered panes instead of only the one tower that lines up
                    float3 gnS = normalize(gn + ((pHash.x - 0.5) * facadeTU + (pHash.y - 0.5) * float3(0, 1, 0)) * 0.16);
                    float gNH = saturate(dot(gnS, gH)), gSun = saturate(dot(gnS, gL.direction));
                    float gFres = 0.05 + 0.95 * pow(1.0 - saturate(dot(gL.direction, gH)), 5.0);
                    // direct sun: a GGX lobe (D / D at the mirror direction, so the peak is a fixed gain), wide enough that more of the skyline glows at golden hour
                    // and a little wider across the bay; the sun's own colour makes it gold at golden hour.
                    float gAl = lerp(0.26, 0.40, gDf); gAl *= gAl; float gAl2 = gAl * gAl;
                    float gDen = gNH * gNH * (gAl2 - 1.0) + 1.0;
                    float glint = (gAl2 * gAl2) / (gDen * gDen) * lerp(16.0, 9.0, gDf) * gSun * gFres;
                    // broad sheen on the sun-facing side: the sun's colour (warm gold low, near white at noon), shadowed; from mid range out, not only across the bay
                    float sheen = pow(gNH, 5.0) * gSun * gFres * 0.9 * lerp(0.4, 1.0, gDf);
                    float3 sun = gL.color * gL.shadowAttenuation * (glint + sheen);
                    // interior: rooms lit by a share of the sky fill by day; at low sun (< 12 deg) clusters of warm lit offices
                    // From the sun when the weather drives it (the main light is the moon at night, which must not switch the city off), else the main light
                    bool cityN = _FlCityNight.z > 0.5;
                    float litK = cityN ? _FlCityNight.x : 1.0 - smoothstep(0.10, 0.208, gL.direction.y);
                    float deepK = cityN ? _FlCityNight.y : saturate(-gL.direction.y * 8.0);
                    float lampL = FL_IsPhysical() ? (_FlHarborActive > 0.5 ? 550.0 : 70.0) * FL_Exposure() : 0.04 * (1.0 + 4.0 * litK);
                    float3 vT = float3(dot(gV, facadeTU), gV.y, dot(gV, facadeNGeo));
                    float3 room = FL_Interior(float2(dot(i.posWS.xz, facadeTU.xz), i.posWS.y), vT, SampleSH(facadeNGeo), litK, deepK, lampL);
                    float3 tintN = _FacadeGlassTint.rgb / max(max(_FacadeGlassTint.r, max(_FacadeGlassTint.g, _FacadeGlassTint.b)), 1e-4);
                    // floor-slab bands: spandrel vs vision glass, a dark band every storey (a heavier one every sixth), filtered out where a storey is under ~2 px
                    float2 bw = float2(dot(i.posWS.xz, facadeTU.xz), i.posWS.y);
                    float bPix = fwidth(bw.y) / FL_FLOOR, bFade = 1.0 - smoothstep(0.15, 0.5, bPix);
                    float bf = frac(bw.y / FL_FLOOR), slab = smoothstep(0.0, 0.1, bf) * (1.0 - smoothstep(0.2, 0.3, bf));
                    float bf6 = frac(bw.y / (FL_FLOOR * 6.0)), slab6 = smoothstep(0.0, 0.03, bf6) * (1.0 - smoothstep(0.03, 0.06, bf6));
                    float bandK = 1.0 - bFade * 0.42 * slab - (1.0 - smoothstep(0.05, 0.3, fwidth(bw.y) / (FL_FLOOR * 6.0))) * 0.2 * slab6;
                    // sun vs shadow: a face turned from the sun is deeper and cool sky-blue, the lit face crisp and warm
                    float sunLit = saturate(dot(facadeNGeo, gL.direction) * 2.0) * gL.shadowAttenuation;
                    float3 faceT = lerp(1.0, lerp(float3(0.76, 0.87, 1.10), float3(1.05, 1.0, 0.92), sunLit), shadeK) * lerp(1.0, lerp(0.72, 1.0, sunLit), shadeK);
                    float3 glassC = (env * gF * saturate(_GlassRefl + 0.2) + room * (1.0 - gF) * lerp(1.0, tintN, 0.6 - 0.4 * deepK) * 0.55 + SampleSH(facadeNGeo) * tintN * (_FacadeGlassRemap.w * (1.0 - gF))) * bandK * faceT + sun;
                    if (_FlHarborActive > 0.5)
                    {
                        float2 cell = pnl / float2(0.5 * FL_BAY, FL_FLOOR);
                        float2 px = max(fwidth(cell), 0.001);
                        float2 edge = abs(frac(cell + 0.5) - 0.5);
                        float2 bars = saturate((float2(0.033, 0.026) - edge) / px + 0.5)
                            * (1.0 - smoothstep(0.28, 0.65, px));
                        glassC = lerp(glassC, 0.16 * SampleSH(facadeNGeo), max(bars.x, bars.y));
                    }
                    glassC = max(glassC, 0.0);   // preserve HDR reflections for camera tonemapping
                    c = lerp(c, c * 0.5 + glassC, facadeGlass);
                }
                // night floodlight wash (_FacadeFlood: rgb warm colour, a strength; 0 = off, the default): towers uplit from below glow gold over the whole facade, stone and glass alike,
                // brighter toward the top. Additive and emissive-like (a floodlit wall is its own light source as far as the camera cares), in the same units as the lit rooms
                // (lampL: 550 x exposure in the harbour, a = 1 is ~35% of one lit room). Gated by the same city-night clock as FL_Interior: deep night full, dusk half, 0 by day
                // (then no sun-facing term needed). Height ramp uses world y (no per-building wall base here): 0.55 at the waterline up to 1.0 at ~160 m, ie the Marriott crown.
                if (_FacadeFlood.a > 0.0 && n.y < 0.5 && !fw)
                {
                    float fMy = GetMainLight(d.shadowCoord).direction.y;
                    bool fcN = _FlCityNight.z > 0.5;
                    float fLit = fcN ? _FlCityNight.x : 1.0 - smoothstep(0.10, 0.208, fMy);
                    float fDeep = fcN ? _FlCityNight.y : saturate(-fMy * 8.0);
                    float fK = max(fDeep, 0.5 * fLit);
                    float fL = FL_IsPhysical() ? (_FlHarborActive > 0.5 ? 550.0 : 70.0) * FL_Exposure() : 0.04 * (1.0 + 4.0 * fLit);
                    float fH = lerp(0.55, 1.0, saturate(i.posWS.y / 160.0));
                    c += _FacadeFlood.rgb * (_FacadeFlood.a * fK * fH * fL * 0.35);
                }
                #endif
                #if defined(_FL_TREE)
                    if (fw && _FwLandmark < 0.5) c += lerp(_FlHemiGround, _FlHemiSky, 0.5 * n.y + 0.5) * albedo * INV_PI;   // hemi fill (RE_IndirectDiffuse)
                #else
                    if (fw) c += fw_shadowTint(fwSH * s.occlusion * albedo * OneMinusReflectivityMetallic(0.0));   // <lights_fragment_end>
                #endif

                // the direct sun's diffuse irradiance × albedo, three's units (URP's light intensity carries three's 1/π)
                Light L = GetMainLight(d.shadowCoord);
                float ndl = dot(n, L.direction);
                float3 sunDiffuse = L.color * L.shadowAttenuation * L.distanceAttenuation * albedo * (1.0 - metal);
                c -= sunDiffuse * saturate(ndl) * (1.0 - lerp(1.0, lmAO, _AODirect));   // contact AO on the direct sun (diffuse)
                {   // buoys.js rim: indirectDiffuse += uBRim.rgb * diffuseColor * fresnel
                    float3 bv = normalize(_WorldSpaceCameraPos - i.posWS);
                    c += _Rim.rgb * albedo * pow(1.0 - saturate(abs(dot(n, bv))), _Rim.w);
                }
                c += _Emissive.rgb * SAMPLE_TEXTURE2D(_EmissiveMap, sampler_EmissiveMap, FL_Uv(i.uv, _EmUv0, _EmUv1)).rgb;   // emissivemap_fragment
                #if defined(_FL_TREE)
                    float wrap = max(saturate((ndl + 0.55) / 1.55) - saturate(ndl), 0.0);
                    c += sunDiffuse * wrap * uTreeWrap;                                  // RE_Direct_Tree
                    float3 sunW = normalize(float3(uTreeSun.x, uTreeSun.y, -uTreeSun.z)); // web -> Unity
                    float3 vd = normalize(_WorldSpaceCameraPos - i.posWS);                // vViewPosition = -mvPosition: surface -> camera
                    float edge = pow(1.0 - saturate(abs(dot(n, -vd))), 3.0);
                    float back = smoothstep(-0.1, 0.75, dot(vd, sunW));
                    c += uTreeRimCol * albedo * (1.0 - metal) * edge * back * 2.2;   // TREE_FS_RIM (indirect diffuse)
                    c *= uLightScale;                                                    // FS_LIGHTSCALE
                #elif defined(_FL_MOSS)
                {   // world-space Worley caustics on the boulders, gated by the sun's direct diffuse (WATER_OPT 2)
                    float3 cWp = webPos;
                    float cD = max(-cWp.y, 0.0), cT = _Time.y * uCauT.z;
                    float2 cp = cWp.xz * uCauT.x;
                    float c1 = rkLace(cp + float2(0.31, -0.17) * cT, cT, uCauT.y);
                    float2 cp2 = float2(0.8 * cp.x + 0.6 * cp.y, -0.6 * cp.x + 0.8 * cp.y);   // GLSL mat2(0.8, -0.6, 0.6, 0.8) * cp
                    float c2 = rkLace(cp2 * 1.37 - float2(0.31, -0.17) * cT * 1.1 + 5.3, cT * 1.21, uCauT.y);
                    float cA = pow(clamp(0.65 * c1 * c2 + 0.18 * (c1 + c2), 0.0, 1.5), 1.35);
                    float cF = (1.0 + 0.6 * (1.0 - smoothstep(0.0, uCauS.y, cD))) * exp(-cD * uCauS.z) * (1.0 - smoothstep(0.4 * uCauS.w, uCauS.w, cD));
                    float3 cauLight = albedo * float3(1.0, 0.97, 0.85) * cA * cF * uCauS.x * 0.9;
                    float sunGate = saturate(dot(sunDiffuse * saturate(ndl), float3(0.3, 0.6, 0.1)) * 1.4);
                    c += cauLight * sunGate;
                    c *= _LightScale;
                }
                #else
                    c *= _LightScale;
                #endif

                _glFragColor = float4(toneMapping(c), 1.0);   // <tonemapping_fragment>
                #if defined(_FL_TREE)
                    if (!FL_IsPhysical()) ter_post();   // FS_HAZE, then FS_FOG (physical mode: HDRP fogs the opaques)
                    if (fw && _FwLandmark < 0.5) fw_flat(albedo);   // flattenTerrain at <premultiplied_alpha_fragment> (fwAlb: after TREE_FS_AO)
                    else if (fw) _glFragColor.rgb = fwFog(_glFragColor.rgb, vTerWorld);   // landmark pines: unifyMaterial's fog
                #else
                    if (fw) _glFragColor.rgb = fwFog(_glFragColor.rgb, vTerWorld);   // fog.js's chunk: three's fog_fragment
                #endif
                if (!fw && _SceneFog > 0.5)
                {   // three FogExp2 (fog_fragment): URP's exp2 law on the view depth, unity_FogParams.x = density / sqrt(ln 2)
                    float fz = unity_FogParams.x * i.ter.w;
                    _glFragColor.rgb = lerp(unity_FogColor.rgb, _glFragColor.rgb, saturate(exp2(-fz * fz)));
                }
                return _glFragColor;
            }
            #endif
            ENDHLSL
        }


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
            #pragma fragment FragNull
            #pragma multi_compile_local _ _FL_INSTANCED
            #pragma multi_compile_local _ _FL_KELP

            TEXTURE2D(_Map); SAMPLER(sampler_Map);
            float2 FL_UvD(float2 uv, float4 r0, float4 r1) { float3 u = float3(uv, 1); return float2(dot(r0.xyz, u), dot(r1.xyz, u)); }
            struct DepthV2F { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            DepthV2F VertDepth(FL_TerrainAttributes IN)
            {
                float3 posWS, nrmWS;
                FL_TerrainWorld(IN, posWS, nrmWS);
                posWS.y -= FL_CurvatureDrop(posWS, _WorldSpaceCameraPos);
                DepthV2F o; o.positionCS = TransformWorldToHClip(posWS); o.uv = IN.uv0; return o;
            }
            half4 FragNull(DepthV2F i) : SV_Target
            {
                if (_AlphaClip > 0.0) clip(SAMPLE_TEXTURE2D(_Map, sampler_Map, FL_UvD(i.uv, _MapUv0, _MapUv1)).a - _AlphaClip);   // the foliage cards' needle cut-out, as the lit pass
                return 0;
            }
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
            #pragma fragment FragNull
            #pragma multi_compile_local _ _FL_INSTANCED
            #pragma multi_compile_local _ _FL_KELP

            TEXTURE2D(_Map); SAMPLER(sampler_Map);
            float2 FL_UvD(float2 uv, float4 r0, float4 r1) { float3 u = float3(uv, 1); return float2(dot(r0.xyz, u), dot(r1.xyz, u)); }
            struct DepthV2F { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            DepthV2F VertDepth(FL_TerrainAttributes IN)
            {
                float3 posWS, nrmWS;
                FL_TerrainWorld(IN, posWS, nrmWS);
                float3 drawn; float viewDepth;
                DepthV2F o; o.positionCS = FL_TerrainClip(posWS, drawn, viewDepth); o.uv = IN.uv0; o.normalWS = nrmWS; return o;   // as the lit pass
            }
            void FragNull(DepthV2F i, bool front : SV_IsFrontFace, out float4 normalBuffer : SV_Target0)
            {
                if (_AlphaClip > 0.0) clip(SAMPLE_TEXTURE2D(_Map, sampler_Map, FL_UvD(i.uv, _MapUv0, _MapUv1)).a - _AlphaClip);   // the foliage cards' needle cut-out, as the lit pass
                FL_WriteNormalBuffer(front ? i.normalWS : -i.normalWS, _Roughness, normalBuffer);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
