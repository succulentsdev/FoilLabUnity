// WorldMapStage.cs - worldMap.js's 3D chart and card model in the HDRP build (MenuStage cameras on their own layers):
//   chart: the baked coastline pictures (StreamingAssets/menu/chart-*.png, tools: bake_chart.py from worldMapData.js) on
//          planes in the Mercator frame (x east, Unity z = -y so north is +z), the world one repeated either side; finer
//          patches lie over it, finest on top, shown once the view is narrow enough to need them. The camera tilts
//          58° → 36° from the vertical as the view widens (the site's tilt()), fading into the background with distance.
//   model: the picked place's height map (dem-<id>.png: 0 water, 1..255 land) as a coloured relief on a plinth with a
//          water plane, turning slowly under worldMap.js's hemisphere and sun (BoatLit, vertex colours).
using System.Collections.Generic;
using System.IO;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Threading.Tasks;
#endif
using FoilLab;
using UnityEngine;
using UnityEngine.Rendering;

namespace SailingSim.UI.Bridge
{
    public sealed class WorldMapStage : MonoBehaviour, IWorldMapStage
    {
        static readonly Vector3 ChartOrigin = new Vector3(0, -6000, 0), ModelOrigin = new Vector3(0, -9000, 0);
        static readonly Color ChartBg = new Color(0.031f, 0.071f, 0.125f);   // #081220
        // worldMap.js DEM: [km across, highest point m]
        static readonly Dictionary<string, Vector2> Dem = new Dictionary<string, Vector2>
        {
            { "cda", new Vector2(49.6f, 1046) }, { "tahoe", new Vector2(49.6f, 1314) }, { "sfbay", new Vector2(49.6f, 748) }, { "garda", new Vector2(49.6f, 2778) },
            { "hoodriver", new Vector2(11.2f, 666) }, { "ocean", new Vector2(11.2f, 27) }, { "sydney", new Vector2(11.2f, 100) }, { "goldengate", new Vector2(11.2f, 298) },
            { "r2ak", new Vector2(7.2f, 1033) },
        };

        const int MaxCachedPatches = 6;

        [System.Serializable] sealed class Patch { public string file; public float[] box; }
        [System.Serializable] sealed class Index { public Patch[] patches; }
        sealed class Layer
        {
            public float X0, Y0, W;
            public GameObject Go;
            public MeshRenderer Renderer;
            public Material Mat;
            public Texture2D Tex;
            public string FilePath;
            public bool World, Loaded, Loading;
            public volatile bool BytesReady;
            public byte[] PendingBytes;
            public int LastUsedFrame;
        }

        MenuStage _chart, _model;
        Transform _chartRoot, _modelRoot, _modelSpin;
        readonly List<Layer> _layers = new List<Layer>();
        readonly List<Object> _owned = new List<Object>();
        Material _chartMatProto;
        bool _built; int _w = 1200, _h = 600, _mw = 216, _mh = 144;
        Vector3 _view = new Vector3(500, 470, 1000);
        string _modelId; float _spin = 0.6f;

        public Texture ChartTexture => _chart?.Target;
        public Texture ModelTexture => _modelRoot != null && _modelSpin != null && _modelSpin.childCount > 0 ? _model?.Target : null;
        public bool Visible { get; set; }

        public void SetViewport(int width, int height) { _w = Mathf.Max(8, width); _h = Mathf.Max(8, height); if (!_built) Build(); else Place(); }   // the menu calls this once the map shows
        public void SetModelViewport(int width, int height) { _mw = Mathf.Max(8, width); _mh = Mathf.Max(8, height); }
        public void SetView(Vector3 view) { _view = view; if (_built) Place(); }
        public float ModelSpanKm(string id) => id != null && Dem.TryGetValue(id, out var d) ? d.x : 0;
        public float ModelPeakM(string id) => id != null && Dem.TryGetValue(id, out var d) ? d.y : 0;

        static float Tilt(float w) => (58f - 22f * Mathf.Clamp01(Mathf.Log(w / 3f) / Mathf.Log(1000f / 3f))) * Mathf.Deg2Rad;

