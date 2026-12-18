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
        SailHem _hem; Material[] _own, _ownSrc; Material _paneMat; GameObject _paneGo;   // the window's private cloth copies (and the baked materials they copy) and its clear pane
        // GPU jib (the Hobie 16): the rig's 13 x 9 points go to FoilLabSailLoad.hlsl each frame and a dense grid, made once, is drawn through them
        const int DenseCols = 49, DenseRows = 65;
        SailLoadDriver _drv; Vector4[] _grid;
        /// <summary>The GPU load driver, or null on a CPU jib.</summary>
        public SailLoadDriver Load => _drv;

        public static ClassJib Create(Transform parent, Vector3 tack, Mesh src, MeshRenderer[] baked, bool window = false, bool hem = false, SailLoadTuning gpu = null)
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
            var jib = new ClassJib(parent, rig, baked, window ? footAspect : 0f, hem, gpu);
            jib.Tack = tack; jib.Head = tack + head;
            return jib;
        }

        /// <summary>The sail's tack (the jib group's origin) and head, in the space of the transform the jib hangs on.</summary>
        public Vector3 Tack, Head;

        Bounds _bounds;
        ClassJib(Transform parent, JibRig rig, MeshRenderer[] baked, float windowAspect, bool hem, SailLoadTuning gpu)
        {
            _rig = rig;
            _go = new GameObject(ObjectName); _go.transform.SetParent(parent, false);
            var matA = baked[0].sharedMaterial; var matB = baked.Length > 1 ? baked[1].sharedMaterial : matA;
            Material paneMat = null;
            if (windowAspect > 0f)
            {   // the competition jib's clear telltale window (the Hobie 16's): private copies of the cloth materials with the window cut, and a clear plastic pane over the same mesh
                // the cut sits on the livery's painted window (SailLivery, make_unity_sail_textures.py WINDOW_JIB): a negative frame grows it 6 mm into the
                // painted tape border, so no painted vinyl shows round its edge
                float L = Mathf.Max(0.5f, (float)rig.LuffLength), fw = -0.006f / L, rad = 0f;
                _ownSrc = new[] { matA, matB }; matA = new Material(matA); matB = new Material(matB); _own = new[] { matA, matB };
                foreach (var m in _own) { m.SetVector("_SailWindow", new Vector4(0.28f, 0.88f, 0.045f, 0.105f)); m.SetVector("_SailWindowB", new Vector4(fw, 0f, windowAspect, rad)); }
                paneMat = new Material(matA) { name = "jib window pane", renderQueue = 3000 };
                paneMat.SetVector("_SailWindowB", new Vector4(fw, 1f, windowAspect, rad));
                paneMat.SetVector("_Cloth", Vector4.zero); paneMat.SetVector("_Glass", new Vector4(1f, 0.1f, 0.9f, 0f)); paneMat.SetVector("_Detail", Vector4.zero);
                paneMat.SetVector("_BaseColor", new Vector4(0.8f, 0.92f, 1f, 1f)); paneMat.SetOverrideTag("RenderType", "Transparent");
                paneMat.SetFloat("_SrcBlend", 1f); paneMat.SetFloat("_DstBlend", 10f); paneMat.SetFloat("_ZWrite", 0f); paneMat.SetFloat("_Cull", 0f);
                _paneMat = paneMat;
            }
            // the baked back-face material culls FRONT faces (BoatBakeView side 1) because its mesh shares the front's winding; the reversed winding below
            // would then be culled from behind as well, and the jib vanished from the lee side. Keep one winding for such a material.
            bool bCullsFront = matB != matA && matB != null && matB.HasProperty("_Cull") && (int)matB.GetFloat("_Cull") == (int)UnityEngine.Rendering.CullMode.Front;
            int n = JibRig.Rows * JibRig.Cols; _v = new Vector3[n]; _nA = new Vector3[n]; _nB = new Vector3[n];
            var tris = (int[])rig.Index.Clone(); SimToUnity.FlipWinding(tris);
            var rev = new int[tris.Length]; for (int i = 0; i < tris.Length; i += 3) { rev[i] = tris[i]; rev[i + 1] = bCullsFront ? tris[i + 1] : tris[i + 2]; rev[i + 2] = bCullsFront ? tris[i + 2] : tris[i + 1]; }
            var uv = new Vector2[n]; for (int i = 0; i < n; i++) uv[i] = new Vector2(rig.Coord[i * 2], rig.Coord[i * 2 + 1]);
            var bounds = new Bounds(Vector3.zero, Vector3.one * (float)rig.LuffLength * 2.2f);
            _bounds = bounds;
            if (gpu != null)
            {
                int dn = DenseCols * DenseRows; var dv = new Vector3[dn]; var duv = new Vector2[dn]; var dnr = new Vector3[dn];
                for (int r = 0, i = 0; r < DenseRows; r++) for (int c = 0; c < DenseCols; c++, i++)
                {
                    duv[i] = new Vector2((float)c / (DenseCols - 1), (float)r / (DenseRows - 1)); dv[i] = new Vector3(duv[i].x, duv[i].y, 0f); dnr[i] = Vector3.forward;
                }
                var dt = new int[(DenseRows - 1) * (DenseCols - 1) * 6]; int q = 0;   // the rig's own triangle order (JibRig.Index), so the faces wind as before
                for (int r = 0; r < DenseRows - 1; r++) for (int c = 0; c < DenseCols - 1; c++)
                {
                    int a = r * DenseCols + c, b = a + 1, d = a + DenseCols, e = d + 1;
                    dt[q++] = a; dt[q++] = d; dt[q++] = b; dt[q++] = b; dt[q++] = d; dt[q++] = e;
                }
                SimToUnity.FlipWinding(dt);
                var drev = new int[dt.Length]; for (int i = 0; i < dt.Length; i += 3) { drev[i] = dt[i]; drev[i + 1] = bCullsFront ? dt[i + 1] : dt[i + 2]; drev[i + 2] = bCullsFront ? dt[i + 2] : dt[i + 1]; }
                _a = Dense("jibA", dv, dnr, duv, dt, bounds, matA, out _clothA); _b = Dense("jibB", dv, dnr, duv, drev, bounds, matB, out _clothB);
                _grid = new Vector4[n]; _drv = new SailLoadDriver(gpu, true, 0f);
                _drv.Add(_clothA.GetComponent<MeshRenderer>(), 1f, SailLoadDriver.ModeGrid); _drv.Add(_clothB.GetComponent<MeshRenderer>(), -1f, SailLoadDriver.ModeGrid);
                if (hem)
                {
                    _hem = SailHem.Create(_go.transform, dv, dt, duv, matA, 0.006f, 0.005f, _go.layer);
                    if (_hem != null) { _hem.BakeOnGrid(duv, bounds); _drv.Add(_hem.Renderer, 1f, SailLoadDriver.ModeGridHem); }
                }
            }
            else { _a = Cloth("jibA", tris, uv, bounds, matA, out _clothA); _b = Cloth("jibB", rev, uv, bounds, matB, out _clothB); }
            if (hem && gpu == null)
            {   // a rolled hem round the outline (found on the uv grid: the cloth's positions are not set until the first Update)
                var flat = new Vector3[n]; for (int i = 0; i < n; i++) flat[i] = new Vector3(uv[i].x, uv[i].y, 0f);
                _hem = SailHem.Create(_go.transform, flat, tris, uv, matA, 0.006f, 0.005f, _go.layer);
            }
            if (paneMat != null)
            {
                var pg = new GameObject("jibWindow"); pg.transform.SetParent(_go.transform, false);
                pg.AddComponent<MeshFilter>().sharedMesh = _a; var pr = pg.AddComponent<MeshRenderer>(); pr.sharedMaterial = paneMat; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                if (_drv != null) _drv.Add(pr, 1f, SailLoadDriver.ModeGrid);   // the pane bends with the cloth: without the load it hung flat off the loaded sail
                SailWindows.Add(pr);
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

        Mesh Dense(string name, Vector3[] v, Vector3[] nr, Vector2[] uv, int[] tris, Bounds b, Material mat, out GameObject go)
        {
            var m = new Mesh { name = name }; m.vertices = v; m.normals = nr; m.uv = uv; m.triangles = tris; m.bounds = b;
            go = new GameObject(name); go.transform.SetParent(_go.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m; var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return m;
        }

        /// <summary>The rig's points to the shader. The shader draws the luff flutter and the wind shake itself, so the rig is given a quiet
        /// luff and a wind under its shake threshold: it keeps the sheet spring, the camber, the tack crossing and the furl.</summary>
        void UpdateGpu(in SimOutput o, float dt)
        {
            var p = _rig.Pos; int cols = JibRig.Cols;
            for (int i = 0; i < _grid.Length; i++) _grid[i] = new Vector4(p[i * 3], p[i * 3 + 1], -p[i * 3 + 2], 0f);
            // which side the belly is on, against the surface normal the shader builds (chord x luff): through zero as the sail crosses
            int mid = (JibRig.Rows / 2) * cols;
            Vector3 luff = _grid[mid], leech = _grid[mid + cols - 1], belly = _grid[mid + cols / 2];
            Vector3 up = (Vector3)_grid[mid + cols + cols / 2] - (Vector3)_grid[mid - cols + cols / 2];
            Vector3 nrm = Vector3.Cross(leech - luff, up); float nl = nrm.magnitude, chordMid = (leech - luff).magnitude;
            float lee = nl > 1e-6f && chordMid > 1e-4f ? Mathf.Clamp(Vector3.Dot(belly - (luff + leech) * 0.5f, nrm / nl) / (0.03f * chordMid), -1f, 1f) : 0f;
            float foot = ((Vector3)_grid[cols - 1] - (Vector3)_grid[0]).magnitude;
            _drv.Update(o, dt, foot, lee, _grid);
        }

        public void Update(in SimOutput o, float dt)
        {
            bool gpu = _drv != null;
            _rig.Update(new JibInput
            {
                T = o.T, Dt = _first ? 0 : dt, CrewSide = o.CrewSide, Tws = gpu ? System.Math.Min(o.Tws, 9.9 * 0.514444) : o.Tws, Aws = o.Aws, MainAngle = o.MainAngle, JibAngle = o.JibAngle,
                JibLoad = o.JibLoad, JibLuff = gpu ? 0 : o.JibLuff, JibFurl = o.JibFurl,
            });
            _first = false;
            bool vis = _rig.Visible;
            if (_clothA.activeSelf != vis) { _clothA.SetActive(vis); _clothB.SetActive(vis); if (_paneGo != null) _paneGo.SetActive(vis); }
            if (_hem != null) _hem.SetActive(vis);
            if (_own != null)   // the private copies follow their baked material's map (ClassBoatView.SetTack swaps it): lettering reads the right way round on both tacks
                for (int k = 0; k < _own.Length; k++) { var bm = _ownSrc[k] != null ? _ownSrc[k].GetTexture("_BaseMap") : null; if (bm != null && _own[k].GetTexture("_BaseMap") != bm) _own[k].SetTexture("_BaseMap", bm); }
            if (vis && gpu) UpdateGpu(o, dt);
            else if (vis)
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
