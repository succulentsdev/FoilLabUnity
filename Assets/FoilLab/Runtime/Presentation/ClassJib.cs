// ClassJib.cs — the Hobie 14's furling jib (JibRig: sheet spring, camber, luff flutter, chord collapsing toward the luff, the roll growing on the
// stay) drawn on a baked class boat. Its corners come from the class bake's own jib mesh (tack = the jib group's origin, head = the highest
// vertex, clew = the vertex farthest from the luff), the baked jib is hidden, and the cloth reuses the baked jib's material. Buffers are made
// once; Update only rewrites the vertices.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    internal sealed class ClassJib
    {
        public const string ObjectName = "procJib";
        readonly JibRig _rig; readonly GameObject _go, _clothA, _clothB; readonly Mesh _a, _b, _roll;
        readonly Vector3[] _v, _nA, _nB, _rv, _rn; readonly Material _rollMat;
        float _lastFurl = float.NaN; bool _first = true;
        SailHem _hem; Material[] _own; Material _paneMat; GameObject _paneGo;   // the window's private cloth copies and its clear pane

        public static ClassJib Create(Transform parent, Vector3 tack, Mesh src, MeshRenderer[] baked, bool window = false, bool hem = false)
        {
            var verts = src.vertices; if (verts.Length < 8) return null;
            Vector3 head = verts[0]; for (int i = 1; i < verts.Length; i++) if (verts[i].y > head.y) head = verts[i];
            if (head.magnitude < 0.5f) return null;
            var ax = head.normalized; Vector3 clew = verts[0]; float best = -1;
            for (int i = 0; i < verts.Length; i++) { var p = verts[i]; float d = (p - Vector3.Dot(p, ax) * ax).sqrMagnitude; if (d > best) { best = d; clew = p; } }
            if (best < 0.01f) return null;
            var T = new double[] { tack.x, tack.y, -tack.z };
            var H = new double[] { tack.x + head.x, tack.y + head.y, -(tack.z + head.z) };
            var C = new double[] { tack.x + clew.x, tack.y + clew.y, -(tack.z + clew.z) };
            var rig = new JibRig(T, H, C);
            float footAspect = clew.magnitude * 0.95f / Mathf.Max(0.5f, (float)rig.LuffLength);   // chord at the window's height (low in the foot panel) over the luff
            return new ClassJib(parent, rig, baked, window ? footAspect : 0f, hem);
        }

        Bounds _bounds;
        ClassJib(Transform parent, JibRig rig, MeshRenderer[] baked, float windowAspect, bool hem)
        {
            _rig = rig;
            _go = new GameObject(ObjectName); _go.transform.SetParent(parent, false);
            var matA = baked[0].sharedMaterial; var matB = baked.Length > 1 ? baked[1].sharedMaterial : matA;
            Material paneMat = null;
            if (windowAspect > 0f)
            {   // the competition jib's clear telltale window (the Hobie 16's): private copies of the cloth materials with the window cut, and a clear plastic pane over the same mesh
                float L = Mathf.Max(0.5f, (float)rig.LuffLength), fw = 0.02f / L, rad = 0f;
                matA = new Material(matA); matB = new Material(matB); _own = new[] { matA, matB };
                foreach (var m in _own) { m.SetVector("_SailWindow", new Vector4(0.28f, 0.88f, 0.045f, 0.105f)); m.SetVector("_SailWindowB", new Vector4(fw, 0f, windowAspect, rad)); }
                paneMat = new Material(matA) { name = "jib window pane", renderQueue = 3000 };
                paneMat.SetVector("_SailWindowB", new Vector4(fw, 1f, windowAspect, rad));
                paneMat.SetVector("_Cloth", Vector4.zero); paneMat.SetVector("_Glass", new Vector4(1f, 0.1f, 0.9f, 0f)); paneMat.SetVector("_Detail", Vector4.zero);
                paneMat.SetVector("_BaseColor", new Vector4(0.8f, 0.92f, 1f, 1f)); paneMat.SetOverrideTag("RenderType", "Transparent");
                paneMat.SetFloat("_SrcBlend", 1f); paneMat.SetFloat("_DstBlend", 10f); paneMat.SetFloat("_ZWrite", 0f); paneMat.SetFloat("_Cull", 0f);
                _paneMat = paneMat;
            }
            int n = JibRig.Rows * JibRig.Cols; _v = new Vector3[n]; _nA = new Vector3[n]; _nB = new Vector3[n];
            var tris = (int[])rig.Index.Clone(); SimToUnity.FlipWinding(tris);
            var rev = new int[tris.Length]; for (int i = 0; i < tris.Length; i += 3) { rev[i] = tris[i]; rev[i + 1] = tris[i + 2]; rev[i + 2] = tris[i + 1]; }
            var uv = new Vector2[n]; for (int i = 0; i < n; i++) uv[i] = new Vector2(rig.Coord[i * 2], rig.Coord[i * 2 + 1]);
            var bounds = new Bounds(Vector3.zero, Vector3.one * (float)rig.LuffLength * 2.2f);
            _a = Cloth("jibA", tris, uv, bounds, matA, out _clothA); _b = Cloth("jibB", rev, uv, bounds, matB, out _clothB);
            _bounds = bounds;
            if (hem)
            {   // a rolled hem round the outline (found on the uv grid: the cloth's positions are not set until the first Update)
                var flat = new Vector3[n]; for (int i = 0; i < n; i++) flat[i] = new Vector3(uv[i].x, uv[i].y, 0f);
                _hem = SailHem.Create(_go.transform, flat, tris, uv, matA, 0.006f, 0.005f, _go.layer);
            }
            if (paneMat != null)
            {
                var pg = new GameObject("jibWindow"); pg.transform.SetParent(_go.transform, false);
                pg.AddComponent<MeshFilter>().sharedMesh = _a; var pr = pg.AddComponent<MeshRenderer>(); pr.sharedMaterial = paneMat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _paneGo = pg;
            }
            _rv = new Vector3[rig.RollPos.Length / 3]; _rn = new Vector3[_rv.Length];
            _roll = new Mesh { name = "jibRoll" }; _roll.MarkDynamic(); _roll.vertices = _rv;
            var rt = (int[])rig.RollIndex.Clone(); SimToUnity.FlipWinding(rt); _roll.triangles = rt; _roll.bounds = bounds;
            _rollMat = new Material(matA); var rg = new GameObject("jibRoll"); rg.transform.SetParent(_go.transform, false);
            rg.AddComponent<MeshFilter>().sharedMesh = _roll; var rr = rg.AddComponent<MeshRenderer>(); rr.sharedMaterial = _rollMat; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            for (int i = 0; i < baked.Length; i++) if (baked[i] != null) baked[i].enabled = false;   // the baked jib gives way to this one
        }

        Mesh Cloth(string name, int[] tris, Vector2[] uv, Bounds b, Material mat, out GameObject go)
        {
            var m = new Mesh { name = name }; m.MarkDynamic(); m.vertices = _v; m.triangles = tris; m.uv = uv; m.bounds = b;
            go = new GameObject(name); go.transform.SetParent(_go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return m;
        }

        public void Update(in SimOutput o, float dt)
        {
            _rig.Update(new JibInput
            {
                T = o.T, Dt = _first ? 0 : dt, CrewSide = o.CrewSide, Tws = o.Tws, Aws = o.Aws, MainAngle = o.MainAngle, JibAngle = o.JibAngle,
                JibLoad = o.JibLoad, JibLuff = o.JibLuff, JibFurl = o.JibFurl,
            });
            _first = false;
            bool vis = _rig.Visible;
            if (_clothA.activeSelf != vis) { _clothA.SetActive(vis); _clothB.SetActive(vis); if (_paneGo != null) _paneGo.SetActive(vis); }
            if (_hem != null) _hem.SetActive(vis);
            if (vis)
            {
                var p = _rig.Pos; var nn = _rig.Normal;
                for (int i = 0; i < _v.Length; i++)
                {
                    _v[i] = new Vector3(p[i * 3], p[i * 3 + 1], -p[i * 3 + 2]);
                    _nA[i] = new Vector3(nn[i * 3], nn[i * 3 + 1], -nn[i * 3 + 2]); _nB[i] = -_nA[i];
                }
                _a.SetVertices(_v); _a.SetNormals(_nA); _b.SetVertices(_v); _b.SetNormals(_nB);
                if (_hem != null) _hem.Update(_v, _nA, _bounds);
            }
            float f = (float)o.JibFurl;
            if (f != _lastFurl)
            {
                _lastFurl = f; var rp = _rig.RollPos; var rnn = _rig.RollNormal;
                for (int i = 0; i < _rv.Length; i++) { _rv[i] = new Vector3(rp[i * 3], rp[i * 3 + 1], -rp[i * 3 + 2]); _rn[i] = new Vector3(rnn[i * 3], rnn[i * 3 + 1], -rnn[i * 3 + 2]); }
                _roll.SetVertices(_rv); _roll.SetNormals(_rn);
            }
        }

        public void Dispose()
        {
            if (_a != null) Object.Destroy(_a); if (_b != null) Object.Destroy(_b); if (_roll != null) Object.Destroy(_roll);
            if (_rollMat != null) Object.Destroy(_rollMat); if (_paneMat != null) Object.Destroy(_paneMat); if (_own != null) foreach (var m in _own) if (m != null) Object.Destroy(m); _hem?.Dispose(); if (_go != null) Object.Destroy(_go);
        }
    }
}
