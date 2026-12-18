// ClassSailCloth.cs — the Hobie 14's sail fabric behaviour (HobieSails: gust breathing, load billow, luff flutter, leech flutter, plus the wind
// shake from 10 kt, SailShake) on the other class boats' baked fabric sails. The baked sail keeps its shape and trim; this adds a luff-pinned
// out-of-plane ripple to a private copy of its mesh (u = chord fraction, 0 luff to 1 leech; v = height up the luff), so the baked meshes the menu
// copies share are never touched. The baked renderers give way to the copies; normals are recalculated each frame.
using System.Collections.Generic;
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    internal sealed class ClassSailCloth
    {
        public const string ObjectName = "procSail", WindowName = ObjectName + "Window";
        const double KT = 0.514444;

        sealed class Face { public Mesh M; public Vector3[] Rest, V, N, FootRef; public float[] F, H, Cw, Cd, Vv; }
        const float HalfThickness = 0.0025f;   // hemmed sails: each face stands 2.5 mm off the mid-surface, the hem tube closes the edge
        // A main whose foot runs in the boom's track (Hobie 16): the foot row is carried onto the boom's top line each frame and the cloth above it
        // shears over to meet it; nothing ripples or pulls at the foot itself.
        const float FootBand = 0.16f, TrackSink = 0.004f;   // height fraction over which the cloth blends onto the boom; how far the bolt rope sits into the track (m)
        Transform _boom; Vector3 _boomA, _boomB; float _footLen;
        SailHem _hem; readonly List<Vector3> _hemN = new List<Vector3>();
        Vector3 _corner, _out; float _cornerR;   // the sheeted corner (foot, leech end): its radius of influence and the direction the sheet draws it (away from the sail's middle)
        readonly List<Material> _mats = new List<Material>(); readonly List<(Material copy, Material src)> _links = new List<(Material, Material)>(); /* private cloth copies follow their baked material's map: ClassBoatView.SetTack swaps it per tack */ readonly List<Face> _faces = new List<Face>(); readonly List<GameObject> _gos = new List<GameObject>();
        readonly Vector3 _dir; readonly float _bulge, _size, _freq; readonly bool _jib;
        double _awsS = -1, _gust;
        // GPU sails (the Hobie 16): a dense copy made once, moved by FoilLabSailLoad.hlsl; this class only seats the foot and feeds the driver
        SailLoadDriver _drv; float _chord; Matrix4x4 _seatM; bool _seated, _hemAdded;
        /// <summary>The GPU load driver, or null on a CPU cloth.</summary>
        public SailLoadDriver Load => _drv;

        /// <summary>How a class's cloth behaves (educated guesses from the real sail): Stiff 0 soft Dacron .. 1 membrane laminate (tauter: smaller, quicker ripples and
        /// a firmer shape when deflated); Luff how freely the luff flutters (a sleeved or taped luff on a flexible mast hugs; a stay or track-loose luff flaps);
        /// Leech how freely the leech wanders and shakes (full battens and a big roach pin it; a battenless leech flogs). Rigid sails (wings) are skipped.</summary>
        internal readonly struct Profile
        {
            public readonly float Stiff, Luff, Leech; public readonly bool RigidMain, RigidJib;
            public Profile(float stiff, float luff, float leech, bool rigidMain = false, bool rigidJib = false) { Stiff = stiff; Luff = luff; Leech = leech; RigidMain = rigidMain; RigidJib = rigidJib; }
            public static Profile For(string id)
            {
                switch (id)
                {
                    case "hobie16": return new Profile(0.35f, 0.85f, 1.00f);   // Dacron main on a rotating mast, short battens, loose-footed jib
                    case "ilca": return new Profile(0.30f, 0.55f, 1.45f);      // sleeved, battenless Dacron on a bendy mast: the luff hugs, the leech flogs
                    case "49er": return new Profile(0.70f, 0.65f, 0.70f);      // laminate main with battens
                    case "skiff18": return new Profile(0.80f, 0.65f, 0.60f);   // film laminate, big roach, full-ish battens
                    case "nacra17": return new Profile(0.75f, 0.60f, 0.65f);   // laminate main on a rotating mast
                    case "corsairF27": return new Profile(0.50f, 0.85f, 0.85f);   // Dacron / light laminate cruiser-racer, slab battens, hanked jib
                    case "imoca": return new Profile(0.90f, 0.50f, 0.45f);     // membrane laminate, full battens, huge roach
                    case "persico69f": return new Profile(0.90f, 0.50f, 0.50f);   // carbon-laminate foiling monohull rig
                    case "moth": return new Profile(0.85f, 0.45f, 0.55f);         // membrane main, full battens, deck-sweeper foot
                    case "jclass": return new Profile(0.50f, 0.80f, 1.05f);    // big, soft-ish J: long track luff, few battens, soft leech
                    case "ac50": case "f50": return new Profile(0.90f, 0.55f, 0.60f, rigidMain: true);   // wing main, soft laminate jib
                    case "ac75": case "ac72": case "ac40": case "gitana17": return new Profile(0.95f, 0.50f, 0.50f, rigidMain: true, rigidJib: true);   // wing main and wing / rigid jib
                    default: return new Profile(0.5f, 0.8f, 1.0f);
                }
            }
        }

        readonly float _stiff, _luffK, _leechK, _aspect, _vK;

        public static ClassSailCloth Create(Transform node, List<MeshRenderer> renderers, bool jib, string classId, SailLoadTuning gpu = null)
        {
            var prof = Profile.For(classId);
            if (jib ? prof.RigidJib : prof.RigidMain) return null;
            // The Hobie 16 main's telltale window: the cloth is cut over the livery's painted window (SailLivery) and a clear pane, bent by the same GPU load
            // as the cloth, shows the scene through it (SailWindowPass). Its cloth also gets a hemmed edge and a little thickness, so it does not read
            // as a sheet of paper edge-on.
            var c = Create(node, renderers, jib, prof, !jib && classId == "hobie16", classId == "hobie16" ? gpu : null);
            if (c != null && classId == "hobie16") { if (!jib) c.SeatFootOnBoom(node); c.AddHem(jib ? 0.006f : 0.011f, 0.007f); }
            return c;
        }

        static ClassSailCloth Create(Transform node, List<MeshRenderer> renderers, bool jib, Profile prof, bool window, SailLoadTuning gpu)
        {
            var faces = new List<(MeshRenderer r, Mesh m)>();
            foreach (var r in renderers)
            {
                if (r == null || !r.enabled || r.name.ToLowerInvariant().Contains("wing")) continue;
                var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
                if (m == null || m.vertexCount < 24 || m.uv.Length != m.vertexCount) continue;
                faces.Add((r, m));
            }
            if (faces.Count == 0) return null;
            return new ClassSailCloth(node, faces, jib, prof, window, gpu);
        }

        /// <summary>The mesh with every triangle split in four, <paramref name="levels"/> times over (positions, normals and uv at the edge
        /// midpoints): enough vertices for the shader to bend the cloth between the battens. Made once.</summary>
        static Mesh Subdivide(Mesh src, int levels)
        {
            var v = new List<Vector3>(src.vertices); var n = new List<Vector3>(src.normals); var uv = new List<Vector2>(src.uv); var tri = src.triangles;
            for (int l = 0; l < levels; l++)
            {
                var mid = new Dictionary<long, int>(); var nt = new int[tri.Length * 4]; int o = 0;
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int i)) return i;
                    i = v.Count; v.Add((v[a] + v[b]) * 0.5f); n.Add((n[a] + n[b]).normalized); uv.Add((uv[a] + uv[b]) * 0.5f); mid[key] = i; return i;
                }
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt[o++] = a; nt[o++] = ab; nt[o++] = ca; nt[o++] = ab; nt[o++] = b; nt[o++] = bc;
                    nt[o++] = ca; nt[o++] = bc; nt[o++] = c; nt[o++] = ab; nt[o++] = bc; nt[o++] = ca;
                }
                tri = nt;
            }
            var m = new Mesh { name = src.name };
            if (v.Count > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0, true);
            return m;
        }

        ClassSailCloth(Transform node, List<(MeshRenderer r, Mesh m)> src, bool jib, Profile prof, bool window, SailLoadTuning gpu)
        {
            _jib = jib; _stiff = prof.Stiff; _luffK = prof.Luff; _leechK = prof.Leech;
            var m0 = src[0].m; var n0 = m0.normals; Vector3 avg = Vector3.zero; foreach (var n in n0) avg += n;
            if (avg.sqrMagnitude < 1e-6f) avg = Vector3.forward; _dir = avg.normalized;
            // size relative to the Hobie 14 main (about 9 m2): amplitude follows sqrt(area) and the cloth's natural frequency falls as it grows
            var bs = m0.bounds.size; float chord = Mathf.Max(bs.x, bs.z);
            float aspect = bs.y / Mathf.Max(0.1f, chord), aspectK = Mathf.Clamp(aspect / 2.4f, 0.4f, 4f);   // the Hobie 14 main is about 2.4 tall per chord
            _aspect = aspectK; _vK = Mathf.Sqrt(aspectK);   // a tall narrow sail ripples in more waves up its luff
            // ripples are chordwise: amplitude follows the chord (and a little the luff), stiffer cloth ripples less and quicker
            _size = Mathf.Clamp(Mathf.Pow(chord / 2.6f, 0.65f) * Mathf.Pow(bs.y / 6.1f, 0.35f), 0.3f, 3.5f);
            _freq = Mathf.Lerp(0.9f, 1.35f, _stiff) / Mathf.Sqrt(Mathf.Max(_size, 0.5f));
            // which way the baked camber bulges (+1 along _dir): the mid-chord vertices against the luff / leech edges
            var v0 = m0.vertices; var u0 = m0.uv; float mid = 0, edge = 0; int nm = 0, ne = 0;
            for (int i = 0; i < v0.Length; i++)
            {
                float d = Vector3.Dot(v0[i], _dir), f = u0[i].x;
                if (f > 0.4f && f < 0.6f) { mid += d; nm++; } else if (f < 0.06f || f > 0.94f) { edge += d; ne++; }
            }
            _bulge = nm > 0 && ne > 0 && mid / nm < edge / ne ? -1f : 1f;
            // the clew: the vertex lowest on the foot and furthest toward the leech; the sheet pulls it away from the sail's centre, in the sail's plane
            float bestScore = float.MinValue; Vector3 centre = m0.bounds.center; _corner = v0[0];
            for (int i = 0; i < v0.Length; i++) { float sc = u0[i].x * 2f - (v0[i].y - m0.bounds.min.y) / Mathf.Max(0.01f, bs.y) * 2f; if (sc > bestScore) { bestScore = sc; _corner = v0[i]; } }
            _out = _corner - centre; _out -= Vector3.Dot(_out, _dir) * _dir; _out = _out.sqrMagnitude > 1e-6f ? _out.normalized : Vector3.zero;
            _cornerR = 0.2f * Mathf.Min(bs.y, chord);
            foreach (var (r, m) in src)
            {
                var c = gpu != null ? Subdivide(m, 2) : Object.Instantiate(m); c.name = m.name + "_cloth"; if (gpu == null) c.MarkDynamic();
                var b = c.bounds; b.Expand(_size * 0.4f); c.bounds = b;
                var rest = c.vertices; var uv = c.uv; float y0 = m.bounds.min.y, hh = Mathf.Max(0.01f, m.bounds.size.y);
                var fc = new Face { M = c, Rest = rest, V = new Vector3[rest.Length], F = new float[rest.Length], H = new float[rest.Length] };
                fc.Cw = new float[rest.Length]; fc.Cd = new float[rest.Length];
                for (int i = 0; i < rest.Length; i++)
                {
                    fc.F[i] = Mathf.Clamp01(uv[i].x); fc.H[i] = Mathf.Clamp01((rest[i].y - y0) / hh);
                    float dist = (rest[i] - _corner).magnitude; fc.Cd[i] = dist / _cornerR; fc.Cw[i] = (float)SailShake.CornerW(dist, _cornerR);
                }
                _faces.Add(fc);
                var go = new GameObject(ObjectName); go.transform.SetParent(r.transform.parent, false);
                go.transform.localPosition = r.transform.localPosition; go.transform.localRotation = r.transform.localRotation; go.transform.localScale = r.transform.localScale;
                go.layer = r.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = c; var nr = go.AddComponent<MeshRenderer>();
                nr.sharedMaterial = r.sharedMaterial; nr.shadowCastingMode = r.shadowCastingMode; nr.receiveShadows = r.receiveShadows;
                float faceSign = 1f; GameObject paneGo = null;
                if (gpu != null)
                {   // this face's normals against the sail's own (face 0's): the shader moves both faces the same way
                    var mat = r.sharedMaterial; float battens = mat != null && mat.HasProperty("_ClothB") ? mat.GetVector("_ClothB").x : 0f;
                    if (_drv == null) { _drv = new SailLoadDriver(gpu, jib, battens); _chord = chord; }
                    Vector3 fa = Vector3.zero; foreach (var nn in c.normals) fa += nn;
                    faceSign = Vector3.Dot(fa, _dir) >= 0f ? 1f : -1f;
                    _drv.Add(nr, faceSign, SailLoadDriver.ModeMesh);
                }
                if (window)
                {   // private cloth material with the window cut (the menu copies keep the shared one); one clear pane over the first face's mesh
                    // the cut sits on the livery's painted window (make_unity_sail_textures.py WINDOW_MAIN): a negative frame grows it 8 mm into the painted
                    // tape border, so no painted vinyl shows round its edge
                    float H = Mathf.Max(0.5f, bs.y), fw = -0.008f / H, rad = 0f, asp = chord * 0.9f / H;
                    var cm = new Material(r.sharedMaterial); _mats.Add(cm); nr.sharedMaterial = cm; _links.Add((cm, r.sharedMaterial));
                    cm.SetVector("_SailWindow", new Vector4(0.31f, 0.69f, 0.025f, 0.07f)); cm.SetVector("_SailWindowB", new Vector4(fw, 0f, asp, rad));
                    if (_faces.Count == 1)
                    {
                        var pm = new Material(cm) { name = "sail window pane", renderQueue = 3000 }; _mats.Add(pm);
                        pm.SetVector("_SailWindowB", new Vector4(fw, 1f, asp, rad)); pm.SetVector("_Cloth", Vector4.zero); pm.SetVector("_Glass", new Vector4(1f, 0.1f, 0.9f, 0f)); pm.SetVector("_Detail", Vector4.zero);
                        pm.SetVector("_BaseColor", new Vector4(0.8f, 0.92f, 1f, 1f)); pm.SetOverrideTag("RenderType", "Transparent");
                        pm.SetFloat("_SrcBlend", 1f); pm.SetFloat("_DstBlend", 10f); pm.SetFloat("_ZWrite", 0f); pm.SetFloat("_Cull", 0f);
                        var pg = new GameObject(WindowName); pg.transform.SetParent(go.transform.parent, false);
                        pg.transform.localPosition = go.transform.localPosition; pg.transform.localRotation = go.transform.localRotation; pg.transform.localScale = go.transform.localScale;
                        pg.AddComponent<MeshFilter>().sharedMesh = c; var pr = pg.AddComponent<MeshRenderer>(); pr.sharedMaterial = pm; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        pr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                        if (_drv != null) _drv.Add(pr, faceSign, SailLoadDriver.ModeMesh);   // the pane bends with the cloth: without the load it hung flat off the loaded sail
                        SailWindows.Add(pr);
                        paneGo = pg;
                    }
                }
                _gos.Add(go); r.enabled = false;   // the baked sail gives way to its cloth copy
                if (paneGo != null) { _gos.Add(paneGo); paneGo = null; }   // after the cloth: _gos[0] is face 0's cloth (the hem and the boom seat read it)
            }
        }

        /// <summary>Find the boom beside the sail (the long, thin, near-level mesh under the sail node's parent) and note its top line, so
        /// Update can run the foot along it. No boom found: the sail keeps its baked foot.</summary>
        void SeatFootOnBoom(Transform sailNode)
        {
            if (_faces.Count == 0 || sailNode == null || sailNode.parent == null) return;
            MeshFilter best = null; float bestLen = 1.2f; int bestAxis = 0;
            foreach (var mf in sailNode.parent.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.transform.IsChildOf(sailNode) || mf.name == ObjectName || mf.name == WindowName) continue;
                var e = mf.sharedMesh.bounds.size; int ax = e.x >= e.y && e.x >= e.z ? 0 : e.y >= e.z ? 1 : 2;
                float len = e[ax] * mf.transform.lossyScale[ax]; if (len <= bestLen) continue;
                float thick = Mathf.Max(e[(ax + 1) % 3], e[(ax + 2) % 3]); if (thick > 0.25f * e[ax]) continue;                   // long and thin
                Vector3 axis = Vector3.zero; axis[ax] = 1f; if (Mathf.Abs(mf.transform.TransformDirection(axis).normalized.y) > 0.5f) continue;   // near level: not the mast
                best = mf; bestLen = len; bestAxis = ax;
            }
            if (best == null) return;
            // the track: the boom's top line, in the boom's own space (its local axis nearest to up carries the offset to the top surface)
            var b = best.sharedMesh.bounds; int up = (bestAxis + 1) % 3, other = (bestAxis + 2) % 3;
            Vector3 ua = Vector3.zero, ub = Vector3.zero; ua[up] = 1f; ub[other] = 1f;
            if (Mathf.Abs(best.transform.TransformDirection(ub).y) > Mathf.Abs(best.transform.TransformDirection(ua).y)) { up = other; ua = ub; }
            float sign = best.transform.TransformDirection(ua).y >= 0f ? 1f : -1f;
            Vector3 top = b.center; top[up] += sign * (b.extents[up] - TrackSink / Mathf.Max(1e-3f, best.transform.lossyScale[up]));
            _boomA = top; _boomB = top; _boomA[bestAxis] -= b.extents[bestAxis]; _boomB[bestAxis] += b.extents[bestAxis];
            _boom = best.transform;
            foreach (var fc in _faces)
            {
                var uv = fc.M.uv; fc.Vv = new float[fc.Rest.Length]; for (int i = 0; i < fc.Vv.Length; i++) fc.Vv[i] = uv[i].y;
                // the rest foot as a polyline in chord fraction, then each vertex's own point on it
                var foot = new List<(float f, Vector3 p)>();
                float vmin = float.MaxValue; for (int i = 0; i < uv.Length; i++) vmin = Mathf.Min(vmin, uv[i].y);
                for (int i = 0; i < uv.Length; i++) if (uv[i].y <= vmin + 1e-3f) foot.Add((fc.F[i], fc.Rest[i]));
                foot.Sort((x, y) => x.f.CompareTo(y.f));
                if (foot.Count < 2) { _boom = null; return; }
                fc.FootRef = new Vector3[fc.Rest.Length];
                for (int i = 0; i < fc.Rest.Length; i++)
                {
                    float f = fc.F[i]; int k = 0; while (k < foot.Count - 2 && foot[k + 1].f < f) k++;
                    float span = Mathf.Max(1e-5f, foot[k + 1].f - foot[k].f);
                    fc.FootRef[i] = Vector3.Lerp(foot[k].p, foot[k + 1].p, Mathf.Clamp01((f - foot[k].f) / span));
                }
                if (fc == _faces[0]) { _footLen = 0f; for (int k = 0; k + 1 < foot.Count; k++) _footLen += (foot[k + 1].p - foot[k].p).magnitude; }
            }
        }

        /// <summary>Give the cloth a body: both faces stand off the mid-surface and a rolled hem follows the outline (luff rope, leech and foot tabling).</summary>
        void AddHem(float luffRadius, float edgeRadius)
        {
            if (_faces.Count == 0 || _gos.Count == 0 || _hem != null) return;
            var f0 = _faces[0]; var g0 = _gos[0]; var r0 = g0.GetComponent<MeshRenderer>(); if (r0 == null) return;
            foreach (var fc in _faces) { var nn = fc.M.normals; fc.N = nn != null && nn.Length == fc.Rest.Length ? nn : null; }
            _hem = SailHem.Create(g0.transform.parent, f0.Rest, f0.M.triangles, f0.M.uv, r0.sharedMaterial, luffRadius, edgeRadius, g0.layer);
            if (_hem == null) return;
            _hem.Transform.localPosition = g0.transform.localPosition; _hem.Transform.localRotation = g0.transform.localRotation; _hem.Transform.localScale = g0.transform.localScale;
        }

        /// <summary>The rest foot's luff end (tack) or leech end (clew).</summary>
        static Vector3 FootAt(Face fc, bool tack)
        {
            int best = 0; for (int i = 1; i < fc.F.Length; i++) if (tack ? fc.F[i] < fc.F[best] : fc.F[i] > fc.F[best]) best = i;
            return fc.FootRef[best];
        }

        static double Smooth01(double t) { t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }
        static double LuffPin(double f) { double t = f / 0.15; t = t < 0 ? 0 : t > 1 ? 1 : t; return t * t * (3 - 2 * t); }

        /// <summary>GPU sail: the cloth at rest with its foot run along the boom's track, written once (and again only if the boom moves
        /// against the sail), then the frame's load to the shader.</summary>
        void UpdateGpu(in SimOutput o, float dt)
        {
            bool onBoom = _boom != null && _gos.Count > 0 && _gos[0] != null;
            var toCloth = onBoom ? _gos[0].transform.worldToLocalMatrix * _boom.localToWorldMatrix : Matrix4x4.identity;
            if (!_seated || (onBoom && Moved(toCloth, _seatM))) { _seatM = toCloth; _seated = true; BakeRest(onBoom, toCloth); }
            _drv.Update(o, dt, _chord, _bulge, null);
        }

        // more than 3 mm or about 0.1 degree: beyond what the two world matrices lose to rounding far from the origin
        static bool Moved(in Matrix4x4 a, in Matrix4x4 b)
        {
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++) if (Mathf.Abs(a[r, c] - b[r, c]) > 0.002f) return true;
                if (Mathf.Abs(a[r, 3] - b[r, 3]) > 0.003f) return true;
            }
            return false;
        }

        void BakeRest(bool onBoom, Matrix4x4 toCloth)
        {
            Vector3 trackA = Vector3.zero, trackDir = Vector3.right; float trackT0 = 0f, trackLen = 0f;
            if (onBoom)
            {
                Vector3 a = toCloth.MultiplyPoint3x4(_boomA), b = toCloth.MultiplyPoint3x4(_boomB), tack = _faces[0].FootRef != null ? FootAt(_faces[0], true) : a;
                if ((b - tack).sqrMagnitude < (a - tack).sqrMagnitude) { var sw = a; a = b; b = sw; }
                float bl = (b - a).magnitude; trackDir = bl > 1e-4f ? (b - a) / bl : Vector3.right; trackA = a;
                trackT0 = Mathf.Clamp(Vector3.Dot(tack - a, trackDir), 0f, bl); trackLen = Mathf.Min(_footLen, bl - trackT0);
            }
            foreach (var fc in _faces)
            {
                var rest = fc.Rest; var v = fc.V; bool seat = onBoom && fc.FootRef != null && fc.Vv != null;
                for (int i = 0; i < rest.Length; i++)
                {
                    v[i] = rest[i];
                    if (seat)
                    {
                        float k = Mathf.Clamp01(fc.Vv[i] / FootBand), free = k * k * (3f - 2f * k);
                        if (free < 1f) v[i] += (trackA + trackDir * (trackT0 + fc.F[i] * trackLen) - fc.FootRef[i]) * (1f - free);
                    }
                    if (_hem != null && fc.N != null) v[i] += fc.N[i] * HalfThickness;
                }
                fc.M.vertices = v;
            }
            if (_hem != null)
            {
                var f0 = _faces[0]; f0.M.GetNormals(_hemN); _hem.BakeOnMesh(f0.V, _hemN, f0.M.uv, 1f, f0.M.bounds);
                if (!_hemAdded) { _hemAdded = true; _drv.Add(_hem.Renderer, 1f, SailLoadDriver.ModeMeshHem); }
            }
        }

        public void Update(in SimOutput o, float dt)
        {
            for (int li = 0; li < _links.Count; li++) { var bm = _links[li].src != null ? _links[li].src.GetTexture("_BaseMap") : null; if (bm != null && _links[li].copy.GetTexture("_BaseMap") != bm) _links[li].copy.SetTexture("_BaseMap", bm); }   // lettering reads the right way round on both tacks
            if (_drv != null) { UpdateGpu(o, dt); return; }
            double t = o.T, aws = o.Aws > 0 ? o.Aws : o.Tws;
            if (_awsS < 0 || !(dt > 0)) _awsS = aws; else _awsS += (aws - _awsS) * (1 - System.Math.Exp(-dt / 2.5));
            _gust = System.Math.Max(-0.3, System.Math.Min(0.3, (aws - _awsS) / System.Math.Max(_awsS, 0.5)));
            double load = System.Math.Max(0, System.Math.Min(1, _jib ? o.JibLoad : o.MainLoad));
            double L = System.Math.Max(0, System.Math.Min(1, _jib ? o.JibLuff : o.MainLuff));
            double windK = System.Math.Max(0, System.Math.Min(1, (o.Tws / KT - 6) / 12));
            double fill = 0.35 + 0.65 * Smooth01(_awsS / KT / 5);
            double shake = SailShake.Amount(o.Tws), slack = SailShake.Slack(o.Tws), sz = _size;
            double billow = fill * (0.35 * _gust + 0.04 * (load - 0.5) + 0.02 * System.Math.Sin(t * 0.83 + 1.7 * System.Math.Sin(t * 0.29)) * (0.4 + 0.6 * windK));
            t *= _freq;   // bigger and stiffer-or-softer cloth ripples at its own pace
            double ampK = Mathf.Lerp(1.25f, 0.35f, _stiff);                          // stiff cloth ripples less ...
            billow *= Mathf.Lerp(1.2f, 0.6f, _stiff);                                 // ... and breathes less
            double luffA = _luffK * ampK * sz, leechA = _leechK * ampK * sz * System.Math.Pow(_aspect, 0.3);   // a tall, narrow sail's leech wanders more
            double shakeSz = sz * _leechK * ampK, slackSz = sz * 1.2 * ampK;
            bool onBoom = _boom != null && _gos.Count > 0 && _gos[0] != null;
            Vector3 trackA = Vector3.zero, trackDir = Vector3.right; float trackT0 = 0f, trackLen = 0f;
            if (onBoom)
            {   // the boom's top line in the cloth's own space this frame; the tack keeps its place along it and the foot runs aft from there
                var toCloth = _gos[0].transform.worldToLocalMatrix * _boom.localToWorldMatrix;
                Vector3 a = toCloth.MultiplyPoint3x4(_boomA), b = toCloth.MultiplyPoint3x4(_boomB), tack = _faces[0].FootRef != null ? FootAt(_faces[0], true) : a;
                if ((b - tack).sqrMagnitude < (a - tack).sqrMagnitude) { var sw = a; a = b; b = sw; }
                float bl = (b - a).magnitude; trackDir = bl > 1e-4f ? (b - a) / bl : Vector3.right; trackA = a;
                trackT0 = Mathf.Clamp(Vector3.Dot(tack - a, trackDir), 0f, bl); trackLen = Mathf.Min(_footLen, bl - trackT0);
            }
            foreach (var fc in _faces)
            {
                var rest = fc.Rest; var v = fc.V; bool seat = onBoom && fc.FootRef != null && fc.Vv != null;
                for (int i = 0; i < rest.Length; i++)
                {
                    double f = fc.F[i], h = fc.H[i], hv = h * _vK, d = _bulge * billow * 0.35 * sz * System.Math.Sin(System.Math.PI * f);
                    if (L > 0.001)
                    {
                        double lf = System.Math.Pow(1 - f, 1.2);
                        d += L * (0.03 + 0.07 * L) * luffA * lf * System.Math.Sin(t * 13 + hv * 9 - f * 6) * (0.6 + 0.4 * System.Math.Sin(t * 3.1 + hv * 2.3));
                    }
                    d += (0.006 + 0.03 * L) * leechA * System.Math.Pow(f, 4) * System.Math.Sin(t * 8.5 + hv * 7);
                    d += SailShake.Offset(shake, t, hv, f, shakeSz) + _bulge * SailShake.Baggy(slack, t, hv, f, slackSz, 1);
                    double cw = seat ? 0 : fc.Cw[i];   // a foot in the boom track is not drawn toward the sheet
                    if (cw > 0)
                    {   // the sheet draws the cloth into the corner: the foot and leech curve in toward the rope, creases fan out from it
                        d += 0.03 * _cornerR * cw * (0.3 + load) * System.Math.Sin(fc.Cd[i] * 14 - t * 0.4) * (1 - cw * 0.5) * _bulge;
                        v[i] = rest[i] + _out * (float)(SailShake.CornerPull(load) * _cornerR * cw * (1 - 0.5 * L));
                    }
                    else v[i] = rest[i];
                    if (seat)
                    {
                        float vv = fc.Vv[i], k = Mathf.Clamp01(vv / FootBand), free = k * k * (3f - 2f * k);   // 0 on the foot, 1 above the band
                        v[i] += _dir * (float)(d * LuffPin(f)) * free;
                        if (free < 1f) v[i] += (trackA + trackDir * (trackT0 + (float)f * trackLen) - fc.FootRef[i]) * (1f - free);
                    }
                    else v[i] += _dir * (float)(d * LuffPin(f));
                }
                if (_hem != null && fc.N != null) for (int i = 0; i < v.Length; i++) v[i] += fc.N[i] * HalfThickness;
                fc.M.vertices = v; fc.M.RecalculateNormals();
            }
            if (_hem != null) { var f0 = _faces[0]; f0.M.GetNormals(_hemN); _hem.Update(f0.V, _hemN, f0.M.bounds); }
        }

        public void Dispose()
        {
            foreach (var f in _faces) if (f.M != null) Object.Destroy(f.M);
            foreach (var g in _gos) if (g != null) Object.Destroy(g);
            foreach (var m in _mats) if (m != null) Object.Destroy(m);
            _hem?.Dispose(); _hem = null;
        }
    }
}
