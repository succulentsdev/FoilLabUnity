// VenuePropImporter.cs — turns the approved downloads in ArtSource/VenueProps (Sketchfab / Fab .glb, Quixel surface zips) into
// game-ready venue props under Assets/FoilLab/Art/VenueProps/{Trees,Boats,Waterfront} and fills Resources/VenuePropLibrary.
//   Meshes: every primitive of the chosen node subtree is baked through its node transforms, converted to Unity's frame (x mirrored,
//     winding flipped, v flipped), merged per material into submeshes, then normalized (see VenuePropLibrary's header for the pivot,
//     scale and axis conventions). Saved as mesh assets with Read/Write off.
//   Textures: decoded, box-downsampled on the CPU to the spec's cap, written as PNG and imported BC7 (colour, HDRP mask) or BC5
//     (normal) with mips; foliage keeps its alpha coverage through the mips. HDRP masks are packed here: R metallic, G AO, B 0, A smoothness.
//   Materials: shared HDRP/Lit per source material (instancing on, no emission), alpha-clipped and double-sided where the source had
//     alpha; smoothness clamped into the kind's PBR range through the mask remap. Untextured ship materials are packed into one
//     colour-palette material so a 26-material ship draws in a few calls.
//   Prefabs: a LODGroup wrapper per prop (no colliders) for one-off placement and inspection.
// Run from FoilLab > Venue Props > Import from ArtSource, or batch: -executeMethod FoilLab.VenuePropImporter.ImportAllBatch
// The source folder defaults to <project>/../../ArtSource/VenueProps (override with FOILLAB_ARTSOURCE). Re-running keeps asset GUIDs.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace FoilLab
{
    public static class VenuePropImporter
    {
        const string OutRoot = "Assets/FoilLab/Art/VenueProps";
        const string LibraryPath = "Assets/FoilLab/Resources/VenuePropLibrary.asset";
        static readonly string[] Pnw = { "cda", "tahoe", "hoodriver", "r2ak" };
        static readonly string[] SanDiego = { "sandiego" };
        static readonly string[] Marinas = { "sandiego", "cda" };
        static readonly string[] Cda = { "cda" };
        static readonly string[] Everywhere = { "sandiego", "cda", "tahoe", "hoodriver", "r2ak" };
        static readonly string[] None = new string[0];

        // ---- specs -------------------------------------------------------------------------------------------------------------------

        sealed class LodSpec { public string Node; public float MaxDistance; public bool Shadows = true; }

        sealed class Spec
        {
            public string Id, Src, Folder;
            public VenuePropKind Kind;
            public string[] Venues;
            public LodSpec[] Lods;                 // node subtree per LOD (null node = whole scene)
            public float Scale = 1f;               // source units -> metres (when TargetLength is 0)
            public float TargetLength;             // boats / ships: real length overall (m)
            public float Waterline;                // boats / ships: waterline height in source units (glTF frame)
            public float WaterlineFrac;            // boats / ships: or the waterline as a fraction of the hull bounds height above its lowest point
            public Vector3 BowGltf = Vector3.forward;
            public bool Lying;                     // pre-rotate: raw length along y (bow -y), up along -z -> glTF frame bow +z, up +y
            public int MaxTex = 1024;
            public float SmoothMin = -1, SmoothMax = -1;
            public bool Palette;                   // pack untextured materials into one palette material
            public Dictionary<string, Color> Recolor;   // source material name -> linear colour (texture dropped)
            public HashSet<string> Drop;           // source material names left out
            public HashSet<string> TintMats;       // source material names that take the per-instance tint (house wall cladding)
            public string StemSuffix = "";       // appended to the source stem for materials / textures: two colourways cut from one file must not share (and overwrite) them
            public Color? WallColor, RoofColor;    // houses: linear albedo the atlas' near-white stucco / orange tile texels are recoloured to at import (texture detail kept); one colourway per variant
            public HashSet<string> DropNodes;      // source node names left out (livery lettering)
            public float SailMinArea, SailMinSpan;  // strip hoisted sails: triangles larger and taller than these (source units)
            public bool FurlJib;                   // roll the stripped headsail onto the forestay (tack = most forward, head = highest stripped point)
            public Vector3 CoverFrom, CoverTo; public float CoverR0, CoverR1;   // furled-main sail cover along the boom (source units)
        }

        static LodSpec[] One(float dist) => new[] { new LodSpec { MaxDistance = dist } };
        static LodSpec[] Node(string node, float dist) => new[] { new LodSpec { Node = node, MaxDistance = dist } };

        static List<Spec> Specs()
        {
            var s = new List<Spec>
            {
                // conifers (unit height): Pacific Northwest and mountain venues
                // the three conifers are the volumetric upgrades from Tools/VenueBake/upgrade_conifers.py (originals stay in ArtSource, untouched): envelope normals, COLOR_0.a canopy AO, drooped cards, LOD0-2
                new Spec { Id = "douglas_fir", Src = "Trees/douglasfir_up.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw, Lods = new[] { new LodSpec { Node = "douglas_fir_LOD0", MaxDistance = 45 }, new LodSpec { Node = "douglas_fir_LOD1", MaxDistance = 110 }, new LodSpec { Node = "douglas_fir_LOD2", MaxDistance = 220 } } },
                new Spec { Id = "spruce_fir", Src = "Trees/Sprucepine_up.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw, Lods = new[] { new LodSpec { Node = "spruce_fir_LOD0", MaxDistance = 45 }, new LodSpec { Node = "spruce_fir_LOD1", MaxDistance = 110 }, new LodSpec { Node = "spruce_fir_LOD2", MaxDistance = 220 } } },
                new Spec { Id = "ponderosa_pine", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw, Lods = Node("PineTree_1", 220) },
                new Spec { Id = "conifer_sapling", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw, Lods = Node("Coniferous Sapling_4", 120) },
                new Spec { Id = "dead_fir", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Trees", Kind = VenuePropKind.Snag, Venues = Pnw, Lods = Node("Coniferous Dead Tree_6", 400) },
                new Spec { Id = "dead_fir_small", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Trees", Kind = VenuePropKind.Snag, Venues = Pnw, Lods = Node("Coniferous Dead Tree 2_7", 300) },
                new Spec { Id = "dead_log", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Waterfront", Kind = VenuePropKind.Log, Venues = Pnw, Lods = Node("Coniferous Dead Log_5", 250) },
                new Spec { Id = "boulder_mossy", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Waterfront", Kind = VenuePropKind.Rock, Venues = Pnw, Lods = Node("BoulderMossyLarge_8", 600) },
                new Spec { Id = "boulder_plain", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Waterfront", Kind = VenuePropKind.Rock, Venues = Pnw, Lods = Node("BoulderPlainLarge_13", 600) },
                new Spec { Id = "outcrop_mossy_large", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Waterfront", Kind = VenuePropKind.Rock, Venues = Pnw, Lods = Node("BoulderOutcropMossyLarge_9", 900) },
                new Spec { Id = "outcrop_mossy_medium", Src = "Trees/coniferous_forest_assets_pack.glb", Folder = "Waterfront", Kind = VenuePropKind.Rock, Venues = Pnw, Lods = Node("BoulderOutcropMossyMedium_10", 700) },
                // palms (unit height): San Diego bayfront
                new Spec { Id = "palm_fan", Src = "Trees/palm_tree_realistic.glb", Folder = "Trees", Kind = VenuePropKind.Palm, Venues = SanDiego, Lods = One(600), MaxTex = 2048 },
                new Spec { Id = "palm_alt", Src = "Trees/alternatepalmtree.glb", Folder = "Trees", Kind = VenuePropKind.Palm, Venues = SanDiego, Lods = One(600) },
                new Spec { Id = "palm_short", Src = "Trees/palmtreerrealisticshort.glb", Folder = "Trees", Kind = VenuePropKind.Palm, Venues = SanDiego, Lods = One(600) },
                new Spec { Id = "palm_tall", Src = "Trees/tallpalmtreerealistic.glb", Folder = "Trees", Kind = VenuePropKind.Palm, Venues = SanDiego, Lods = One(600) },
                new Spec { Id = "palm_windmill", Src = "Trees/windmillpalm.glb", Folder = "Trees", Kind = VenuePropKind.Palm, Venues = SanDiego, Lods = One(600) },
                // ---- the archive: every other model in ArtSource/VenueProps/Archive ----
                new Spec { Id = "douglas_fir_tall", Src = "Archive/Trees/tree_3d_model_fir_douglas_pine.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw, Lods = One(220) },
                new Spec { Id = "shrub_bush", Src = "Archive/Ground/bush.glb", Folder = "Ground", Kind = VenuePropKind.Bush, Venues = Everywhere, Lods = One(250) },
                new Spec { Id = "saguaro_cactus", Src = "Archive/Ground/realistic_saguaro_cactus_1_3d_model_free.glb", Folder = "Ground", Kind = VenuePropKind.Cactus, Venues = None, Lods = One(400) },
                new Spec { Id = "grass_clump", Src = "Archive/Ground/realisticgrass.glb", Folder = "Ground", Kind = VenuePropKind.Grass, Venues = Everywhere, Lods = One(120), Scale = 0.01f },
                new Spec { Id = "beach_rock_patch", Src = "Archive/Ground/beachwithscatteredrocks.glb", Folder = "Ground", Kind = VenuePropKind.Debris, Venues = SanDiego, Lods = One(200) },
                new Spec { Id = "breakwater_coast", Src = "breakwater_coast.glb", Folder = "Ground", Kind = VenuePropKind.Debris, Venues = SanDiego, Lods = One(500), MaxTex = 2048 },
                new Spec { Id = "breakwater_riprap", Src = "breakwater_riprap.glb", Folder = "Ground", Kind = VenuePropKind.Debris, Venues = SanDiego, Lods = One(900), MaxTex = 1024 },   // breakwater_coast decimated to ~2.5k triangles (Blender), instanced along the riprap chords
                new Spec { Id = "channel_buoy", Src = "Archive/Ocean/oceanbuoy.glb", Folder = "Ocean", Kind = VenuePropKind.Buoy, Venues = Marinas, Lods = One(900) },
                new Spec { Id = "rope_coil", Src = "Archive/Other/bundled_rope_coils_vhnmee2s_mid.glb", Folder = "Other", Kind = VenuePropKind.Debris, Venues = Marinas, Lods = One(80) },
                new Spec { Id = "wall_kit", Src = "Archive/Other/modular_building_wall_kit_vjqiejkdw_mid.glb", Folder = "Other", Kind = VenuePropKind.Debris, Venues = None, Lods = One(300) },
                new Spec { Id = "j80_sailboat", Src = "Archive/Boats/j80sailboat.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = Marinas, Lods = One(900), Scale = 1f, Waterline = -0.9f, SmoothMin = 0.40f, SmoothMax = 0.78f },
                new Spec { Id = "dinghy_wooden", Src = "Archive/Boats/smallwoodensailboatdinghy.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = Marinas, Lods = One(700), Scale = 1f, Waterline = -0.2f, BowGltf = Vector3.right, MaxTex = 1024 },
                // the Coeur d'Alene resort and its marina: Blender builds (Tools/VenueBake/blender_cda_resort.py, blender_cda_marina.py -> cda_assets/*.blend + .glb, copied to ArtSource/VenueProps/Cda)
                new Spec { Id = "cda_resort", Src = "Cda/cda_resort.glb", Folder = "Waterfront", Kind = VenuePropKind.House, Venues = Cda, Lods = One(6000), Scale = 1f, MaxTex = 512, SmoothMin = 0.10f, SmoothMax = 0.55f },
                new Spec { Id = "cda_slip_cover", Src = "Cda/cda_slip_cover.glb", Folder = "Waterfront", Kind = VenuePropKind.Debris, Venues = Cda, Lods = One(900), Scale = 1f, MaxTex = 512 },
                new Spec { Id = "cda_kiosk", Src = "Cda/cda_kiosk.glb", Folder = "Waterfront", Kind = VenuePropKind.Debris, Venues = Cda, Lods = One(900), Scale = 1f, MaxTex = 512 },
                new Spec { Id = "cda_tour_boat", Src = "Cda/cda_tour_boat.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = Cda, Lods = One(1800), TargetLength = 24f, Waterline = 0f, BowGltf = Vector3.right, MaxTex = 512 },
                new Spec { Id = "motor_yacht_small", Src = "Archive/Boats/smallmotoryacht.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = Marinas, Lods = One(900), TargetLength = 15f, Lying = true, DropNodes = new HashSet<string> { "Object_66", "Object_68", "Object_73", "Object_92", "Object_93", "Object_113", "Object_115", "Icosphere" }, WaterlineFrac = 0.22f, SmoothMin = 0.40f, SmoothMax = 0.78f },
                new Spec { Id = "destroyer_modern", Src = "Archive/Boats/modernusnavydestroyer.glb", Folder = "Boats", Kind = VenuePropKind.Ship, Venues = SanDiego, Lods = One(6000), TargetLength = 154f, Waterline = 415f, BowGltf = Vector3.right, Palette = true, SmoothMin = 0.25f, SmoothMax = 0.45f },
                new Spec { Id = "ferry_cruise", Src = "Archive/Boats/cruiseshipvikingglory.glb", Folder = "Boats", Kind = VenuePropKind.Ship, Venues = SanDiego, Lods = One(6000), TargetLength = 218f, WaterlineFrac = 0.085f, BowGltf = Vector3.right, SmoothMin = 0.35f, SmoothMax = 0.60f },
                // marine wildlife (metres, nose +z, bottom at y 0): offshore San Diego
                new Spec { Id = "whale_blue", Src = "Archive/animals/blue_whale_-_textured.glb", Folder = "Wildlife", Kind = VenuePropKind.Wildlife, Venues = SanDiego, Lods = One(2500), TargetLength = 24f },
                new Spec { Id = "whale_killer", Src = "Archive/animals/killer_whale.glb", Folder = "Wildlife", Kind = VenuePropKind.Wildlife, Venues = SanDiego, Lods = One(1500), TargetLength = 7f },
                new Spec { Id = "turtle_green", Src = "Archive/animals/model_46a_-_subadult_green_sea_turtle.glb", Folder = "Wildlife", Kind = VenuePropKind.Wildlife, Venues = SanDiego, Lods = One(300), TargetLength = 1.1f },
                new Spec { Id = "turtle_loggerhead", Src = "Archive/animals/model_47a_-_loggerhead_sea_turtle.glb", Folder = "Wildlife", Kind = VenuePropKind.Wildlife, Venues = SanDiego, Lods = One(300), TargetLength = 1.0f },
                new Spec { Id = "dolphin_bottlenose", Src = "Archive/animals/model_61a_-_bottlenose_dolphin.glb", Folder = "Wildlife", Kind = VenuePropKind.Wildlife, Venues = SanDiego, Lods = One(600), TargetLength = 2.8f },
                // moored boats (real metres, waterline at 0, bow +z)
                new Spec { Id = "sailboat_cruiser", Src = "Boats/genericsailboat.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = Marinas, Lods = One(900),
                           Scale = 0.01f, Waterline = 20f, SmoothMin = 0.40f, SmoothMax = 0.78f,
                           SailMinArea = 20000f, SailMinSpan = 500f, FurlJib = true,
                           CoverFrom = new Vector3(0, 392, 100), CoverTo = new Vector3(0, 392, -470), CoverR0 = 24f, CoverR1 = 13f },
                new Spec { Id = "motor_yacht_40m", Src = "Boats/Largeluxuryyacht.glb", Folder = "Boats", Kind = VenuePropKind.MooredBoat, Venues = SanDiego, Lods = One(1500),
                           Scale = 1f, Waterline = -11.0f, MaxTex = 2048, SmoothMin = 0.40f, SmoothMax = 0.78f },
                // one-off harbour ships (real metres)
                new Spec { Id = "cruise_ship", Src = "Boats/alternativecruiseship.glb", Folder = "Boats", Kind = VenuePropKind.Ship, Venues = SanDiego, Lods = One(6000),
                           TargetLength = 177f, Waterline = -0.10f, BowGltf = Vector3.right, Palette = true, SmoothMin = 0.35f, SmoothMax = 0.60f,
                           // de-branded: the Viking Line red hull, green stripes, logo decal and gold name board become a plain white and navy livery
                           Recolor = new Dictionary<string, Color> {
                               ["Material.012"] = Hull, ["Material.014"] = Hull, ["Material.030"] = Hull, ["Material.001"] = Hull,
                               ["Material.004"] = Navy, ["Material.002"] = Navy, ["Material.008"] = Hull },
                           Drop = new HashSet<string> { "VikingLogo-removebg-preview" },
                           DropNodes = new HashSet<string> { "Object_39", "Object_59" } },   // the white hull lettering and swoosh, both sides
                new Spec { Id = "aircraft_carrier", Src = "Boats/ussjohnfkennedyaircraftcarrier.glb", Folder = "Boats", Kind = VenuePropKind.Ship, Venues = SanDiego, Lods = One(8000),
                           TargetLength = 337f, Waterline = 1.5f, BowGltf = Vector3.back, Palette = true, MaxTex = 2048, SmoothMin = 0.25f, SmoothMax = 0.45f },
                new Spec { Id = "frigate", Src = "Boats/Usnavydestroyer.glb", Folder = "Boats", Kind = VenuePropKind.Ship, Venues = SanDiego, Lods = One(6000),
                           TargetLength = 136f, Waterline = -270f, BowGltf = Vector3.right, Palette = true, SmoothMin = 0.25f, SmoothMax = 0.45f },
            };
            // residential houses (instanced on OSM house footprints by Runtime/Landmarks/VenueHouses.cs; real metres, ground floor at y 0)
            // (the old house_bungalow, generichouse.glb, is no longer imported: San Diego uses only the Spanish / California houses)
            // six simple stucco-and-tile California houses (68-104 tris each, one 1024 px atlas, already metres, origin at footprint centre on the ground, door +z)
            // colourways (linear albedo; real San Diego: cream stucco #B3A597 shaded / white-cream lit, terracotta roofs #CB8463 lit, plus tans, ochre-cream, a few pastels, some dark shingle).
            // Variants split about equally by footprint hash: ~1/3 cream, 1/6 each tan / pale yellow / white / pastel; roofs terracotta apart from one dark-shingle variant.
            // (a touch under the Seaport Village swatches: the sun-lit side clips toward white under the fixed-EV capture, the roofs most)
            var wallCol = new[] { new Color(.78f, .70f, .55f), new Color(.56f, .44f, .30f), new Color(.72f, .62f, .46f), new Color(.80f, .68f, .36f), new Color(.74f, .73f, .71f), new Color(.76f, .54f, .46f) };
            var roofCol = new[] { new Color(.41f, .13f, .064f), new Color(.34f, .10f, .052f), new Color(.45f, .15f, .072f), new Color(.39f, .115f, .054f), new Color(.09f, .077f, .068f), new Color(.37f, .12f, .064f) };
            for (int k = 1; k <= 6; k++)
                if (File.Exists(Path.Combine(SourceRoot, "SpanishVariants", $"spanish_house_v{k}.glb")))
                    s.Add(new Spec { Id = "house_ca_v" + k, Src = $"SpanishVariants/spanish_house_v{k}.glb", Folder = "Houses", Kind = VenuePropKind.House, Venues = SanDiego,
                                     Lods = One(2500), Scale = 1f, MaxTex = 1024, SmoothMin = 0.10f, SmoothMax = 0.25f, WallColor = wallCol[k - 1], RoofColor = roofCol[k - 1] });   // 70-100 tris: instanced to the houses' 2 km range
            // mid-detail Spanish colonial family (five layouts, 1.4-1.8k tris + a 0.3-0.4k-tri far LOD per layout sharing its atlas; ~12.5 x 11 m, origin at footprint centre on the ground, door +z).
            // Each layout has two colourways (id "house_mid_vN" and "house_mid_vNb"); the far LOD is its own prop "<id>_far" (same colourway, 512 px atlas) that VenueHouses draws from MidRange on.
            // Mid ranges: the mid LOD to VenueHouses.MidRange, the far LOD to 2500 (past the 2 km hand-off to the plain footprint boxes). Keep these in step with VenueHouses.
            var midLay = new[] { "Spanish_Colonialhouse_mid", "Spanish_Colonialhouse_mid_v2", "Spanish_Colonialhouse_mid_v3", "Spanish_Colonialhouse_mid_v4", "Spanish_Colonialhouse_mid_v5" };
            // (wall, roof) per colourway: cream / tan / pale yellow / white / pastel, terracotta roofs apart from one dark-shingle colourway (v4 white)
            var midWall = new[] { wallCol[0], wallCol[4], wallCol[1], wallCol[3], wallCol[2], wallCol[5], wallCol[4], new Color(.60f, .47f, .33f), new Color(.78f, .66f, .40f), new Color(.82f, .72f, .58f) };
            var midRoof = new[] { roofCol[0], roofCol[3], roofCol[1], roofCol[2], roofCol[3], roofCol[5], roofCol[4], roofCol[0], roofCol[2], roofCol[1] };
            for (int k = 0; k < midLay.Length; k++)
                for (int cw = 0; cw < 2; cw++)
                {
                    if (!File.Exists(Path.Combine(SourceRoot, midLay[k] + ".glb")) || !File.Exists(Path.Combine(SourceRoot, midLay[k] + "_far.glb"))) continue;
                    string id = "house_mid_v" + (k + 1) + (cw == 0 ? "" : "b"), suf = cw == 0 ? "" : "_b"; int ci = k * 2 + cw;
                    s.Add(new Spec { Id = id, Src = midLay[k] + ".glb", Folder = "Houses", Kind = VenuePropKind.House, Venues = SanDiego, Lods = One(VenueHouses.MidRange), StemSuffix = suf,
                                     Scale = 1f, MaxTex = 1024, SmoothMin = 0.10f, SmoothMax = 0.25f, WallColor = midWall[ci], RoofColor = midRoof[ci] });
                    s.Add(new Spec { Id = id + "_far", Src = midLay[k] + "_far.glb", Folder = "Houses", Kind = VenuePropKind.House, Venues = SanDiego, Lods = One(2500), StemSuffix = suf,
                                     Scale = 1f, MaxTex = 512, SmoothMin = 0.10f, SmoothMax = 0.25f, WallColor = midWall[ci], RoofColor = midRoof[ci] });
                }
            // young firs (realistic fir trees pack, exported from the pack's .blend so the full-detail LOD0 is there too): nine trees, each LOD0
            // (close up) .. LOD3 (cross billboard); trees 7-9 are the small ones
            for (int k = 1; k <= 9; k++)
            {
                string n = k == 1 ? "Christmas tree" : "Christmas tree_" + k;
                s.Add(new Spec
                {
                    Id = "young_fir_" + k, Src = "Trees/firtreespack_up.glb", Folder = "Trees", Kind = VenuePropKind.Conifer, Venues = Pnw,
                    Lods = new[] { new LodSpec { Node = n + "_LOD0", MaxDistance = 30 }, new LodSpec { Node = n + "_LOD1", MaxDistance = 70 }, new LodSpec { Node = n + "_LOD2", MaxDistance = 250 },
                                   new LodSpec { Node = n + "_LOD3", MaxDistance = 1500, Shadows = false } }
                });
            }
            return s;
        }

        static readonly Color Hull = new Color(.80f, .80f, .79f), Navy = new Color(.018f, .030f, .085f), Canvas = new Color(.012f, .025f, .060f);

        sealed class SurfaceSpec { public string Id, Zip; public string[] Venues; public float SmoothMin, SmoothMax; }
        static readonly SurfaceSpec[] Surfaces =
        {
            new SurfaceSpec { Id = "dock_planks", Zip = "Waterfront/Woodenplanksfordock.zip", Venues = Marinas, SmoothMin = 0.15f, SmoothMax = 0.25f },
            new SurfaceSpec { Id = "shore_riprap", Zip = "Waterfront/shoreline_beach_rocks_ulsldj0dy_2k_ue_mid.zip", Venues = new[] { "sandiego", "cda" }, SmoothMin = 0.12f, SmoothMax = 0.30f },
        };

        // ---- entry points --------------------------------------------------------------------------------------------------------------

        [MenuItem("FoilLab/Venue Props/Import from ArtSource")]
        public static void ImportAllMenu() => ImportAll();

        public static void ImportAllBatch()
        {
            int code = 0;
            try { ImportAll(); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static string SourceRoot
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("FOILLAB_ARTSOURCE");
                return !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "../../ArtSource/VenueProps"));
            }
        }

        public static void ImportAll()
        {
            var t0 = DateTime.Now;
            var ctx = new Ctx();
            var props = new List<VenuePropLibrary.Prop>();
            var surfaces = new List<VenuePropLibrary.Surface>();
            foreach (var spec in Specs()) props.Add(ImportProp(ctx, spec));
            foreach (var ss in Surfaces) surfaces.Add(ImportSurface(ctx, ss));

            var lib = AssetDatabase.LoadAssetAtPath<VenuePropLibrary>(LibraryPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<VenuePropLibrary>(); AssetDatabase.CreateAsset(lib, LibraryPath); }
            lib.Props = props.ToArray(); lib.Surfaces = surfaces.ToArray();
            EditorUtility.SetDirty(lib);
            WriteCredits(ctx);
            File.WriteAllText(OutRoot + "/IMPORT_REPORT.md", ctx.Report.ToString());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"VenuePropImporter: {props.Count} props, {surfaces.Count} surfaces, {ctx.Materials.Count} materials, {ctx.Textures.Count} textures in {(DateTime.Now - t0).TotalSeconds:F0} s");
        }

        /// <summary>Re-imports just these prop ids (e.g. the three conifers) into the existing library, leaving every other prop and asset alone.</summary>
        public static void ImportOnly(params string[] ids)
        {
            var set = new HashSet<string>(ids); var ctx = new Ctx();
            var lib = AssetDatabase.LoadAssetAtPath<VenuePropLibrary>(LibraryPath);
            if (lib == null) throw new Exception("no VenuePropLibrary yet: run the full import first");
            var props = lib.Props.ToList();
            foreach (var spec in Specs().Where(sp => set.Contains(sp.Id)))
            {
                var p = ImportProp(ctx, spec); int i = props.FindIndex(x => x.Id == spec.Id);
                if (i >= 0) props[i] = p; else props.Add(p);
            }
            lib.Props = props.ToArray(); EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log($"VenuePropImporter.ImportOnly: {string.Join(", ", ids)} ({ctx.Materials.Count} materials)");
        }

        // ---- import context ------------------------------------------------------------------------------------------------------------

        sealed class Ctx
        {
            public readonly Dictionary<string, Glb> Files = new Dictionary<string, Glb>();
            public readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
            public readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();
            public readonly SortedDictionary<string, string> Credits = new SortedDictionary<string, string>();
            public readonly StringBuilder Report = new StringBuilder("# Venue prop import report\n\nGenerated by Editor/VenuePropImporter.cs. Sizes in metres.\n\n" +
                "| Prop | Kind | LOD tris (max distance m) | Submeshes / materials | Mesh bounds (x y z) | Real size | Checks |\n|---|---|---|---|---|---|---|\n");
            public Glb Load(string rel)
            {
                if (!Files.TryGetValue(rel, out var g)) Files[rel] = g = Glb.Read(Path.Combine(SourceRoot, rel));
                return g;
            }
        }

        static string Stem(string rel) => Path.GetFileNameWithoutExtension(rel);
        static string Dir(string folder, string stem, string sub = null)
        {
            var d = $"{OutRoot}/{folder}/{stem}" + (sub != null ? "/" + sub : "");
            if (!AssetDatabase.IsValidFolder(d))
            {
                var parts = d.Split('/'); var cur = parts[0];
                for (int i = 1; i < parts.Length; i++) { var next = cur + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]); cur = next; }
            }
            return d;
        }

        // ---- glTF reading -------------------------------------------------------------------------------------------------------------

        sealed class Glb
        {
            public JObject J; public byte[] Bin; public string Path;

            public static Glb Read(string path)
            {
                var data = File.ReadAllBytes(path); var g = new Glb { Path = path };
                if (BitConverter.ToUInt32(data, 0) != 0x46546C67) throw new Exception("not a GLB: " + path);
                int off = 12;
                while (off < data.Length)
                {
                    int len = BitConverter.ToInt32(data, off); uint type = BitConverter.ToUInt32(data, off + 4);
                    if (type == 0x4E4F534A) g.J = JObject.Parse(Encoding.UTF8.GetString(data, off + 8, len));
                    else if (type == 0x004E4942) { g.Bin = new byte[len]; Buffer.BlockCopy(data, off + 8, g.Bin, 0, len); }
                    off += 8 + len;
                }
                return g;
            }

            public string Credit()
            {
                var e = J["asset"]?["extras"];
                if (e == null) return null;
                return $"\"{(string)e["title"]}\" by {(string)e["author"]}, {(string)e["license"]}, {(string)e["source"]}";
            }

            public float[] Accessor(int index, out int comps)
            {
                var a = J["accessors"][index];
                if (a["sparse"] != null) throw new Exception("sparse accessors are not supported: " + Path);
                int count = (int)a["count"]; int ctype = (int)a["componentType"]; bool norm = (bool?)a["normalized"] ?? false;
                comps = ((string)a["type"]) switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, _ => 1 };
                var bv = J["bufferViews"][(int)a["bufferView"]];
                int size = ctype switch { 5126 => 4, 5125 => 4, 5123 => 2, 5122 => 2, _ => 1 };
                int start = ((int?)bv["byteOffset"] ?? 0) + ((int?)a["byteOffset"] ?? 0);
                int stride = (int?)bv["byteStride"] ?? size * comps;
                var o = new float[count * comps];
                for (int i = 0; i < count; i++)
                    for (int c = 0; c < comps; c++)
                    {
                        int p = start + i * stride + c * size; float v;
                        switch (ctype)
                        {
                            case 5126: v = BitConverter.ToSingle(Bin, p); break;
                            case 5125: v = BitConverter.ToUInt32(Bin, p); break;
                            case 5123: v = BitConverter.ToUInt16(Bin, p); if (norm) v /= 65535f; break;
                            case 5122: v = BitConverter.ToInt16(Bin, p); if (norm) v = Mathf.Max(v / 32767f, -1f); break;
                            case 5121: v = Bin[p]; if (norm) v /= 255f; break;
                            default: v = (sbyte)Bin[p]; if (norm) v = Mathf.Max(v / 127f, -1f); break;
                        }
                        o[i * comps + c] = v;
                    }
                return o;
            }

            public byte[] ImageBytes(int textureIndex)
            {
                int src = (int)J["textures"][textureIndex]["source"];
                var img = J["images"][src];
                if (img["bufferView"] == null) throw new Exception("external image URIs are not supported: " + Path);
                var bv = J["bufferViews"][(int)img["bufferView"]];
                int off = (int?)bv["byteOffset"] ?? 0, len = (int)bv["byteLength"];
                var b = new byte[len]; Buffer.BlockCopy(Bin, off, b, 0, len); return b;
            }

            public static Matrix4x4 Local(JToken n)
            {
                if (n["matrix"] is JArray m)
                {
                    var r = new Matrix4x4();
                    for (int c = 0; c < 4; c++) for (int rr = 0; rr < 4; rr++) r[rr, c] = (float)m[c * 4 + rr];
                    return r;
                }
                var t = n["translation"] as JArray; var q = n["rotation"] as JArray; var s = n["scale"] as JArray;
                return Matrix4x4.TRS(t != null ? new Vector3((float)t[0], (float)t[1], (float)t[2]) : Vector3.zero,
                                     q != null ? new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]) : Quaternion.identity,
                                     s != null ? new Vector3((float)s[0], (float)s[1], (float)s[2]) : Vector3.one);
            }

            /// <summary>Every mesh node under the scene (or under the first node called <paramref name="root"/>) with its world matrix.</summary>
            public List<(int mesh, Matrix4x4 world, string name)> MeshNodes(string root)
            {
                var res = new List<(int, Matrix4x4, string)>();
                var nodes = (JArray)J["nodes"];
                void Walk(int i, Matrix4x4 parent, bool inside)
                {
                    var n = nodes[i]; var w = parent * Local(n);
                    bool here = inside || (root != null && (string)n["name"] == root);
                    if (here && n["mesh"] != null) res.Add(((int)n["mesh"], w, (string)n["name"] ?? ""));
                    if (n["children"] is JArray ch) foreach (var c in ch) Walk((int)c, w, here);
                }
                var scene = J["scenes"][(int?)J["scene"] ?? 0];
                foreach (var r in (JArray)scene["nodes"]) Walk((int)r, Matrix4x4.identity, root == null);
                if (res.Count == 0) throw new Exception($"no mesh under node '{root}' in {Path}");
                return res;
            }
        }

        // ---- source materials --------------------------------------------------------------------------------------------------------

        sealed class SrcMat
        {
            public int Index; public string Name; public Color Factor = Color.white; public string Alpha = "OPAQUE"; public float Cutoff = 0.5f;
            public int BaseTex = -1, NormalTex = -1, MrTex = -1, OccTex = -1, SgTex = -1;
            public float NormalScale = 1, Metallic = 1, Roughness = 1, Gloss = 1; public bool SpecGloss;
            public bool Textured => BaseTex >= 0;
            public bool Clip => Alpha != "OPAQUE" && Textured;
        }

        static SrcMat ReadMat(Glb g, int i)
        {
            var m = new SrcMat { Index = i };
            if (i < 0) { m.Name = "default"; return m; }
            var j = g.J["materials"][i];
            m.Name = (string)j["name"] ?? "mat" + i; m.Alpha = (string)j["alphaMode"] ?? "OPAQUE"; m.Cutoff = (float?)j["alphaCutoff"] ?? 0.5f;
            int Tex(JToken t) => t?["index"] != null ? (int)t["index"] : -1;
            var pbr = j["pbrMetallicRoughness"];
            if (pbr != null)
            {
                if (pbr["baseColorFactor"] is JArray f) m.Factor = new Color((float)f[0], (float)f[1], (float)f[2], (float)f[3]);
                m.BaseTex = Tex(pbr["baseColorTexture"]); m.MrTex = Tex(pbr["metallicRoughnessTexture"]);
                m.Metallic = (float?)pbr["metallicFactor"] ?? 1f; m.Roughness = (float?)pbr["roughnessFactor"] ?? 1f;
            }
            var sg = j["extensions"]?["KHR_materials_pbrSpecularGlossiness"];
            if (sg != null)
            {
                m.SpecGloss = true;
                if (sg["diffuseFactor"] is JArray d) m.Factor = new Color((float)d[0], (float)d[1], (float)d[2], (float)d[3]);
                if (Tex(sg["diffuseTexture"]) >= 0) m.BaseTex = Tex(sg["diffuseTexture"]);
                m.SgTex = Tex(sg["specularGlossinessTexture"]); m.Gloss = (float?)sg["glossinessFactor"] ?? 1f; m.Metallic = 0f;
            }
            m.NormalTex = Tex(j["normalTexture"]); m.NormalScale = (float?)j["normalTexture"]?["scale"] ?? 1f;
            m.OccTex = Tex(j["occlusionTexture"]);
            return m;
        }

        // ---- mesh assembly ------------------------------------------------------------------------------------------------------------

        sealed class Part
        {
            public string Key; public SrcMat Src; public bool Palette, Cover;
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> I = new List<int>();
            public readonly List<Color> C = new List<Color>();   // COLOR_0 (baked crown AO on conifers), empty when the source has none
            public readonly List<string> K = new List<string>();   // palette cell per vertex
        }

        static readonly Matrix4x4 LyingM = new Matrix4x4(new Vector4(-1, 0, 0, 0), new Vector4(0, 0, -1, 0), new Vector4(0, -1, 0, 0), new Vector4(0, 0, 0, 1));   // columns: x->-x, y->-z, z->-y

        sealed class Built { public List<Part> Parts = new List<Part>(); public Bounds Box; }

        /// <summary>Bakes the node subtree into per-material parts in Unity's frame, in source units.</summary>
        static Built Collect(Glb g, Spec spec, string node, Dictionary<string, Color> palette)
        {
            var parts = new Dictionary<string, Part>(); var order = new List<Part>();
            bool first = true; var box = new Bounds(); var stripped = new List<Vector3>();
            foreach (var (meshIndex, world0, nodeName) in g.MeshNodes(node))
            {
                if (spec.DropNodes != null && spec.DropNodes.Contains(nodeName)) continue;
                var world = spec.Lying ? LyingM * world0 : world0;   // source hull lies on its side (length along y, up = -z): stand it up bow +z
                var normalM = world.inverse.transpose;
                foreach (var prim in (JArray)g.J["meshes"][meshIndex]["primitives"])
                {
                    if (((int?)prim["mode"] ?? 4) != 4) continue;
                    var src = ReadMat(g, (int?)prim["material"] ?? -1);
                    if (spec.Drop != null && spec.Drop.Contains(src.Name)) continue;
                    Color col = src.Factor; bool recol = spec.Recolor != null && spec.Recolor.TryGetValue(src.Name, out col);
                    if (!recol) col = src.Factor;
                    bool pal = spec.Palette && (recol || !src.Textured);
                    string key = pal ? "palette" : "m" + src.Index;
                    if (!parts.TryGetValue(key, out var part)) { parts[key] = part = new Part { Key = key, Src = src, Palette = pal }; order.Add(part); }
                    string ck = src.Name + (recol ? "*" : "");
                    if (pal) palette[ck] = new Color(col.r, col.g, col.b, Mathf.Clamp01(1f - src.Roughness));

                    var attrs = prim["attributes"];
                    var pos = g.Accessor((int)attrs["POSITION"], out _);
                    float[] nrm = attrs["NORMAL"] != null ? g.Accessor((int)attrs["NORMAL"], out _) : null;
                    float[] uv = attrs["TEXCOORD_0"] != null ? g.Accessor((int)attrs["TEXCOORD_0"], out _) : null;
                    int ccomps = 0; float[] vcol = attrs["COLOR_0"] != null ? g.Accessor((int)attrs["COLOR_0"], out ccomps) : null;
                    int vc = pos.Length / 3;
                    float[] idxF = prim["indices"] != null ? g.Accessor((int)prim["indices"], out _) : Enumerable.Range(0, vc).Select(x => (float)x).ToArray();
                    var idx = idxF.Select(x => (int)x).ToArray();
                    var wp = new Vector3[vc]; var wn = new Vector3[vc];
                    for (int v = 0; v < vc; v++)
                    {
                        var p = world.MultiplyPoint3x4(new Vector3(pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]));
                        wp[v] = new Vector3(-p.x, p.y, p.z);   // glTF (right-handed) -> Unity (left-handed): mirror x
                        if (nrm != null) { var n = normalM.MultiplyVector(new Vector3(nrm[v * 3], nrm[v * 3 + 1], nrm[v * 3 + 2])).normalized; wn[v] = new Vector3(-n.x, n.y, n.z); }
                    }
                    var map = new Dictionary<int, int>();
                    int Add(int v)
                    {
                        if (map.TryGetValue(v, out var o)) return o;
                        o = part.P.Count; map[v] = o; part.P.Add(wp[v]); part.N.Add(wn[v]);
                        if (pal) part.K.Add(ck);
                        if (vcol != null && !pal) part.C.Add(new Color(vcol[v * ccomps], vcol[v * ccomps + 1], vcol[v * ccomps + 2], ccomps >= 4 ? vcol[v * ccomps + 3] : 1f));   // alpha = baked canopy AO
                        part.U.Add(pal ? Vector2.zero : uv != null ? new Vector2(uv[v * 2], 1f - uv[v * 2 + 1]) : Vector2.zero);
                        if (first) { box = new Bounds(wp[v], Vector3.zero); first = false; } else box.Encapsulate(wp[v]);
                        return o;
                    }
                    for (int t = 0; t + 2 < idx.Length; t += 3)
                    {
                        int a = idx[t], b = idx[t + 1], c = idx[t + 2];
                        if (spec.SailMinArea > 0)
                        {
                            float span = Mathf.Max(wp[a].y, Mathf.Max(wp[b].y, wp[c].y)) - Mathf.Min(wp[a].y, Mathf.Min(wp[b].y, wp[c].y));
                            float area = Vector3.Cross(wp[b] - wp[a], wp[c] - wp[a]).magnitude * 0.5f;
                            if (span > spec.SailMinSpan && area > spec.SailMinArea) { stripped.Add(wp[a]); stripped.Add(wp[b]); stripped.Add(wp[c]); continue; }   // a hoisted sail: moored boats have them furled
                        }
                        part.I.Add(Add(a)); part.I.Add(Add(c)); part.I.Add(Add(b));   // winding flipped with the mirror
                    }
                    if (nrm == null) part.N.Clear();
                }
            }
            if (spec.CoverR0 > 0 || (spec.FurlJib && stripped.Count > 0))
            {
                // the furled sails, one tintable canvas submesh: the main under its cover along the boom, the genoa rolled on the forestay
                var cover = new Part { Key = "cover", Cover = true, Src = new SrcMat { Index = -2, Name = "SailCover", Factor = Canvas, Roughness = 0.85f } };
                if (spec.CoverR0 > 0)
                    Tube(cover, new Vector3(-spec.CoverFrom.x, spec.CoverFrom.y, spec.CoverFrom.z), new Vector3(-spec.CoverTo.x, spec.CoverTo.y, spec.CoverTo.z), spec.CoverR0, spec.CoverR1, 1.15f);
                if (spec.FurlJib && stripped.Count > 0)
                {
                    var tack = stripped.OrderByDescending(v => v.z).First(); var head = stripped.OrderByDescending(v => v.y).First();
                    Tube(cover, tack + (head - tack) * 0.03f, head - (head - tack) * 0.02f, spec.CoverR0 * 0.42f, spec.CoverR0 * 0.15f, 1f);
                }
                order.Add(cover);
            }
            foreach (var p in order) if (p.N.Count != p.P.Count) { p.N.Clear(); }
            return new Built { Parts = order.Where(p => p.I.Count > 0).ToList(), Box = box };
        }

        /// <summary>A tapered tube from a to b with closed ends (radius r0 to r1, `tall` stretches it vertically), appended to the part.</summary>
        static void Tube(Part part, Vector3 a, Vector3 b, float r0, float r1, float tall)
        {
            var axis = (b - a).normalized; var side = Vector3.Cross(axis, Vector3.up).normalized; var up = Vector3.Cross(side, axis);
            const int Seg = 12, Rings = 6;
            int b0 = part.P.Count;
            for (int r = 0; r <= Rings; r++)
            {
                float t = r / (float)Rings, rad = Mathf.Lerp(r0, r1, t) * (r == 0 || r == Rings ? 0.55f : 1f);
                var c = Vector3.Lerp(a, b, t);
                for (int s = 0; s <= Seg; s++)
                {
                    float ang = s / (float)Seg * Mathf.PI * 2f;
                    var n = side * Mathf.Cos(ang) + up * Mathf.Sin(ang) * tall;   // the main bunches on top of the boom: a little taller than wide
                    part.P.Add(c + n * rad); part.N.Add(n.normalized); part.U.Add(new Vector2(s / (float)Seg, t));
                }
            }
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Seg; s++)
                {
                    int i0 = b0 + r * (Seg + 1) + s, i1 = i0 + 1, i2 = i0 + Seg + 1, i3 = i2 + 1;
                    part.I.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
                }
            void Cap(int ring, Vector3 centre, bool flip)
            {
                int ci = part.P.Count; part.P.Add(centre); part.N.Add(flip ? axis : -axis); part.U.Add(new Vector2(0.5f, 0.5f));
                for (int s = 0; s < Seg; s++)
                {
                    int i0 = b0 + ring * (Seg + 1) + s, i1 = i0 + 1;
                    if (flip) part.I.AddRange(new[] { ci, i0, i1 }); else part.I.AddRange(new[] { ci, i1, i0 });
                }
            }
            Cap(0, a, false); Cap(Rings, b, true);
        }

        static bool UnitHeight(VenuePropKind k) => k == VenuePropKind.Conifer || k == VenuePropKind.Palm || k == VenuePropKind.Snag || k == VenuePropKind.Bush || k == VenuePropKind.Cactus;
        /// <summary>Metre props whose pivot is the bottom centre and whose Embed is how far the source sat below its ground.</summary>
        static bool BottomPivot(VenuePropKind k) => k == VenuePropKind.House || k == VenuePropKind.Rock || k == VenuePropKind.Log || k == VenuePropKind.Grass || k == VenuePropKind.Buoy || k == VenuePropKind.Debris || k == VenuePropKind.Wildlife;
        static bool Boat(VenuePropKind k) => k == VenuePropKind.MooredBoat || k == VenuePropKind.Ship;
        static bool Vegetation(VenuePropKind k) => !Boat(k);

        static Bounds Rotated(Built b, Quaternion q)
        {
            bool first = true; var box = new Bounds();
            foreach (var p in b.Parts) foreach (var v in p.P) { var r = q * v; if (first) { box = new Bounds(r, Vector3.zero); first = false; } else box.Encapsulate(r); }
            return box;
        }

        /// <summary>Base centroid: the mean x / z of the lowest 3 % of the model (a trunk base, not the lean of the crown).</summary>
        static Vector3 BaseCentre(Built b, Quaternion q, Bounds box)
        {
            float lim = box.min.y + box.size.y * 0.03f; double sx = 0, sz = 0; int n = 0;
            foreach (var p in b.Parts) if (!p.Cover) foreach (var v in p.P) { var r = q * v; if (r.y <= lim) { sx += r.x; sz += r.z; n++; } }
            return n > 0 ? new Vector3((float)(sx / n), box.min.y, (float)(sz / n)) : new Vector3(box.center.x, box.min.y, box.center.z);
        }

        // ---- textures ----------------------------------------------------------------------------------------------------------------

        enum Role { Color, Normal, Mask, Palette, PaletteMask }

        static Color32[] Decode(byte[] bytes, out int w, out int h)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!t.LoadImage(bytes)) throw new Exception("could not decode an image");
            w = t.width; h = t.height; var px = t.GetPixels32(); UnityEngine.Object.DestroyImmediate(t); return px;
        }

        /// <summary>Box-halves while at least twice the target, then bilinear to the exact size.</summary>
        static Color32[] Resize(Color32[] px, int w, int h, int tw, int th)
        {
            while (w >= tw * 2 && h >= th * 2)
            {
                int nw = w / 2, nh = h / 2; var o = new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                    for (int x = 0; x < nw; x++)
                    {
                        Color32 a = px[(2 * y) * w + 2 * x], b = px[(2 * y) * w + 2 * x + 1], c = px[(2 * y + 1) * w + 2 * x], d = px[(2 * y + 1) * w + 2 * x + 1];
                        o[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2), (byte)((a.b + b.b + c.b + d.b + 2) >> 2), (byte)((a.a + b.a + c.a + d.a + 2) >> 2));
                    }
                px = o; w = nw; h = nh;
            }
            if (w == tw && h == th) return px;
            var r = new Color32[tw * th];
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    float fx = Mathf.Clamp((x + 0.5f) * w / tw - 0.5f, 0, w - 1), fy = Mathf.Clamp((y + 0.5f) * h / th - 0.5f, 0, h - 1);
                    int x0 = (int)fx, y0 = (int)fy, x1 = Mathf.Min(x0 + 1, w - 1), y1 = Mathf.Min(y0 + 1, h - 1); float ax = fx - x0, ay = fy - y0;
                    r[y * tw + x] = Color32.Lerp(Color32.Lerp(px[y0 * w + x0], px[y0 * w + x1], ax), Color32.Lerp(px[y1 * w + x0], px[y1 * w + x1], ax), ay);
                }
            return r;
        }

        static (int w, int h) Capped(int w, int h, int cap)
        {
            float s = Mathf.Min(1f, cap / (float)Mathf.Max(w, h));
            return (Mathf.Max(1, Mathf.RoundToInt(w * s)), Mathf.Max(1, Mathf.RoundToInt(h * s)));
        }

        static Texture2D SaveTexture(Ctx ctx, string path, Color32[] px, int w, int h, Role role, int cap, bool clip, float cutoff)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, role != Role.Color);
            t.SetPixels32(px); t.Apply(false);
            File.WriteAllBytes(path, t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = role == Role.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = role == Role.Color || role == Role.Palette;
            ti.isReadable = false;
            bool pal = role == Role.Palette || role == Role.PaletteMask;
            ti.mipmapEnabled = !pal;
            ti.filterMode = pal ? FilterMode.Point : FilterMode.Trilinear;
            ti.anisoLevel = pal ? 0 : 4;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.alphaSource = role == Role.Color && clip ? TextureImporterAlphaSource.FromInput : role == Role.Mask || role == Role.PaletteMask ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = role == Role.Color && clip;
            ti.mipMapsPreserveCoverage = role == Role.Color && clip;
            if (clip) ti.alphaTestReferenceValue = cutoff;
            ti.maxTextureSize = cap;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Standalone", overridden = true, maxTextureSize = cap,
                format = role == Role.Normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7,
                textureCompression = TextureImporterCompression.CompressedHQ
            });
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            ctx.Textures[path] = tex;
            return tex;
        }

        static Texture2D Tex(Ctx ctx, Glb g, string dir, string stem, int texIndex, Role role, int cap, bool clip, float cutoff, Spec spec = null)
        {
            if (texIndex < 0) return null;
            var path = $"{dir}/{stem}_t{texIndex}_{role.ToString().ToLowerInvariant()}.png";
            if (ctx.Textures.TryGetValue(path, out var done)) return done;
            var px = Decode(g.ImageBytes(texIndex), out int w, out int h);
            var (tw, th) = Capped(w, h, cap);
            var rs = Resize(px, w, h, tw, th);
            if (spec != null && role == Role.Color && spec.Kind == VenuePropKind.House && (spec.WallColor.HasValue || spec.RoofColor.HasValue)) TuneHouseAtlas(rs, spec.WallColor, spec.RoofColor);
            return SaveTexture(ctx, path, rs, tw, th, role, cap, clip, cutoff);
        }

        /// <summary>The house atlases (spanish_house_v1..6, the colonial) share one layout: near-white stucco, orange clay tile, a little brown / yellow trim, grey chimney.
        /// Recolours the stucco texels (neutral, light) to wall and the tile texels (orange / brown, not yellow) to roof, both linear albedo, keeping each texel's
        /// luminance relative to its region's mean so the tile pattern and the faint drawn lines survive. Everything else (chimney, door, trim) is left alone.</summary>
        static void TuneHouseAtlas(Color32[] px, Color? wall, Color? roof)
        {
            var wf = new bool[px.Length]; var rf = new bool[px.Length]; var lum = new float[px.Length];
            double wSum = 0, wN = 0, rSum = 0, rN = 0;
            for (int i = 0; i < px.Length; i++)
            {
                float r = px[i].r / 255f, g = px[i].g / 255f, b = px[i].b / 255f;
                lum[i] = 0.2126f * Mathf.GammaToLinearSpace(r) + 0.7152f * Mathf.GammaToLinearSpace(g) + 0.0722f * Mathf.GammaToLinearSpace(b);
                float mx = Mathf.Max(r, Mathf.Max(g, b)), mn = Mathf.Min(r, Mathf.Min(g, b));
                bool tile = r > g * 1.15f && g >= b && g < r * 0.8f && r - b > 0.16f;   // orange / brown tile (the yellow accent has g > 0.8 r)
                bool stucco = mx - mn < 0.07f && lum[i] > 0.55f;
                if (tile) { rf[i] = true; rSum += lum[i]; rN++; }
                else if (stucco) { wf[i] = true; wSum += lum[i]; wN++; }
            }
            float wMean = wN > 0 ? (float)(wSum / wN) : 1f, rMean = rN > 0 ? (float)(rSum / rN) : 1f;
            for (int i = 0; i < px.Length; i++)
            {
                Color target; float k;
                if (rf[i] && roof.HasValue) { target = roof.Value; k = lum[i] / rMean; }
                else if (wf[i] && wall.HasValue) { target = wall.Value; k = Mathf.Min(lum[i] / wMean, 1.15f); }
                else continue;
                px[i] = new Color32((byte)Mathf.Clamp(Mathf.LinearToGammaSpace(target.r * k) * 255f + 0.5f, 0f, 255f), (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(target.g * k) * 255f + 0.5f, 0f, 255f),
                                    (byte)Mathf.Clamp(Mathf.LinearToGammaSpace(target.b * k) * 255f + 0.5f, 0f, 255f), px[i].a);
            }
        }

        /// <summary>Re-imports only the House props (meshes, atlases, materials) and swaps them into the existing library by id; every other prop is left alone.</summary>
        public static void ImportHouses()
        {
            var ctx = new Ctx(); var lib = AssetDatabase.LoadAssetAtPath<VenuePropLibrary>(LibraryPath);
            if (lib == null) { Debug.LogError("VenuePropImporter.ImportHouses: no library yet, run ImportAll"); return; }
            var props = new List<VenuePropLibrary.Prop>(lib.Props); int n = 0;
            props.RemoveAll(x => x.Id == "house_spanish_colonial");   // replaced by the house_mid_* family
            foreach (var spec in Specs())
            {
                if (spec.Kind != VenuePropKind.House) continue;
                var p = ImportProp(ctx, spec); int at = props.FindIndex(x => x.Id == spec.Id);
                if (at >= 0) props[at] = p; else props.Add(p);
                n++;
            }
            lib.Props = props.ToArray(); EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log($"VenuePropImporter.ImportHouses: {n} house props, {ctx.Materials.Count} materials, {ctx.Textures.Count} textures");
        }

        /// <summary>HDRP mask (R metallic, G AO, B detail 0, A smoothness) from glTF metallic-roughness + occlusion or spec-gloss.</summary>
        static Texture2D MaskTex(Ctx ctx, Glb g, string dir, string stem, SrcMat m, int cap, bool allowMetal)
        {
            int key = m.SpecGloss ? m.SgTex : m.MrTex;
            if (key < 0 && m.OccTex < 0) return null;
            var path = $"{dir}/{stem}_m{m.Index}_mask.png";
            if (ctx.Textures.TryGetValue(path, out var done)) return done;
            int w = 0, h = 0; Color32[] a = null, o = null;
            if (key >= 0) a = Decode(g.ImageBytes(key), out w, out h);
            if (m.OccTex >= 0) { o = Decode(g.ImageBytes(m.OccTex), out int ow, out int oh); if (a == null) { w = ow; h = oh; } else if (ow != w || oh != h) o = Resize(o, ow, oh, w, h); }
            var (tw, th) = Capped(w, h, cap);
            if (a != null) a = Resize(a, w, h, tw, th);
            if (o != null) o = Resize(o, w, h, tw, th);
            var px = new Color32[tw * th];
            for (int i = 0; i < px.Length; i++)
            {
                float metal = 0f, smooth, ao = o != null ? o[i].r / 255f : 1f;
                if (m.SpecGloss) smooth = (a != null ? a[i].a / 255f : 1f) * m.Gloss;
                else
                {
                    smooth = 1f - (a != null ? a[i].g / 255f : 1f) * m.Roughness;
                    if (allowMetal && a != null) metal = a[i].b / 255f * m.Metallic;
                }
                px[i] = new Color32((byte)(metal * 255f + 0.5f), (byte)(ao * 255f + 0.5f), 0, (byte)(Mathf.Clamp01(smooth) * 255f + 0.5f));
            }
            return SaveTexture(ctx, path, px, tw, th, Role.Mask, cap, false, 0.5f);
        }

        // ---- materials ---------------------------------------------------------------------------------------------------------------

        static (float min, float max) SmoothRange(Spec s)
        {
            if (s.SmoothMin >= 0) return (s.SmoothMin, s.SmoothMax);
            return Boat(s.Kind) ? (0.65f, 0.80f) : (0.15f, 0.25f);
        }

        static Material Lit(Ctx ctx, string path, Action<Material> setup, string shader = "HDRP/Lit")
        {
            var lit = Shader.Find(shader);
            if (lit == null) throw new Exception(shader + " not found");
            var m = new Material(lit);
            m.SetColor("_EmissiveColor", Color.black); m.SetColor("_EmissiveColorLDR", Color.black);
            m.SetFloat("_Metallic", 0f); m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            setup(m);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) { EditorUtility.CopySerialized(m, existing); UnityEngine.Object.DestroyImmediate(m); m = existing; EditorUtility.SetDirty(m); }
            else AssetDatabase.CreateAsset(m, path);
            ctx.Materials[path] = m;
            return m;
        }

        static void Clip(Material m, float cutoff)
        {
            m.SetFloat("_AlphaCutoffEnable", 1f); m.SetFloat("_AlphaCutoff", cutoff);
            m.SetFloat("_DoubleSidedEnable", 1f); m.SetFloat("_DoubleSidedNormalMode", 1f);   // mirror: needle cards lit from both faces
            m.SetFloat("_CullMode", 0f);
        }

        static Material PartMaterial(Ctx ctx, Glb g, Spec spec, Part part, Dictionary<string, Color> palette)
        {
            string stem = Stem(spec.Src) + spec.StemSuffix;
            string srcFolder = spec.Src.Contains('/') ? spec.Src.Split('/')[0] : spec.Folder;   // materials and textures live with the source file, shared by every prop cut from it
            var matDir = Dir(srcFolder, stem, "Materials"); var texDir = Dir(srcFolder, stem, "Textures");
            var (sMin, sMax) = SmoothRange(spec);
            if (part.Cover)
            {
                var cp = $"{matDir}/{stem}_SailCover.mat";
                if (ctx.Materials.TryGetValue(cp, out var cm)) return cm;
                return Lit(ctx, cp, m => { m.SetColor("_BaseColor", Canvas.gamma); m.SetFloat("_Smoothness", 0.2f); });
            }
            if (part.Palette)
            {
                var pp = $"{matDir}/{stem}_Palette.mat";
                if (ctx.Materials.TryGetValue(pp, out var pm)) return pm;
                var (colTex, palMask) = PaletteTextures(ctx, texDir, stem, palette, sMin, sMax);
                return Lit(ctx, pp, m =>
                {
                    m.SetColor("_BaseColor", Color.white); m.SetTexture("_BaseColorMap", colTex); m.SetTexture("_MaskMap", palMask);
                    m.SetFloat("_SmoothnessRemapMin", sMin); m.SetFloat("_SmoothnessRemapMax", sMax);
                    m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 0f);
                });
            }
            var src = part.Src;
            var path = $"{matDir}/{stem}_{Safe(src.Name)}.mat";
            if (ctx.Materials.TryGetValue(path, out var done)) return done;
            bool clip = src.Clip, metal = spec.Kind == VenuePropKind.MooredBoat;
            var baseTex = Tex(ctx, g, texDir, stem, src.BaseTex, Role.Color, spec.MaxTex, clip, Mathf.Clamp(src.Cutoff, 0.35f, 0.6f), spec);
            var nrmTex = Tex(ctx, g, texDir, stem, src.NormalTex, Role.Normal, spec.MaxTex, false, 0.5f);
            var maskTex = MaskTex(ctx, g, texDir, stem, src, spec.MaxTex, metal);
            return Lit(ctx, path, m =>
            {
                var f = src.Factor; bool tuned = spec.Kind == VenuePropKind.House && (spec.WallColor.HasValue || spec.RoofColor.HasValue);   // tuned house atlases already carry the albedo
                m.SetColor("_BaseColor", tuned ? Color.white : new Color(f.r, f.g, f.b, 1f).gamma);
                if (baseTex != null) m.SetTexture("_BaseColorMap", baseTex);
                if (nrmTex != null) { m.SetTexture("_NormalMap", nrmTex); m.SetFloat("_NormalScale", src.NormalScale); }
                if (maskTex != null)
                {
                    m.SetTexture("_MaskMap", maskTex);
                    m.SetFloat("_SmoothnessRemapMin", sMin); m.SetFloat("_SmoothnessRemapMax", sMax);
                    m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", metal ? 1f : 0f);
                }
                else m.SetFloat("_Smoothness", Mathf.Lerp(sMin, sMax, Mathf.Clamp01(1f - src.Roughness)));
                if (clip) Clip(m, Mathf.Clamp(src.Cutoff, 0.35f, 0.6f));
                if (clip && spec.Kind == VenuePropKind.Conifer) m.SetFloat("_DoubleSidedNormalMode", 2f);   // None: the crown's smooth outward normals must not flip/mirror on the back face
                if (spec.Kind == VenuePropKind.Conifer) ConiferMaterials.Tune(m, clip, src.Name);   // translucent foliage + diffusion profile / rough furrowed bark, on the vertex-AO shader
            }, spec.Kind == VenuePropKind.Conifer ? "FoilLab/ConiferFoliage" : "HDRP/Lit");
        }

        /// <summary>8 x 8 texel cells, one per untextured material: colour (sRGB) and an HDRP mask (smoothness in the kind's range).</summary>
        static (Texture2D col, Texture2D mask) PaletteTextures(Ctx ctx, string dir, string stem, Dictionary<string, Color> palette, float sMin, float sMax)
        {
            const int Cell = 8;
            int n = Mathf.Max(1, palette.Count), grid = Mathf.CeilToInt(Mathf.Sqrt(n)), size = Mathf.NextPowerOfTwo(grid * Cell);
            var col = new Color32[size * size]; var mask = new Color32[size * size];
            int k = 0;
            foreach (var kv in palette)
            {
                int cx = k % grid, cy = k / grid; var c = kv.Value;
                var sc = (Color32)new Color(c.r, c.g, c.b, 1f).gamma; byte smooth = (byte)(c.a * 255f + 0.5f);   // 0..1 across the material's smoothness remap (sMin..sMax)
                for (int y = 0; y < Cell; y++) for (int x = 0; x < Cell; x++)
                    {
                        int i = (cy * Cell + y) * size + cx * Cell + x; col[i] = sc; mask[i] = new Color32(0, 255, 0, smooth);
                    }
                k++;
            }
            return (SaveTexture(ctx, $"{dir}/{stem}_palette.png", col, size, size, Role.Palette, size, false, 0.5f),
                    SaveTexture(ctx, $"{dir}/{stem}_palette_mask.png", mask, size, size, Role.PaletteMask, size, false, 0.5f));
        }

        static Vector2 PaletteUv(Dictionary<string, Color> palette, string key)
        {
            const int Cell = 8;
            int n = Mathf.Max(1, palette.Count), grid = Mathf.CeilToInt(Mathf.Sqrt(n)), size = Mathf.NextPowerOfTwo(grid * Cell);
            int k = 0; foreach (var kv in palette) { if (kv.Key == key) break; k++; }
            return new Vector2(((k % grid) * Cell + Cell * 0.5f) / size, ((k / grid) * Cell + Cell * 0.5f) / size);
        }

        static string Safe(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());

        // ---- props -------------------------------------------------------------------------------------------------------------------

        static VenuePropLibrary.Prop ImportProp(Ctx ctx, Spec spec)
        {
            var g = ctx.Load(spec.Src); string stem = Stem(spec.Src);
            var credit = g.Credit(); if (credit != null) ctx.Credits[stem] = credit;
            var meshDir = Dir(spec.Folder, stem, "Meshes");
            var prop = new VenuePropLibrary.Prop { Id = spec.Id, Kind = spec.Kind, Venues = spec.Venues, Credit = credit };

            // the palette is per source file (ship), shared by its LODs; collect every LOD first so its layout is final before UVs are set
            var palette = new Dictionary<string, Color>();
            var built = spec.Lods.Select(l => Collect(g, spec, l.Node, palette)).ToArray();

            // frame from LOD 0: rotate the bow to +z, scale to metres (or unit height), pivot at the base / waterline
            var bow = new Vector3(-spec.BowGltf.x, spec.BowGltf.y, spec.BowGltf.z);
            var rot = Quaternion.Euler(0f, -Mathf.Atan2(bow.x, bow.z) * Mathf.Rad2Deg, 0f);
            var box0 = Rotated(built[0], rot);
            float scale = UnitHeight(spec.Kind) ? 1f / box0.size.y : spec.TargetLength > 0 ? spec.TargetLength / box0.size.z : spec.Scale;
            float metres = UnitHeight(spec.Kind) ? spec.Scale : spec.TargetLength > 0 ? scale : spec.Scale;   // metres per source unit

            var lods = new List<VenuePropLibrary.Lod>(); var tint = new List<int>(); var checks = new List<string>();
            Bounds outBox = default;
            for (int li = 0; li < built.Length; li++)
            {
                var b = built[li]; var box = Rotated(b, rot);
                Vector3 pivot = Boat(spec.Kind) ? new Vector3(box.center.x, spec.WaterlineFrac > 0f ? box.min.y + spec.WaterlineFrac * box.size.y : spec.Waterline, box.center.z)
                    : BottomPivot(spec.Kind) ? new Vector3(box.center.x, box.min.y, box.center.z)
                    : BaseCentre(b, rot, box);
                if (li == 0 && BottomPivot(spec.Kind)) prop.Embed = Mathf.Max(0f, -box.min.y) * scale;

                var mesh = new Mesh { name = $"{spec.Id}_LOD{li}" };
                var cols = new List<Color>(); var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var subs = new List<List<int>>(); var mats = new List<Material>();
                bool needNormals = false, needTangents = false;
                foreach (var part in b.Parts)
                {
                    int v0 = verts.Count;
                    for (int i = 0; i < part.P.Count; i++)
                    {
                        verts.Add((rot * part.P[i] - pivot) * scale);
                        norms.Add(part.N.Count == part.P.Count ? (rot * part.N[i]).normalized : Vector3.up);
                        uvs.Add(part.Palette ? PaletteUv(palette, part.K[i]) : part.U[i]);
                        cols.Add(part.C.Count == part.P.Count ? part.C[i] : Color.white);
                    }
                    if (part.N.Count != part.P.Count) needNormals = true;
                    subs.Add(part.I.Select(i => i + v0).ToList());
                    var mat = PartMaterial(ctx, g, spec, part, palette);
                    mats.Add(mat);
                    if (mat.GetTexture("_NormalMap") != null) needTangents = true;
                    if (li == 0 && (part.Cover || (UnitHeight(spec.Kind) && part.Src.Clip) || (spec.TintMats != null && part.Src != null && spec.TintMats.Contains(part.Src.Name)))) tint.Add(subs.Count - 1);
                }
                mesh.indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.SetVertices(verts); mesh.SetNormals(norms); mesh.SetUVs(0, uvs);
                if (cols.Count == verts.Count) mesh.SetColors(cols);   // conifer crown AO (needs a shader that reads vertex colour; HDRP/Lit ignores it)
                mesh.subMeshCount = subs.Count;
                for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
                if (needNormals) mesh.RecalculateNormals();
                if (needTangents) mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                if (li == 0) outBox = mesh.bounds;
                int tris = subs.Sum(s => s.Count) / 3;
                var asset = SaveMesh(mesh, $"{meshDir}/{spec.Id}_LOD{li}.asset");
                var ls = spec.Lods[li];
                lods.Add(new VenuePropLibrary.Lod { Mesh = asset, Materials = mats.ToArray(), MaxDistance = ls.MaxDistance, CastShadows = ls.Shadows, Triangles = tris });
                checks.Add(Check(spec, asset.bounds, li));
            }
            prop.Lods = lods.ToArray(); prop.TintSubmeshes = tint.ToArray();
            if (UnitHeight(spec.Kind)) prop.Height = box0.size.y * metres;
            else { prop.Height = outBox.size.y; prop.Length = outBox.size.z; prop.Beam = outBox.size.x; prop.Draft = Boat(spec.Kind) ? -outBox.min.y : 0f; }
            prop.Prefab = SavePrefab(spec, prop, Dir(spec.Folder, stem));

            string realSize = UnitHeight(spec.Kind) ? $"{prop.Height:F1} m tall (unit mesh)"
                : Boat(spec.Kind) ? $"LOA {prop.Length:F1}, beam {prop.Beam:F1}, draft {prop.Draft:F2}, air {outBox.max.y:F1}" : $"{outBox.size.x:F1} x {outBox.size.y:F1} x {outBox.size.z:F1}, embed {prop.Embed:F2}";
            ctx.Report.Append($"| {spec.Id} | {spec.Kind} | {string.Join(" / ", lods.Select(l => $"{l.Triangles} ({l.MaxDistance:0}{(l.CastShadows ? "" : ", no shadow")})"))} | " +
                $"{lods[0].Materials.Length} / {string.Join(", ", lods.SelectMany(l => l.Materials).Distinct().Select(m => m.name))} | " +
                $"{outBox.size.x:F2} {outBox.size.y:F2} {outBox.size.z:F2} | {realSize} | {string.Join("; ", checks.Distinct())} |\n");
            return prop;
        }

        static string Check(Spec spec, Bounds b, int lod)
        {
            var issues = new List<string>();
            if (UnitHeight(spec.Kind))
            {
                if (Mathf.Abs(b.min.y) > 0.002f || Mathf.Abs(b.max.y - 1f) > 0.08f) issues.Add($"LOD{lod} y {b.min.y:F3}..{b.max.y:F3}");
                if (Mathf.Abs(b.center.x) > 0.35f * b.size.x || Mathf.Abs(b.center.z) > 0.35f * b.size.z) issues.Add($"LOD{lod} base far from bounds centre");
            }
            else if (Boat(spec.Kind))
            {
                if (b.min.y >= 0f || b.max.y <= 0f) issues.Add("waterline outside the hull");
                if (b.size.z < b.size.x) issues.Add("length not along z");
            }
            else if (Mathf.Abs(b.min.y) > 0.002f) issues.Add($"bottom at {b.min.y:F3}");
            return issues.Count == 0 ? "ok" : string.Join(", ", issues);
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);
            var so = new SerializedObject(mesh);
            var rw = so.FindProperty("m_IsReadable"); if (rw != null) { rw.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>A LODGroup wrapper (no colliders) at the prop's real size; LOD switches follow the library's distances (60 degree FOV).</summary>
        static GameObject SavePrefab(Spec spec, VenuePropLibrary.Prop prop, string dir)
        {
            var root = new GameObject(spec.Id);
            float real = UnitHeight(spec.Kind) ? prop.Height : 1f;
            if (UnitHeight(spec.Kind)) root.transform.localScale = Vector3.one * real;
            var lodGroup = root.AddComponent<LODGroup>();
            var lods = new LOD[prop.Lods.Length];
            float size = 0f;
            for (int i = 0; i < prop.Lods.Length; i++)
            {
                var l = prop.Lods[i];
                var go = new GameObject($"LOD{i}"); go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = l.Mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = l.Materials;
                mr.shadowCastingMode = l.CastShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                size = Mathf.Max(size, l.Mesh.bounds.size.magnitude * (UnitHeight(spec.Kind) ? real : 1f));
                lods[i] = new LOD(0f, new Renderer[] { mr });
            }
            float tanHalf = Mathf.Tan(30f * Mathf.Deg2Rad);
            for (int i = 0; i < lods.Length; i++) lods[i].screenRelativeTransitionHeight = Mathf.Clamp(size / (2f * prop.Lods[i].MaxDistance * tanHalf), 0.0005f, 0.99f - i * 0.01f);
            lodGroup.SetLODs(lods); lodGroup.RecalculateBounds();
            var path = $"{dir}/{spec.Id}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        // ---- surfaces (Quixel zips) --------------------------------------------------------------------------------------------------

        static VenuePropLibrary.Surface ImportSurface(Ctx ctx, SurfaceSpec ss)
        {
            var zipPath = Path.Combine(SourceRoot, ss.Zip);
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            JObject meta = null;
            using (var zip = new ZipArchive(File.OpenRead(zipPath), ZipArchiveMode.Read))
                foreach (var e in zip.Entries)
                {
                    if (e.Length == 0) continue;
                    using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms);
                    files[e.FullName] = ms.ToArray();
                    if (e.FullName.EndsWith(".json") && !e.FullName.Contains("/")) meta = JObject.Parse(Encoding.UTF8.GetString(ms.ToArray()));
                }
            byte[] Find(params string[] suffixes) { foreach (var suf in suffixes) foreach (var kv in files) if (Path.GetFileNameWithoutExtension(kv.Key).EndsWith(suf, StringComparison.OrdinalIgnoreCase)) return kv.Value; return null; }

            var dir = Dir("Waterfront", ss.Id); var texDir = Dir("Waterfront", ss.Id, "Textures");
            const int Cap = 1024;
            Texture2D Img(byte[] bytes, string name, Role role)
            {
                if (bytes == null) return null;
                var px = Decode(bytes, out int w, out int h); var (tw, th) = Capped(w, h, Cap);
                return SaveTexture(ctx, $"{texDir}/{ss.Id}_{name}.png", Resize(px, w, h, tw, th), tw, th, role, Cap, false, 0.5f);
            }
            var col = Img(Find("_BaseColor", "_B"), "basecolor", Role.Color);
            var nrm = Img(Find("_Normal", "_N"), "normal", Role.Normal);
            // mask: AO + smoothness from roughness (planks: separate AO / Roughness; Quixel UE export: ORM = R AO, G roughness, B metal)
            Texture2D mask = null;
            var orm = Find("_ORM"); var rough = Find("_Roughness"); var ao = Find("_AO");
            if (orm != null || rough != null)
            {
                int w, h; Color32[] r, a = null;
                if (orm != null) r = Decode(orm, out w, out h);
                else { r = Decode(rough, out w, out h); if (ao != null) { a = Decode(ao, out int aw, out int ah); if (aw != w || ah != h) a = Resize(a, aw, ah, w, h); } }
                var (tw, th) = Capped(w, h, Cap); r = Resize(r, w, h, tw, th); if (a != null) a = Resize(a, w, h, tw, th);
                var px = new Color32[tw * th];
                for (int i = 0; i < px.Length; i++)
                {
                    byte occ = orm != null ? r[i].r : a != null ? a[i].r : (byte)255; byte rg = orm != null ? r[i].g : r[i].r;
                    px[i] = new Color32(0, occ, 0, (byte)(255 - rg));
                }
                mask = SaveTexture(ctx, $"{texDir}/{ss.Id}_mask.png", px, tw, th, Role.Mask, Cap, false, 0.5f);
            }
            float tile = 2f;
            var scan = meta?["meta"]?.FirstOrDefault(m => (string)m["key"] == "scanArea")?["value"]?.ToString();
            if (scan != null && float.TryParse(scan.Split('x')[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) tile = t;
            string credit = $"Quixel Megascans \"{(string)meta?["name"]}\" ({(string)meta?["id"]}), Fab / Megascans license";
            ctx.Credits[ss.Id] = credit;
            var mat = Lit(ctx, $"{dir}/{ss.Id}.mat", m =>
            {
                m.SetColor("_BaseColor", Color.white);
                if (col != null) m.SetTexture("_BaseColorMap", col);
                if (nrm != null) m.SetTexture("_NormalMap", nrm);
                if (mask != null) { m.SetTexture("_MaskMap", mask); m.SetFloat("_SmoothnessRemapMin", ss.SmoothMin); m.SetFloat("_SmoothnessRemapMax", ss.SmoothMax); m.SetFloat("_MetallicRemapMax", 0f); }
                else m.SetFloat("_Smoothness", ss.SmoothMin);
            });
            ctx.Report.Append($"| {ss.Id} | Surface | - | 1 / {mat.name} | tile {tile} m | {(col != null ? col.width : 0)} px | {(col != null && nrm != null && mask != null ? "ok" : "missing maps")} |\n");
            return new VenuePropLibrary.Surface { Id = ss.Id, Material = mat, TileMetres = tile, Venues = ss.Venues, Credit = credit };
        }

        static void WriteCredits(Ctx ctx)
        {
            var sb = new StringBuilder("# Venue prop credits\n\nGenerated by Editor/VenuePropImporter.cs from the source files' metadata. CC-BY-4.0 models need this " +
                "attribution in the game's credits. \"SKETCHFAB Standard\" models allow use in games without attribution but not redistribution of the raw files. " +
                "Sources live in ArtSource/VenueProps (outside Assets).\n\n");
            foreach (var kv in ctx.Credits) sb.Append($"- {kv.Key}: {kv.Value}\n");
            File.WriteAllText(OutRoot + "/CREDITS.md", sb.ToString());
        }
    }
}