        // ------------------------------------------------------------------ chart
        void BuildModelStage()
        {
            if (_model != null) return;
            _model = new MenuStage("FoilLab Lake Stage", new Color(0.044f, 0.10f, 0.17f), 32f, MenuStage.ModelLayer) { Supersample = 2f, Light = MenuStage.Studio.Lake };
            _modelRoot = new GameObject("LakeModel").transform; _modelRoot.position = ModelOrigin;
            _modelSpin = new GameObject("Spin").transform; _modelSpin.SetParent(_modelRoot, false);
        }

        void Build()
        {
            _built = true;
            BuildModelStage();
            _chart = new MenuStage("FoilLab Chart Stage", ChartBg, 38f, MenuStage.ChartLayer) { Supersample = 1.25f };
            _chartRoot = new GameObject("WorldChart").transform; _chartRoot.position = ChartOrigin;

            var sh = Shader.Find("FoilLab/UnlitTexture");
            if (sh == null) { Debug.LogWarning("WorldMapStage: FoilLab/UnlitTexture shader missing"); return; }
            _chartMatProto = new Material(sh); _owned.Add(_chartMatProto);
            _chartMatProto.SetColor("_FadeColor", ChartBg);

            MenuFiles.Fetch("chart-index.json", idxBytes =>
            {
                if (idxBytes == null) { Debug.LogWarning("WorldMapStage: no menu/chart-index.json"); return; }
                var idx = JsonUtility.FromJson<Index>(System.Text.Encoding.UTF8.GetString(idxBytes));
                var quad = Quad(); _owned.Add(quad);
                for (int i = 0; i < idx.patches.Length; i++) AddPatch(idx.patches[i], i == 0, quad);
                MenuStage.SetLayer(_chartRoot.gameObject, MenuStage.ChartLayer);
                Place();
            });
        }

        // one chart plane (the world one is fetched and decoded now, repeated either side; finer patches load when the view reaches them)
        void AddPatch(Patch p, bool world, Mesh quad)
        {
            if (_chartRoot == null) return;   // the stage was torn down while the index was in flight
            string rel = p.file;
            if (world)
            {
                MenuFiles.Fetch(rel, bytes =>
                {
                    if (_chartRoot == null) return;
                    var tex = DecodeTex(bytes, rel, TextureWrapMode.Repeat, true);
                    if (tex == null) return;
                    _owned.Add(tex);
                    MakePlanes(p, rel, true, tex, quad);
                    MenuStage.SetLayer(_chartRoot.gameObject, MenuStage.ChartLayer);
                    Place();
                });
                return;
            }
            if (!MenuFiles.Exists(rel)) return;
            MakePlanes(p, rel, false, null, quad);
        }

        void MakePlanes(Patch p, string rel, bool world, Texture2D tex, Mesh quad)
        {
            var m = new Material(_chartMatProto) { name = p.file };
            if (tex != null) { m.mainTexture = tex; m.SetTexture("_BaseMap", tex); }
            _owned.Add(m);
            float x0 = p.box[0], y0 = p.box[1], w = p.box[2] - p.box[0], h = p.box[3] - p.box[1];
            foreach (float off in world ? new[] { -1000f, 0f, 1000f } : new[] { 0f })
            {
                var go = new GameObject(p.file); go.transform.SetParent(_chartRoot, false);
                go.transform.localPosition = new Vector3(x0 + off, 0, -y0); go.transform.localScale = new Vector3(w, 1, h);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off;
                if (!world) go.SetActive(false);
                _layers.Add(new Layer
                {
                    X0 = x0, Y0 = y0, W = w, Go = go, Renderer = mr, Mat = m,
                    Tex = tex, FilePath = rel, World = world, Loaded = world
                });
            }
        }

