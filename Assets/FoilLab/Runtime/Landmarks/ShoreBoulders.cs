// ShoreBoulders.cs — rocky shoreline grounding for a real lake: boulders scattered on the land side of the waterline,
// merged into one vertex-coloured mesh (1 draw call) and drawn with the lake's FoilLab/Terrain material. Additive: it only
// reads TerrainQueries (HeightAt, IsWater, DistanceToShore) and never edits a bake, so the parity tests are untouched.
// Frames: points are in the web frame (x east, z south, metres at world scale 0.7); the mesh is in Unity world (z = -z).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class ShoreScatter
    {
        public struct Pt { public float X, Z, Scale, Yaw; }

        /// <summary>Jittered grid over the web-frame rect; keeps cells on land whose signed shore distance is in [nearLand, nearWater]
        /// (negative = inland), with probability keep. Deterministic for a seed.</summary>
        public static List<Pt> Scatter(TerrainQueries q, double x0, double x1, double z0, double z1, int seed, int max,
            double step = 4, double nearLand = -5, double nearWater = 0.5, double keep = 0.35)
        {
            var rng = new System.Random(seed); var pts = new List<Pt>();
            for (double z = z0; z < z1 && pts.Count < max; z += step)
                for (double x = x0; x < x1 && pts.Count < max; x += step)
                {
                    double px = x + (rng.NextDouble() - 0.5) * step, pz = z + (rng.NextDouble() - 0.5) * step;
                    double r = rng.NextDouble(), s = 0.5 + rng.NextDouble() * rng.NextDouble() * 2.5, yaw = rng.NextDouble() * 6.2832;
                    if (r > keep || q.IsWater(px, pz)) continue;
                    double d = q.DistanceToShore(px, pz);
                    if (d < nearLand || d > nearWater) continue;
                    pts.Add(new Pt { X = (float)px, Z = (float)pz, Scale = (float)s, Yaw = (float)yaw });
                }
            return pts;
        }
    }

    public static class BoulderMesh
    {
        // unit icosahedron (12 verts, 20 faces): one boulder is 12 verts / 60 indices
        static readonly Vector3[] V;
        static readonly int[] I = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
        static BoulderMesh()
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new[] { new Vector3(-1,t,0), new Vector3(1,t,0), new Vector3(-1,-t,0), new Vector3(1,-t,0), new Vector3(0,-1,t), new Vector3(0,1,t),
                            new Vector3(0,-1,-t), new Vector3(0,1,-t), new Vector3(t,0,-1), new Vector3(t,0,1), new Vector3(-t,0,-1), new Vector3(-t,0,1) };
            for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized;
            V = v;
        }

        /// <summary>Merge the boulders into one mesh in Unity world space. Height comes from the terrain; each sinks 30 % into it so none floats.</summary>
        public static Mesh Build(TerrainQueries q, IReadOnlyList<ShoreScatter.Pt> pts, int seed = 1, float brightness = 1f)
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>(pts.Count * 12); var cols = new List<Color>(pts.Count * 12); var idx = new List<int>(pts.Count * 60);
            foreach (var p in pts)
            {
                float y = (float)q.HeightAt(p.X, p.Z), c = Mathf.Cos(p.Yaw), s = Mathf.Sin(p.Yaw);
                float shade = (0.13f + (float)rng.NextDouble() * 0.09f) * brightness;     // linear granite, sRGB about 0.41-0.52
                var tint = new Color(shade * 1.02f, shade, shade * 0.95f, 1);
                int b = verts.Count;
                for (int i = 0; i < V.Length; i++)
                {
                    float k = 0.75f + (float)rng.NextDouble() * 0.5f;       // per-vertex radius noise: no two boulders alike
                    var u = V[i] * k;
                    var l = new Vector3(u.x * p.Scale * 1.15f, u.y * p.Scale * 0.65f, u.z * p.Scale);
                    float wx = p.X + l.x * c - l.z * s, wz = p.Z + l.x * s + l.z * c;
                    verts.Add(new Vector3(wx, y + l.y + p.Scale * 0.2f, -wz));   // web z -> Unity -z
                    cols.Add(Color.Lerp(tint, tint * 1.25f, Mathf.Clamp01(u.y * 0.5f + 0.5f)));
                }
                for (int i = 0; i < I.Length; i += 3) { idx.Add(b + I[i]); idx.Add(b + I[i + 2]); idx.Add(b + I[i + 1]); }   // winding flipped by the z mirror
            }
            var m = new Mesh { name = "shore boulders", indexFormat = IndexFormat.UInt32 };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(idx, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>Runtime bootstrap: per lake, scatters shore boulders (and piers where listed) and draws them with the lake's FoilLab/Terrain
    /// material. No scene edit; absent TerrainView/Queries or shader means nothing is added. Rects are web-frame metres read from each DEM.</summary>
    public sealed class LakeShoreProps : MonoBehaviour
    {
        struct Cfg { public double X0, X1, Z0, Z1; public float Bright; public float[] PierZ; public Vector2? BridgeAt; }   // BridgeAt: web-frame crossing centre, picked from the DEM
        static readonly Dictionary<string, Cfg> Lakes = new Dictionary<string, Cfg>
        {
            ["cda"]   = new Cfg { },                                                                          // Tubbs Hill: CdaProps' angular basalt outcrops replace the round boulders
            ["hoodriver"] = new Cfg { X0 = -1100, X1 = 1100, Z0 = 200, Z1 = 760, BridgeAt = new Vector2(-700, -250) },   // Bridge of the Gods: N-S crossing about 0.8 km down-river (west) of the start, inside the near DEM so it is in view from the spawn; + south bank
            ["garda"] = new Cfg { X0 = -1100, X1 = 1100, Z0 = -1100, Z1 = 1100, Bright = 2.4f },                  // limestone shore rocks + villages, castle, cypress
            ["sfbay"] = new Cfg { },                                                                          // landmarks only (near level is all water)
            ["tahoe"] = new Cfg { X0 = -1100, X1 = -100, Z0 = -1100, Z1 = 300, PierZ = new[] { -250f, -60f, 120f } }, // west shore
            // VenueCatalog harbours: landmarks, bridges, marinas and the OSM skyline come from VenueProps; boulders where the real shore is rock
            ["sandiego"] = new Cfg { },
            ["auckland"] = new Cfg { X0 = -1100, X1 = 1100, Z0 = -1100, Z1 = 1100, Bright = 0.7f },   // basalt: North Head, Devonport
            ["newport"] = new Cfg { X0 = -1100, X1 = 1100, Z0 = -1100, Z1 = 1100, Bright = 1.3f },    // granite ledges: Fort Adams, Jamestown
            ["solent"] = new Cfg { },
            ["kiel"] = new Cfg { X0 = -1100, X1 = 1100, Z0 = -1100, Z1 = 1100, Bright = 1.1f },       // glacial erratics along the Förde
        };

        // Every scene load, not just the first: picking a lake in the menu reloads the scene with the new FoilLabLaunch.Lake.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Boot; UnityEngine.SceneManagement.SceneManager.sceneLoaded += Boot; }

        static void Boot(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
        {
            // shader globals outlive scene loads: reset to this venue (all zero for fantasy maps / venues without props) before any early-out below
            SetTerrainLook(FoilLabLaunch.Game == "fantasy" ? "" : FoilLabLaunch.Lake);
            if (FoilLabLaunch.DeferWorldForMenu || FoilLabLaunch.TestMode || FoilLabLaunch.Game == "fantasy" || !Lakes.ContainsKey(FoilLabLaunch.Lake) || FindFirstObjectByType<LakeShoreProps>() != null) return;
            var go = new GameObject("Lake shore props"); UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, s); go.AddComponent<LakeShoreProps>();
        }

        static Material Mat(Shader shader, string name)
        {
            var mat = new Material(shader) { name = name };
            mat.SetFloat("_Roughness", 0.96f); mat.SetFloat("_Metalness", 0); mat.SetFloat("_EnvIntensity", 0.5f); mat.SetFloat("_VertexColors", 1);
            mat.SetFloat("_Cull", (float)CullMode.Back); mat.SetFloat("_SceneFog", 1); mat.SetFloat("_Curve", 0); mat.SetFloat("_FwLandmark", 1); mat.SetFloat("uLightScale", 1);
            return mat;
        }

        void Add(string name, Mesh mesh, Material mat, float lodThreshold = 0.006f, bool castShadows = false)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            if (mesh != null && mesh.isReadable) mesh.UploadMeshData(true);   // nothing reads these props back on the CPU (no colliders, no scans): drop the managed copy of millions of vertices
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off; mr.receiveShadows = true;   // small props: no shadow casters (CdA buildings, docks and trees cast)
            var lod = go.AddComponent<LODGroup>();   // one LOD, culled below 0.6 % screen height: far props cost nothing
            lod.SetLODs(new[] { new LOD(lodThreshold, new Renderer[] { mr }) }); lod.RecalculateBounds();
        }

        // USS Midway: the Sketchfab 1945 model (Assets/StreamingAssets/landmarks/uss-midway.glb, 400k tris, textures embedded) through
        // glTFast. On HDRP it keeps glTFast's own HDRP Lit shader-graph materials (base colour, metallic-roughness, double sided), so it
        // gets the pipeline's lighting, shadows, SSAO and fog; it casts shadows (the island on the deck, the deck edge on the hull).
        // Its box stand-in stays up until the glb is in, and for good if glTFast is missing or the load fails.
        const float MidwayUnderDeckFraction = 0.33f;   // fraction of the model's height below which a mesh no longer casts shadows (glb z <= 8 of -6.5..37.4)

        async void LoadMidway(GeoFrame g)
        {
            if (GlbBoatView.Loader == null) { Debug.Log("LakeShoreProps: glTFast is not installed; keeping the USS Midway stand-in"); return; }
            string path = System.IO.Path.Combine(Application.streamingAssetsPath, "landmarks", "uss-midway.glb");
            var holder = new GameObject("uss midway"); holder.transform.SetParent(transform, false); holder.SetActive(false);
            var (pos, rot, scale) = VenueProps.MidwayPose(g);
            holder.transform.localPosition = pos; holder.transform.localRotation = rot; holder.transform.localScale = Vector3.one * scale;
            try
            {
                if (!await GlbBoatView.Loader(path, holder.transform)) { Debug.LogWarning("LakeShoreProps: could not load " + path); Destroy(holder); return; }
            }
            catch (Exception ex) { Debug.LogWarning("LakeShoreProps: USS Midway: " + ex.Message); if (holder != null) Destroy(holder); return; }
            if (this == null || holder == null) return;
            var renderers = holder.GetComponentsInChildren<Renderer>(true);
            var seen = new HashSet<Material>();
            // Shadow casters: the lower third of the model (lower hull, hangar-deck level and below: 32 of 121 meshes, 26 % of the 404k
            // tris in uss-midway.glb) sits under the flight-deck overhang, whose shadow envelope contains theirs, so they stop casting
            // (they still receive and draw). The island, flight deck, aircraft and sponsons keep casting.
            float yLo = float.MaxValue, yHi = float.MinValue;
            foreach (var r in renderers) { var b = r.bounds; yLo = Mathf.Min(yLo, b.min.y); yHi = Mathf.Max(yHi, b.max.y); }
            float deckY = yHi - yLo > 1f ? yLo + MidwayUnderDeckFraction * (yHi - yLo) : float.MinValue; int noCast = 0;   // degenerate bounds (inactive holder): cast everything
            foreach (var r in renderers)
            {
                bool under = r.bounds.max.y <= deckY; if (under) noCast++;
                r.shadowCastingMode = under ? ShadowCastingMode.Off : ShadowCastingMode.On; r.receiveShadows = true;
                foreach (var m in r.sharedMaterials)   // the model's G-channel roughness reads glossy (deck ~0.37); navy haze grey and non-skid are matte: x1.8, capped at 1
                    if (m != null && seen.Add(m) && m.HasProperty("roughnessFactor")) m.SetFloat("roughnessFactor", Mathf.Min(1f, m.GetFloat("roughnessFactor") * 1.8f));
            }
            var lod = holder.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(0.0015f, renderers) }); lod.RecalculateBounds();
            holder.SetActive(true);
            var blocks = transform.Find(VenueProps.MidwayStandIn); if (blocks != null) Destroy(blocks.gameObject);
            Debug.Log($"LakeShoreProps: USS Midway glb in ({renderers.Length} renderers, {noCast} under-deck non-casters, shader {renderers[0].sharedMaterial?.shader?.name})");
        }

        // San Francisco Bay: everything is 4-9 km away, so these are silhouettes. Positions are real lat / lon through GeoFrame (checked against the DEM:
        // the Golden Gate centre is water, its north tower is on the Marin shore, Alcatraz and Telegraph Hill are land).
        void SfBay(TerrainQueries q, GeoFrame g, Material mat)
        {
            var gg = g.ToWeb(37.8197, -122.4789);
            Add("golden gate", SuspensionMesh.Build(q, gg, g.Dir(352), SuspensionMesh.GoldenGate), mat);
            var a = g.ToWeb(37.7890, -122.3880); var b = g.ToWeb(37.8100, -122.3635);   // Bay Bridge west crossing, Rincon Hill to Yerba Buena Island (simplified truss)
            var d = (b - a); float len = d.magnitude; d /= len;
            Add("bay bridge", BridgeMesh.Build(q, (a + b) * 0.5f, d, -len * 0.5f, len * 0.5f, BridgeMesh.BayBridge), mat);
            foreach (var (m, f) in SkylineMesh.BuildFacades(q, g, SkylineMesh.SanFrancisco)) Add("skyline", m, f >= 0 ? CityFacades.Material(mat, f) : mat);
            Add("alcatraz", AlcatrazMesh.Build(q, g), mat);
            Add("oaks", OakMesh.Build(q, -5000, 5000, -5000, 5000, 20251210, 2200), mat, 0.003f);   // Marin, Angel Island, SF hills: sparse grass-and-oak country
        }

        // Lake Garda (frame bearing 100, so the sim wind blows from 190: the Ora up the lake). Real lat / lon through GeoFrame, checked against the DEM.
        void Garda(TerrainQueries q, GeoFrame g, Material mat)
        {
            var towns = new List<TownMesh.Town>();
            void T(double lat, double lon, float radius, int n, int seed) => towns.Add(new TownMesh.Town { Centre = g.ToWeb(lat, lon), Radius = radius, Count = n, Seed = seed });
            T(45.8865, 10.8410, 330, 140, 1);   // Riva del Garda
            T(45.8743, 10.8750, 260, 90, 2);    // Torbole
            T(45.8128, 10.7917, 240, 80, 3);    // Limone sul Garda
            T(45.7647, 10.8085, 300, 110, 4);   // Malcesine
            Add("garda houses", TownMesh.Houses(q, towns), mat);
            var groves = new List<TownMesh.Town>();
            foreach (var t in towns) groves.Add(new TownMesh.Town { Centre = t.Centre, Radius = t.Radius * 1.8f, Count = 120, Seed = t.Seed + 10 });
            var olives = new List<TownMesh.Town>();
            foreach (var t in towns) olives.Add(new TownMesh.Town { Centre = t.Centre, Radius = t.Radius * 2.6f, Count = 220, Seed = t.Seed + 20 });
            Add("garda olives", TownMesh.Olives(q, olives), mat);
            Add("garda cypress far", TownMesh.Cypresses(q, groves), mat);
            Add("scaliger castle", TownMesh.Castle(q, g.ToWeb(45.7647, 10.8085), Mathf.Atan2(g.Dir(60).y, g.Dir(60).x)), mat, 0.0003f);   // Malcesine: ~19 km from the mid-lake spawn, keep it drawn (cheap: ~20 boxes)
            GardaProps.Build(q, g, (n, m, lod) => Add(n, m, mat, lod));   // towns near the spawn, campanili, cypress, Isola del Garda, Torri castle, limonaie, forest belt
        }

        // Per-lake terrain look driven through shader globals (TerrainGround.shader): snow above a line, pale limestone cliffs, murky silt bed and matte ground.
        static void SetTerrainLook(string lake)
        {
            Shader.SetGlobalFloat("_FlSnowLine", lake == "tahoe" ? 430f : 0f);       // Tahoe: ~2,500 m geo, the high Sierra crest
            Shader.SetGlobalFloat("_FlCliffTint", lake == "garda" ? 0.8f : 0f);      // Garda: Monte Baldo / Limone limestone
            Shader.SetGlobalFloat("_FlBedSilt", lake == "sandiego" ? 1f : 0f);       // San Diego Bay: murky water over silt, not a clear-water sand beach in front of the seawall
            Shader.SetGlobalFloat("_FlSheenCut", lake == "sandiego" ? 0.75f : 0f);   // ... and concrete that stays concrete at a grazing angle instead of mirroring the sky
            Shader.SetGlobalFloat("_FlCoastal", lake == "sandiego" ? 1f : 0f);       // San Diego: sandstone bedding on the bluffs, scrub breakup, smoothness 0.16 (colours: bake_venue_ground.py coastal_land)
            Shader.SetGlobalFloat("_FlRippleCut", lake == "cda" || lake == "sandiego" ? 0.85f : 0f);   // CdA: fine lake sand and gravel; San Diego: clean beaches. Not 1.5 m dune ripples
            Shader.SetGlobalFloat("_FlShoreFoamCut", lake == "cda" ? 0.85f : 0f);   // Tubbs basalt reads at the waterline: a thin, faint shore break
            TerrainMacro.Apply(lake);   // Garda's per-pixel normal / curvature / AO textures and pre-Alpine look; cleared for every other lake
        }

        HDAdditionalReflectionData _harborProbe;
        Vector3 _lastSun;

        void CreateHarborProbe(GeoFrame frame)
        {
            var location = frame.ToWeb(32.7076, -117.168);
            var go = new GameObject("Embarcadero reflections");
            go.transform.SetParent(transform, false);
            go.transform.position = SimToUnity.Point(location.x, 24, location.y);
            var probe = go.AddComponent<ReflectionProbe>();
            probe.farClipPlane = 3000f;
            _harborProbe = go.GetComponent<HDAdditionalReflectionData>();
            if (_harborProbe == null) _harborProbe = go.AddComponent<HDAdditionalReflectionData>();
            _harborProbe.mode = ProbeSettings.Mode.Realtime;
            _harborProbe.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
            _harborProbe.timeSlicing = true;
            RenderPipelineManager.beginCameraRendering += BindHarborReflection;
            _harborProbe.influenceVolume.boxSize = new Vector3(2100f, 450f, 2100f);
        }

        void BindHarborReflection(ScriptableRenderContext context, Camera camera)
        {
            // Never sample a cubemap while HDRP is rendering into it.
            var cube = camera.cameraType == CameraType.Game && _harborProbe != null ? _harborProbe.texture : null;
            Shader.SetGlobalTexture("_FlHarborCube", cube);
            Shader.SetGlobalFloat("_FlHarborActive", cube != null ? 1f : 0f);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BindHarborReflection;
            Shader.SetGlobalFloat("_FlHarborActive", 0f);
            Shader.SetGlobalTexture("_FlHarborCube", null);
        }

        void LateUpdate()
        {
            if (_harborProbe == null || RenderSettings.sun == null) return;
            Vector3 sun = RenderSettings.sun.transform.forward;
            if (Vector3.Dot(sun, _lastSun) > 0.99619f) return;   // cos 5 degrees (was 0.9994, ~2 degrees): the probe refreshes less often as the sun drifts
            _lastSun = sun;
            _harborProbe.RequestRenderNextUpdate();
        }

        void Start()
        {
            VenueProps.BuildStep("Setup");
            SetTerrainLook(FoilLabLaunch.Lake);
            TerrainQueries q = null;
            foreach (var tv in FindObjectsByType<TerrainView>(FindObjectsSortMode.None)) if (tv.Queries != null) { q = tv.Queries; break; }
            Shader shader = null;
            foreach (var tv in FindObjectsByType<TerrainView>(FindObjectsSortMode.None)) if (tv.TerrainShader != null) { shader = tv.TerrainShader; break; }   // serialized ref survives player stripping
            if (shader == null) shader = Shader.Find("FoilLab/Terrain");
            if (q == null || shader == null) { Debug.LogWarning("LakeShoreProps(" + FoilLabLaunch.Lake + "): no landmarks, " + (q == null ? "no TerrainView has Queries (DEMs not loaded)" : "FoilLab/Terrain shader missing from the build")); Destroy(gameObject); return; }
            var c = Lakes[FoilLabLaunch.Lake];
            var mat = Mat(shader, "lake shore props");
            VenueProps.BuildStep("PropInstancer"); PropInstancer.Create(transform);   // GPU-instanced VenuePropLibrary props (trees, palms, rocks, boats, ships); inert when the library is not imported
            VenueProps.BuildStep("Scatter"); var rocks = ShoreScatter.Scatter(q, c.X0, c.X1, c.Z0, c.Z1, seed: 20251209, max: 900);
            if (rocks.Count > 0) Add("boulders", BoulderMesh.Build(q, rocks, 1, c.Bright > 0 ? c.Bright : 1f), mat);
            if (c.PierZ != null)
            {
                var piers = new List<PierMesh.Pier>();
                foreach (var z in c.PierZ) { var p = PierMesh.FromShore(q, c.X0, z, 1, 0, 42); if (p.HasValue) piers.Add(p.Value); }
                if (piers.Count > 0) Add("piers", PierMesh.Build(q, piers), mat);
            }
            VenueProps.BuildStep(null, "LakeShoreProps pre");
            if (FoilLabLaunch.Lake == "garda" && GeoFrame.For("garda") is GeoFrame gd) Garda(q, gd, mat);
            if (FoilLabLaunch.Lake == "sfbay" && GeoFrame.For("sfbay") is GeoFrame sf) SfBay(q, sf, mat);
            if (FoilLabLaunch.Lake == "cda" && GeoFrame.For("cda") is GeoFrame cdaFrame) { CdaProps.Build(q, cdaFrame, mat, (n, m, lod, mt, cast) => Add(n, m, mt ?? mat, lod, cast)); CdaAstra.Start(transform, q); CdaWaterfront.Start(transform); }   // OSM waterfront (CdaCity), then Astra's authored structures and trees over it
            if (VenueCatalog.Find(FoilLabLaunch.Lake) is VenueDef venue)
            {
                bool harbor = venue.Id == "sandiego";
                VenueProps.Build(venue, q, (n, m, lod, mt) => Add(n, m, mt ?? mat, lod, castShadows: harbor), mat);
                VenueProps.BuildStep("HarborProbeMidway"); if (harbor) { CreateHarborProbe(venue.Frame); LoadMidway(venue.Frame); SanDiegoAssets.Start(transform, venue.Frame); }   // Blender-modelled landmarks over the hero bake
            }
            if (c.BridgeAt.HasValue && GeoFrame.For(FoilLabLaunch.Lake) is GeoFrame g)
            {
                var centre = c.BridgeAt.Value; var axis = g.North;   // the real bridge runs N-S
                if (BridgeMesh.Banks(q, centre, axis) is var b && b.HasValue)
                {
                    // the spawn lane crosses the span where the origin projects onto it, if the bridge passes within 150 m of the origin
                    var from = (GeoFrame.StartFor(FoilLabLaunch.Lake) ?? Vector2.zero) - centre;
                    float along = Vector2.Dot(from, axis), perp = Mathf.Abs(Vector2.Dot(from, new Vector2(-axis.y, axis.x)));
                    Add("bridge", BridgeMesh.Build(q, centre, axis, b.Value.t0, b.Value.t1, BridgeMesh.BridgeOfTheGods, perp < 150 ? along : (float?)null), mat);
                }
                else Debug.LogWarning("LakeShoreProps: bridge centre is not on water at " + centre);
            }
            VenueProps.BuildStep(null, "LakeShoreProps post");
            Debug.Log("LakeShoreProps(" + FoilLabLaunch.Lake + "): " + transform.childCount + " prop meshes built");
        }
    }
}
