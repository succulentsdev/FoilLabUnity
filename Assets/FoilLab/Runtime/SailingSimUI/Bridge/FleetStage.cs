// FleetStage.cs - foil-lab's boatCarousel.js in the HDRP build: every class boat at true scale in one row, floating in
// space over a soft glow, smallest to largest, each standing on the baseline (its lowest point at y 0) over a halo
// (orange for the boat in view, blue for the rest), a metre ruler along the baseline in front and stars behind, shown
// to the menu as a texture (MenuStage: its own camera and studio light). The models are copies of the scene's own:
// ClassBoatView's bakes (with their glb hulls, GlbBoatView, nearest first, two at a time), BoatBakeView's Hobie.
// Layout as the site: each boat turned YAW (bow toward the camera), its footprint loa·|cos| + beam·|sin|, clear space
// 3.5 + 0.18 × the mean footprint of the pair; the camera frames the current boat and its neighbours' near edges,
// easing between boats (distance in log space), elevation 0.1 rad. Web frame -> Unity: z flips, so yaw and z negate.
using System.Collections.Generic;
using System.Threading.Tasks;
using FoilLab;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSim.UI.Bridge
{
    public sealed class FleetStage : MonoBehaviour, IFleetStage
    {
        const float Yaw = 0.38f, Fov = 30f, Elev = 0.10f;          // web YAW = -0.38 about +y; mirrored in z it turns the other way
        static readonly Vector3 Origin = new Vector3(0, -2000, 0);    // under the world; only the stage camera sees layer 30
        // the stage's own glow over the screen: radial-gradient(90% 80% at 50% 70%, rgba(40,70,105,.32), transparent 70%) on #0b1525-ish
        static readonly Color Background = new Color(0.0065f, 0.0105f, 0.020f, 1f);

        sealed class Slot { public FleetEntry B; public float W, X, Y0, H = 3, Cy = 1.5f, HaloA = 0.4f; public Transform T, Model; public Material Halo; public Renderer HaloR; public bool ModelBuilt, Glb, Loading; }
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _haloProps;   // the per-frame halo colour (alpha eased in HaloA, not read back from the material)

        readonly List<Slot> _slots = new List<Slot>();
        readonly List<Object> _owned = new List<Object>();
        MenuStage _stage; Transform _root;
        FleetEntry[] _entries; bool _built;
        int _w = 960, _h = 500;
        float _target, _pos, _clock; bool _snap = true;
        ClassBoatView _cls; BoatBakeView _hobie; GlbBoatView _glb; int _busy;

        /// <summary>In-game carousel: once hidden for a moment, destroy the boat copies (and their own glb meshes) and let ClassBoatView free the
        /// models nobody shows any more; they are rebuilt lazily, nearest first, the next time the row is shown. The start menu keeps them.</summary>
        public bool DropWhenHidden;
        float _hiddenFor; int _releaseIn;

        public Texture Texture => _stage?.Target;
        public bool Visible { get; set; }
        public float Position => _pos;

        /// <summary>The row, in order (the host sorts it by length overall).</summary>
        public void Begin(FleetEntry[] entries) { _entries = entries; }

        public void SetViewport(int width, int height) { _w = Mathf.Max(8, width); _h = Mathf.Max(8, height); }
        public void LookAt(float index, bool instant) { _target = index; if (instant) _snap = true; }

        public int Pick(Vector2 uv)
        {
            if (_stage == null || _slots.Count == 0) return -1;
            var cam = _stage.Camera; int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                var a = cam.WorldToViewportPoint(Origin + new Vector3(s.X - s.W * 0.5f, s.Cy, 0));
                var b = cam.WorldToViewportPoint(Origin + new Vector3(s.X + s.W * 0.5f, s.Cy, 0));
                var top = cam.WorldToViewportPoint(Origin + new Vector3(s.X, s.H, 0));
                if (a.z <= 0 || b.z <= 0) continue;
                if (uv.y > top.y + 0.02f || uv.y < a.y - 0.25f) continue;
                float c = (a.x + b.x) * 0.5f, d = Mathf.Abs(uv.x - c);
                if (uv.x >= Mathf.Min(a.x, b.x) && uv.x <= Mathf.Max(a.x, b.x) && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        // ------------------------------------------------------------------ build
        void Build()
        {
            _built = true;
            if (_entries == null) return;
            _stage = new MenuStage("FoilLab Fleet Stage", Background, Fov);
            _stage.Camera.nearClipPlane = 0.1f; _stage.Camera.farClipPlane = 2000f;
            _root = new GameObject("FleetStage").transform; _root.position = Origin;

            _cls = FindFirstObjectByType<ClassBoatView>(FindObjectsInactive.Include);
            _hobie = FindFirstObjectByType<BoatBakeView>(FindObjectsInactive.Include);
            _glb = FindFirstObjectByType<GlbBoatView>(FindObjectsInactive.Include);
            var glowTex = GlowTexture(); _owned.Add(glowTex);
            var quad = HaloQuad(); _owned.Add(quad);

            int cur = Mathf.Clamp(Mathf.RoundToInt(_target), 0, _entries.Length - 1);
            float x = 0; Slot prev = null;
            for (int i = 0; i < _entries.Length; i++)
            {
                var e = _entries[i];
                var s = new Slot { B = e };
                s.T = new GameObject("fleet_" + e.Id).transform; s.T.SetParent(_root, false);
                // the halo on the baseline: loa × 1.5 by max(beam, loa × 0.45) × 1.7, in the slot's turn
                s.Halo = Additive(new Color(0.435f, 0.698f, 1f, 0.4f), glowTex);
                var h = new GameObject("halo"); h.transform.SetParent(s.T, false);
                h.transform.localScale = new Vector3(Mathf.Max(e.Beam, e.Loa * 0.45f) * 1.7f, 1, e.Loa * 1.5f);   // bow along local z
                h.AddComponent<MeshFilter>().sharedMesh = quad; var mr = h.AddComponent<MeshRenderer>(); mr.sharedMaterial = s.Halo; mr.shadowCastingMode = ShadowCastingMode.Off; s.HaloR = mr;
                s.T.localRotation = Quaternion.Euler(0, Yaw * Mathf.Rad2Deg, 0);
                s.W = e.Loa * Mathf.Abs(Mathf.Cos(Yaw)) + e.Beam * Mathf.Abs(Mathf.Sin(Yaw));
                if (prev != null) x += prev.W * 0.5f + Gap(prev.W, s.W) + s.W * 0.5f;
                s.X = x; s.T.localPosition = new Vector3(x, 0, 0);
                s.Glb = e.Id == "hobie" || _glb == null;
                if (Mathf.Abs(i - cur) <= 1) BuildSlotModel(s);
                _slots.Add(s); prev = s;
            }
            BuildStars(); BuildRuler();
            MenuStage.SetLayer(_root.gameObject);
        }

        void BuildSlotModel(Slot s)
        {
            if (s.ModelBuilt) return;
            s.ModelBuilt = true;
            var model = s.B.Id == "hobie" ? (_hobie != null ? _hobie.CloneModel(s.T) : null) : (_cls != null ? _cls.CloneModel(s.B.Id, s.T) : null);
            if (model != null) { s.Model = model.transform; s.Model.localPosition = Vector3.zero; s.Model.localRotation = Quaternion.identity; }
            Measure(s);
            MenuStage.SetLayer(s.T.gameObject);
        }

        static float Gap(float a, float b) => 3.5f + 0.18f * (a + b) * 0.5f;

        // visible bounds in the slot's frame; the boat then sits with its lowest point on the baseline
        static void Measure(Slot s)
        {
            if (s.Model == null) return;
            s.Model.localPosition = Vector3.zero;
            bool any = false; float lo = 0, hi = 0;
            foreach (var r in s.Model.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                var b = r.bounds; float a = b.min.y - s.T.position.y, c = b.max.y - s.T.position.y;
                if (!any) { lo = a; hi = c; any = true; } else { lo = Mathf.Min(lo, a); hi = Mathf.Max(hi, c); }
            }
            if (!any) return;
            s.Y0 = -lo; s.H = hi - lo; s.Cy = s.H / 2;
            s.Model.localPosition = new Vector3(0, s.Y0, 0);
        }

        // lazy-build 1 unbuilt slot per frame (nearest first), and .glb hulls, nearest the view first, two at a time (pump())
        void Pump()
        {
            int c = Mathf.Clamp(Mathf.RoundToInt(_pos), 0, _slots.Count - 1);
            Slot needModel = null; int bestModelD = int.MaxValue;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.ModelBuilt) continue;
                int d = Mathf.Abs(i - c);
                if (d < bestModelD) { bestModelD = d; needModel = s; }
            }
            if (needModel != null) BuildSlotModel(needModel);

            if (_glb == null) return;
            while (_busy < 2)
            {
                Slot next = null; int bestD = int.MaxValue;
                for (int i = 0; i < _slots.Count; i++) { var s = _slots[i]; if (!s.ModelBuilt || s.Glb || s.Loading || s.Model == null) continue; int d = Mathf.Abs(i - c); if (d < bestD) { bestD = d; next = s; } }
                if (next == null) return;
                next.Loading = true; _busy++;
                _ = LoadGlb(next);
            }
        }
        async Task LoadGlb(Slot s)
        {
            try { await _glb.LoadOnto(s.B.Id, s.Model); }
            finally
            {
                _busy--; s.Loading = false; s.Glb = true;
                if (this != null && s.Model != null) { MenuStage.SetLayer(s.T.gameObject); Measure(s); }
            }
        }

        Material Additive(Color c, Texture tex)
        {
            var sh = Shader.Find("FoilLab/UnlitAdditive");
            if (sh == null) return null;
            var m = new Material(sh) { name = "fleet-additive" }; m.SetColor("_BaseColor", c); if (tex != null) m.SetTexture("_BaseMap", tex); _owned.Add(m); return m;
        }

        // the site's glow canvas: radial white .9 -> .32 at 35% -> 0
        static Texture2D GlowTexture()
        {
            const int n = 128; var t = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, name = "fleet-glow" };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x + 0.5f - n / 2f) * (x + 0.5f - n / 2f) + (y + 0.5f - n / 2f) * (y + 0.5f - n / 2f)) / (n / 2f);
                    float a = r < 0.35f ? Mathf.Lerp(0.9f, 0.32f, r / 0.35f) : r < 1 ? Mathf.Lerp(0.32f, 0f, (r - 0.35f) / 0.65f) : 0;
                    px[y * n + x] = new Color(1, 1, 1, a);
                }
            t.SetPixels(px); t.Apply(false, true); return t;
        }
        static Mesh HaloQuad()
        {
            var m = new Mesh { name = "fleet-halo" };
            m.SetVertices(new[] { new Vector3(-0.5f, 0.002f, -0.5f), new Vector3(-0.5f, 0.002f, 0.5f), new Vector3(0.5f, 0.002f, 0.5f), new Vector3(0.5f, 0.002f, -0.5f) });
            m.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0); m.RecalculateBounds(); return m;
        }

        void MeshObject(string name, Mesh mesh, Material mat)
        {
            if (mat == null) return;
            _owned.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(_root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        void BuildStars()
        {
            // 1100 points on a shell 400-700 m out, pushed above and behind the row (boatCarousel.js), 1 px each
            var rnd = new System.Random(7); var v = new Vector3[1100]; var idx = new int[v.Length];
            for (int k = 0; k < v.Length; k++)
            {
                Vector3 d; do { d = new Vector3((float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1, (float)rnd.NextDouble() * 2 - 1); } while (d.sqrMagnitude > 1 || d.sqrMagnitude < 1e-4f);
                d = d.normalized * (400 + 300 * (float)rnd.NextDouble());
                v[k] = new Vector3(d.x + 80, Mathf.Abs(d.y) * 0.9f - 40, Mathf.Abs(d.z) + 60);   // web z = -|z| - 60: behind the row
                idx[k] = k;
            }
            var m = new Mesh { name = "fleet-stars" }; m.vertices = v; m.SetIndices(idx, MeshTopology.Points, 0); m.RecalculateBounds();
            MeshObject("Stars", m, Additive(new Color(0.62f, 0.69f, 0.79f, 0.75f), null));   // #cfd8e6, .75
        }

        void BuildRuler()
        {
            // along the baseline 2 m in front: a tick every metre, longer every 5 and 10 (lines, #8a8f98 at .45)
            var v = new List<Vector3>(); var idx = new List<int>();
            var first = _slots[0]; var last = _slots[_slots.Count - 1];
            float x0 = -first.W / 2 - 4, x1 = last.X + last.W / 2 + 4;
            void Line(Vector3 a, Vector3 b) { idx.Add(v.Count); v.Add(a); idx.Add(v.Count); v.Add(b); }
            Line(new Vector3(x0, 0, -2), new Vector3(x1, 0, -2));
            for (int m = 0; x0 + m <= x1; m++) { float t = m % 10 == 0 ? 0.9f : m % 5 == 0 ? 0.5f : 0.18f; Line(new Vector3(x0 + m, 0, -2), new Vector3(x0 + m, -t, -2)); }
            var mesh = new Mesh { name = "fleet-ruler", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetIndices(idx.ToArray(), MeshTopology.Lines, 0); mesh.RecalculateBounds();
            MeshObject("Ruler", mesh, Additive(new Color(0.25f, 0.27f, 0.30f, 0.45f), null));
        }

        // ------------------------------------------------------------------ frame
        float Fit(int i, float tn, float aspect, out float x, out float cy)
        {
            var s = _slots[i]; int n = _slots.Count;
            float gl = i > 0 ? Gap(_slots[i - 1].W, s.W) : Gap(s.W, s.W), gr = i < n - 1 ? Gap(s.W, _slots[i + 1].W) : gl;
            x = s.X; cy = s.Cy;
            return Mathf.Max(s.H * 1.4f / (2 * tn), (s.W + gl + gr + 3) / (2 * tn * aspect), 5f);
        }

        void LateUpdate()
        {
            if (!Visible)
            {
                if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false);
                if (DropWhenHidden && _built)
                {
                    _hiddenFor += Time.unscaledDeltaTime;
                    if (_hiddenFor > 0.5f && _releaseIn == 0) DropModels();
                    if (_releaseIn > 0 && --_releaseIn == 0 && _cls != null) _cls.ReleaseUnused();   // a frame later: the copies are gone by then
                }
                return;
            }
            _hiddenFor = 0;
            if (!_built) Build();
            if (_stage == null || _slots.Count == 0) return;
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);
            Pump();

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); _clock += dt;
            int n = _slots.Count;
            _pos = _snap ? _target : Mathf.Lerp(_pos, _target, 1 - Mathf.Exp(-dt * 6f)); _snap = false;
            if (Mathf.Abs(_pos - _target) < 0.0005f) _pos = _target;

            float aspect = (float)_w / _h, tn = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(_pos), 0, n - 1), i1 = Mathf.Clamp(i0 + 1, 0, n - 1); float u = Mathf.Clamp01(_pos - i0);
            float dA = Fit(i0, tn, aspect, out var xA, out var cA), dC = Fit(i1, tn, aspect, out var xC, out var cC);
            float d = Mathf.Exp(Mathf.Lerp(Mathf.Log(dA), Mathf.Log(dC), u)), cx = Mathf.Lerp(xA, xC, u), cy = Mathf.Lerp(cA, cC, u);
            var look = Origin + new Vector3(cx, cy, 0);
            var eye = look + new Vector3(0, d * Mathf.Sin(Elev), -d * Mathf.Cos(Elev));
            _stage.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));

            int cur = Mathf.Clamp(Mathf.RoundToInt(_pos), 0, n - 1);
            for (int i = 0; i < n; i++)
            {
                var s = _slots[i]; bool on = i == cur;
                if (s.Halo != null && s.HaloR != null)
                {
                    var want = on ? new Color(1f, 0.643f, 0.353f) : new Color(0.435f, 0.698f, 1f);
                    s.HaloA = Mathf.Lerp(s.HaloA, on ? 0.7f : 0.3f, 0.15f);
                    _haloProps ??= new MaterialPropertyBlock();
                    _haloProps.SetColor(BaseColorId, new Color(want.r, want.g, want.b, s.HaloA));
                    s.HaloR.SetPropertyBlock(_haloProps);
                }
                // a slow float, a hair of heel and swing (web rotation.z / .y; mirrored)
                if (s.Model != null) s.Model.localPosition = new Vector3(0, s.Y0 + Mathf.Sin(_clock * 0.8f + i * 1.7f) * 0.012f * s.H, 0);
                s.T.localRotation = Quaternion.Euler(0, (Yaw - Mathf.Sin(_clock * 0.25f + i * 0.9f) * 0.05f) * Mathf.Rad2Deg, -Mathf.Sin(_clock * 0.6f + i) * 0.02f * Mathf.Rad2Deg);
            }
            _stage.Render(_w, _h);
        }

        void DropModels()
        {
            bool any = false;
            foreach (var s in _slots)
            {
                if (!s.ModelBuilt || s.Loading) continue;
                if (s.Model != null)
                {
                    foreach (var mf in s.Model.GetComponentsInChildren<MeshFilter>(true))
                    {   // the copy's glb brought its own meshes (the baked parts' are shared with the original)
                        bool inGlb = false; for (var t = mf.transform.parent; t != null && t != s.Model; t = t.parent) if (t.name.StartsWith("glb-")) inGlb = true;
                        if (inGlb && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                    }
                    Destroy(s.Model.gameObject);
                }
                s.Model = null; s.ModelBuilt = false; s.Glb = s.B.Id == "hobie" || _glb == null; any = true;
            }
            if (any) _releaseIn = 3;
        }

        void OnDestroy()
        {
            _stage?.Dispose();
            if (_root != null) Destroy(_root.gameObject);
            foreach (var o in _owned) if (o != null) Destroy(o);
        }
    }
}