        // a unit quad in the chart frame: (0, 0, 0) = the box's north-west corner, x east to 1, z south to -1; v = 1 at the north edge
        static Mesh Quad()
        {
            var m = new Mesh { name = "chart-quad" };
            m.SetVertices(new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, 0, -1), new Vector3(0, 0, -1) });
            m.SetUVs(0, new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0); m.RecalculateBounds(); m.bounds = new Bounds(new Vector3(0.5f, 0, -0.5f), new Vector3(1, 0.01f, 1));
            return m;
        }

        static Texture2D DecodeTex(byte[] bytes, string name, TextureWrapMode wrap, bool srgb)
        {
            if (bytes == null || bytes.Length == 0) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, !srgb) { name = name, wrapMode = wrap, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            if (!t.LoadImage(bytes, false)) { Destroy(t); return null; }
            t.Compress(false);   // DXT on desktop (mips included): the 4096² charts are 64 MB each raw
            t.Apply(false, true);
            return t;
        }

        bool IsLayerVisible(Layer l) =>
            !l.World && _view.z <= l.W * 6f
            && l.X0 < _view.x + _view.z && l.X0 + l.W > _view.x - _view.z
            && l.Y0 < _view.y + _view.z && l.Y0 + l.W > _view.y - _view.z;

        void PumpChartPatches()
        {
            bool uploaded = false;
            foreach (var l in _layers)
            {
                if (l.World || !l.BytesReady) continue;
                var bytes = l.PendingBytes;
                l.PendingBytes = null;
                l.BytesReady = false;
                l.Loading = false;
                if (bytes == null || !IsLayerVisible(l)) continue;

                var tex = DecodeTex(bytes, Path.GetFileName(l.FilePath), TextureWrapMode.Clamp, true);
                if (tex == null) continue;
                l.Tex = tex;
                l.Mat.mainTexture = tex;
                l.Mat.SetTexture("_BaseMap", tex);
                l.Loaded = true;
                l.LastUsedFrame = Time.frameCount;
                l.Go.SetActive(true);
                uploaded = true;
                break;   // upload at most 1 patch per frame so panning stays responsive
            }
            if (uploaded) EvictOldestPatches();
        }

        void EvictOldestPatches()
        {
            int loadedCount = 0;
            foreach (var l in _layers) if (!l.World && l.Loaded) loadedCount++;
            while (loadedCount > MaxCachedPatches)
            {
                Layer oldest = null;
                foreach (var l in _layers)
                {
                    if (l.World || !l.Loaded || IsLayerVisible(l)) continue;
                    if (oldest == null || l.LastUsedFrame < oldest.LastUsedFrame) oldest = l;
                }
                if (oldest == null) break;
                oldest.Go.SetActive(false);
                if (oldest.Mat != null) { oldest.Mat.mainTexture = null; oldest.Mat.SetTexture("_BaseMap", null); }
                if (oldest.Tex != null) { Destroy(oldest.Tex); oldest.Tex = null; }
                oldest.Loaded = false;
                loadedCount--;
            }
        }

        // the site's place(): the camera south of the view centre, tilted, at the distance that fits the view's width
        void Place()
        {
            if (_chart == null) return;
            var cam = _chart.Camera; float aspect = (float)_w / _h; cam.aspect = aspect;
            float t = Tilt(_view.z), d = _view.z / (2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * aspect);
            var look = ChartOrigin + new Vector3(_view.x, 0, -_view.y);
            var eye = look + new Vector3(0, d * Mathf.Cos(t), -d * Mathf.Sin(t));
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.forward));
            cam.nearClipPlane = d * 0.02f; cam.farClipPlane = d * 30f;
            if (_chartMatProto != null)
                foreach (var l in _layers) if (l.Mat != null) l.Mat.SetVector("_Fade", new Vector4(d * 1.1f, d * 3.2f, 0, 0));
            // patches: shown once the view is at most 6× as wide (paintChart's rule), lifted a hair per level so finer wins
            foreach (var l in _layers)
            {
                if (l.World) continue;
                bool on = IsLayerVisible(l);
                if (on)
                {
                    l.LastUsedFrame = Time.frameCount;
                    if (!l.Loaded && !l.Loading && !string.IsNullOrEmpty(l.FilePath))
                    {
                        l.Loading = true;
                        l.BytesReady = false;
                        string rel = l.FilePath;
#if UNITY_WEBGL && !UNITY_EDITOR
                        MenuFiles.Fetch(rel, bytes => { l.PendingBytes = bytes; l.BytesReady = true; });   // no threads on WebGL; the download is the async part
#else
                        Task.Run(() =>
                        {
                            try { string full = Path.Combine(Application.streamingAssetsPath, "menu", rel); l.PendingBytes = File.ReadAllBytes(full); }
                            catch { l.PendingBytes = null; }
                            finally { l.BytesReady = true; }
                        });
#endif
                    }
                }
                l.Go.SetActive(on && l.Loaded);
                var p = l.Go.transform.localPosition; p.y = _view.z * (l.W < 20 ? 0.0008f : 0.0004f); l.Go.transform.localPosition = p;
            }
        }

        public Vector2 ToPixel(Vector2 merc)
        {
            if (_chart == null) return new Vector2(-1e4f, -1e4f);
            var v = _chart.Camera.WorldToViewportPoint(ChartOrigin + new Vector3(merc.x, 0, -merc.y));
            if (v.z <= 0) return new Vector2(-1e4f, -1e4f);
            return new Vector2(v.x * _w, (1 - v.y) * _h);
        }

        // ------------------------------------------------------------------ the card's model (worldMap.js buildModel)
        static readonly Color Low = Hex(0x4f6a4a), Mid = Hex(0x7d7a5c), High = Hex(0xd9d4c6), Sand = Hex(0x9a8f6e);
        static Color Hex(int c) => new Color(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f).linear;

        public bool ShowModel(string id)
        {
            BuildModelStage();
            if (id == _modelId) return _modelSpin.childCount > 0 || Application.platform == RuntimePlatform.WebGLPlayer;
            _modelId = id;
            for (int i = _modelSpin.childCount - 1; i >= 0; i--) Destroy(_modelSpin.GetChild(i).gameObject);
            if (id == null || !Dem.TryGetValue(id, out var dem)) return false;
            string rel = "dem-" + id + ".png";
            if (!MenuFiles.Exists(rel)) return false;
            bool ok = false;
            MenuFiles.Fetch(rel, bytes =>
            {
                if (id != _modelId || bytes == null) return;
                ok = BuildModel(id, dem, bytes);
            });
            return ok || Application.platform == RuntimePlatform.WebGLPlayer;   // on WebGL the model appears when the download lands
        }

        bool BuildModel(string id, Vector2 dem, byte[] bytes)
        {
            var img = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            if (!img.LoadImage(bytes)) { Destroy(img); return false; }
            int n = img.width; var px = img.GetPixels32(); Destroy(img);
            float At(float u, float v)
            {
                float x = Mathf.Clamp(u * (n - 1), 0, n - 1), y = Mathf.Clamp(v * (n - 1), 0, n - 1);
                int i = (int)x, j = (int)y, i1 = Mathf.Min(n - 1, i + 1), j1 = Mathf.Min(n - 1, j + 1); float fx = x - i, fy = y - j;
                float S(int a, int b) => px[(n - 1 - b) * n + a].r;   // image row 0 (north) is GetPixels32's last row
                return S(i, j) * (1 - fx) * (1 - fy) + S(i1, j) * fx * (1 - fy) + S(i, j1) * (1 - fx) * fy + S(i1, j1) * fx * fy;
            }
            const int seg = 110; float rel = 0.05f + 0.16f * Mathf.Min(1, dem.y / 1500f);
            var vs = new Vector3[(seg + 1) * (seg + 1)]; var cs = new Color[vs.Length]; var tris = new int[seg * seg * 6];
            for (int r = 0, k = 0; r <= seg; r++)
                for (int c = 0; c <= seg; c++, k++)
                {
                    float u = (float)c / seg, v = (float)r / seg, s = At(u, v); bool land = s > 0.5f; float t = land ? (s - 1) / 254f : 0;
                    vs[k] = new Vector3(u - 0.5f, land ? 0.004f + Mathf.Pow(t, 0.85f) * rel : -0.02f, 0.5f - v);   // north (v = 0) away from the camera
                    cs[k] = !land ? Sand : t < 0.05f ? Color.Lerp(Sand, Low, t / 0.05f) : t < 0.45f ? Color.Lerp(Low, Mid, (t - 0.05f) / 0.4f) : Color.Lerp(Mid, High, Mathf.Min(1, (t - 0.45f) / 0.45f));
                }
            for (int r = 0, q = 0; r < seg; r++)
                for (int c = 0; c < seg; c++)
                {
                    int a = r * (seg + 1) + c, b = a + 1, d = a + seg + 1, e = d + 1;
                    tris[q++] = a; tris[q++] = b; tris[q++] = d; tris[q++] = b; tris[q++] = e; tris[q++] = d;
                }
            var mesh = new Mesh { name = "dem-" + id }; mesh.SetVertices(vs); mesh.SetColors(cs); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Part("Terrain", mesh, Color.white, 0.95f, 0f, true, Color.black, Vector3.zero, Vector3.one);
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            Part("Water", cube, Hex(0x1f5f8f), 0.25f, 0.2f, false, Hex(0x0a2840) * 0.6f, new Vector3(0, -0.0005f, 0), new Vector3(1, 0.001f, 1), owned: false);
            Part("Plinth", cube, Hex(0x111c2a), 0.8f, 0f, false, Color.black, new Vector3(0, -0.061f, 0), new Vector3(1, 0.08f, 1), owned: false);
            MenuStage.SetLayer(_modelRoot.gameObject, MenuStage.ModelLayer);
            return true;
        }

        void Part(string name, Mesh mesh, Color col, float rough, float metal, bool vcol, Color emit, Vector3 pos, Vector3 scale, bool owned = true)
        {
            var sh = Shader.Find("FoilLab/BoatLit"); if (sh == null) return;
            var m = new Material(sh) { name = "lake-" + name };
            m.SetColor("_BaseColor", col); m.SetFloat("_Roughness", rough); m.SetFloat("_Metalness", metal); m.SetFloat("_VertexColors", vcol ? 1 : 0);
            m.SetColor("_EmissionColor", emit); m.SetVector("_Wet", new Vector4(0.09f, 1, 0, 0)); m.SetFloat("_EnvIntensity", 0);
            if (owned) _owned.Add(mesh);
            var go = new GameObject(name); go.transform.SetParent(_modelSpin, false); go.transform.localPosition = pos; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<MaterialOwner>().Mat = m;
        }

        sealed class MaterialOwner : MonoBehaviour { public Material Mat; void OnDestroy() { if (Mat != null) Destroy(Mat); } }

        void LateUpdate()
        {
            bool on = Visible;
            if (_chartRoot != null && _chartRoot.gameObject.activeSelf != on) _chartRoot.gameObject.SetActive(on);
            if (_modelRoot != null && _modelRoot.gameObject.activeSelf != on) _modelRoot.gameObject.SetActive(on);
            if (!on) return;
            if (!_built) Build();
            PumpChartPatches();
            _chart.Render(_w, _h);
            if (_modelSpin.childCount > 0)
            {
                _spin += Mathf.Min(0.05f, Time.unscaledDeltaTime) * 0.25f;
                _modelSpin.localRotation = Quaternion.Euler(0, -_spin * Mathf.Rad2Deg, 0);
                var cam = _model.Camera;
                var eye = ModelOrigin + new Vector3(0, 1.05f, -1.55f);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(ModelOrigin - eye, Vector3.up));
                cam.nearClipPlane = 0.01f; cam.farClipPlane = 20f;
                _model.Render(_mw, _mh);
            }
        }

        void OnDestroy()
        {
            _chart?.Dispose(); _model?.Dispose();
            if (_chartRoot != null) Destroy(_chartRoot.gameObject);
            if (_modelRoot != null) Destroy(_modelRoot.gameObject);
            foreach (var l in _layers) if (!l.World && l.Tex != null) Destroy(l.Tex);
            foreach (var o in _owned) if (o != null) Destroy(o);
        }
    }
}
