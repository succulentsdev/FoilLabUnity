// GlbBoatView.cs — the add-boat pipeline's .glb hulls standing in for a class boat's procedural hull (phase 7b), as boat.js's
// boatAssetLoader.attachClassHulls does: for the sim's class, load assets/models/boats/<slug>/model.glb, hide the class meshes the manifest
// says it replaces (none listed = the meshes named hull*), and set the glb on the class model with its origin raised to the manifest's waterline
// (BOAT_CLASSES hull.glbWaterlineY, else spec.waterlineOffsetY). The manifest is Data/Baked/boat/glb-boats.json (unity/tools/extract_boat_manifest.mjs).
// The .glb files are not baked: put assets/models/boats (copy or symlink) at Assets/StreamingAssets/boats. Loading needs the glTFast package
// (and Draco for Unity); without it this does nothing and the procedural hull stays (the web's "no manifest = nothing changes"). The glb's
// materials are swapped for FoilLab/BoatLit (base colour, texture, roughness, metalness).
// glTFast flips X to go right-handed -> left-handed, so the glb root is turned 180 degrees about y to land in the sim's mirrored-z frame (an
// assumption: check it on the first load). Not yet: the glb's foil arms / boards / rudders driven in place of the class model's drawn foils
// (classBoats.js glbFoils), the livery map, per-material overrides (entry.materials), nor the underwater tint and refraction.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace FoilLab
{
    public sealed class GlbBoatView : MonoBehaviour
    {
        /// <summary>Set by FoilLab.Glb (glTFast) at startup: load the .glb at an absolute path under a parent; true on success.</summary>
        public static Func<string, Transform, Task<bool>> Loader;

        [SerializeField] TextAsset manifest;   // Data/Baked/boat/glb-boats.json
        [SerializeField] SimRunner runner;
        [SerializeField] ClassBoatView classView;
        [SerializeField] Shader boatShader;
        [Tooltip("Folder under StreamingAssets holding <slug>/model.glb (the repo's assets/models/boats)")] [SerializeField] string streamingFolder = "boats";

        [Serializable] sealed class Pivot { public string name; public float[] p; }
        [Serializable] sealed class Entry { public string slug, name, classId, model; public string[] replace; public float waterlineY; public Pivot[] pivots; }
        [Serializable] sealed class Manifest { public Entry[] boats; }

        readonly Dictionary<string, GameObject> _loaded = new Dictionary<string, GameObject>();
        readonly HashSet<string> _loading = new HashSet<string>(), _failed = new HashSet<string>();
        readonly List<Material> _mats = new List<Material>();
        Manifest _man;

        void OnEnable() { if (runner != null) runner.Rebuilt += Refresh; if (classView != null) classView.ModelReleased += Forget; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Refresh; if (classView != null) classView.ModelReleased -= Forget; }

        /// <summary>ClassBoatView released a class's model (and the glb hung on it): load it afresh next time that class is shown.</summary>
        void Forget(string classId)
        {
            if (_man?.boats == null) return;
            foreach (var b in _man.boats) if (b.classId == classId) _loaded.Remove(b.slug);
        }
        void Awake() { if (manifest != null) _man = JsonUtility.FromJson<Manifest>(manifest.text); }
        void Start() { if (!FoilLabLaunch.DeferWorldForMenu) Refresh(); }
        void OnDestroy() { foreach (var m in _mats) if (m != null) Destroy(m); }

        async void Refresh()
        {
            await Task.Yield();   // let ClassBoatView's own Refresh show its model first
            if (_man?.boats == null || runner == null || runner.Sim == null || classView == null) return;
            string cls = runner.Sim.Boat.Id;
            Entry e = null; foreach (var b in _man.boats) if (b.classId == cls) { e = b; break; }
            if (e == null || _loaded.ContainsKey(e.slug) || _failed.Contains(e.slug) || !_loading.Add(e.slug)) return;
            try
            {
                if (Loader == null) { Debug.Log("GlbBoatView: glTFast is not installed; keeping the procedural " + cls + " hull"); _failed.Add(e.slug); return; }
                // Hobie 14 has no class bake: its baked hull lives on BoatBakeView's root, posed the same way.
                var bakeView = cls == "hobie" ? GetComponent<BoatBakeView>() ?? FindFirstObjectByType<BoatBakeView>() : null;
                var root = bakeView != null ? bakeView.Root : classView.ActiveRoot;
                if (root == null || (bakeView == null && root.name != cls)) return;   // that class's model is not shown: keep the stand-in
#if UNITY_WEBGL && !UNITY_EDITOR
                string path = $"{Application.streamingAssetsPath.TrimEnd('/')}/{streamingFolder}/{e.slug}/model.glb";
#else
                string path = Path.Combine(Application.streamingAssetsPath, streamingFolder, e.slug, "model.glb");
#endif
                var holder = new GameObject("glb-" + e.slug); holder.transform.SetParent(root, false);
                holder.SetActive(false);
                if (!await Loader(path, holder.transform)) { Debug.LogWarning("GlbBoatView: could not load " + path); Destroy(holder); _failed.Add(e.slug); return; }
                if (this == null) return;
                if (bakeView != null) bakeView.HideMeshes(e.replace); else classView.HideMeshes(e.replace);
                holder.transform.localPosition = new Vector3(0, e.waterlineY, 0);   // class frame: keel line at y 0, the glb's waterline at its y 0
                holder.transform.localRotation = Quaternion.Euler(0, 180, 0);
                SwapMaterials(holder, cls == "hobie16"); HideGlbSpars(holder.transform); SmallPartShadows.Apply(holder.transform);
                GlbHardwareDriver.Attach(holder, runner, cls);
                holder.SetActive(runner.Sim.Boat.Id == cls);
                _loaded[e.slug] = holder;
                if (holder.activeSelf && bakeView == null) classView.GlbLoaded();
            }
            catch (Exception ex) { Debug.LogWarning("GlbBoatView: " + e.slug + ": " + ex.Message); _failed.Add(e.slug); }
            finally { _loading.Remove(e.slug); }
        }

        /// <summary>The menu's fleet row: load a class's glb onto a model copy (hiding the baked parts it replaces); false if it has none.</summary>
        public async Task<bool> LoadOnto(string classId, Transform root, FoilLab.Sim.FoilSim aiSim = null)
        {
            if (_man == null && manifest != null) _man = JsonUtility.FromJson<Manifest>(manifest.text);
            if (_man?.boats == null || Loader == null || root == null) return false;
            Entry e = null; foreach (var b in _man.boats) if (b.classId == classId) { e = b; break; }
            if (e == null) return false;
            string path = Path.Combine(Application.streamingAssetsPath, streamingFolder, e.slug, "model.glb");
            var holder = new GameObject("glb-" + e.slug); holder.transform.SetParent(root, false); holder.SetActive(false);
            try
            {
                if (!await Loader(path, holder.transform)) { if (holder != null) Destroy(holder); return false; }
            }
            catch (Exception ex) { Debug.LogWarning("GlbBoatView: fleet " + e.slug + ": " + ex.Message); if (holder != null) Destroy(holder); return false; }
            if (this == null || root == null) return false;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.IsChildOf(holder.transform)) continue;
                var n = r.gameObject.name;
                if (e.replace != null && e.replace.Length > 0 ? Array.IndexOf(e.replace, n) >= 0 : n.StartsWith("hull")) r.enabled = false;
            }
            holder.transform.localPosition = new Vector3(0, e.waterlineY, 0);
            holder.transform.localRotation = Quaternion.Euler(0, 180, 0);
            SwapMaterials(holder, classId == "hobie16"); HideGlbSpars(holder.transform); SmallPartShadows.Apply(holder.transform);
            HideCopyRig(root, holder.transform);
            if (aiSim != null)
            {   // an AI boat: the glb's own rudders, tiller and furler turn with that boat's sim, and the bake's static blades at the stocks go
                GlbHardwareDriver.Attach(holder, null, classId, aiSim);
                var stocks = new System.Collections.Generic.List<Vector3>();
                foreach (var t in holder.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Pivot_Rudder" || t.name == "Pivot_Rudder_Port" || t.name == "Pivot_Rudder_Stbd") stocks.Add(root.InverseTransformPoint(t.position));
                if (stocks.Count > 0)
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (r.transform.IsChildOf(holder.transform) || !r.enabled) continue;
                        var b = r.bounds; if (b.size.magnitude > 1.5f) continue;
                        var c = root.InverseTransformPoint(b.center);
                        foreach (var p in stocks) if (Mathf.Abs(c.x - p.x) < 0.3f && Mathf.Abs(c.z - p.z) < 0.3f) { r.enabled = false; break; }
                    }
            }
            holder.SetActive(true);
            return true;
        }

        /// <summary>A model copy (menu fleet row, AI boat) of a class whose glb ships its own rig (GlbMainsail): the copy still carries the bake's rig at rest
        /// (no track info to find it by), so hide its renderers that are long in any axis: at least 35% of the glb mast's height (mast, boom, sails, stays).</summary>
        static void HideCopyRig(Transform root, Transform glb)
        {
            bool ships = false; float mastH = 0f;
            foreach (var t in glb.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "GlbMainsail") ships = true;
                else if (t.name == "GlbMast") mastH = Mathf.Max(mastH, ClassBoatView.RootExtent(root, t.GetComponentsInChildren<Renderer>(true)).y);
            }
            if (!ships || mastH < 1f) return;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.IsChildOf(glb) || !r.enabled) continue;
                var e = ClassBoatView.RootExtent(root, new[] { r });
                if (Mathf.Max(e.x, Mathf.Max(e.y, e.z)) >= 0.35f * mastH) r.enabled = false;
            }
        }

        /// <summary>Some glbs (ILCA, 49er, AC75, Gitana 17, Corsair F27) carry their own static Mast and Boom, but the class bake already has an
        /// animated mast, boom and sails: with both drawn the boat shows two masts. The bake's rig stays (it swings with the sheet); the glb's twin is hidden.</summary>
        static void HideGlbSpars(Transform glb)
        {
            bool imoca = false;
            foreach (var t in glb.GetComponentsInChildren<Transform>(true)) if (t.name == "IMOCA60") imoca = true;
            foreach (var t in glb.GetComponentsInChildren<Transform>(true))
                if (t.name == "Mast" || t.name == "Boom")
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                else if (imoca && (t.name == "Pivot_Mast" || t.name == "Pivot_Boom"))   // the IMOCA glb names its spar nodes this way; only the node's own mesh, so the rigging parented under the mast stays
                    foreach (var r in t.GetComponents<Renderer>()) r.enabled = false;
        }

        /// <summary>Clear acrylic and lit screens (the AC40 cockpit): BoatLit has no alpha of its own, so these two switch on its glass blend / map emission by material name.</summary>
        static void SpecialSurface(Material m, string name)
        {
            if (name.IndexOf("AcrylicGlass", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                m.SetVector("_BaseColor", new Vector4(0.012f, 0.016f, 0.02f, 1));
                m.SetFloat("_Roughness", 0.04f); m.SetFloat("_Metalness", 0f);
                m.SetVector("_Glass", new Vector4(1, 0.06f, 0.85f, 0));
                m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 10); m.SetFloat("_ZWrite", 0);   // One, OneMinusSrcAlpha
                m.renderQueue = 3000;
            }
            else if (name.IndexOf("TelemetryScreen", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                m.SetFloat("_EmitBase", 1);
                m.SetColor("_EmissionColor", new Color(1.1f, 1.1f, 1.1f, 1));
                m.SetFloat("_Roughness", 0.2f); m.SetFloat("_Metalness", 0f);
            }
        }

        void SwapMaterials(GameObject go, bool liveHobieHull = false)
        {
            var sh = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
            var cache = new Dictionary<Material, Material>();
            Material fallback = null;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var src = r.sharedMaterials; var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    var s = src[i];
                    if (s == null)
                    {
                        if (fallback == null) { fallback = new Material(sh) { name = "glb-fallback" }; _mats.Add(fallback); }
                        dst[i] = fallback;
                        continue;
                    }
                    if (!cache.TryGetValue(s, out var m))
                    {
                        m = new Material(sh) { name = s.name };
                        // glTFast's shader-graph materials use glTF names (baseColorFactor/baseColorTexture/...), the built-in ones _BaseColor/_Color etc.
                        var c = s.HasProperty("baseColorFactor") ? s.GetColor("baseColorFactor") : s.HasProperty("_BaseColor") ? s.GetColor("_BaseColor") : s.HasProperty("_Color") ? s.GetColor("_Color") : Color.white;
                        m.SetVector("_BaseColor", new Vector4(c.r, c.g, c.b, 1));
                        var tex = s.HasProperty("baseColorTexture") ? s.GetTexture("baseColorTexture") : s.HasProperty("_BaseMap") ? s.GetTexture("_BaseMap") : s.mainTexture;
                        if (tex != null)
                        {
                            m.SetTexture("_BaseMap", tex);
                            if (s.HasProperty("baseColorTexture_ST")) { var st = s.GetVector("baseColorTexture_ST"); m.SetVector("_BaseMap_ST", st); }   // KHR_texture_transform: (scale xy, offset zw)
                        }
                        m.SetFloat("_Metalness", s.HasProperty("metallicFactor") ? s.GetFloat("metallicFactor") : s.HasProperty("_Metallic") ? s.GetFloat("_Metallic") : 0f);
                        m.SetFloat("_Roughness", s.HasProperty("roughnessFactor") ? s.GetFloat("roughnessFactor") : s.HasProperty("_Smoothness") ? 1f - s.GetFloat("_Smoothness") : 0.5f);
                        m.SetFloat("_EnvIntensity", 1);
                        SpecialSurface(m, s.name);
                        if (liveHobieHull && s.name == "Livery_Hull") m.SetFloat("_LiveHullWet", 1);
                        _mats.Add(m); cache[s] = m;
                    }
                    dst[i] = m;
                }
                r.sharedMaterials = dst;
            }
            BoatMaterialDetails.ApplyTo(go.transform);   // by the glb's material names (Docs/HDRP_BOAT_MATERIALS.md)
        }
    }

    /// <summary>Boat parts too small to throw a visible shadow (cleats, blocks, bolts, bezels, LEDs) skip the shadow passes: each caster
    /// is drawn again into every cascade that covers the boat. Size is the mesh's bounds at world scale, so it also works on objects
    /// that are still inactive. Hull, spars, sails and crew are far above the cutoff.</summary>
    public static class SmallPartShadows
    {
        public const float MaxDiagonal = 0.15f;   // metres

        public static bool IsSmall(Mesh mesh, Transform t) => mesh != null && Vector3.Scale(mesh.bounds.size, t.lossyScale).magnitude < MaxDiagonal;

        /// <summary>On for a part at or above the cutoff, Off below it.</summary>
        public static UnityEngine.Rendering.ShadowCastingMode For(Mesh mesh, Transform t) =>
            IsSmall(mesh, t) ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;

        /// <summary>Turn shadow casting off on every small mesh under root (a loaded glb).</summary>
        public static void Apply(Transform root)
        {
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (IsSmall(mf.sharedMesh, mf.transform) && mf.TryGetComponent<MeshRenderer>(out var r)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
