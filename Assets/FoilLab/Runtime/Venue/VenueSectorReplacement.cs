// VenueSectorReplacement.cs - opt-in production fallback layer for the Gaussian-hybrid plan (Sailborne-Gaussian-Hybrid-Master-Plan.md 7.1, 9).
// Replaces original renderers per stable surface ID with baked B (direct) or C (hybrid) meshes+textures. Originals are hidden only after the
// replacement validates; any failure leaves them untouched. Mode A restores everything; D (live splats) is not implemented here and behaves as A.
// Opt-in: nothing happens until optIn is true AND Apply() is called. One shared material for the whole sector; per-surface textures go through
// a MaterialPropertyBlock, so no material is ever cloned per building. Content marked owned is released on destroy.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public enum SectorMode { A_Existing, B_Direct, C_Hybrid, D_Live }
    public enum SurfaceStatus { Original, Replaced, MissingCell, InvalidCell }

    /// <summary>Baked content for one surface ID. Set owned=true when the layer should destroy the assets on release.</summary>
    public sealed class ReplacementCell
    {
        public Mesh meshB, meshC;
        public Texture textureB, textureC;
        public bool owned;
    }

    [DisallowMultipleComponent, ExecuteAlways] // ExecuteAlways so OnDestroy also restores in edit mode / EditMode tests
    public sealed class VenueSectorReplacement : MonoBehaviour
    {
        public bool optIn;                       // off by default: Apply() is a no-op until set
        public SectorMode mode = SectorMode.A_Existing;
        public Material sharedMaterial;          // one material for the sector; if null, Apply() fails safe (originals stay)
        public string baseMapProperty = "_BaseColorMap";

        SectorManifest manifest;
        readonly Dictionary<string, Renderer[]> originals = new Dictionary<string, Renderer[]>();
        readonly Dictionary<string, ReplacementCell> cells = new Dictionary<string, ReplacementCell>();
        readonly Dictionary<string, SurfaceStatus> status = new Dictionary<string, SurfaceStatus>();
        readonly Dictionary<string, GameObject> live = new Dictionary<string, GameObject>();
        readonly List<Renderer> hidden = new List<Renderer>();
        // Domain-reload safety: Unity serializes this component's fields (not the dictionaries/lists above), so the renderers this layer disabled
        // are mirrored in a serialized list and re-enabled in OnEnable when the in-memory bookkeeping was lost. Replacement GameObjects use
        // HideFlags.DontSave and are tagged so stale ones from before a reload are removed.
        [SerializeField, HideInInspector] List<Renderer> hiddenSerialized = new List<Renderer>();
        const string ReplacementPrefix = "sector_";
        MaterialPropertyBlock block;
        static readonly List<Vector2> uvScratch = new List<Vector2>();

        void OnEnable()
        {
            // After a domain reload `hidden` is empty but hiddenSerialized survives: give those renderers back, drop stale replacement children.
            if (hidden.Count == 0 && hiddenSerialized.Count > 0)
            {
                foreach (var r in hiddenSerialized) if (r != null) r.enabled = true;
                hiddenSerialized.Clear();
            }
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name.StartsWith(ReplacementPrefix) && (c.hideFlags & HideFlags.DontSave) != 0 && !live.ContainsValue(c.gameObject))
                    Dispose(c.gameObject);
            }
        }

        public SurfaceStatus StatusOf(string id) => status.TryGetValue(id, out var s) ? s : SurfaceStatus.Original;

        public void Configure(SectorManifest m) { manifest = m; }
        public void RegisterOriginals(string id, params Renderer[] renderers) { originals[id] = renderers; }
        public void SetCell(string id, ReplacementCell cell) { cells[id] = cell; }

        /// <summary>Re-evaluate every manifest surface for the current mode. Safe to call repeatedly.</summary>
        public void Apply()
        {
            Restore();
            if (!optIn || manifest == null || !manifest.Validate(out _)) return;
            if (mode == SectorMode.A_Existing || mode == SectorMode.D_Live) return;
            if (sharedMaterial == null) return;

            foreach (var id in manifest.surface_ids)
            {
                if (!cells.TryGetValue(id, out var cell) || cell == null) { status[id] = SurfaceStatus.MissingCell; continue; }
                var mesh = mode == SectorMode.B_Direct ? cell.meshB : cell.meshC;
                var tex = mode == SectorMode.B_Direct ? cell.textureB : cell.textureC;
                if (!Valid(mesh, tex)) { status[id] = SurfaceStatus.InvalidCell; continue; }

                var go = new GameObject(ReplacementPrefix + id) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = sharedMaterial;
                block = block ?? new MaterialPropertyBlock();
                block.Clear();
                block.SetTexture(baseMapProperty, tex);
                block.SetTexture("_MainTex", tex);
                mr.SetPropertyBlock(block);
                live[id] = go;

                if (originals.TryGetValue(id, out var rs))
                    foreach (var r in rs)
                        if (r != null && r.enabled && !hidden.Contains(r)) { r.enabled = false; hidden.Add(r); hiddenSerialized.Add(r); }
                status[id] = SurfaceStatus.Replaced;
            }
        }

        /// <summary>Back to mode A: destroy replacement renderers and re-enable only the originals this layer hid.</summary>
        public void Restore()
        {
            foreach (var go in live.Values) if (go != null) Dispose(go);
            live.Clear();
            foreach (var r in hidden) if (r != null) r.enabled = true;
            hidden.Clear();
            status.Clear();
        }

        static bool Valid(Mesh m, Texture t)
        {
            if (m == null || t == null || m.vertexCount == 0) return false;
            m.GetUVs(0, uvScratch); // reuses a static list: no per-call array allocation (Mesh.uv would copy)
            if (uvScratch.Count != m.vertexCount) return false;
            if (t.width <= 0 || t.height <= 0) return false;
            var b = m.bounds;
            return IsFinite(b.size) && IsFinite(b.center);
        }

        static bool IsFinite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        void OnDestroy()
        {
            Restore();
            foreach (var c in cells.Values)
            {
                if (c == null || !c.owned) continue;
                Dispose(c.meshB); Dispose(c.meshC); Dispose(c.textureB); Dispose(c.textureC);
            }
            cells.Clear();
            if (sharedMaterial != null && ownsMaterial) Dispose(sharedMaterial);
        }

        /// <summary>Set when the layer created sharedMaterial itself and should destroy it.</summary>
        public bool ownsMaterial;

        static void Dispose(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
