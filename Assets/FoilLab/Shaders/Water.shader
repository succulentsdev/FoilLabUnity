// Water.shader — the web build's lake surface (env.js WATER_VS / WATER_FS), converted by unity/tools/glsl2hlsl.py.
// Same state as three's material: premultiplied alpha, no depth write, both faces, drawn before other transparents.
//
// Feature defines, as the web sets them: WATER_SUNSHADOW (URP main-light shadows stand in for three's map) and
// USE_ATM_ENV (Unity's reflection probe stands in for the PMREM).
// _FL_REFR: USE_REFR, the refraction / depth-water pass. URP's opaque and depth textures stand in for env.js's
//   pre-pass target (uSceneTex / uSceneDepth): turn on Opaque Texture (no downsampling) and Depth Texture on the URP asset.
//   gl_FragCoord.xy is fed as GetNormalizedScreenSpaceUV × uBufSize and the fragment stage's projectionMatrix is unflipped
//   (× _ProjectionParams.x), so every screen uv the GLSL computes lands where Unity's textures keep it. Depth: on reversed-Z
//   platforms PlanarAndRefraction sets uCamNF = (far, near), which makes dwLinZ() of a raw reversed depth exact.
// _FL_PLANAR: USE_PLANAR, the half-res planar mirror (PlanarAndRefraction renders it; uPlanarTex / uPlanarMat).
// _FL_WAKE: the GPU wake field (wakefield.js via WakeFieldView): height in the vertex stage, slope and foam in the
//   fragment stage.
// _FL_WATER_LITE: the phone shader (env.js WATER_FS_LITE: one detail layer, simplified main).
Shader "FoilLab/Water"
{
    // Declared so the runtime material holds and returns them: Material.GetFloat / GetVector / GetColor answer 0 for a name
    // the shader doesn't declare (and log "doesn't have a float property"), even right after Set*. C# reads these back:
    // WaterStyleControls (its multipliers on uSSSIntensity / uWhitecap / uGlintGain), EnvironmentView and TerrainView
    // (uMoonDir -> the sun), FoilLabGraphicsPanel (one component of a uLk* vector). Undeclared, each read gave 0 and the
    // write-back zeroed the uniform. The realistic pass (UsePass below) brings no Properties block with it, so its artist
    // properties are declared here too, with FoilLab/WaterRealistic's defaults, and hold sane values before any driver runs.
    // Never declare a name the C# sets with Shader.SetGlobal*: a material property hides the global.
    // Defaults are EnvLookData's day values; EnvironmentView.ApplyLook overwrites them on the first frame.
    Properties
    {
        [HideInInspector] uSSSIntensity ("SSS intensity (web look)", Float) = 0.6
        [HideInInspector] uWhitecap ("Whitecap (per frame)", Float) = 0
        [HideInInspector] uGlintGain ("Glint gain (web look)", Float) = 1.1
        [HideInInspector] uShallowTint ("Shallow tint (web look)", Vector) = (0.012, 0.658, 0.607, 0)
        [HideInInspector] uDeepEdgeColor ("Deep edge colour (web look)", Vector) = (0.0018, 0.0262, 0.1119, 0)
        [HideInInspector] uMoonDir ("Moon / sun direction (web frame)", Vector) = (0.49, 0.616, 0.617, 0)
        [HideInInspector] uLkWave2 ("Look: wave 2", Vector) = (0.55, 1.25, 0.02, 0.2)
        [HideInInspector] uLkGlit ("Look: glitter", Vector) = (20, 160, 0.35, 0.02)
        [HideInInspector] uLkRefl ("Look: reflection", Vector) = (0.6, 3.2, 900, 2)
        [HideInInspector] uLkRefl2 ("Look: reflection 2", Vector) = (900, 5000, 0.85, 0.38)
        [HideInInspector] uLkRefl3 ("Look: reflection 3", Vector) = (0.012, 0.22, 0, 0)
        [HideInInspector] uLkFoam ("Look: foam", Vector) = (1, 0.09, 0.55, 0.88)

        // FoilLab/WaterRealistic's artist properties (keep in step with that file)
        _ShallowColor ("Shallow tint", Color) = (0.12, 0.62, 0.58, 1)
        _DeepColor ("Deep tint", Color) = (0.008, 0.07, 0.115, 1)
        _Clarity ("Clarity (m): bigger = clearer", Range(0.5, 40)) = 7
        _AbsorbRGB ("Absorption RGB (per m at clarity 1)", Vector) = (1.6, 0.32, 0.2, 0)
        _RefractStrength ("Refraction strength", Range(0, 0.25)) = 0.07
        _ReflStrength ("Reflection strength", Range(0, 1.5)) = 1
        _GlintSharpness ("Sun glint sharpness", Range(0, 1)) = 0.8
        _GlintIntensity ("Sun glint intensity", Range(0, 8)) = 2.5
        _SSSColor ("SSS colour", Color) = (0.02, 0.62, 0.45, 1)
        _SSSIntensity ("SSS intensity", Range(0, 4)) = 1.2
        _SSSPower ("SSS lobe tightness", Range(1, 12)) = 4
        _FresnelF0 ("Schlick F0", Range(0.01, 0.08)) = 0.02
        _FresnelPower ("Schlick exponent", Range(2, 8)) = 5
        _ArtFresnelFloor ("Art: Fresnel floor (reflectivity looking straight down; 0 = off)", Range(0, 0.25)) = 0.13
        _ArtFresnelPower ("Art: Fresnel exponent for the art floor curve (lower = reflective sooner)", Range(1.5, 6)) = 3.5
        _SunSheenStrength ("Art: broad sun-tinted wave sheen (0 = off)", Range(0, 3)) = 1
        _DeepWaterDesat ("Art: deepen + desaturate the water body (0 = off)", Range(0, 1)) = 0.35
        _SkyHorizonBias ("Art: pull the sky reflection toward the horizon glow (0 = off)", Range(0, 1)) = 0.4
        _DetailStrength ("Detail normal strength", Range(0, 2)) = 0.7
        _DetailScale ("Detail scale", Range(0.2, 4)) = 1
        _DetailFadeDist ("Detail fade distance (m)", Range(40, 2000)) = 380
        _FoamColor ("Foam colour", Color) = (0.93, 0.96, 0.97, 1)
        _FoamThreshold ("Whitecap threshold", Range(0, 1)) = 0.38
        _FoamSoftness ("Whitecap softness", Range(0.02, 0.5)) = 0.2
        _FoamAmount ("Foam amount", Range(0, 3)) = 1
        _FoamDepth ("Intersection foam depth (m)", Range(0.05, 2)) = 0.45
        _WhitecapOnsetKt ("Whitecaps start (kt)", Range(0, 20)) = 9
        _ShoreFoam ("Shore break foam", Range(0, 2)) = 1
        _StreakAmount ("Wind streaks (open ocean)", Range(0, 2)) = 0
        _CatsPaws ("Cat's-paws and gust patches", Range(0, 2)) = 1
        _SeaDetail ("Sea detail band strength", Range(0, 2)) = 1
        _Turbidity ("Turbidity: extinction per m on every colour (murky bay ~1.8, clear lake ~0.3)", Range(0, 4)) = 0.9
        _CapillaryStrength ("Capillary ripples (grow with the wind)", Range(0, 2)) = 1
        _SubPixelRough ("Sub-pixel wave roughness", Range(0, 2)) = 1
        _SpecularAA ("Specular AA: ripple normal variance widens the sun glint (0 = off)", Range(0, 2)) = 1
        _HiddenFacetFix ("Hidden ripple facets: no full-mirror pixels where a ripple faces away (0 = off)", Range(0, 1)) = 1
        _FoldSafe ("Folding crests: no upside-down normals where a choppy crest folds over (0 = off)", Range(0, 1)) = 1
        _DistRough ("Distance roughness: far water diffuses into wind-swept sheen", Range(0, 2)) = 1
        _GrazeReflect ("Grazing-angle Fresnel scale (1 = textbook Schlick)", Range(0.2, 1)) = 0.6
        _TroughShade ("Trough body shade", Range(0.4, 1)) = 0.78
        _WakeFoam ("Wake, bow wave and foil foam (GPU wake field)", Range(0, 3)) = 1.2
        _WakeAirStrength ("Wake bubble strength", Range(0, 1)) = 0.35
        [Enum(Composite,0,Off,1,Bubbles,2,Foam,3,Field,4)] _WakeDebug ("Wake comparison", Float) = 0
        [Enum(Off,0,Coverage,1,Youth,2,Bubbles,3,Age,4)] _WakeMaskDebug ("Wake mask channel", Float) = 0
        _ContactFoam ("Foam collar where hulls and foils pierce the surface", Range(0, 3)) = 1
        [Toggle] _ToneMap ("Tone-map in shader (project default)", Float) = 1
        _Brightness ("Brightness", Range(0.3, 2)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }

        Pass
        {
            Name "FoilLabWater"
            Tags { "LightMode" = "ForwardOnly" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex FL_WaterVert
            #pragma fragment FL_WaterFrag
            #pragma multi_compile_local _ _FL_WATER_LITE   // both set from code at runtime: shader_feature would be stripped
            #pragma multi_compile_local _ _FL_WAKE         // from player builds
            #pragma multi_compile_local _ _FL_REFR
            #pragma multi_compile_local _ _FL_PLANAR

            #define FL_NO_SCENE_DECL   // the generated fragment code declares uSceneTex / uSceneDepth itself
            #include "Include/FoilLabHDRP.hlsl"
            #include "Include/FoilLabBow.hlsl"

            #define WATER_SUNSHADOW
            #define USE_ATM_ENV
            #if defined(_FL_WAKE)
                #define USE_WAKE        // env.js: set when createWakeField is supported (WakeFieldView supplies uWake*)
            #endif
            #if defined(_FL_REFR)
                #define USE_REFR
                #define uSceneTex _FlSceneColor                 // FoilLabCustomPasses' copy of the opaques (env.js's pre-pass colour)
                #define sampler_uSceneTex sampler_FlSceneColor
                #define uSceneDepth _FlSceneDepth               // ... and its depth
                #define sampler_uSceneDepth sampler_FlSceneDepth
            #endif
            #if defined(_FL_PLANAR)
                #define USE_PLANAR
            #endif
            #if defined(_FL_WATER_LITE)
                #define WATER_LOW
                #define WATER_LITE
            #endif

            #include "Include/FoilLabGlslCompat.hlsl"
            #include "Generated/WaterVaryings.hlsl"

            // three compiles the vertex and fragment GLSL as separate programs, which declare the same uniforms and helpers;
            // Unity compiles each stage on its own with SHADER_STAGE_* defined, so each stage includes only its own half.
            #if defined(SHADER_STAGE_VERTEX)
                #include "Generated/WaterVS.hlsl"

                struct FL_WaterAttributes
                {
                    float3 positionOS : POSITION;   // WaterGridBuilder: the web build's grid (x, 0, z)
                    float2 uv : TEXCOORD0;          // x: aSpacing, the grid spacing at the vertex (m)
                };

                FL_WATER_V2F FL_WaterVert(FL_WaterAttributes v)
                {
                    position = FL_ToWeb(v.positionOS);
                    aSpacing = v.uv.x;
                    water_vs_main();
                    FL_WATER_V2F o = (FL_WATER_V2F)0;
                    FL_WATER_Pack(o);
                    o.positionCS = _glPosition;
                    return o;
                }
            #else
                // screen uvs from clip positions: the GL convention (y up), as Unity's screen textures are sampled
                #undef projectionMatrix
                #define projectionMatrix mul(float4x4(1, 0, 0, 0, 0, _ProjectionParams.x, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1), UNITY_MATRIX_P)
                #if defined(_FL_WATER_LITE)
                    #include "Generated/WaterFSLite.hlsl"
                #else
                    #include "Generated/WaterFS.hlsl"
                #endif

                float4 FL_WaterFrag(FL_WATER_V2F i) : SV_Target
                {
                    FL_WATER_Unpack(i);
                    _glFragCoord = i.positionCS;
                    #if defined(_FL_REFR)
                        _glFragCoord.xy = GetNormalizedScreenSpaceUV(i.positionCS) * uBufSize;   // xy / uBufSize = Unity's screen uv
                    #endif
                    _glFragColor = float4(0, 0, 0, 0);
                    water_fs_main();
                    return _glFragColor;
                }
            #endif
            ENDHLSL
        }

        // The rewrite lives in FoilLab/WaterRealistic and is pulled in as a second pass (LightMode SRPDefaultUnlit) so one
        // material, and its uniform sheet, serves both looks. WaterStyleControls enables exactly one of the two passes.
        UsePass "FoilLab/WaterRealistic/FOILLABWATERREALISTIC"
        // its depth + motion-vector prepass (drawn by FoilLabCustomPasses.WaterDepthPass; LightMode FoilLabWaterPrepass, enabled with the realistic pass)
        UsePass "FoilLab/WaterRealistic/FOILLABWATERPREPASS"
    }
    Fallback Off
}
