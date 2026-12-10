// FantasyMapViewSetpieces.cs — the Dreaming River's set pieces (FantasySetpieces) on the voyage: the reach the raft is in and the next one (built early, so the swap does not hitch),
// each as four merged meshes drawn with FoilLab/FantasyFx and moved with the world's lift (runtime.js moves the group by minus the raft's height).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed partial class FantasyMapView
    {
        sealed class SpSet { public GameObject go; public Mesh[] meshes; }
        readonly Dictionary<int, SpSet> _sp = new Dictionary<int, SpSet>();
        readonly List<Material> _spOwned = new List<Material>();   // not _mats: that list is freed at every world swap
        readonly Dictionary<string, Material[]> _spMats = new Dictionary<string, Material[]>();
        Shader _sheetSh, _spraySh, _billowSh, _gorgeSh, _fallSh;
        readonly Dictionary<string, Material> _gorgeMats = new Dictionary<string, Material>();   // per wall style (several can be in view)
        Material _gorgeTrees, _gorgeFall;
        const double SpLead = 220, SpTail = 60;   // build the next reach this far before its boundary; keep the last one this far past it

        Material SpMat(FantasySetpieces.Style s, bool glow, bool portal, string id)
        {
            var m = new Material(fxShader) { name = $"sp.{(portal ? "portal" : "")}{(glow ? "glow" : "rock")}.{id}" };
            Vector4 C(int hex) { var c = Lin(hex); return new Vector4(c.r, c.g, c.b, 1); }
            bool ice = s.kind == "ice" || s.kind == "crystal";
            int feat = 0;
            if (!glow)
            {
                if (s.kind == "crystal") feat |= (1 << 5) | (1 << 4);          // ICE, IRID
                else if (s.kind == "ice") feat |= 1 << 5;
                else if (s.kind == "coral") feat |= 1 << 4;
                else if (s.kind == "basalt") feat |= 1 << 2;                    // VEINS
                if (portal) feat = ice ? 1 << 5 : 0;
            }
            Vector4 rock = C(s.rock), rock2 = C(s.rock2), g = C(s.glow);
            if (glow) { m.SetVector("uColor", g); m.SetVector("uColor2", g); m.SetVector("uEmissive", g); m.SetVector("uEmissive2", g); m.SetVector("uRim", g); }
            else
            {
                m.SetVector("uColor", rock); m.SetVector("uColor2", rock2); m.SetVector("uRim", g); m.SetFloat(FantasyMapViewIds.uRimPow, portal ? 3 : 4);
                if (!portal && s.kind == "basalt") { m.SetVector("uEmissive", g); m.SetVector("uEmissive2", g); }
                if (portal && id == "clockwork-lotus") { var a = Lin(0xc8331f); var b = Lin(0xe8502a); m.SetVector("uColor", new Vector4(a.r, a.g, a.b, 1)); m.SetVector("uColor2", new Vector4(b.r, b.g, b.b, 1)); }
            }
            m.SetFloat(FantasyMapViewIds._Feat, feat);
            m.SetVector("uUltraD", new Vector4(0.9f, 0.025f, 0.82f, 0.95f)); m.SetVector("uUltraR", new Vector4(0, 1.5f, ice && !glow ? 1 : 0, ice && !glow ? 1 : 0));
            m.SetFloat(FantasyMapViewIds._SrcBlend, 1); m.SetFloat(FantasyMapViewIds._DstBlend, 0); m.SetFloat(FantasyMapViewIds._ZWrite, 1); m.SetFloat(FantasyMapViewIds._Cull, 2);
            _spOwned.Add(m); return m;
        }


        // the water's own colours for the reach's biome (the web: the world's waterUniforms shallow / foam, else 0x9fd8e8 / 0xf4fbff)
        void SpWaterColors(string id, out Vector4 tint, out Vector4 foam)
        {
            var a = Lin(0x9fd8e8); var b = Lin(0xf4fbff); tint = new Vector4(a.r, a.g, a.b, 1); foam = new Vector4(b.r, b.g, b.b, 1);
            var ma = FindAssets(id); if (ma == null) return;
            string json = ma.meta != null ? ma.meta.text : FoilLabBakedStream.TryGetText(ma.metaPath);
            if (string.IsNullOrEmpty(json)) return;
            Meta m; try { m = JsonUtility.FromJson<Meta>(json); } catch { return; }
            if (m?.w == null) return;
            foreach (var e in m.w) if (e != null && e.v != null && e.v.Length >= 3) { if (e.n == "uShallow") tint = new Vector4(e.v[0], e.v[1], e.v[2], 1); else if (e.n == "uFoam") foam = new Vector4(e.v[0], e.v[1], e.v[2], 1); }
        }

        GameObject SpDraw(GameObject parent, Mesh mesh, Material mat, int layer)
        {
            var c = new GameObject(mesh.name) { layer = layer }; c.transform.SetParent(parent.transform, false);
            c.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = c.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.allowOcclusionWhenDynamic = false;
            return c;
        }

        void SpWaterworks(int k, string id, GameObject go, List<Mesh> extra)
        {
            if (_sheetSh == null) _sheetSh = Shader.Find("FoilLab/FantasySheet");
            if (_spraySh == null) _spraySh = Shader.Find("FoilLab/FantasySpray");
            if (_billowSh == null) _billowSh = Shader.Find("FoilLab/FantasyBillow");
            if (_sheetSh == null || _spraySh == null || _billowSh == null) { Debug.LogWarning("FantasyMapView: FoilLab/FantasySheet / Spray / Billow not found"); return; }
            SpWaterColors(id, out var tint, out var foam);
            var ww = FantasyWaterworks.Build(k);
            if (ww != null)
            {
                if (ww.sheets != null) { var m = new Material(_sheetSh) { name = "voyage.sheet" }; m.SetVector("uTint", tint); m.SetVector("uFoam", foam); m.SetFloat("uFlow", ww.sheetFlow); _spOwned.Add(m); SpDraw(go, ww.sheets, m, gameObject.layer); extra.Add(ww.sheets); }
                if (ww.curtain != null) { var m = new Material(_sheetSh) { name = "voyage.curtain" }; m.SetVector("uTint", tint); m.SetVector("uFoam", foam); m.SetFloat("uFlow", 1.3f); _spOwned.Add(m); SpDraw(go, ww.curtain, m, gameObject.layer); extra.Add(ww.curtain); }
                if (ww.spray != null) { var m = new Material(_spraySh) { name = "voyage.spray" }; m.SetVector("uFoam", foam); m.SetFloat("_Px", 260f); _spOwned.Add(m); SpDraw(go, ww.spray, m, gameObject.layer); extra.Add(ww.spray); }
            }
            if (id == "cloud-sea")
                foreach (var b in FantasyWaterworks.Billows)
                {
                    var m = new Material(_billowSh) { name = "sp.billow" }; var fc = new Vector4(foam.x, foam.y, foam.z, 1);
                    m.SetVector("uCol", fc); m.SetFloat("uSc", b.sc); m.SetFloat("uSp", b.sp); m.SetFloat("uAl", b.al); _spOwned.Add(m);
                    var mesh = FantasyWaterworks.BillowPlane(k, b.dy); SpDraw(go, mesh, m, gameObject.layer); extra.Add(mesh);
                }
        }


        // gorge.js STY: rock, rock 2, moss, vein colour, vein amount per wall style
        static readonly Dictionary<string, (int r1, int r2, int moss, int vein, float va)> GorgeStyles = new Dictionary<string, (int, int, int, int, float)>
        { ["hero"] = (0x3a3634, 0x1c1a1c, 0x3f6a2c, 0x000000, 0f), ["abyss"] = (0x15161c, 0x07080b, 0x1b2a2a, 0x37e6ff, 1.2f), ["ice"] = (0xb9d4e6, 0x6f93ad, 0xf2f8ff, 0x9fd8ff, 0.15f) };
        static Vector4 V4(Color c) => new Vector4(c.r, c.g, c.b, 1);

        void SpGorge(int k, GameObject go, List<Mesh> extra)
        {
            var g = FantasyGorge.Build(k); if (g == null) return;
            if (_gorgeSh == null) _gorgeSh = Shader.Find("FoilLab/FantasyGorge");
            if (_fallSh == null) _fallSh = Shader.Find("FoilLab/FantasyFall");
            if (_gorgeSh == null || _fallSh == null) { Debug.LogWarning("FantasyMapView: FoilLab/FantasyGorge / Fall not found"); return; }
            if (!_gorgeMats.TryGetValue(g.style, out var wm))
            {
                var st = GorgeStyles[g.style]; wm = new Material(_gorgeSh) { name = "gorge.wall." + g.style };
                wm.SetVector("uRock", V4(Lin(st.r1))); wm.SetVector("uRock2", V4(Lin(st.r2))); wm.SetVector("uMoss", V4(Lin(st.moss))); wm.SetVector("uVein", V4(Lin(st.vein))); wm.SetFloat("uVeinAmt", st.va);
                _gorgeMats[g.style] = wm; _spOwned.Add(wm);
            }
            SpDraw(go, g.walls, wm, gameObject.layer); extra.Add(g.walls);
            if (g.trees != null)
            {
                if (_gorgeTrees == null) { _gorgeTrees = new Material(fxShader) { name = "gorge.trees" }; _gorgeTrees.SetFloat(FantasyMapViewIds._Cull, 2); _gorgeTrees.SetFloat(FantasyMapViewIds._SrcBlend, 1); _gorgeTrees.SetFloat(FantasyMapViewIds._DstBlend, 0); _gorgeTrees.SetFloat(FantasyMapViewIds._ZWrite, 1); _gorgeTrees.SetFloat(FantasyMapViewIds._Feat, 0); _spOwned.Add(_gorgeTrees); }
                SpDraw(go, g.trees, _gorgeTrees, gameObject.layer); extra.Add(g.trees);
            }
            if (g.falls != null)
            {
                if (_gorgeFall == null) { _gorgeFall = new Material(_fallSh) { name = "gorge.falls" }; _gorgeFall.SetVector("uTint", V4(Lin(0xeaf4ff))); _spOwned.Add(_gorgeFall); }
                SpDraw(go, g.falls, _gorgeFall, gameObject.layer); extra.Add(g.falls);
            }
        }

        // per frame: ride with the world's height (the pattern stays on the rock); the hero gorge takes the current world's palette (gorge.js update)
        void SpGorgeTick(float lift)
        {
            foreach (var m in _gorgeMats.Values) m.SetFloat("uLift", lift);
            Color G(string n) { var v = Shader.GetGlobalVector(n); return new Color(v.x, v.y, v.z); }
            if (_gorgeMats.TryGetValue("hero", out var hero))
            {
                Color ground = G("uAmbGround"), sky = G("uAmbSky"), hz = G("uHorizon"), zen = G("uZenith"), fog = G("uFogCol");
                hero.SetVector("uRock", V4(Color.Lerp(ground * 1.6f, hz, 0.22f)));
                hero.SetVector("uRock2", V4(Color.Lerp(ground * 0.7f, zen, 0.25f)));
                hero.SetVector("uMoss", V4(Color.Lerp(Lin(0x3a6a2a), sky, 0.35f) * 0.9f));
                if (_gorgeTrees != null) { var t = Color.Lerp(Lin(0x1c3a20), sky, 0.25f); _gorgeTrees.SetVector("uColor", V4(t)); _gorgeTrees.SetVector("uColor2", V4(t)); }
                if (_gorgeFall != null) _gorgeFall.SetVector("uTint", V4(Color.Lerp(Lin(0xeaf4ff), fog, 0.3f)));
            }
        }

        void SpEnsure(int k)
        {
            if (_sp.ContainsKey(k)) return;
            string id = FantasyVoyage.IdOf(k);
            if (!FantasySetpieces.Styles.TryGetValue(id, out var style)) return;
            if (!_spMats.TryGetValue(id, out var mats))
                _spMats[id] = mats = new[] { SpMat(style, false, false, id), SpMat(style, true, false, id), SpMat(style, false, true, id), SpMat(style, true, true, id) };
            var meshes = FantasySetpieces.Build(k);
            var go = new GameObject($"setpieces {k} {id}") { layer = gameObject.layer }; go.transform.SetParent(transform, false);
            for (int i = 0; i < 4; i++)
            {
                if (meshes[i] == null) continue;
                var c = new GameObject(meshes[i].name) { layer = gameObject.layer }; c.transform.SetParent(go.transform, false);
                c.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                var r = c.AddComponent<MeshRenderer>(); r.sharedMaterial = mats[i]; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            }
            var extra = new List<Mesh>(); SpWaterworks(k, id, go, extra); SpGorge(k, go, extra); extra.AddRange(meshes);
            _sp[k] = new SpSet { go = go, meshes = extra.ToArray() };
        }

        void SpTick()
        {
            double x = _rx; int k = FantasyVoyage.ReachOf(x); double rem = (k + 1) * FantasyVoyage.Reach - x, past = x - k * FantasyVoyage.Reach;
            SpEnsure(k);
            if (rem < SpLead) SpEnsure(k + 1);
            var drop = new List<int>();
            foreach (var kv in _sp) if (kv.Key < k - 1 || (kv.Key == k - 1 && past > SpTail) || kv.Key > k + 1) drop.Add(kv.Key);
            foreach (int d in drop) SpFree(d);
            float y = (float)-FantasyVoyage.PathY(x);   // liftFrame: the group rides up and down round the raft
            foreach (var kv in _sp) kv.Value.go.transform.position = new Vector3(0, y, 0);
            SpGorgeTick(y);
        }

        void SpFree(int k)
        {
            if (!_sp.TryGetValue(k, out var s)) return;
            if (s.go != null) Destroy(s.go);
            foreach (var m in s.meshes) if (m != null) Destroy(m);
            _sp.Remove(k);
        }

        void SpCleanup()
        {
            foreach (int k in new List<int>(_sp.Keys)) SpFree(k);
            _spMats.Clear(); _gorgeMats.Clear(); _gorgeTrees = null; _gorgeFall = null; foreach (var m in _spOwned) if (m != null) Destroy(m); _spOwned.Clear();
        }
    }
}
