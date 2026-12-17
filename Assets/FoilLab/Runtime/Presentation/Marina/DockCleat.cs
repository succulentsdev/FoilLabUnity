// DockCleat.cs — one dock cleat on the guest pier: the Blender-baked galvanised horn cleat (StreamingAssets/marina/dock_cleat.glb, horn
// along x) once it has loaded, a primitive stand-in until then; a trigger sphere for the crosshair; hover feedback (a hot material and
// a ring on the deck). PlayerMarina owns which slip and line it serves.
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class DockCleat : MonoBehaviour
    {
        public int Slip;
        public bool Bow;
        /// <summary>The cleat's horn (where the line is made fast), web frame x / z and height.</summary>
        public double WebX, WebZ, TopY;
        /// <summary>The boat whose line is on it (null: free).</summary>
        public object TiedBy;

        Renderer[] _parts = new Renderer[0]; Material[] _normal = new Material[0];
        Material _hot; GameObject _ring, _standIn; bool _lit;

        public string LineName => Bow ? "Bow Line" : "Stern Line";
        public Vector3 HornWorld => SimToUnity.Point(WebX, TopY, WebZ);

        /// <summary>A cleat at web point `web` on the deck, its horn along `alongU` (Unity, horizontal).</summary>
        public static DockCleat Create(Transform parent, Vector2 web, float deckY, Vector3 alongU, int slip, bool bow, Material metal, Material hot, Material ring)
        {
            var go = new GameObject((bow ? "Bow" : "Stern") + " cleat " + (slip + 1));
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(SimToUnity.Point(web.x, deckY, web.y), Quaternion.LookRotation(Vector3.Cross(alongU, Vector3.up), Vector3.up));
            var c = go.AddComponent<DockCleat>();
            c.Slip = slip; c.Bow = bow; c.WebX = web.x; c.WebZ = web.y; c.TopY = deckY + 0.1f; c._hot = hot;
            // stand-in horn cleat until the baked one is in: base, two posts, the horn
            c._standIn = new GameObject("stand-in"); c._standIn.transform.SetParent(go.transform, false);
            Part(c._standIn.transform, new Vector3(0, 0.008f, 0), new Vector3(0.15f, 0.016f, 0.075f), metal);
            Part(c._standIn.transform, new Vector3(-0.046f, 0.05f, 0), new Vector3(0.036f, 0.07f, 0.038f), metal);
            Part(c._standIn.transform, new Vector3(0.046f, 0.05f, 0), new Vector3(0.036f, 0.07f, 0.038f), metal);
            Part(c._standIn.transform, new Vector3(0, 0.098f, 0), new Vector3(0.30f, 0.032f, 0.042f), metal);
            c.Collect(c._standIn);
            var col = go.AddComponent<SphereCollider>(); col.isTrigger = true; col.radius = 0.32f; col.center = new Vector3(0, 0.08f, 0);
            var r = GameObject.CreatePrimitive(PrimitiveType.Cylinder); Kill(r.GetComponent<Collider>());
            r.name = "highlight"; r.transform.SetParent(go.transform, false);
            r.transform.localPosition = new Vector3(0, 0.004f, 0); r.transform.localScale = new Vector3(0.62f, 0.002f, 0.62f);
            var rr = r.GetComponent<MeshRenderer>(); rr.sharedMaterial = ring; rr.shadowCastingMode = ShadowCastingMode.Off; rr.receiveShadows = false;
            r.SetActive(false); c._ring = r;
            return c;
        }

        /// <summary>Swap the stand-in for a copy of the baked cleat (its glTF root, horn along local x, base at y 0).</summary>
        public void UseModel(GameObject template)
        {
            if (template == null) return;
            bool lit = _lit; SetHighlight(false);
            var m = Instantiate(template, transform, false); m.name = "dock_cleat"; m.SetActive(true);
            m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity; m.transform.localScale = Vector3.one;
            foreach (var mr in m.GetComponentsInChildren<Renderer>(true)) { mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true; }
            if (_standIn != null) Kill(_standIn);
            Collect(m);
            SetHighlight(lit);
        }

        void Collect(GameObject root)
        {
            _parts = root.GetComponentsInChildren<Renderer>(true);
            _normal = new Material[_parts.Length];
            for (int i = 0; i < _parts.Length; i++) _normal[i] = _parts[i].sharedMaterial;
        }

        static void Part(Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Kill(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false); g.transform.localPosition = pos; g.transform.localScale = size;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;   // too small to throw a visible shadow
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        /// <summary>Hover feedback; cheap to call every frame (touches the renderers only on a change).</summary>
        public void SetHighlight(bool on)
        {
            if (on == _lit) return;
            _lit = on;
            for (int i = 0; i < _parts.Length; i++) if (_parts[i] != null) _parts[i].sharedMaterial = on ? _hot : _normal[i];
            if (_ring != null) _ring.SetActive(on);
        }
    }
}
