// TerrainGround.shader — terrain.js's ground material (terrainMat: MeshStandardMaterial + patchMaterial(…, 'ground'),
// TERRAIN_DETAIL + TERRAIN_GROUND, GROUND_LITE on 'low') for the baked DEM grids and lake beds.
// The patch snippets are converted from the web build (Generated/TerrainGroundFS*.hlsl, unity/tools/build_terrain_shaders.sh):
// forest canopy colour and relief (FS_DETAIL / FS_CANOPY_NORMAL), the ortho albedo (FS_ORTHO), the ground layers near the
// camera (FS_GROUND: sand, pebbles, berm grass, wet stone, cliffs, the procedural lake bed and weed beds) with their
// roughness and micro-relief normal, then after lighting three's order: light scale, tone mapping, night haze (FS_HAZE),
// day fog (FS_FOG). The vertex stage is VS_PROJECT by hand: the varyings are in the web frame (the noise lattices are
// world-anchored there), the curvature drop moves the drawn surface, lighting uses the true one.
// Lighting is URP's PBR, not three's MeshStandardMaterial; FS_GROUND_SPEC (the wet band's sky reflection × (1 + terWet))
// rides on URP's occlusion, which scales the indirect diffuse too.
// Firewatch (uFwOn, FirewatchView): firewatchAtmosphere.js flattenTerrain(mat, 'ground'): roughness 1, envMapIntensity 0
// (so the fill is env.js's hemisphere light alone, as BoatLit adds it), then after terrain.js's own haze / fog the
// palette ground (Generated/FwFlatGround.hlsl: sand / grass / cliff / beach by albedo and slope, lit by the screen-space
// facet normal) mixed in by uP_groundFlat, and fog.js fwFog. As on the web it runs by night too.
Shader "FoilLab/TerrainGround"
{
    Properties
    {
        _Roughness ("Roughness (three)", Range(0, 1)) = 0.96
        _EnvMapIntensity ("Env map intensity (three)", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "ForwardOnly" }
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local _ _FL_GROUND_LITE

            #include "Include/FoilLabSun.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Roughness, _EnvMapIntensity;
            CBUFFER_END
            float _FlRippleCut;                    // ... the bed's sand ripples cut by this share (0..1) and left only in patches: 1.5 m corduroy reads as desert dunes
            float _FlSnowLine, _FlCliffTint;       // Unity-side per-lake additions (LakeShoreProps): snow above this height (world m above the lake), pale limestone on steep slopes
            float _FlBedSilt, _FlSheenCut;         // ... and a murky-harbour look: the shallow bed's sand goes to silt (0..1), dry ground loses that share of its sky reflection
            float _FlCoastal;                      // ... and Southern California coast (San Diego, 0..1): sandstone strata on the bluffs, multi-scale scrub breakup, matte smoothness 0.16
            float uFwOn;                         // FirewatchView: the Firewatch layer is on
            float3 _FlHemiSky, _FlHemiGround;    // env.js HemisphereLight (linear x intensity), as BoatLit

            // terrain.js's varyings (VS_DECL), web frame
            static float3 vTerWorld;
            static float2 vTerLocal;
            static float vTerFogDepth, vTerDetail, vTerH, vTerSlope;

            #if !defined(SHADER_STAGE_VERTEX)
                #if defined(_FL_GROUND_LITE)
                    #include "Generated/TerrainGroundFSLite.hlsl"
                #else
                    #include "Generated/TerrainGroundFS.hlsl"
                #endif
                #include "Generated/FwFlatGround.hlsl"   // flattenTerrain 'ground': fw_flat(fwAlb)
                #include "Include/FoilLabTerrainMacro.hlsl"   // Garda pre-Alpine look: macro normal / curvature / AO (_FlMacroOn, _FlPrealpine)
                #include "Include/FoilLabTerrainShadow.hlsl"  // Garda distant-terrain self-shadow from baked horizon maps (_FlHorizonOn)
            #endif

            // terrain.js GLSL_CURVATURE: EARTH_RADIUS_WORLD = 6371000 × WORLD_SCALE (0.7)
            float FL_CurvatureDrop(float3 worldPos, float3 camPos) { float2 d = worldPos.xz - camPos.xz; return dot(d, d) * (0.87 / (2.0 * 4459700.0)); }

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;   // Unity world, before the curvature drop (lighting, shadows)
                float3 normalWS : TEXCOORD1;
                float3 color : TEXCOORD2;
                float3 terWorld : TEXCOORD3;     // vTerWorld (web, dropped)
                float4 terA : TEXCOORD4;         // vTerLocal.xy, vTerFogDepth, vTerDetail
                float2 terB : TEXCOORD5;         // vTerH, vTerSlope
            };

            Varyings Vert(Attributes IN)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(IN.positionOS);
                float3 nWS = TransformObjectToWorldNormal(IN.normalOS);
                float3 w = FL_ToWeb(posWS);                       // terrain group frame = web world (shift 0)
                float drop = FL_CurvatureDrop(w, cameraPosition);
                o.terB = float2(w.y, 1.0 - saturate(normalize(nWS).y));
                float2 local = w.xz;
                w.y -= drop;
                o.terWorld = w;
                float3 drawn = posWS; drawn.y -= drop;
                float3 vpos = TransformWorldToView(drawn);
                o.terA = float4(local, -vpos.z, IN.uv.x);         // aDetail rides in uv.x (TerrainGroundView)
                o.positionCS = TransformWViewToHClip(vpos);
                o.positionWS = posWS;
                o.normalWS = nWS;
                o.color = IN.color.rgb;                            // three keeps vertex colours linear
                return o;
            }

            #if !defined(SHADER_STAGE_VERTEX)   // the converted snippets (and so Frag) exist in the fragment stage only
            float4 Frag(Varyings i) : SV_Target
            {
                vTerWorld = i.terWorld; vTerLocal = i.terA.xy; vTerFogDepth = i.terA.z; vTerDetail = i.terA.w;
                vTerH = i.terB.x; vTerSlope = i.terB.y;

                // three: diffuseColor = vec4(diffuse, opacity); <color_fragment> multiplies the vertex colour in
                float4 diffuseColor = float4(diffuse * i.color, 1.0);
                bool fw = uFwOn > 0.5;
                float roughnessFactor = fw ? 1.0 : _Roughness;         // flattenTerrain: mat.roughness = 1
                float3x3 V3 = (float3x3)viewMatrix;
                float3 nWS = normalize(i.normalWS);
                // Garda macro textures: per-pixel normal (web frame, so the z mirror is FL_ToWeb), curvature and AO from the DEM bake
                bool macro = _FlMacroOn > 0.5 && _FlPrealpine > 0.0;
                float mCover = 0.0, mCurv = 0.0, mAo = 1.0; float3 mN = float3(0, 1, 0); float4 mRock = float4(0, 0, 0.5, 0);
                if (macro)
                {
                    mCover = FL_MacroFetch(vTerLocal, mN, mCurv, mAo, mRock);
                    float3 nvW = FL_ToWeb(nWS);
                    float nw = FL_MacroNormalWeight(mCover, vTerFogDepth, vTerH) * _FlPrealpine;
                    mN = normalize(lerp(nvW, mN, nw));
                    float3 mNr = mN; FL_RockNormal(mNr, mRock, vTerLocal, vTerH, mCover * _FlPrealpine);   // bedding steps and jointing on rock only (mN stays smooth for the colour's fall line)
                    nWS = normalize(FL_ToWeb(mNr));
                    vTerSlope = lerp(vTerSlope, 1.0 - mN.y, saturate(nw * 1.5));   // the grid's facet slope -> the per-pixel one, for ter_surface's cliff layers
                }
                float3 normal = normalize(mul(V3, FL_ToWeb(nWS)));   // three's view-space normal
                float terWet;
                ter_surface(diffuseColor, roughnessFactor, normal, terWet);
                if (_FlSnowLine > 0.0)   // snow: thin patchy line, steep faces shed it
                {
                    float sn = smoothstep(_FlSnowLine, _FlSnowLine + 90.0, vTerH + 25.0 * sin(vTerLocal.x * 0.013) * sin(vTerLocal.y * 0.017)) * (1.0 - smoothstep(0.30, 0.55, vTerSlope));
                    diffuseColor.rgb = lerp(diffuseColor.rgb, float3(0.62, 0.66, 0.72), sn);
                }
                if (macro) FL_PrealpineLook(diffuseColor.rgb, roughnessFactor, mN, mCurv, mAo, mCover, vTerLocal, vTerH, vTerFogDepth, mRock);
                if (_FlCliffTint > 0.0 && !(macro && mCover > 0.0))   // limestone: steep, high faces go pale grey-cream (the pre-Alpine look replaces it where the macro textures cover)
                {
                    float cl = smoothstep(0.28, 0.5, vTerSlope) * smoothstep(8.0, 30.0, vTerH) * _FlCliffTint;
                    diffuseColor.rgb = lerp(diffuseColor.rgb, float3(0.36, 0.33, 0.27), cl);
                }
                if (_FlCoastal > 0.0)   // the bake's colours (bake_venue_ground.py coastal_land) carry the biome; this adds what a 29 m grid cannot
                {
                    float dryC = smoothstep(0.3, 1.5, vTerH) * _FlCoastal;
                    float2 cp = vTerLocal;
                    float n1 = terNoise(cp * (1.0 / 37.0) + 1.3), n2 = terNoise(cp * (1.0 / 131.0) + 5.3), n3 = terNoise(cp * (1.0 / 523.0) - 2.1);
                    float brk = (n1 - 0.5) * 0.12 + (n2 - 0.5) * 0.16 + (n3 - 0.5) * 0.10;   // scrub clumps, slope patches, hillside-scale variation
                    // horizontal sedimentary bedding on the steep faces: ~3.5 m and ~11 m beds, faded out once a bed is under a pixel (no moire across the bay)
                    float bluff = smoothstep(0.09, 0.18, vTerSlope) * smoothstep(3.0, 8.0, vTerH);
                    float hw = fwidth(vTerH);
                    float s1 = sin(vTerH * 1.8 + (n2 - 0.5) * 4.0) * (1.0 - smoothstep(0.6, 1.6, hw * 1.8 / 6.2832 * 2.0));
                    float s2 = sin(vTerH * 0.57 + (n3 - 0.5) * 3.0) * (1.0 - smoothstep(0.6, 1.6, hw * 0.57 / 6.2832 * 2.0));
                    float strata = 0.07 * s1 + 0.09 * s2;
                    diffuseColor.rgb *= 1.0 + dryC * (brk * (1.0 - 0.4 * bluff) + strata * bluff);
                    roughnessFactor = lerp(roughnessFactor, 0.84, dryC);   // smoothness 0.16: matte, but not chalk-dead in the low sun
                }
                float damp = smoothstep(-0.18,0.0,vTerH)*(1.0-smoothstep(0.04,0.43,vTerH));
                diffuseColor.rgb *= 1.0-0.18*damp;
                roughnessFactor = lerp(roughnessFactor,min(roughnessFactor,0.32),damp);
                float dryK = smoothstep(-0.3, -0.02, vTerH);          // 1 on dry ground, 0 on the bed (ter_surface's own `under` ramp, inverted)
                if (_FlBedSilt > 0.0) diffuseColor.rgb = lerp(diffuseColor.rgb, diffuseColor.rgb * float3(0.30, 0.33, 0.30), _FlBedSilt * (1.0 - dryK) * (1.0 - smoothstep(1.5, 6.0, -vTerH)));   // shallow sand -> olive-brown silt (the deep bed already is)
                nWS = FL_ToWeb(mul(transpose(V3), normal));           // back to Unity world (V3 is orthonormal)
                float3 fwAlb = diffuseColor.rgb;                      // flattenTerrain: before <lights_fragment_begin>

                InputData d = (InputData)0;
                d.positionWS = i.positionWS;
                d.positionCS = i.positionCS;
                d.normalWS = normalize(nWS);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                d.bakedGI = SampleSH(d.normalWS);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                d.shadowMask = half4(1, 1, 1, 1);

                SurfaceData s = (SurfaceData)0;
                s.albedo = diffuseColor.rgb;
                s.metallic = 0;
                s.smoothness = 1 - roughnessFactor;                   // three roughness is perceptual, as URP's smoothness
                s.occlusion = (fw ? 0.0 : _EnvMapIntensity) * (1.0 + terWet);   // envMapIntensity (0 under flattenTerrain), and FS_GROUND_SPEC's wet-band boost
                s.occlusion *= 1.0 - _FlSheenCut * dryK;               // a grazing view of dark ground otherwise reflects the sky as a bluish sheen that reads as water
                s.alpha = 1;

                FL_DirectOcclusion = FL_SunVisibility(i.positionCS, i.positionWS, i.normalWS);
                if (macro && _FlHorizonOn > 0.5) FL_DirectOcclusion *= FL_TerrainHorizonShadow(vTerLocal, FL_ToWeb(normalize(_FlMainLightDir.xyz)));   // ridges shadow valleys beyond the shadow map
                float3 c = UniversalFragmentPBR(d, s).rgb;
                if (fw) c += lerp(_FlHemiGround, _FlHemiSky, 0.5 * d.normalWS.y + 0.5) * s.albedo * INV_PI;   // hemi fill (RE_IndirectDiffuse)
                c *= uLightScale;                                      // FS_LIGHTSCALE (no emissive)
                _glFragColor = float4(toneMapping(c), 1.0);            // <tonemapping_fragment>
                if (!FL_IsPhysical()) ter_post();   // FS_HAZE, then FS_FOG (physical mode: HDRP fogs the opaques)
                if (fw) fw_flat(fwAlb);                                // flattenTerrain at <premultiplied_alpha_fragment>
                return _glFragColor;
            }
            #endif
            ENDHLSL
        }

        // Depth prepass, same curvature drop as the lit pass. Without it HDRP's prepass and depth pyramid miss the
        // hills, and volumetric clouds and fog composite over them as if they were sky.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertDepth
            #pragma fragment FragNull
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Roughness, _EnvMapIntensity;
            CBUFFER_END

            float FL_CurvatureDrop(float3 worldPos, float3 camPos) { float2 d = worldPos.xz - camPos.xz; return dot(d, d) * (0.87 / (2.0 * 4459700.0)); }

            float4 VertDepth(float3 positionOS : POSITION) : SV_POSITION
            {
                float3 posWS = TransformObjectToWorld(positionOS);
                float3 w = FL_ToWeb(posWS);
                float drop = FL_CurvatureDrop(w, cameraPosition);
                float3 drawn = posWS; drawn.y -= drop;
                return TransformWViewToHClip(TransformWorldToView(drawn));
            }
            half4 FragNull() : SV_Target { return 0; }
            ENDHLSL
        }

        // Shadow caster: the hills shade themselves and the water (Point Loma's bluffs and canyons, the inland rise). Same curvature drop
        // as the lit pass, about the viewing camera (as Terrain.shader). Only grids the bake flags as casters (FLTG flag 1) render it.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            ZClip [_ZClip]
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertShadow
            #pragma fragment FragShadow
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabGlslCompat.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Roughness, _EnvMapIntensity;
            CBUFFER_END

            float FL_CurvatureDrop(float3 worldPos, float3 camPos) { float2 d = worldPos.xz - camPos.xz; return dot(d, d) * (0.87 / (2.0 * 4459700.0)); }

            float4 VertShadow(float3 positionOS : POSITION) : SV_POSITION
            {
                float3 posWS = TransformObjectToWorld(positionOS);
                posWS.y -= FL_CurvatureDrop(posWS, _WorldSpaceCameraPos);
                return TransformWorldToHClip(posWS);
            }
            half4 FragShadow() : SV_Target { return 0; }
            ENDHLSL
        }

    }
    Fallback Off
}
