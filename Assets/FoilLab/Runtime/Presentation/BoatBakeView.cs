// BoatBakeView.cs — boat.js's static Hobie 14 Turbo geometry in Unity (phase 6a): the two vertex-coloured hulls, the tramp and
// the merged crossbar / casting / fitting meshes, as unity/tools/extract_boat.mjs baked them from createBoat({merge:true})
// (Data/Baked/boat/boat-hobie.bytes, fltb v2: the Hobie14Turbo root's direct children that createBoat's own `dynamic` set
// does not move, the four foil sets (the sim's foil shown) and the two rudder pivots (turned by the rudder angle)). Like BoatDebugView they are posed from the runner's interpolated pose; put this component on the same GameObject; the debug view
// then leaves its stand-in hull out (it still draws mast, sails, foils, rudders and the crew's CG until their phases land).
// Only for the Hobie: any other boat class hides the bake and the debug hull comes back.
// Differences: boat.js's bounce light, warm rim, nav lights and hull wet band are BoatLit + BoatLookDriver (phase 6c); the rig fade is not applied
// ; materials are FoilLab/BoatLit with the baked colour, roughness, metalness and env intensity.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class BoatBakeView : MonoBehaviour
    {
        [Tooltip("Data/Baked/boat/boat-hobie.bytes (unity/tools/extract_boat.mjs)")] [SerializeField] TextAsset bake;
        [SerializeField] SimRunner runner;
        [SerializeField] Shader boatShader;

        [System.Serializable] sealed class Extra { public string foil; public int rudder; public int windex; }
        [System.Serializable] sealed class Pivot { public int side; public float[] pos; }
        [System.Serializable] sealed class RootInfo { public Pivot[] pivots; }

        Transform _root;
        readonly Dictionary<string, Transform> _foilSets = new Dictionary<string, Transform>();   // "J" / "Z" / "T" / "N": shown for the sim's foil
        Transform _windex;                                                                             // the windex pivot: BoatRigView puts it at the masthead and turns it to the apparent wind
        /// <summary>The windex's pivot (parent of its baked meshes), in the boat's frame under the baked root.</summary>
        public Transform Windex => _windex;
        /// <summary>The baked Hobie root (null until built): GlbBoatView hangs the Hobie 14 glb hull on it.</summary>
        public Transform Root => _root;

        /// <summary>Hide baked meshes the glb replaces (hullStbd/hullPort/tramp), leaving foils/rudders/windex.</summary>
        public void HideMeshes(string[] names)
        {
            if (_root == null || names == null) return;
            foreach (var r in _root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool inGlb = false; for (var t = r.transform.parent; t != null && t != _root; t = t.parent) if (t.name.StartsWith("glb-")) inGlb = true;
                if (!inGlb && System.Array.IndexOf(names, r.gameObject.name) >= 0) r.enabled = false;
            }
        }
        readonly Transform[] _pivots = new Transform[2];                                              // rudder pivots: starboard, port
        readonly List<Mesh> _meshes = new List<Mesh>();
        readonly List<Material> _mats = new List<Material>();

        /// <summary>True while the baked hull stands in for BoatDebugView's: the bake is loaded and the class is the Hobie.</summary>
        public bool ReplacesDebugHull => bake != null && _root != null && _root.gameObject.activeSelf;

        /// <summary>The menu's fleet row: a copy of the Hobie's baked hull with the J foils, or null.</summary>
        public GameObject CloneModel(Transform parent)
        {
            EnsureBuilt();
            if (_root == null) return null;
            var go = Instantiate(_root.gameObject, parent, false);
            go.name = "hobie"; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity;
            foreach (Transform t in go.transform) if (t.name.StartsWith("foil")) t.gameObject.SetActive(t.name == "foilJ");
            go.SetActive(true);
            return go;
        }

        void OnEnable() { if (runner != null) runner.Rebuilt += Refresh; }
        void OnDisable() { if (runner != null) runner.Rebuilt -= Refresh; }
        void Awake() { }
        void Start() { if (!FoilLabLaunch.DeferWorldForMenu) Refresh(); }
        void EnsureBuilt() { if (_root == null) Build(); }

        void OnDestroy()
        {
            foreach (var m in _meshes) if (m != null) Destroy(m);
            foreach (var m in _mats) if (m != null) Destroy(m);
        }

        void LateUpdate()
        {
            // like BoatDebugView, the root is posed from the sim's interpolated pose (this component's own transform stays put)
            if (runner == null || runner.Sim == null || _root == null) return;
            // the Hobie 14 Turbo's hull is only for the Hobie 14: if a Rebuilt handler ahead of Refresh threw, it would stay up inside another class's boat
            if (_root.gameObject.activeSelf != (runner.Sim.Boat.Id == "hobie" && !FoilLabLaunch.DeferWorldForMenu)) Refresh();
            runner.GetInterpolatedPose(out var pos, out var rot);
            _root.SetPositionAndRotation(pos, rot);
            // rudders: boat.js turns each pivot by S.rudder = -RudderDeg (three rotation.y), clamped to +-0.6 rad
            var yaw = SimToUnity.YawLocal(System.Math.Max(-0.6, System.Math.Min(0.6, -runner.Sim.Out.RudderDeg * System.Math.PI / 180)));
            foreach (var pv in _pivots) if (pv != null) pv.localRotation = yaw;
            ShowFoil();
        }

        void ShowFoil()
        {
            string id = runner.Sim.Out.Foil.ToString();   // FoilType J / Z / T / N
            foreach (var kv in _foilSets) kv.Value.gameObject.SetActive(kv.Key == id);
        }

        void Refresh()
        {
            bool hobie = !FoilLabLaunch.DeferWorldForMenu && runner != null && runner.Sim != null && runner.Sim.Boat.Id == "hobie";
            if (hobie) EnsureBuilt();
            if (_root != null) _root.gameObject.SetActive(hobie);
            if (hobie) ShowFoil();
            var dbg = GetComponent<BoatDebugView>();
            if (dbg != null) dbg.RebuildIfNeeded();   // its hull follows ReplacesDebugHull
        }

        void Build()
        {
            if (bake == null) { Debug.LogWarning("BoatBakeView: assign the boat bake (Data/Baked/boat/boat-hobie.bytes)"); return; }
            var shader = boatShader != null ? boatShader : Shader.Find("FoilLab/BoatLit");
            var B = TerrainBake.Read(bake.bytes, j => JsonUtility.FromJson<TerrainBake.MaterialInfo>(j), computeHash: false);
            _root = new GameObject("BoatBake").transform;
            _root.SetParent(transform, false);
            var mats = new Material[B.Materials.Count];
            var rootInfo = JsonUtility.FromJson<RootInfo>(B.Root);
            if (rootInfo?.pivots != null)
                foreach (var pv in rootInfo.pivots)
                {
                    int ix = pv.side > 0 ? 0 : 1;
                    var t = new GameObject(pv.side > 0 ? "rudderStbd" : "rudderPort").transform;
                    t.SetParent(_root, false);
                    t.localPosition = new Vector3(pv.pos[0], pv.pos[1], -pv.pos[2]);
                    _pivots[ix] = t;
                }
            foreach (var e in B.Meshes)
            {
                var ex = JsonUtility.FromJson<Extra>(e.Extra);
                var go = new GameObject(e.Name);
                Transform parent = _root;
                if (ex != null && ex.rudder != 0 && _pivots[ex.rudder > 0 ? 0 : 1] != null) parent = _pivots[ex.rudder > 0 ? 0 : 1];
                else if (ex != null && ex.windex != 0)
                {
                    if (_windex == null) { _windex = new GameObject("windex").transform; _windex.SetParent(_root, false); }
                    parent = _windex;
                }
                else if (ex != null && !string.IsNullOrEmpty(ex.foil))
                {
                    if (!_foilSets.TryGetValue(ex.foil, out parent))
                    {
                        parent = new GameObject("foil" + ex.foil).transform; parent.SetParent(_root, false); _foilSets[ex.foil] = parent;
                    }
                }
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = BuildMesh(e, _meshes);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mats[e.Material] ?? (mats[e.Material] = Mat(shader, B.Materials[e.Material], _mats));
                mr.shadowCastingMode = (e.Flags & TerrainBake.Flags.CastShadow) != 0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = (e.Flags & TerrainBake.Flags.ReceiveShadow) != 0;
            }
            BoatMaterialDetails.ApplyTo(_root);   // gelcoat hulls, close-up detail (Docs/HDRP_BOAT_MATERIALS.md)
        }

        /// <summary>A bake's 8-bit RGBA / R8 DataTexture as a Texture2D (sRGB / linear, repeat / clamp, mipmaps and anisotropy 4 as three),
        /// as TerrainView.Tex: the class boats' sail cloth (extract_class_boats.mjs bakes sailMat's canvases).</summary>
        internal static Texture2D Tex(TerrainBake.TextureEntry t, List<Texture2D> own)
        {
            bool mips = t.Mipmaps && t.Channels == 4;
            var tx = new Texture2D(t.Width, t.Height, t.Channels == 1 ? TextureFormat.R8 : TextureFormat.RGBA32, mips, !t.Srgb)
            {
                name = t.Name, wrapMode = t.Repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp,
                filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = mips ? 4 : 0,
            };
            if (mips) { var mip0 = new Color32[t.Width * t.Height]; for (int q = 0; q < mip0.Length; q++) mip0[q] = new Color32(t.Data[q * 4], t.Data[q * 4 + 1], t.Data[q * 4 + 2], t.Data[q * 4 + 3]); tx.SetPixels32(mip0); }
            else tx.LoadRawTextureData(t.Data);
            tx.Apply(mips, true);
            own.Add(tx);
            return tx;
        }

        internal static Material Mat(Shader shader, TerrainBake.MaterialInfo info, List<Material> own, Texture map = null)
        {
            var m = new Material(shader) { name = "boat " + info.type };
            m.SetVector("_BaseColor", new Vector4(info.color[0], info.color[1], info.color[2], 1));   // linear already
            m.SetFloat("_Roughness", info.roughness);
            m.SetFloat("_Metalness", info.metalness);
            m.SetFloat("_EnvIntensity", info.envMapIntensity);
            m.SetFloat("_VertexColors", info.vertexColors ? 1 : 0);
            if (info.type == "MeshPhysicalMaterial" && info.vertexColors) m.SetVector("_Wet", new Vector4(0.09f, 0.78f, 0, 0));   // the hull gelcoat: LOOK.boat waterlineBand / waterlineDark
            m.SetFloat("_Cull", (float)(info.side == 2 ? CullMode.Off : info.side == 1 ? CullMode.Front : CullMode.Back));
            if (map != null) m.SetTexture("_BaseMap", map);   // BoatLit: albedo = _BaseColor x vertex colour x _BaseMap (three's map x color)
            own.Add(m);
            return m;
        }

        /// <summary>The baked mesh in the sim's right-handed boat frame (+x bow, +y up, +z starboard) with its bake matrix applied,
        /// then z mirrored and the winding reversed (SimToUnity). Normals take the matrix's 3x3 (rigid or uniform scale).</summary>
        internal static Mesh BuildMesh(TerrainBake.MeshEntry e, List<Mesh> own)
        {
            var P = e.Get("position").Floats; var nrm = e.Get("normal")?.Floats; var uv = e.Get("uv")?.Floats; var col = e.Get("color")?.Floats;
            int n = P.Length / 3; var M = e.Matrix;   // column-major
            // cofactors of the matrix's 3x3 (rows m_r,c = M[c * 4 + r]), stored row-major
            float a00 = M[0], a10 = M[1], a20 = M[2], a01 = M[4], a11 = M[5], a21 = M[6], a02 = M[8], a12 = M[9], a22 = M[10];
            var C = new[] { a11 * a22 - a21 * a12, a21 * a02 - a01 * a22, a01 * a12 - a11 * a02,
                            a20 * a12 - a10 * a22, a00 * a22 - a20 * a02, a10 * a02 - a00 * a12,
                            a10 * a21 - a20 * a11, a20 * a01 - a00 * a21, a00 * a11 - a10 * a01 };
            var v = new Vector3[n]; var nv = nrm != null ? new Vector3[n] : null;
            for (int i = 0; i < n; i++)
            {
                float x = P[i * 3], y = P[i * 3 + 1], z = P[i * 3 + 2];
                float wx = M[0] * x + M[4] * y + M[8] * z + M[12], wy = M[1] * x + M[5] * y + M[9] * z + M[13], wz = M[2] * x + M[6] * y + M[10] * z + M[14];
                v[i] = new Vector3(wx, wy, -wz);
                if (nv != null)
                {
                    float nx = nrm[i * 3], ny = nrm[i * 3 + 1], nz = nrm[i * 3 + 2];
                    // normal matrix = the 3x3's cofactor matrix (inverse transpose up to scale: right for the rods' and bulbs' non-uniform scales)
                    float nwx = C[0] * nx + C[3] * ny + C[6] * nz, nwy = C[1] * nx + C[4] * ny + C[7] * nz, nwz = C[2] * nx + C[5] * ny + C[8] * nz;
                    nv[i] = new Vector3(nwx, nwy, -nwz).normalized;
                }
            }
            var mesh = new Mesh { name = e.Name };
            if (n > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = v;
            if (nv != null) mesh.normals = nv;
            if (uv != null) { var u = new Vector2[n]; for (int i = 0; i < n; i++) u[i] = new Vector2(uv[i * 2], uv[i * 2 + 1]); mesh.uv = u; }
            if (col != null) { var c = new Color[n]; for (int i = 0; i < n; i++) c[i] = new Color(col[i * 3], col[i * 3 + 1], col[i * 3 + 2], 1); mesh.colors = c; }   // three's vertex colours are linear
            int[] tri;
            if (e.Index != null) { tri = new int[e.Index.Length]; for (int i = 0; i < tri.Length; i++) tri[i] = (int)e.Index[i]; }
            else { tri = new int[n]; for (int i = 0; i < n; i++) tri[i] = i; }
            SimToUnity.FlipWinding(tri);
            mesh.SetTriangles(tri, 0, true);
            if (nv == null) mesh.RecalculateNormals();
            own.Add(mesh);
            return mesh;
        }
    }
}
