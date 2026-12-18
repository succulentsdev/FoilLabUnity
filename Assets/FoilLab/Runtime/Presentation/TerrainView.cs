// TerrainView.cs — terrain.js's CdA terrain in Unity: the createTerrain() bake (Data/Baked/terrain/terrain-high.bytes:
// the three DEM grids, lakebed, underwater rocks / kelp / bushes, 56k lidar + procedural trees in culling tiles, the
// ridge tree lines; the ground only with Draw Ground, as TerrainGroundView draws it), drawn with FoilLab/Terrain, and terrain.js's CPU queries (TerrainQueries) from the DEM PNGs.
//
// Frames: the bake is in the web frame. Vertices and normals are mirrored in z with the winding reversed, and every
// matrix M becomes F·M·F (F = diag(1, 1, -1)), so world = F·(web world) as SimToUnity. Put this on an object at the
// origin (terrain.js's group sits at the slide shift, 0 for the CdA course).
// The same component draws the landmarks bake (landmarks.js: Data/Baked/landmarks/landmarks-high.bytes, version 2):
// the materials' maps, emissive (by day / night, applyMode), the shore drape's contact AO, three's scene fog and no
// curvature drop; landmarks.glows (night only) with FoilLab/LandmarkGlows; update()'s far-prop culling (hideBeyond);
// the shoreline accent PointLights (URP point lights: intensity / pi as the sun, range = distance; three's decay 2.6
// becomes URP's inverse square). Not ported for the landmarks: the terrain's ground layers on the shore drape
// (opts.patchGround), env.tintUnderwater, their night reflection columns (env.setNightLights).
// Night shore lights: FoilLab/TerrainLights. Not drawn: terrain.uwRockShadows (soft contact decals under the boulders,
// a generated texture on a MeshBasicMaterial; the boulders' own shading carries them).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    /// <summary>One non-CdA lake's baked data (areas.js ?lake=): the web loads only that lake's DEMs and has no shore field, ortho or course there.</summary>
    [System.Serializable]
    public sealed class LakeAssets
    {
        public string id;
        public TextAsset bake, demNear, demMid, demFar, ground;
        [Tooltip("Harbour areas: Data/Baked/landmarks/harbor-<id>.bytes (harbors.js, unity/tools/extract_harbors.mjs), drawn by the landmarks instance")] public TextAsset landmarks;
        [HideInInspector] public string bakePath, demNearPath, demMidPath, demFarPath, groundPath, landmarksPath;
        public bool HasBake => bake != null || !string.IsNullOrEmpty(bakePath);
        public bool HasDemNear => demNear != null || !string.IsNullOrEmpty(demNearPath);
        public bool HasGround => ground != null || !string.IsNullOrEmpty(groundPath);
        public bool HasLandmarks => landmarks != null || !string.IsNullOrEmpty(landmarksPath);
        public static LakeAssets Find(LakeAssets[] a, string id)
        {
            if (a != null && id != null && id != "cda") foreach (var l in a) if (l != null && l.id == id && l.HasBake && l.HasDemNear) return l;
            return null;
        }
    }

    public sealed class TerrainView : MonoBehaviour
    {
        // live instances, so other views need not search the scene for one (FindFirstObjectByType polling)
        static readonly List<TerrainView> Live = new List<TerrainView>(2);
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetLive() => Live.Clear();
        /// <summary>The first live terrain whose DEM queries are built, or null.</summary>
        public static TerrainView WithQueries { get { foreach (var t in Live) if (t != null && t.Queries != null) return t; return null; } }

        [Tooltip("Data/Baked/terrain/terrain-high.bytes (unity/tools/extract_terrain.mjs)")] [SerializeField] TextAsset bake;
        [SerializeField] Shader terrainShader;
        /// <summary>The serialized FoilLab/Terrain shader: always in a player build, unlike Shader.Find (used by the lake landmark props).</summary>
        public Shader TerrainShader => terrainShader;
        [Tooltip("FoilLab/TerrainLights (night shore lights)")] [SerializeField] Shader lightsShader;
        [Tooltip("Landmarks bake only: FoilLab/LandmarkGlows (found by name if empty)")] [SerializeField] Shader glowsShader;
        [SerializeField] bool day = true;
        [Tooltip("Also draw the DEM grids and lake beds (off: TerrainGroundView / Environment View's Terrain Ground draws them)")]
        [SerializeField] bool drawGround;
        [Tooltip("Optional: follow its Day switch and the sun direction (TREE_LIGHT.uTreeSun / uFogSunDir)")]
        [SerializeField] EnvironmentView environment;
        [Tooltip("Data/Baked/cda-near.png.bytes, cda-mid, cda-far (copies of assets/cda-*.png)")]
        [SerializeField] TextAsset demNear, demMid, demFar;
        [Tooltip("Data/Baked/shore-field.png.bytes and shore-sdf.bin.bytes (as on Environment View)")]
        [SerializeField] TextAsset shoreFieldPng, shoreSdf;
        [Tooltip("?lake= sailing areas other than CdA (Data/Baked/terrain/terrain-high-<id>.bytes, areas/<id>-near|mid|far.png.bytes, terrain-ground-<id>.bytes). Picked by FoilLabLaunch.Lake; no shore field there.")]
        [SerializeField] LakeAssets[] lakes;
        [HideInInspector] [SerializeField] string bakePath, demNearPath, demMidPath, demFarPath, shoreFieldPngPath, shoreSdfPath;

        int NoReflectLayer => environment != null ? environment.NoReflectLayer : 4;
        public TerrainQueries Queries { get; private set; }
        /// <summary>True when this lake's baked data is wired (the menu's Lake picker lists only those).</summary>
        public bool HasLake(string id) => LakeAssets.Find(lakes, id) != null;
        /// <summary>True if any TerrainView in the scene has baked data for the lake (the scene holds two: the terrain one with lakes[] and the landmarks one without).</summary>
        public static bool AnyHasLake(string id) { foreach (var t in FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (t.HasLake(id)) return true; return false; }
        public static LakeAssets FindLakeInScene(string id) { foreach (var t in FindObjectsByType<TerrainView>(FindObjectsInactive.Include, FindObjectsSortMode.None)) { var l = LakeAssets.Find(t.lakes, id); if (l != null) return l; } return null; }
        public TerrainBake Bake { get; private set; }
        bool _built, _isLandmarks;
        bool IsLandmarksView => demNear == null && string.IsNullOrEmpty(demNearPath);

        sealed class Batch { public Mesh mesh; public Material mat; public MaterialPropertyBlock mpb; public Texture2D m, c, k; public int layer; public int count; public Bounds bounds; public ShadowCastingMode cast; public bool receive; public bool nightOnly, hidden; public float hideBeyond; public Vector3 bsCentre; public float bsRadius; public Mesh lod0, lod1; public List<(string id, int bucket, Matrix4x4[] m)> libParts; public bool libReg, libNear; }
        // landmarks (bake v2): renderers that update() culls or applyMode shows by night, the glows, the accent lights
        sealed class Culled { public Renderer r; public bool nightOnly; public float hideBeyond; public Vector3 c; public float radius; }
        readonly List<Culled> _culled = new List<Culled>();
        readonly List<Texture2D> _texs = new List<Texture2D>();
        Texture2D[] _tex;
        Material _glowMat; Texture2D _glows; int _glowCount; Bounds _glowBounds;
        readonly List<(Light l, float day, float night)> _accents = new List<(Light, float, float)>();
        bool Landmarks => _isLandmarks || (Bake != null && Bake.Version >= 2);
        [System.Serializable] sealed class MeshExtra { public bool nightOnly; public float hideBeyond; public float[] bs; }
        [System.Serializable] sealed class LmLight { public float[] p, color; public float distance, decay, day, night; }
        [System.Serializable] sealed class LmRoot { public LmLight[] lights; }
        readonly List<Batch> _batches = new List<Batch>();
        readonly List<Material> _mats = new List<Material>();
        readonly List<Mesh> _meshes = new List<Mesh>();
        Material[] _plain, _inst;
        bool _appliedDay;
        Material _lightsMat; Texture2D _lights; int _lightCount; Bounds _lightBounds;

        static readonly Matrix4x4 F = Matrix4x4.Scale(new Vector3(1, 1, -1));
        static readonly int IdInstM = Shader.PropertyToID("_FlInstMatrix"), IdInstC = Shader.PropertyToID("_FlInstColor"), IdInstK = Shader.PropertyToID("_FlInstBase");

        internal void CollectStreamPaths(string lakeId, List<string> paths)
        {
            if (string.IsNullOrEmpty(lakeId) || lakeId == "cda")
            {
                if (!string.IsNullOrEmpty(bakePath)) paths.Add(bakePath);
                if (!IsLandmarksView)
                {
                    if (!string.IsNullOrEmpty(demNearPath)) paths.Add(demNearPath);
                    if (!string.IsNullOrEmpty(demMidPath)) paths.Add(demMidPath);
                    if (!string.IsNullOrEmpty(demFarPath)) paths.Add(demFarPath);
                    if (!string.IsNullOrEmpty(shoreFieldPngPath)) paths.Add(shoreFieldPngPath);
                    if (!string.IsNullOrEmpty(shoreSdfPath)) paths.Add(shoreSdfPath);
                }
                return;
            }
            var lk = LakeAssets.Find(lakes, lakeId) ?? FindLakeInScene(lakeId);
            if (lk == null) return;
            if (IsLandmarksView)
            {
                if (!string.IsNullOrEmpty(lk.landmarksPath)) paths.Add(lk.landmarksPath);
                return;
            }
            if (!string.IsNullOrEmpty(lk.bakePath)) paths.Add(lk.bakePath);
            if (!string.IsNullOrEmpty(lk.demNearPath)) paths.Add(lk.demNearPath);
            if (!string.IsNullOrEmpty(lk.demMidPath)) paths.Add(lk.demMidPath);
            if (!string.IsNullOrEmpty(lk.demFarPath)) paths.Add(lk.demFarPath);
        }

        static byte[] BytesOf(TextAsset ta, string streamPath) => ta != null ? ta.bytes : (FoilLabBakedStream.TryGet(streamPath, out var d) ? d : null);

        void Awake()
        {
            Live.Add(this);
            if (FoilLabLaunch.DeferWorldForMenu || FoilLabLaunch.TestMode) { enabled = false; return; }
            string activeBakePath = bakePath;
            var lk = LakeAssets.Find(lakes, FoilLabLaunch.Lake) ?? FindLakeInScene(FoilLabLaunch.Lake);
            if (IsLandmarksView && FoilLabLaunch.Lake != "cda")   // the landmarks instance (no DEMs): CdA's resort has no place on another lake
            {
                if (lk == null || !lk.HasLandmarks) return;   // a harbour area brings its own (harbors.js)
                bake = lk.landmarks; activeBakePath = lk.landmarksPath; lk = null;
            }
            string demNearP = demNearPath, demMidP = demMidPath, demFarP = demFarPath, shorePngP = shoreFieldPngPath, shoreSdfP = shoreSdfPath;
            if (lk != null)
            {
                bake = lk.bake ?? bake;
                if (lk.HasBake) activeBakePath = lk.bakePath;
                demNear = lk.demNear; demNearP = lk.demNearPath;
                demMid = lk.demMid; demMidP = lk.demMidPath;
                demFar = lk.demFar; demFarP = lk.demFarPath;
                shoreFieldPng = null; shoreSdf = null; shorePngP = null; shoreSdfP = null;
            }
            byte[] dn = BytesOf(demNear, demNearP), dm = BytesOf(demMid, demMidP), df = BytesOf(demFar, demFarP);
            if (dn != null && dm != null && df != null)
            {
                ShoreField shore = environment != null ? environment.Shore : null;
                if (shore == null)
                {
                    byte[] sp = BytesOf(shoreFieldPng, shorePngP), ss = BytesOf(shoreSdf, shoreSdfP);
                    if (sp != null && ss != null)
                    {
                        shore = new ShoreField(EnvironmentView.DecodeShorePng(sp), ShoreField.ReadSdf(ss));
                        CdaCarve.ApplyShore(shore);
                    }
                }
                Queries = new TerrainQueries(Dem(dn, out int wn), wn, Dem(dm, out int wm), wm, Dem(df, out int wf), wf, shore);
                CdaCarve.ApplyLevels(Queries);   // the flooded marshes read as water (props, trees, IsWater)
            }
            if (terrainShader == null) { Debug.LogWarning("TerrainView: assign the terrain bake and FoilLab/Terrain"); return; }
            byte[] bakeBytes = BytesOf(bake, activeBakePath);
            if (bakeBytes != null)
            {
                FinishLoad(bakeBytes);
            }
            else if (!string.IsNullOrEmpty(activeBakePath))
            {
                LoadBakeAsync(activeBakePath);
            }
            else
            {
                Debug.LogWarning("TerrainView: assign the terrain bake and FoilLab/Terrain");
            }
        }

        void FinishLoad(byte[] bakeBytes)
        {
            Bake = TerrainBake.Read(bakeBytes, j => JsonUtility.FromJson<TerrainBake.MaterialInfo>(j),
                skipMesh: drawGround ? null : (System.Predicate<string>)IsGround, computeHash: false);
            _isLandmarks = Bake.Version >= 2;
            Build();
            ApplyMode();
            _built = true;
            Bake.Meshes.Clear();
            Bake.Textures.Clear();
        }

        async void LoadBakeAsync(string path)
        {
            var bytes = await FoilLabBakedStream.LoadAsync(path);
            if (this == null || bytes == null) return;
            FinishLoad(bytes);
        }

        static byte[] Dem(byte[] raw, out int w)
        {
            var rgba = EnvironmentView.DecodeShorePng(raw);   // any PNG, web row order, exact bytes
            w = (int)System.Math.Round(System.Math.Sqrt(rgba.Length / 4));   // the DEMs are square
            return rgba;
        }

        void Build()
        {
            int nm = Bake.Materials.Count;
            _plain = new Material[nm]; _inst = new Material[nm];
            var meshCache = new Dictionary<string, Mesh>();
            int skipped = 0;
            if (FoilLabLaunch.Lake == "cda") CdaBakeFilter.Apply(Bake, CdaCity.Load());   // the OSM waterfront replaces the web bake's placeholder city, resort and marina
            foreach (var e in Bake.Meshes)
            {
                if (!drawGround && IsGround(e.Name)) continue;
                if (FoilLabLaunch.Lake == "sfbay" && (e.Name.StartsWith("terrain.trees") || e.Name.StartsWith("terrain.ridgeTrees"))) continue;   // the bake's conifers are the wrong biome for the bay's grass and oak hills
                if (e.Kind == TerrainBake.Kind.Points) { if (e.Name == "terrain.lights") BuildLights(e); else if (e.Name == "landmarks.glows") BuildGlows(e); else skipped++; continue; }
                var ex = Landmarks ? JsonUtility.FromJson<MeshExtra>(e.Extra) : null;
                if (e.Name == "terrain.uwRockShadows") { skipped++; continue; }
                var info = Bake.Materials[e.Material];
                if (info.type == "MeshBasicMaterial" || info.type == "ShaderMaterial") { skipped++; continue; }
                var mesh = GetMesh(e, meshCache);
                var groupM = transform.localToWorldMatrix * F * ToUnity(e.Matrix) * F;
                bool cast = (e.Flags & TerrainBake.Flags.CastShadow) != 0, receive = (e.Flags & TerrainBake.Flags.ReceiveShadow) != 0;
                if (e.Kind == TerrainBake.Kind.Instanced)
                {
                    int n = e.InstanceCount; if (n == 0) continue;
                    var M = new Matrix4x4[n]; var C = new Vector4[n];
                    var b = new Bounds(); float r = mesh.bounds.extents.magnitude;
                    for (int i = 0; i < n; i++)
                    {
                        M[i] = groupM * F * ToUnity(e.InstanceMatrix, i * 16) * F;
                        C[i] = e.InstanceColor != null ? new Vector4(e.InstanceColor[i * 3], e.InstanceColor[i * 3 + 1], e.InstanceColor[i * 3 + 2], 1) : Vector4.one;
                        var c = M[i].MultiplyPoint3x4(mesh.bounds.center);
                        float s = Mathf.Max(M[i].GetColumn(0).magnitude, M[i].GetColumn(1).magnitude, M[i].GetColumn(2).magnitude) * r;
                        var bi = new Bounds(c, Vector3.one * 2 * s);
                        if (i == 0) b = bi; else b.Encapsulate(bi);
                    }
                    var bt = new Batch { layer = (e.Flags & TerrainBake.Flags.NoReflect) != 0 ? NoReflectLayer : gameObject.layer, mesh = mesh, mat = Mat(e.Material, true), count = n, bounds = b, mpb = new MaterialPropertyBlock(),
                        m = FoilLabDataTex.FromMatrices(M, e.Name + "_M"), c = FoilLabDataTex.FromVector4s(C, n, e.Name + "_C"),
                        cast = cast ? ShadowCastingMode.On : ShadowCastingMode.Off, receive = receive };
                    // aKBase (InstancedBufferAttribute, kelp / bush root colour); a 1-element stand-in elsewhere
                    var kb = e.Get("aKBase");
                    Vector4[] K;
                    if (kb != null && kb.MeshPerAttribute > 0)
                    {
                        K = new Vector4[n]; var kf = kb.Floats;
                        for (int i = 0; i < n; i++) K[i] = new Vector4(kf[i * 3], kf[i * 3 + 1], kf[i * 3 + 2], 1);
                    }
                    else K = new[] { Vector4.one };
                    bt.k = FoilLabDataTex.FromVector4s(K, K.Length, e.Name + "_K");
                    bt.mpb.SetTexture(IdInstM, bt.m); bt.mpb.SetTexture(IdInstC, bt.c); bt.mpb.SetTexture(IdInstK, bt.k);
                    if (ex != null)
                    {
                        bt.nightOnly = ex.nightOnly; bt.hideBeyond = ex.hideBeyond;
                        if (ex.bs != null && ex.bs.Length == 4) { bt.bsCentre = transform.TransformPoint(new Vector3(ex.bs[0], ex.bs[1], -ex.bs[2])); bt.bsRadius = ex.bs[3]; }
                    }
                    if (FoilLabLaunch.Lake == "cda" && e.Name.StartsWith("terrain.trees."))
                    {
                        // the lidar matrices reach ~70 world units tall and stretch wider than tall: cap the height and scale uniformly for every level (library, ConiferKit, far cones),
                        // so no tile draws canyon-wall-sized trunks
                        for (int i = 0; i < n; i++) { float h = Mathf.Min(M[i].GetColumn(1).magnitude, MaxTreeH); M[i] = Matrix4x4.TRS(M[i].GetColumn(3), M[i].rotation, Vector3.one * h); }
                        UnityEngine.Object.Destroy(bt.m); bt.m = FoilLabDataTex.FromMatrices(M, e.Name + "_M"); bt.mpb.SetTexture(IdInstM, bt.m);
                        CdaConifers(bt, e.Name); CdaLibraryTrees(bt, e.Name, M);
                    }
                    _batches.Add(bt);
                }
                else
                {
                    var go = new GameObject(e.Name);
                    go.transform.SetParent(transform, false);
                    var local = F * ToUnity(e.Matrix) * F;
                    if (local.ValidTRS()) { go.transform.localPosition = local.GetPosition(); go.transform.localRotation = local.rotation; go.transform.localScale = local.lossyScale; }
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = Mat(e.Material, false);
                    mr.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    mr.receiveShadows = receive;
                    go.isStatic = true;
                    if ((e.Flags & TerrainBake.Flags.NoReflect) != 0) go.layer = NoReflectLayer;   // env.js: userData.noReflect
                    if (ex != null && (ex.nightOnly || ex.hideBeyond > 0))
                    {
                        var cu = new Culled { r = mr, nightOnly = ex.nightOnly, hideBeyond = ex.hideBeyond };
                        if (ex.bs != null && ex.bs.Length == 4) { cu.c = transform.TransformPoint(new Vector3(ex.bs[0], ex.bs[1], -ex.bs[2])); cu.radius = ex.bs[3]; }
                        _culled.Add(cu);
                    }
                }
            }
            if (skipped > 0) Debug.Log($"TerrainView: {skipped} meshes not drawn (rock contact-shadow decals)");
            if (Landmarks) BuildAccents();
        }

        /// <summary>CdA's lidar forest: the bake's stacked-cone trees swapped, tile by tile, for ConiferKit's bough-frond Douglas firs and
        /// ponderosas near the camera (LOD 0 inside TreeLod0 m, LOD 1 inside TreeLod1 m, the bake's cone past that). Same instances
        /// (position, scale, yaw, tint), same shared material, drawn double-sided and a touch less rough (needle sheen ~0.2 smoothness).</summary>
        void CdaConifers(Batch bt, string name)
        {
            // terrain.trees.fir0.t3 / ponderosa2.s9: the type picks the silhouette, so neighbouring trees (other types) differ
            var type = name.Substring("terrain.trees.".Length); int dot = type.IndexOf('.'); if (dot > 0) type = type.Substring(0, dot);
            int k = type.Length > 0 && char.IsDigit(type[type.Length - 1]) ? type[type.Length - 1] - '0' : 0;
            int variant = type.StartsWith("ponderosa") ? (k % 2 == 0 ? 1 : 3) : (k % 2 == 0 ? 0 : 2);
            bt.lod0 = ConiferKit.Unit(variant, 0); bt.lod1 = ConiferKit.Unit(variant, 1);
            ConiferKit.Apply(bt.mat);   // needle-card atlas, alpha cut, bark normal map, double-sided foliage normals (the shared tree material)
            bt.mat.SetFloat(TerrainViewIds._Roughness, 0.8f);
        }
        /// <summary>VenuePropLibrary conifers for the bake's lidar forest: the same instances, partitioned by their height into saplings, young firs
        /// and the tile's species (fir types alternate Douglas / grand fir, ponderosa types the ponderosa pine) in a few tint buckets. They replace
        /// the batch (drawn instanced by PropInstancer) while the tile is inside TreeLod0; the ConiferKit levels and the cone take over past it.</summary>
        void CdaLibraryTrees(Batch bt, string name, Matrix4x4[] M)
        {
            var type = name.Substring("terrain.trees.".Length); int dot = type.IndexOf('.'); if (dot > 0) type = type.Substring(0, dot);
            var lists = new Dictionary<(string, int), List<Matrix4x4>>(); var shrub = PropInstancer.Ready?.Find("shrub_bush");
            for (int i = 0; i < M.Length; i++)
            {
                float h = M[i].GetColumn(1).magnitude; var pos = M[i].GetColumn(3);
                uint hs = (uint)(Mathf.FloorToInt(pos.x * 7.3f) * 73856093 ^ Mathf.FloorToInt(pos.z * 7.3f) * 19349663);
                // the bake's lidar heights run to ~70 world units and its matrices stretch x/z wider than tall: cap the height (~43 m real) and scale uniformly, so trunks
                // and bark stay in proportion (a 9 m firtreespack tree blown up 7x has a 20 m-wide trunk)
                h = Mathf.Min(h, MaxTreeH); var mi = Matrix4x4.TRS(pos, M[i].rotation, Vector3.one * h);
                // firtreespack (young_fir_1-9) for ~3/4 of the trees it can reach without more than TreeStretch x enlargement, douglas_fir / spruce_fir now and then for variance
                // and for everything taller; the small 7-9 are for saplings
                uint r = (hs >> 4) % 100u;
                string id = null;
                if (r < 74)
                {
                    int n = 0; for (int k = 0; k < PackIds.Length; k++) { float ph = PackH(k) * (float)TerrainQueries.S; if (h <= ph * TreeStretch && h >= ph * 0.45f) n++; }
                    if (n > 0) { int pick = (int)(hs % (uint)n); for (int k = 0; k < PackIds.Length; k++) { float ph = PackH(k) * (float)TerrainQueries.S; if (h <= ph * TreeStretch && h >= ph * 0.45f && pick-- == 0) { id = PackIds[k]; break; } } }
                }
                if (id == null) id = (hs >> 12) % 2u == 0u ? "douglas_fir" : "spruce_fir";
                int bucket = (int)((hs >> 8) % PropInstancer.Buckets);
                if (!lists.TryGetValue((id, bucket), out var l)) lists[(id, bucket)] = l = new List<Matrix4x4>();
                l.Add(mi);
                // understory: a shrub clump beside every third full-size trunk (same instanced library, so no extra material), so the trunks stand in brush, not bare ground
                if (shrub != null && h >= 6f && hs % 3u == 0u)
                {
                    float ang = (hs % 628u) * 0.01f, d = 1.4f + (hs % 37u) * 0.09f, sc = shrub.Height * (float)TerrainQueries.S * (0.8f + (hs % 17u) * 0.05f);
                    var sm = Matrix4x4.TRS(new Vector3(pos.x + Mathf.Cos(ang) * d, pos.y - 0.1f, pos.z + Mathf.Sin(ang) * d), Quaternion.Euler(0f, ang * 57.3f, 0f), Vector3.one * sc);
                    if (!lists.TryGetValue(("shrub_bush", bucket), out var sl)) lists[("shrub_bush", bucket)] = sl = new List<Matrix4x4>();
                    sl.Add(sm);
                }
            }
            bt.libParts = new List<(string, int, Matrix4x4[])>();
            foreach (var kv in lists) bt.libParts.Add((kv.Key.Item1, kv.Key.Item2, kv.Value.ToArray()));
        }
        const float MaxTreeH = 30f, TreeStretch = 3f;   // world units (~43 m real) / the most a firtreespack tree is enlarged
        static readonly string[] PackIds = { "young_fir_1", "young_fir_2", "young_fir_3", "young_fir_4", "young_fir_5", "young_fir_6", "young_fir_7", "young_fir_8", "young_fir_9" };
        static float PackH(int k) => PropInstancer.Ready?.Find(PackIds[k])?.Height ?? 1f;
        void RegisterLibraryTrees(Batch b, int index)
        {
            b.libReg = true;
            var pi = PropInstancer.Ready; if (pi == null || pi.Find("douglas_fir") == null) { b.libParts = null; return; }
            string key = "bake trees " + index;
            foreach (var (id, bucket, m) in b.libParts) pi.AddMatrices(pi.Find(id), m, bucket, PropInstancer.Palette.Foliage, key);
            pi.SetSwitch(key, LibRange, near => b.libNear = near);   // firtreespack's own LODs (billboard to 1500 m) draw the whole forest, not only the nearest tiles
        }
        const float TreeLod0 = 220f, TreeLod1 = 1500f;
        /// <summary>How far (m) the library trees stand in for the bake forest; FOILLAB_TREE_LIB_RANGE overrides it (A/B perf captures: 215 = the old near-only reach).</summary>
        static readonly float LibRange = float.TryParse(System.Environment.GetEnvironmentVariable("FOILLAB_TREE_LIB_RANGE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lr) ? lr : TreeLod1;
        /// <summary>Tree instances drawn last frame per level (ConiferKit LOD 0 / LOD 1 / the bake's cone), for ShotTool's perf line.</summary>
        public static int TreesLod0, TreesLod1, TreesFar, TreesLib;
        /// <summary>Extra points the tree LODs are picked from besides the main camera (ShotTool's look views, rendered right after a jump).</summary>
        public static readonly List<Vector3> LodFocus = new List<Vector3>();

        // landmarks.js accentPts: warm shoreline PointLights (intensity 7 by night, 0 by day)
        void BuildAccents()
        {
            var root = JsonUtility.FromJson<LmRoot>(Bake.Root);
            if (root?.lights == null) return;
            foreach (var a in root.lights)
            {
                var go = new GameObject("landmarks.accent");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(a.p[0], a.p[1], -a.p[2]);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(a.color[0], a.color[1], a.color[2]).gamma;   // Unity colours are sRGB-authored
                l.range = a.distance > 0 ? a.distance : 10f;
                l.shadows = LightShadows.None;
                _accents.Add((l, a.day / Mathf.PI, a.night / Mathf.PI));   // three's BRDF_Lambert has the 1/pi, URP's doesn't
            }
        }

        // landmarks.glows: position + vertex colour per point -> _FlGlows
        void BuildGlows(TerrainBake.MeshEntry e)
        {
            var shader = glowsShader != null ? glowsShader : Shader.Find("FoilLab/LandmarkGlows");
            var P = e.Get("position")?.Floats; var C = e.Get("color")?.Floats;
            if (shader == null || P == null) return;
            int n = P.Length / 3, k = e.Get("color")?.ItemSize ?? 3; if (n == 0) return;
            var M = transform.localToWorldMatrix * F * ToUnity(e.Matrix) * F;
            var data = new Vector4[n * 2];
            for (int i = 0; i < n; i++)
            {
                var w = M.MultiplyPoint3x4(new Vector3(P[i * 3], P[i * 3 + 1], -P[i * 3 + 2]));
                if (i == 0) _glowBounds = new Bounds(w, Vector3.one); else _glowBounds.Encapsulate(w);
                data[i * 2] = new Vector4(w.x, w.y, w.z, 0f);
                data[i * 2 + 1] = C != null ? new Vector4(C[i * k], C[i * k + 1], C[i * k + 2], 0f) : Vector4.one;
            }
            _glowBounds.Expand(10f);
            _glows = FoilLabDataTex.FromVector4s(data, n * 2, "LandmarkGlows"); _glowCount = n;
            _glowMat = new Material(shader) { name = "landmarks glows" };
            _glowMat.SetTexture(TerrainViewIds._FlGlows, _glows);
            var j = Bake.Materials[e.Material].json;
            var sz = PatchVal(j, "size"); if (sz != null) _glowMat.SetFloat(TerrainViewIds._Size, sz[0]);
            var mp = PatchVal(j, "map"); if (mp != null) _glowMat.SetTexture(TerrainViewIds._Map, Tex((int)mp[0]));
            _mats.Add(_glowMat);
        }

        /// <summary>The bake's DataTexture i as a Texture2D (sRGB / linear, repeat / clamp, mipmaps, anisotropy 4 as three).</summary>
        Texture2D Tex(int i)
        {
            if (i < 0 || i >= Bake.Textures.Count) return null;
            if (_tex == null) _tex = new Texture2D[Bake.Textures.Count];
            if (_tex[i] != null) return _tex[i];
            var t = Bake.Textures[i];
            var tx = new Texture2D(t.Width, t.Height, t.Channels == 1 ? TextureFormat.R8 : TextureFormat.RGBA32, t.Mipmaps && t.Channels == 4, !t.Srgb)
            {
                name = t.Name, wrapMode = t.Repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = t.Mipmaps ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = t.Mipmaps ? 4 : 0,
            };
            if (t.Mipmaps && t.Channels == 4) { var mip0 = new Color32[t.Width * t.Height]; for (int q = 0; q < mip0.Length; q++) mip0[q] = new Color32(t.Data[q * 4], t.Data[q * 4 + 1], t.Data[q * 4 + 2], t.Data[q * 4 + 3]); tx.SetPixels32(mip0); }
            else tx.LoadRawTextureData(t.Data);
            tx.Apply(t.Mipmaps && t.Channels == 4, true);
            _tex[i] = tx; _texs.Add(tx);
            return tx;
        }

        // terrain.lights (LIGHT_VS / LIGHT_FS): position, aColor, aSize, aPhase per light -> _FlLights
        void BuildLights(TerrainBake.MeshEntry e)
        {
            if (lightsShader == null) return;
            var P = e.Get("position")?.Floats; var C = e.Get("aColor")?.Floats; var S = e.Get("aSize")?.Floats; var Ph = e.Get("aPhase")?.Floats;
            if (P == null || C == null || S == null || Ph == null) return;
            int n = P.Length / 3; if (n == 0) return;
            var M = transform.localToWorldMatrix * F * ToUnity(e.Matrix) * F;
            var data = new Vector4[n * 2];
            for (int i = 0; i < n; i++)
            {
                var w = M.MultiplyPoint3x4(new Vector3(P[i * 3], P[i * 3 + 1], -P[i * 3 + 2]));
                if (i == 0) _lightBounds = new Bounds(w, Vector3.one); else _lightBounds.Encapsulate(w);
                data[i * 2] = new Vector4(w.x, w.y, w.z, S[i]);
                data[i * 2 + 1] = new Vector4(C[i * 3], C[i * 3 + 1], C[i * 3 + 2], Ph[i]);
            }
            _lightBounds.Expand(100f);
            _lights = FoilLabDataTex.FromVector4s(data, n * 2, "TerrainLights"); _lightCount = n;
            _lightsMat = new Material(lightsShader) { name = "terrain lights" };
            _lightsMat.SetTexture(TerrainViewIds._FlLights, _lights);
            var info = Bake.Materials[e.Material];
            var it = PatchVal(info.json, "uIntensity");
            _lightsMat.SetFloat(TerrainViewIds.uIntensity, it != null ? it[0] : 1.6f);
            _mats.Add(_lightsMat);
        }

        static bool IsGround(string n) => n == "terrain.near" || n == "terrain.mid" || n == "terrain.far" || n == "terrain.bed" || n == "terrain.bedFar";

        // three column-major elements -> Unity Matrix4x4 (same matrix, web frame)
        static Matrix4x4 ToUnity(float[] e, int o = 0)
        {
            var m = new Matrix4x4();
            for (int c = 0; c < 4; c++) for (int r = 0; r < 4; r++) m[r, c] = e[o + c * 4 + r];
            return m;
        }

        Mesh GetMesh(TerrainBake.MeshEntry e, Dictionary<string, Mesh> cache)
        {
            var pos = e.Get("position"); var nrm = e.Get("normal"); var col = e.Get("color");
            string key = TerrainBake.Fnv(pos.Data) + "/" + (e.Index != null ? TerrainBake.Fnv(e.Index) : 0) + "/" + (col != null ? TerrainBake.Fnv(col.Data) : 0) + "/" + pos.Count;
            if (cache.TryGetValue(key, out var hit)) return hit;
            int n = pos.Count; var P = pos.Floats;
            var v = new Vector3[n];
            for (int i = 0; i < n; i++) v[i] = new Vector3(P[i * 3], P[i * 3 + 1], -P[i * 3 + 2]);
            var mesh = new Mesh { name = e.Name, indexFormat = n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = v;
            var aH = e.Get("aH");   // kelp / bush: height along the plant (sway weight, colour ramp) -> uv1.x
            if (aH != null && aH.MeshPerAttribute == 0 && aH.Count == n)
            {
                var hv = new Vector2[n]; var hf = aH.Floats;
                for (int i = 0; i < n; i++) hv[i] = new Vector2(hf[i], 0);
                mesh.SetUVs(1, hv);
            }
            var uvA = e.Get("uv");   // landmark maps
            if (uvA != null && uvA.MeshPerAttribute == 0 && uvA.Count == n && uvA.Floats != null)
            {
                var U = uvA.Floats; var uv = new Vector2[n];
                for (int i = 0; i < n; i++) uv[i] = new Vector2(U[i * 2], U[i * 2 + 1]);
                mesh.uv = uv;
            }
            if (nrm != null)
            {
                var N = nrm.Floats; var nv = new Vector3[n];
                for (int i = 0; i < n; i++) nv[i] = new Vector3(N[i * 3], N[i * 3 + 1], -N[i * 3 + 2]);
                mesh.normals = nv;
            }
            if (col != null && col.Floats != null)
            {
                var Cc = col.Floats; var cv = new Color[n]; int k = col.ItemSize;
                for (int i = 0; i < n; i++) cv[i] = new Color(Cc[i * k], Cc[i * k + 1], Cc[i * k + 2], k > 3 ? Cc[i * k + 3] : 1);
                mesh.colors = cv;   // linear, as three's vertex colours; Unity passes them through unconverted
            }
            int[] tri;
            if (e.Index != null) { tri = new int[e.Index.Length]; for (int i = 0; i < tri.Length; i++) tri[i] = (int)e.Index[i]; }
            else { tri = new int[n]; for (int i = 0; i < n; i++) tri[i] = i; }
            for (int i = 0; i + 2 < tri.Length; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }   // mirror flips winding
            mesh.SetTriangles(tri, 0, true);
            if (nrm == null) mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            cache[key] = mesh; _meshes.Add(mesh);
            return mesh;
        }

        Material Mat(int index, bool instanced)
        {
            var arr = instanced ? _inst : _plain;
            if (arr[index] != null) return arr[index];
            var info = Bake.Materials[index];
            var m = new Material(terrainShader) { name = "terrain " + (info.key ?? info.type) + (instanced ? " (instanced)" : "") };
            m.SetFloat(TerrainViewIds._Roughness, info.roughness);
            m.SetFloat(TerrainViewIds._Metalness, info.metalness);
            m.SetFloat(TerrainViewIds._EnvIntensity, info.envMapIntensity);
            m.SetFloat(TerrainViewIds._VertexColors, info.vertexColors ? 1 : 0);
            m.SetFloat(TerrainViewIds._Cull, (float)(info.side == 2 ? CullMode.Off : info.side == 1 ? CullMode.Front : CullMode.Back));
            if (instanced) { m.EnableKeyword("_FL_INSTANCED"); m.SetFloat(TerrainViewIds._Instanced, 1); }
            if (info.flatShading) { m.EnableKeyword("_FL_FLAT"); m.SetFloat(TerrainViewIds._Flat, 1); }
            var j = info.json;
            if (j.Contains("\"treeLight\":true"))
            {
                m.EnableKeyword("_FL_TREE");   // patchMaterial 'tree' + patchConiferLight
                foreach (var u in new[] { "uTreeSun", "uTreeRimCol", "uTreeGrad", "uTreeTip" }) { var v = PatchVal(j, u); if (v != null) m.SetVector(u, new Vector4(v[0], v[1], v[2], 0)); }
                var w = PatchVal(j, "uTreeWrap"); if (w != null) m.SetFloat(TerrainViewIds.uTreeWrap, w[0]);
            }
            else if (PatchVal(j, "sway") is float[] sw)
            {
                m.EnableKeyword("_FL_KELP");
                m.SetVector(TerrainViewIds._Sway, new Vector4(sw[0], sw[1], sw[2], 0));
            }
            else if (j.Contains("\"caustics\":"))
            {
                m.EnableKeyword("_FL_MOSS");
                foreach (var u in new[] { "uMossA", "uMossB", "uCauT", "uCauS", "uMossRamp" })
                {
                    var v = PatchVal(j, u); if (v == null) continue;
                    m.SetVector(u, new Vector4(v[0], v[1], v.Length > 2 ? v[2] : 0, v.Length > 3 ? v[3] : 0));
                }
                var c = PatchVal(j, "uMossCover"); if (c != null) m.SetFloat(TerrainViewIds.uMossCover, c[0]);
            }
            if (Landmarks) LandmarkMat(m, j);
            arr[index] = m; _mats.Add(m);
            return m;
        }

        // landmarks: maps with their uv matrices, the contact AO, scene fog, no curvature, unifyMaterial under Firewatch
        void LandmarkMat(Material m, string j)
        {
            m.SetFloat(TerrainViewIds._SceneFog, 1); m.SetFloat(TerrainViewIds._Curve, 0); m.SetFloat(TerrainViewIds._FwLandmark, 1);
            m.SetFloat(TerrainViewIds.uLightScale, 1);   // the pines: patchConiferLight only (no FS_LIGHTSCALE, haze or terrain fog)
            void Map(string key, string tex, string r0, string r1)
            {
                var v = PatchVal(j, key); if (v == null || v.Length < 10) return;
                m.SetTexture(tex, Tex((int)v[0]));
                m.SetVector(r0, new Vector4(v[1], v[4], v[7], 0));   // three's column-major uvTransform rows
                m.SetVector(r1, new Vector4(v[2], v[5], v[8], 0));
            }
            Map("map", "_Map", "_MapUv0", "_MapUv1");
            Map("emissiveMap", "_EmissiveMap", "_EmUv0", "_EmUv1");
            Map("roughnessMap", "_RMMap", "_RmUv0", "_RmUv1");   // metalnessMap is the same rm texture (landmarks.js rmMaps)
            var ao = PatchVal(j, "tex");
            if (ao != null && j.Contains("\"contactAO\""))
            {
                m.SetTexture(TerrainViewIds._AOTex, Tex((int)ao[0]));
                var box = PatchVal(j, "box"); if (box != null) m.SetVector(TerrainViewIds._AOBox, new Vector4(box[0], box[1], box[2], box[3]));
                var dr = PatchVal(j, "direct"); if (dr != null) m.SetFloat(TerrainViewIds._AODirect, dr[0]);
            }
        }

        /// <summary>A number or array from the material's bake JSON (its patch uniforms, sway); null when absent.</summary>
        static float[] PatchVal(string json, string name)
        {
            var mt = System.Text.RegularExpressions.Regex.Match(json, "\"" + name + "\":(\\[[^\\]]*\\]|-?[0-9.eE+-]+)");
            if (!mt.Success) return null;
            var parts = mt.Groups[1].Value.Trim('[', ']').Split(',');
            var f = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++) f[i] = float.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
            return f;
        }

        /// <summary>terrain.js applyMode + app.js setTimeOfDay: ground / tree colour tint (night 0.8, 0.9, 1.05; day
        /// white); the tree's haze / fog / light-scale uniforms per mode (TerrainLookData, atmosphere.js's fog by day).
        /// Underwater materials are not patchMaterial'd: no tint, no light scale.</summary>
        void ApplyMode()
        {
            _appliedDay = day;
            var table = day ? TerrainLookData.GroundDay : TerrainLookData.GroundNight;
            for (int i = 0; i < Bake.Materials.Count; i++)
            {
                var info = Bake.Materials[i];
                bool tinted = info.key != null && info.key.StartsWith("cda-terrain-");
                var c = tinted ? (day ? new Color(1, 1, 1) : new Color(0.8f, 0.9f, 1.05f)) : new Color(info.color[0], info.color[1], info.color[2]);
                foreach (var m in new[] { _plain[i], _inst[i] })
                {
                    if (m == null) continue;
                    m.SetVector(TerrainViewIds._BaseColor, new Vector4(c.r, c.g, c.b, 1));   // linear already: SetColor would linearise again
                    m.SetFloat(TerrainViewIds._LightScale, 1f);
                    if (Landmarks)
                    {   // applyMode: window / lamp emissive intensity by mode
                        var em = PatchVal(info.json, "emissive");
                        var ei = PatchVal(info.json, day ? "emissiveIntensity" : "emissiveIntensityNight");
                        float k = ei != null ? ei[0] : 0;
                        m.SetVector(TerrainViewIds._Emissive, em != null ? new Vector4(em[0] * k, em[1] * k, em[2] * k, 0) : Vector4.zero);
                    }
                    if (!tinted) continue;
                    foreach (var e in table)
                    {
                        if (e.Kind == EnvLookData.K.Float) m.SetFloat(e.Name, e.V[0]);
                        else if (e.Kind == EnvLookData.K.Vector) m.SetVector(e.Name, new Vector4(e.V[0], e.V[1], e.V[2], e.V[3]));
                    }
                    if (day)
                    {
                        var fc = EnvLookData.AtmFogColor;
                        m.SetVector(TerrainViewIds.uFogColor, new Vector4(fc[0], fc[1], fc[2], 0));
                        m.SetFloat(TerrainViewIds.uFogDensity, EnvLookData.AtmFogDensity);
                        var fw = environment != null ? environment.Firewatch : null;
                        if (fw != null && fw.TerrainDayFog(out var fwc, out var fwd)) { m.SetVector(TerrainViewIds.uFogColor, fwc); m.SetFloat(TerrainViewIds.uFogDensity, fwd); }
                    }
                }
            }
        }

        void Update()
        {
            if (!_built) return;
            day = EnvironmentView.LightsDay(environment, day);   // before the glows draw this frame
            if (Landmarks) UpdateLandmarks();
            if (environment != null)
            {
                day = EnvironmentView.LightsDay(environment, day);   // the physical sun owns the shore lights and glows (on below -4 deg)
                if (environment.WaterMaterial != null)
                {
                    var md = environment.WaterMaterial.GetVector(TerrainViewIds.uMoonDir);   // env's moon / sun direction (web frame)
                    var sun = new Vector4(md.x, md.y, md.z, 0).normalized;
                    foreach (var m in _mats) { m.SetVector(TerrainViewIds.uTreeSun, sun); m.SetVector(TerrainViewIds.uFogSunDir, sun); }
                }
            }
            if (_appliedDay != day) ApplyMode();
            if (!day && _lightsMat != null)   // applyMode: lightsPoints.visible = night
            {
                foreach (var e in TerrainLookData.GroundNight) if (e.Name == "uHazeDensity") _lightsMat.SetFloat(TerrainViewIds.uHazeDensity, e.V[0]);   // shares U.uHazeDensity
                var lp = new RenderParams(_lightsMat) { worldBounds = _lightBounds, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderPrimitives(lp, MeshTopology.Triangles, _lightCount * 6);
            }
            var lodCam = Camera.main; var lodPos = lodCam != null ? lodCam.transform.position : Vector3.zero;
            if (!Landmarks) TreesLod0 = TreesLod1 = TreesFar = TreesLib = 0;
            TreesLib = 0; int bi = 0;
            foreach (var b in _batches)
            {
                bi++;
                if ((b.nightOnly && day) || b.hidden) continue;
                if (b.libParts != null) { if (!b.libReg) RegisterLibraryTrees(b, bi); if (b.libNear) { TreesLib += b.count; continue; } }   // the library's trees stand in for this tile
                var rp = new RenderParams(b.mat) { worldBounds = b.bounds, matProps = b.mpb, shadowCastingMode = b.cast, receiveShadows = b.receive, layer = b.layer };
                var mesh = b.mesh;
                if (b.lod0 != null && lodCam != null)   // ConiferKit's trees by the tile's distance from the camera
                {
                    float d2 = b.bounds.SqrDistance(lodPos);
                    foreach (var f in LodFocus) d2 = Mathf.Min(d2, b.bounds.SqrDistance(f));
                    mesh = d2 < TreeLod0 * TreeLod0 ? b.lod0 : d2 < TreeLod1 * TreeLod1 ? b.lod1 : b.mesh;
                    if (mesh == b.lod0) TreesLod0 += b.count; else if (mesh == b.lod1) TreesLod1 += b.count; else TreesFar += b.count;
                }
                Graphics.RenderMeshPrimitives(rp, mesh, 0, b.count);
            }
        }

        // landmarks.js update(): props past hideBeyond (horizontal, from the bounding sphere's edge) hidden; applyMode:
        // the glows and the accent lights by night
        void UpdateLandmarks()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                var cp = cam.transform.position;
                float Dist(Vector3 c, float r) => new Vector2(cp.x - c.x, cp.z - c.z).magnitude - r;
                foreach (var b in _batches) b.hidden = b.hideBeyond > 0 && Dist(b.bsCentre, b.bsRadius) >= b.hideBeyond;
                foreach (var u in _culled) u.r.enabled = !(u.nightOnly && day) && !(u.hideBeyond > 0 && Dist(u.c, u.radius) >= u.hideBeyond);
            }
            foreach (var (l, dI, nI) in _accents) { l.intensity = day ? dI : nI; l.enabled = l.intensity > 0; }
            if (!day && _glowMat != null && _glowCount > 0)
            {
                var gp = new RenderParams(_glowMat) { worldBounds = _glowBounds, layer = gameObject.layer, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                Graphics.RenderPrimitives(gp, MeshTopology.Triangles, _glowCount * 6);
            }
        }

        void OnDestroy()
        {
            Live.Remove(this);
            if (_glows != null) Destroy(_glows);
            foreach (var t in _texs) Destroy(t);
            foreach (var b in _batches) { if (b.m != null) Destroy(b.m); if (b.c != null) Destroy(b.c); if (b.k != null) Destroy(b.k); }
            if (_lights != null) Destroy(_lights);
            foreach (var m in _mats) Destroy(m);
            foreach (var m in _meshes) Destroy(m);
        }
    }
    // cached shader property IDs: string-keyed Material.Set* hashes the name on every call
    internal static class TerrainViewIds
    {
        public static readonly int _AOBox = Shader.PropertyToID("_AOBox");
        public static readonly int _AODirect = Shader.PropertyToID("_AODirect");
        public static readonly int _AOTex = Shader.PropertyToID("_AOTex");
        public static readonly int _BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int _Cull = Shader.PropertyToID("_Cull");
        public static readonly int _Curve = Shader.PropertyToID("_Curve");
        public static readonly int _Emissive = Shader.PropertyToID("_Emissive");
        public static readonly int _EnvIntensity = Shader.PropertyToID("_EnvIntensity");
        public static readonly int _FlGlows = Shader.PropertyToID("_FlGlows");
        public static readonly int _FlLights = Shader.PropertyToID("_FlLights");
        public static readonly int _Flat = Shader.PropertyToID("_Flat");
        public static readonly int _FwLandmark = Shader.PropertyToID("_FwLandmark");
        public static readonly int _Instanced = Shader.PropertyToID("_Instanced");
        public static readonly int _LightScale = Shader.PropertyToID("_LightScale");
        public static readonly int _Map = Shader.PropertyToID("_Map");
        public static readonly int _Metalness = Shader.PropertyToID("_Metalness");
        public static readonly int _Roughness = Shader.PropertyToID("_Roughness");
        public static readonly int _SceneFog = Shader.PropertyToID("_SceneFog");
        public static readonly int _Size = Shader.PropertyToID("_Size");
        public static readonly int _Sway = Shader.PropertyToID("_Sway");
        public static readonly int _VertexColors = Shader.PropertyToID("_VertexColors");
        public static readonly int uFogColor = Shader.PropertyToID("uFogColor");
        public static readonly int uFogDensity = Shader.PropertyToID("uFogDensity");
        public static readonly int uFogSunDir = Shader.PropertyToID("uFogSunDir");
        public static readonly int uHazeDensity = Shader.PropertyToID("uHazeDensity");
        public static readonly int uIntensity = Shader.PropertyToID("uIntensity");
        public static readonly int uLightScale = Shader.PropertyToID("uLightScale");
        public static readonly int uMoonDir = Shader.PropertyToID("uMoonDir");
        public static readonly int uMossCover = Shader.PropertyToID("uMossCover");
        public static readonly int uTreeSun = Shader.PropertyToID("uTreeSun");
        public static readonly int uTreeWrap = Shader.PropertyToID("uTreeWrap");
    }
}
