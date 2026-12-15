// BotdPropImporter.cs — turns the locally imported "Book of the Dead: Environment" prefabs (Assets/ThirdParty/BotD, Asset Store EULA, git-ignored)
// into a second VenuePropLibrary (Resources/BotdPropLibrary) that PropInstancer draws GPU-instanced next to the main library.
//   Meshes: every LOD's renderers are baked into the prefab root's space (the BotD roots sit at y~105 with a yaw), merged per material, normalized
//     (conifers / snags: unit height, trunk at the origin; rocks / logs: metres, bottom centre) and saved Read/Write off under ThirdParty/BotD/_FoilLab.
//   Materials: FoilLab-owned copies of the BotD ones (instancing on, wind off, tessellation -> plain BotD lit, foliage on the FoilLab diffusion profile).
// Run from FoilLab > Venue Props > Import Book of the Dead, or batch: -executeMethod FoilLab.BotdPropImporter.ImportBatch. A no-op when BotD is absent.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public static class BotdPropImporter
    {
        public const string Root = "Assets/ThirdParty/BotD", Out = Root + "/_FoilLab", LibPath = Out + "/Resources/BotdPropLibrary.asset";
        const string Veg = "Art/Environment/Vegetation/Trees/", Pines = Veg + "Pines/", Quixel = "Art/Environment/_ExternalContent/Quixel/Megascans/", Cliffs = "Art/Environment/Cliffs/";
        static readonly string[] Pnw = { "cda", "tahoe", "hoodriver", "r2ak" };

        sealed class BSpec
        {
            public string Id, Prefab; public VenuePropKind Kind; public float Sink; public float FarTo = 1500f; public float MaxHeight;
            public BSpec(string id, string prefab, VenuePropKind kind, float sink = 0f, float farTo = 1500f) { Id = id; Prefab = prefab; Kind = kind; Sink = sink; FarTo = farTo; }
        }

        const VenuePropKind C = VenuePropKind.Conifer, R = VenuePropKind.Rock, L = VenuePropKind.Log, Sn = VenuePropKind.Snag;

        static List<BSpec> Specs() => new List<BSpec>
        {
            // conifers (unit height). Non-baked prefab where it exists (no wind data), else the _baked_hierarchy one with the same geometry.
            new BSpec("botd_pine_002_l", Pines + "Pine_002_new/Pine_002_L_baked_hierarchy", C),
            new BSpec("botd_pine_002_xxl", Pines + "Pine_002_new/Pine_002_XXL_baked_hierarchy", C),
            new BSpec("botd_pine_002_m", Pines + "Pine_002_new/Pine_002_M_baked_hierarchy", C),
            new BSpec("botd_pine_002_s2", Pines + "Pine_002_new/Pine_002_S2_baked_hierarchy", C),
            new BSpec("botd_pine_002_m2", Pines + "Pine_002_new/Pine_002_M2_baked_hierarchy", C, 0f, 120f),
            new BSpec("botd_pine_002_m3", Pines + "Pine_002_new/Pine_002_M3_baked_hierarchy", C, 0f, 120f),
            new BSpec("botd_pine_004_1", Pines + "Pine_004_new/pine_004_1_baked_hierarchy", C),
            new BSpec("botd_pine_004_2", Pines + "Pine_004_new/pine_004_2", C, 0f, 120f),
            new BSpec("botd_pine_004_3", Pines + "Pine_004_new/pine_004_3", C),
            new BSpec("botd_pine_004_4", Pines + "Pine_004_new/pine_004_4_baked_hierarchy", C),
            new BSpec("botd_pine_004_5", Pines + "Pine_004_new/pine_004_5_baked_hierarchy", C),
            new BSpec("botd_pine_004_6", Pines + "Pine_004_new/pine_004_6_baked_hierarchy", C),
            new BSpec("botd_pine_004_young", Pines + "Pine_004_new/pine_004_3_0", C, 0f, 120f),
            new BSpec("botd_pine_clump_1a", Pines + "Pine_004_new/pine_004_clump01_A_baked_hierarchy", C),
            new BSpec("botd_pine_clump_1b", Pines + "Pine_004_new/pine_004_clump01_B_baked_hierarchy", C),
            new BSpec("botd_pine_clump_2a", Pines + "Pine_004_new/pine_004_clump02_A_baked_hierarchy", C),
            new BSpec("botd_pine_clump_2b", Pines + "Pine_004_new/pine_004_clump02_B_baked_hierarchy", C),
            new BSpec("botd_pine_clump_2c", Pines + "Pine_004_new/pine_004_clump02_C_baked_hierarchy", C),
            new BSpec("botd_pine_005_1", Pines + "Pine_005/Pine_005_01", C),
            new BSpec("botd_pine_005_2", Pines + "Pine_005/Pine_005_02", C),
            new BSpec("botd_pine_007", Pines + "Pine_007/pine_007_01", C),
            new BSpec("botd_sapling_1", Pines + "Pine_006/pine_006_01", C, 0f, 400f),
            new BSpec("botd_sapling_2", Pines + "Pine_006/pine_006_02", C, 0f, 400f),
            new BSpec("botd_sapling_3", Pines + "Pine_006/pine_006_03", C, 0f, 400f),
            new BSpec("botd_sapling_4", Pines + "Pine_006/pine_006_04", C, 0f, 400f),
            new BSpec("botd_snag_02", Pines + "PineDead_001/PineDead_02", Sn, 0f, 120f),
            new BSpec("botd_snag_03", Pines + "PineDead_001/PineDead_03", Sn, 0f, 120f),
            // stumps, logs, branches (metres, bottom centre)
            new BSpec("botd_stump", Veg + "Generic_Stump/Stump_04/Stump_04", L, 0.08f, 300f),
            new BSpec("botd_stump_base", Veg + "Generic_Stump/Stump_04/Stump_04_Base", L, 0.1f, 300f),
            new BSpec("botd_fallen_tree", Quixel + "Wood/Wood_Log_qdhxa/Wood_Log_qdhxa_Prefab", L, 0.1f, 500f),
            new BSpec("botd_log_long", Quixel + "Wood/Wood_Log_rfixH/Aset_wood_log_M_rfixH_prefab", L, 0.1f, 400f),
            new BSpec("botd_log_mid", Quixel + "Wood/Wood_Log_rhfdj/Wood_Log_rhfdj", L, 0.1f, 400f),
            new BSpec("botd_log_short", Quixel + "Wood/Wood_Log_rfgxx/wood_log_M_rfgxx_Prefab", L, 0.08f, 300f),
            new BSpec("botd_branch", Quixel + "Wood/Wood_Branch_pjxuR/Wood_Branch_pjxuR_Prefab", L, 0f, 120f),
            // rocks
            new BSpec("botd_granite_m", Quixel + "Rocks/Rock_Granite_rgAsy/Aset_rock_granite_M_rgAsy", R, 0.3f),
            new BSpec("botd_granite_l", Quixel + "Rocks/Rock_Granite_rcCwC/Rock_Granite_rcCwC_Prefab", R, 0.35f),
            new BSpec("botd_slab", Quixel + "Rocks/Rock_Granite_reFto/Rock_Granite_reFto_brighter", R, 0.4f, 800f),
            new BSpec("botd_flatrock", Cliffs + "FlatRock_01/FlatRock_01", R, 0.2f, 800f),
            new BSpec("botd_ledge", Cliffs + "Rock_06/Rock_06", R, 0.25f, 800f),
            new BSpec("botd_boulder", Cliffs + "RockSlussen_01/RockSlussen_01", R, 0.3f, 800f),
            new BSpec("botd_cliff", Cliffs + "Rock_31/Rock_31_B", R, 0.2f),
        };

        static bool UnitHeight(VenuePropKind k) => k == VenuePropKind.Conifer || k == VenuePropKind.Snag;

        [MenuItem("FoilLab/Venue Props/Import Book of the Dead")]
        public static void ImportMenu() => Import();

        public static void ImportBatch()
        {
            int code = 0;
            try { Import(); } catch (Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        public static void Import()
        {
            if (!AssetDatabase.IsValidFolder(Root)) { Debug.Log("BotdPropImporter: BotD not found under " + Root + " (local Asset Store content), nothing to do"); return; }
            var t0 = DateTime.Now;
            foreach (var d in new[] { Out, Out + "/Resources", Out + "/Meshes", Out + "/Materials" }) EnsureFolder(d);
            var mats = new Dictionary<Material, Material>(); var props = new List<VenuePropLibrary.Prop>(); var report = new System.Text.StringBuilder("# Book of the Dead import\n\n| id | LOD tris (max m) | size (m) | note |\n|---|---|---|---|\n");
            foreach (var s in Specs())
            {
                try { var p = ImportProp(s, mats, report); if (p != null) props.Add(p); }
                catch (Exception e) { Debug.LogWarning($"BotdPropImporter: {s.Id} skipped: {e.Message}"); report.Append($"| {s.Id} | | | SKIPPED: {e.Message} |\n"); }
            }
            var lib = AssetDatabase.LoadAssetAtPath<VenuePropLibrary>(LibPath);
            if (lib == null) { lib = ScriptableObject.CreateInstance<VenuePropLibrary>(); AssetDatabase.CreateAsset(lib, LibPath); }
            lib.Props = props.ToArray(); EditorUtility.SetDirty(lib);
            File.WriteAllText(Out + "/IMPORT_REPORT.md", report.ToString());
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log($"BotdPropImporter: {props.Count} props, {mats.Count} materials in {(DateTime.Now - t0).TotalSeconds:F0} s");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ---- one prop ---------------------------------------------------------------------------------------------------------------------

        static VenuePropLibrary.Prop ImportProp(BSpec s, Dictionary<Material, Material> matMap, System.Text.StringBuilder report)
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{s.Prefab}.prefab");
            if (root == null) throw new Exception("prefab not found: " + s.Prefab);
            var lg = root.GetComponentInChildren<LODGroup>(); if (lg == null) throw new Exception("no LODGroup");
            var lods = lg.GetLODs(); var w2l = Matrix4x4.Translate(-root.transform.position);   // undo the root's scene offset only: its rotation (rocks and logs are authored lying down) and scale are part of the prop
            float lgSize = lg.size * Mathf.Max(root.transform.lossyScale.x, root.transform.lossyScale.y, root.transform.lossyScale.z);
            var lodRenderers = lods.Select(l => l.renderers.OfType<MeshRenderer>().Where(r => r != null && r.GetComponent<MeshFilter>()?.sharedMesh != null).ToArray()).ToList();
            lodRenderers.RemoveAll(a => a.Length == 0);
            if (lodRenderers.Count == 0) throw new Exception("no meshes");
            var b0 = RootBounds(lodRenderers[0], w2l);
            if (b0.size.y < 0.05f) throw new Exception("degenerate bounds");
            bool unit = UnitHeight(s.Kind);
            // unit height: scale to 1, trunk (the root's xz) at the origin, base at y 0; metres: bottom centre
            Matrix4x4 N = unit ? Matrix4x4.Scale(Vector3.one / b0.size.y) * Matrix4x4.Translate(new Vector3(0, -b0.min.y, 0))
                               : Matrix4x4.Translate(new Vector3(-b0.center.x, -b0.min.y, -b0.center.z));
            float unitScale = unit ? 1f / b0.size.y : 1f;
            var prop = new VenuePropLibrary.Prop { Id = s.Id, Kind = s.Kind, Venues = Pnw, Height = b0.size.y, Length = b0.size.z, Beam = b0.size.x, Embed = s.Sink * b0.size.y,
                Credit = "Book of the Dead: Environment (Unity Technologies, Asset Store EULA)" + (s.Prefab.Contains("Quixel") ? "; Quixel Megascans" : "") };
            var outLods = new List<VenuePropLibrary.Lod>(); float prev = 0f; string note = "";
            for (int i = 0; i < lodRenderers.Count; i++)
            {
                var rs = lodRenderers[i];
                var mesh = Bake(rs, N * w2l, s.Id + "_LOD" + i, matMap, out var lodMats);
                int tris = Tris(mesh);
                bool last = i == lodRenderers.Count - 1;
                int srcIdx = Array.FindIndex(lods, l => l.renderers.Length > 0 && l.renderers.Contains(rs[0]));
                float trans = srcIdx >= 0 ? lods[srcIdx].screenRelativeTransitionHeight : 0.01f;
                float d = lgSize / (2f * Mathf.Max(0.005f, trans) * Mathf.Tan(30f * Mathf.Deg2Rad));
                float[] cap = unit ? new[] { 25f, 60f, 120f, 240f, 480f, 960f } : new[] { 30f, 80f, 250f, 700f, 1500f, 1500f };
                d = Mathf.Min(d, cap[Mathf.Min(i, cap.Length - 1)]);
                bool billboard = last && tris < 64;
                if (last || billboard) d = s.FarTo; else d = Mathf.Min(d, s.FarTo * 0.9f);
                if (d <= prev) d = prev + 1f; prev = d;
                var ms = SaveMesh(mesh, $"{Out}/Meshes/{s.Id}_LOD{i}.asset");
                outLods.Add(new VenuePropLibrary.Lod { Mesh = ms, Materials = lodMats, MaxDistance = d, CastShadows = !(billboard && false), Triangles = tris });
                if (billboard) note += "billboard last; ";
            }
            prop.Lods = outLods.ToArray(); prop.TintSubmeshes = unit ? FoliageSubmeshes(prop.Lods[0]) : new int[0];
            var ob = prop.Lods[0].Mesh.bounds;
            if (unit && (Mathf.Abs(ob.min.y) > 0.01f || Mathf.Abs(ob.max.y - 1f) > 0.1f)) note += $"y {ob.min.y:F2}..{ob.max.y:F2}; ";
            report.Append($"| {s.Id} | {string.Join(" / ", outLods.Select(l => $"{l.Triangles} ({l.MaxDistance:0})"))} | {prop.Beam:F1} x {prop.Height:F1} x {prop.Length:F1} | {note} |\n");
            return prop;
        }

        static int[] FoliageSubmeshes(VenuePropLibrary.Lod lod)
        {
            var l = new List<int>();
            for (int i = 0; i < lod.Materials.Length; i++) if (lod.Materials[i] != null && lod.Materials[i].shader.name.Contains("Translucent")) l.Add(i);
            return l.ToArray();
        }

        static int Tris(Mesh m) { long n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i); return (int)(n / 3); }

        static Bounds RootBounds(MeshRenderer[] rs, Matrix4x4 w2l)
        {
            bool has = false; var b = new Bounds();
            foreach (var r in rs)
            {   // real vertices (the mesh is readable in the editor): a rotated bounding box would overshoot lying logs and rocks
                var m = w2l * r.transform.localToWorldMatrix;
                foreach (var v in r.GetComponent<MeshFilter>().sharedMesh.vertices)
                {
                    var c = m.MultiplyPoint3x4(v);
                    if (!has) { b = new Bounds(c, Vector3.zero); has = true; } else b.Encapsulate(c);
                }
            }
            return b;
        }

        /// <summary>All renderers of one LOD baked through `toOut * renderer.localToWorld`, one submesh per distinct source material.</summary>
        static Mesh Bake(MeshRenderer[] rs, Matrix4x4 toOut, string name, Dictionary<Material, Material> matMap, out Material[] mats)
        {
            var groups = new Dictionary<Material, List<CombineInstance>>(); var order = new List<Material>();
            foreach (var r in rs)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var sm = r.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var src = sm[Mathf.Min(s, sm.Length - 1)]; if (src == null) continue;
                    if (!groups.TryGetValue(src, out var list)) { groups[src] = list = new List<CombineInstance>(); order.Add(src); }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = toOut * r.transform.localToWorldMatrix });
                }
            }
            var parts = new List<CombineInstance>(); var outMats = new List<Material>();
            foreach (var src in order)
            {
                var part = new Mesh { indexFormat = IndexFormat.UInt32 }; part.CombineMeshes(groups[src].ToArray(), true, true);
                parts.Add(new CombineInstance { mesh = part, subMeshIndex = 0, transform = Matrix4x4.identity }); outMats.Add(Owned(src, matMap));
            }
            var combined = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            combined.CombineMeshes(parts.ToArray(), false, false);
            combined.RecalculateBounds(); mats = outMats.ToArray();
            foreach (var p in parts) UnityEngine.Object.DestroyImmediate(p.mesh);
            return combined;
        }

        static Mesh SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);
            var so = new SerializedObject(mesh); var rw = so.FindProperty("m_IsReadable"); if (rw != null) { rw.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            EditorUtility.SetDirty(mesh); return mesh;
        }

        // ---- materials --------------------------------------------------------------------------------------------------------------------

        static Material Owned(Material src, Dictionary<Material, Material> map)
        {
            if (map.TryGetValue(src, out var m) && m != null) return m;
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(src)); string path = $"{Out}/Materials/{src.name}_{(guid.Length >= 6 ? guid.Substring(0, 6) : "x")}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
            var sh = src.shader; string sn = sh != null ? sh.name : "";
            if (sn.EndsWith("BotD_Graph_Lit_Tessellation"))
            {   // thousands of instanced trunks: no displacement
                var plain = AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/BotD/BotD_Graph_Lit.shadergraph"); if (plain != null) m.shader = plain;
            }
            else if (sh == null || sn.StartsWith("Hidden/") || ShaderUtil.ShaderHasError(sh)) m.shader = Shader.Find("HDRP/Lit");
            m.CopyPropertiesFromMaterial(src);
            m.enableInstancing = true; m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            foreach (var p in new[] { "_UseWind", "_EnableWind" }) if (m.HasProperty(p)) m.SetFloat(p, 0f);
            foreach (var k in m.shaderKeywords.Where(k => k.StartsWith("_WIND_MODE") || k.StartsWith("_ANIM_HIERARCHY") || k.Contains("TESSELLATION")).ToArray()) m.DisableKeyword(k);
            if (m.HasProperty("_MaterialID") && m.GetFloat("_MaterialID") == 5f) ConiferMaterials.SetProfile(m, ConiferMaterials.Profile());
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", Mathf.Min(m.GetFloat("_SmoothnessRemapMax"), 0.35f));
            EditorUtility.SetDirty(m); map[src] = m; return m;
        }
    }
}
