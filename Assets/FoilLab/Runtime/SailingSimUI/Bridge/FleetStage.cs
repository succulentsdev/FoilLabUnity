// FleetStage.cs - foil-lab's boatCarousel.js in the HDRP build: every class boat at true scale in one row on a starfield,
// with a metre ruler at their feet, shown to the menu as a texture (MenuStage: its own camera and studio light). The
// models are copies of the scene's own: ClassBoatView's bakes (with their glb hulls, GlbBoatView), BoatBakeView's Hobie.
// Layout as the site: each boat turned YAW off the row, its footprint loa·|cos| + beam·|sin|, gaps 3.5 + 0.18 × the mean
// length of the pair; the camera frames the current boat and its gaps, lerping distance in log space between boats.
using System.Collections.Generic;
using FoilLab;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSim.UI.Bridge
{
    public sealed class FleetStage : MonoBehaviour, IFleetStage
    {
        const float Yaw = -0.38f, Fov = 30f, Elev = 0.10f;
        static readonly Vector3 Origin = new Vector3(0, -2000, 0);   // under the world; only the stage camera sees layer 30
        static readonly Color Background = new Color(0.010f, 0.016f, 0.030f, 1f);

        sealed class Slot { public string Id; public float Loa, Beam, Height, W, X; public Transform T; }

        readonly List<Slot> _slots = new List<Slot>();
        readonly List<Object> _owned = new List<Object>();
        MenuStage _stage; Transform _root;
        string[] _ids; bool _built;
        int _w = 960, _h = 300;
        float _target, _pos; bool _snap = true;
        float _ppb = 300;

        public Texture Texture => _stage?.Target;
        public bool Visible { get; set; } = true;
        public float PixelsPerBoat => _ppb;

        /// <summary>The row's boats, by class id, in the menu's order.</summary>
        public void Begin(string[] classIds) { _ids = classIds; }

        public void SetViewport(int width, int height) { _w = Mathf.Max(8, width); _h = Mathf.Max(8, height); }
        public void LookAt(float index, bool instant) { _target = index; if (instant) _snap = true; }

        public int Pick(Vector2 uv)
        {
            if (_stage == null || _slots.Count == 0) return -1;
            var cam = _stage.Camera; int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                var a = cam.WorldToViewportPoint(Origin + new Vector3(s.X - s.W * 0.5f, s.Height * 0.4f, 0));
                var b = cam.WorldToViewportPoint(Origin + new Vector3(s.X + s.W * 0.5f, s.Height * 0.4f, 0));
                if (a.z <= 0 || b.z <= 0) continue;
                float c = (a.x + b.x) * 0.5f, d = Mathf.Abs(uv.x - c);
                if (uv.x >= Mathf.Min(a.x, b.x) - 0.01f && uv.x <= Mathf.Max(a.x, b.x) + 0.01f && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        void Build()
        {
            _built = true;
            if (_ids == null) return;
            _stage = new MenuStage("FoilLab Fleet Stage", Background, Fov);
            _stage.Camera.nearClipPlane = 0.3f; _stage.Camera.farClipPlane = 3000f;
            _root = new GameObject("FleetStage").transform;
            _root.position = Origin;

            var cls = FindFirstObjectByType<ClassBoatView>(FindObjectsInactive.Include);
            var hobie = FindFirstObjectByType<BoatBakeView>(FindObjectsInactive.Include);
            var glb = FindFirstObjectByType<GlbBoatView>(FindObjectsInactive.Include);

            float x = 0; Slot prev = null;
            foreach (var id in _ids)
            {
                var p = BoatClasses.Create(id);
                var s = new Slot { Id = id, Loa = (float)p.Hull.Length, Beam = (float)p.Hull.BeamOverall };
                var holder = new GameObject(id).transform; holder.SetParent(_root, false);
                var model = id == "hobie" ? (hobie != null ? hobie.CloneModel(holder) : null) : (cls != null ? cls.CloneModel(id, holder) : null);
                if (model != null)
                {
                    model.transform.localRotation = Quaternion.Euler(0, Yaw * Mathf.Rad2Deg, 0);
                    if (glb != null && id != "hobie") _ = glb.LoadOnto(id, model.transform);   // async; failures are logged and keep the bake
                }
                s.T = holder;
                s.Height = Mathf.Max(1.5f, ModelHeight(holder, s.Loa));
                s.W = s.Loa * Mathf.Abs(Mathf.Cos(Yaw)) + s.Beam * Mathf.Abs(Mathf.Sin(Yaw));
                if (prev != null) x += prev.W * 0.5f + Gap(prev.Loa, s.Loa) + s.W * 0.5f;
                s.X = x; holder.localPosition = new Vector3(x, 0, 0);
                _slots.Add(s); prev = s;
            }
            BuildStars(); BuildRuler(x);
            MenuStage.SetLayer(_root.gameObject);
            if (glb != null) Invoke(nameof(Relayer), 3f);   // glb hulls load async: put them on the stage layer as they arrive
        }

        void Relayer() { if (_root != null) { MenuStage.SetLayer(_root.gameObject); Invoke(nameof(Relayer), 3f); } }

        static float Gap(float a, float b) => 3.5f + 0.18f * (a + b) * 0.5f;

        static float ModelHeight(Transform t, float loa)
        {
            bool any = false; var b = new Bounds();
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any ? b.max.y - t.position.y : loa * 1.3f;
        }

        Material Additive(Color c)
        {
            var sh = Shader.Find("FoilLab/UnlitAdditive");
            if (sh == null) return null;
            var m = new Material(sh) { name = "fleet-additive" }; m.SetColor("_BaseColor", c); _owned.Add(m); return m;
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
            // boatCarousel.js: a shell of faint points far behind the row; here camera-facing quads on a wall behind it
            var rnd = new System.Random(7); var v = new List<Vector3>(); var t = new List<int>();
            float x0 = -400, x1 = _slots.Count > 0 ? _slots[_slots.Count - 1].X + 400 : 400;
            for (int i = 0; i < 2600; i++)
            {
                float x = Mathf.Lerp(x0, x1, (float)rnd.NextDouble()), y = Mathf.Lerp(-40, 420, (float)rnd.NextDouble()), z = 900 + 300 * (float)rnd.NextDouble();
                float s = 0.35f + 1.1f * Mathf.Pow((float)rnd.NextDouble(), 4);
                int k = v.Count;
                v.Add(new Vector3(x - s, y - s, z)); v.Add(new Vector3(x - s, y + s, z)); v.Add(new Vector3(x + s, y + s, z)); v.Add(new Vector3(x + s, y - s, z));
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }
            var m = new Mesh { name = "fleet-stars", indexFormat = IndexFormat.UInt32 }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateBounds();
            MeshObject("Stars", m, Additive(new Color(0.55f, 0.65f, 0.85f, 0.55f)));
        }

        void BuildRuler(float last)
        {
            // a metre ruler along the row, just in front of the boats' feet: a line, a tick every metre, longer at 5 and 10
            var v = new List<Vector3>(); var t = new List<int>();
            void Quad(float xa, float xb, float za, float zb)
            {
                int k = v.Count;
                v.Add(new Vector3(xa, 0.01f, za)); v.Add(new Vector3(xa, 0.01f, zb)); v.Add(new Vector3(xb, 0.01f, zb)); v.Add(new Vector3(xb, 0.01f, za));
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }
            float a = (_slots.Count > 0 ? -_slots[0].W * 0.5f : 0) - 2, b = last + (_slots.Count > 0 ? _slots[_slots.Count - 1].W * 0.5f : 0) + 2;
            const float z0 = -3.2f;
            Quad(a, b, z0 - 0.03f, z0 + 0.03f);
            for (int m = Mathf.CeilToInt(a); m <= b; m++)
            {
                float len = m % 10 == 0 ? 0.9f : m % 5 == 0 ? 0.55f : 0.28f, hw = m % 10 == 0 ? 0.05f : 0.03f;
                Quad(m - hw, m + hw, z0 - len, z0);
            }
            var mesh = new Mesh { name = "fleet-ruler", indexFormat = IndexFormat.UInt32 }; mesh.SetVertices(v); mesh.SetTriangles(t, 0); mesh.RecalculateBounds();
            MeshObject("Ruler", mesh, Additive(new Color(0.55f, 0.75f, 1f, 0.35f)));
        }

        void LateUpdate()
        {
            if (!Visible) { if (_root != null && _root.gameObject.activeSelf) _root.gameObject.SetActive(false); return; }
            if (!_built) Build();
            if (_stage == null || _slots.Count == 0) return;
            if (!_root.gameObject.activeSelf) _root.gameObject.SetActive(true);

            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            _target = Mathf.Clamp(_target, 0, _slots.Count - 1);
            _pos = _snap ? _target : Mathf.Lerp(_pos, _target, 1 - Mathf.Exp(-dt * 6f)); _snap = false;

            // the slow float of the site's boats: a little heave and heel each, out of phase
            float time = Time.unscaledTime;
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i]; float ph = i * 1.7f;
                s.T.localPosition = new Vector3(s.X, 0.02f * s.Loa * 0.1f * Mathf.Sin(time * 0.6f + ph), 0);
                s.T.localRotation = Quaternion.Euler(0.6f * Mathf.Sin(time * 0.45f + ph * 1.3f), 0, 1.4f * Mathf.Sin(time * 0.5f + ph));
            }

            // frame: between the two boats around _pos, x and the fitted distance lerped (distance in log space)
            int i0 = Mathf.FloorToInt(_pos), i1 = Mathf.Min(i0 + 1, _slots.Count - 1); float u = _pos - i0;
            float aspect = (float)_w / _h, tn = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad);
            float Fit(int i)
            {
                var s = _slots[i];
                float gl = i > 0 ? Gap(_slots[i - 1].Loa, s.Loa) : 3.5f, gr = i < _slots.Count - 1 ? Gap(s.Loa, _slots[i + 1].Loa) : 3.5f;
                return Mathf.Max(s.Height * 1.4f / (2 * tn), (s.W + gl + gr + 3) / (2 * tn * aspect), 5f);
            }
            float d = Mathf.Exp(Mathf.Lerp(Mathf.Log(Fit(i0)), Mathf.Log(Fit(i1)), u));
            float cx = Mathf.Lerp(_slots[i0].X, _slots[i1].X, u), h = Mathf.Lerp(_slots[i0].Height, _slots[i1].Height, u);
            var look = Origin + new Vector3(cx, h * 0.42f, 0);
            var eye = look + new Vector3(0, Mathf.Sin(Elev) * d, -Mathf.Cos(Elev) * d);
            _stage.Camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
            float spacing = i1 > i0 ? _slots[i1].X - _slots[i0].X : (_slots.Count > 1 ? _slots[i0].X - _slots[i0 - 1].X : 10);
            _ppb = spacing / (2 * tn * aspect * d) * _w;

            _stage.Render(_w, _h);
        }

        void OnDestroy()
        {
            CancelInvoke();
            _stage?.Dispose();
            if (_root != null) Destroy(_root.gameObject);
            foreach (var o in _owned) if (o != null) Destroy(o);
        }
    }
}
