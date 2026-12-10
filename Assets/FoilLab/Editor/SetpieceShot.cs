// SetpieceShot.cs — renders a reach's set pieces (FantasySetpieces) on their own, from a camera on the river: shapes and placement, not the game's look.
//   Unity.exe -batchmode -projectPath <p> -executeMethod FoilLab.EditorTools.SetpieceShot.Run   (no -nographics)   Env: FOILLAB_SHOT_DIR, FOILLAB_SP_REACHES ("0,5,6,8")
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class SetpieceShot
    {
        public static void Run()
        {
            var dir = Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(dir);
            var reaches = Array.ConvertAll((Environment.GetEnvironmentVariable("FOILLAB_SP_REACHES") ?? "0,5,6,8").Split(','), int.Parse);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lg = new GameObject("sun").AddComponent<Light>(); lg.type = LightType.Directional; lg.intensity = 1.2f; lg.transform.rotation = Quaternion.Euler(40, -50, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var cam = new GameObject("cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.85f); cam.farClipPlane = 4000; cam.fieldOfView = 70;
            foreach (int k in reaches)
            {
                var root = new GameObject("sp"); var meshes = FantasySetpieces.Build(k); var st = FantasySetpieces.Styles[FantasyVoyage.IdOf(k)];
                var cols = new[] { st.rock, st.glow, st.rock2, st.glow };
                for (int i = 0; i < 4; i++)
                {
                    if (meshes[i] == null) continue;
                    var go = new GameObject(meshes[i].name); go.transform.SetParent(root.transform); go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                    var m = new Material(shader); var c = new Color(((cols[i] >> 16) & 255) / 255f, ((cols[i] >> 8) & 255) / 255f, (cols[i] & 255) / 255f);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c); else m.color = c; if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 2);
                    go.AddComponent<MeshRenderer>().sharedMaterial = m;
                }
                var water = GameObject.CreatePrimitive(PrimitiveType.Plane); water.transform.SetParent(root.transform);
                water.transform.position = new Vector3((float)((k + 0.5) * FantasyVoyage.Reach), (float)FantasyVoyage.PathY((k + 0.5) * FantasyVoyage.Reach), 0); water.transform.localScale = new Vector3(60, 1, 60);
                var wm = new Material(shader); if (wm.HasProperty("_BaseColor")) wm.SetColor("_BaseColor", new Color(0.1f, 0.3f, 0.4f)); else wm.color = new Color(0.1f, 0.3f, 0.4f); water.GetComponent<MeshRenderer>().sharedMaterial = wm;
                int n = 0;
                foreach (var (fx, h, back) in new[] { (0.30, 6.0, 0.0), (0.55, 40.0, 70.0), (0.0, 400.0, 0.0) })
                {
                    double x = k * FantasyVoyage.Reach + FantasyVoyage.Reach * (fx == 0 ? 0.5 : fx) - back;
                    double y = FantasyVoyage.PathY(x);
                    if (fx == 0) { cam.transform.position = new Vector3((float)x, (float)y + 700, (float)-FantasyVoyage.RiverZ(x)); cam.transform.rotation = Quaternion.Euler(90, 90, 0); }   // top-down
                    else { cam.transform.position = new Vector3((float)x, (float)(y + h), (float)-FantasyVoyage.RiverZ(x)); cam.transform.LookAt(new Vector3((float)(x + 40), (float)(y + h * 0.6), (float)-FantasyVoyage.RiverZ(x + 40))); }
                    cam.farClipPlane = fx == 0 ? 1500 : 4000;
                    var rt = RenderTexture.GetTemporary(1280, 720, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
                    File.WriteAllBytes(Path.Combine(dir, $"sp_{k}_{FantasyVoyage.IdOf(k)}_{n++}.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
            EditorApplication.Exit(0);
        }

        /// <summary>The waterworks and the cloud sea's billows with the real fantasy shaders (FOILLAB_SP_REACHES = the reaches whose boundary feature to draw), fog and light as a plain day.</summary>
        public static void RunWaterworks()
        {
            var dir = Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(dir);
            var reaches = Array.ConvertAll((Environment.GetEnvironmentVariable("FOILLAB_SP_REACHES") ?? "2,7,9").Split(','), int.Parse);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader.SetGlobalFloat("uTime", 6f); Shader.SetGlobalVector("uSunDir", new Vector4(0.4f, 0.8f, 0.3f, 0)); Shader.SetGlobalVector("uFogCol", new Vector4(0.6f, 0.75f, 0.9f, 0)); Shader.SetGlobalVector("uFogSun", new Vector4(0.3f, 0.25f, 0.15f, 0));
            Shader.SetGlobalFloat("uFogDen", 0.0009f); Shader.SetGlobalFloat("uFogHeight", 0f); Shader.SetGlobalFloat("toneMappingExposure", 1f);
            var cam = new GameObject("cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.85f); cam.farClipPlane = 5000; cam.fieldOfView = 70;
            var sheetSh = Shader.Find("FoilLab/FantasySheet"); var spraySh = Shader.Find("FoilLab/FantasySpray"); var billowSh = Shader.Find("FoilLab/FantasyBillow");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (int k in reaches)
            {
                var root = new GameObject("ww"); var ww = FantasyWaterworks.Build(k);
                void Draw(Mesh m, Material mat) { if (m == null) return; var go = new GameObject(m.name); go.transform.SetParent(root.transform); go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = mat; }
                Material Sh(float flow) { var m = new Material(sheetSh); m.SetVector("uTint", new Vector4(0.35f, 0.7f, 0.8f, 1)); m.SetVector("uFoam", new Vector4(0.9f, 0.95f, 1, 1)); m.SetFloat("uFlow", flow); return m; }
                if (ww != null) { Draw(ww.sheets, Sh(ww.sheetFlow)); Draw(ww.curtain, Sh(1.3f)); var sm = new Material(spraySh); sm.SetVector("uFoam", new Vector4(0.95f, 0.98f, 1, 1)); sm.SetFloat("_Px", 260); Draw(ww.spray, sm); }
                if (FantasyVoyage.IdOf(k) == "cloud-sea") foreach (var b in FantasyWaterworks.Billows) { var m = new Material(billowSh); m.SetVector("uCol", new Vector4(1f, 0.95f, 0.9f, 1f)); m.SetFloat("uSc", b.sc); m.SetFloat("uSp", b.sp); m.SetFloat("uAl", b.al); Draw(FantasyWaterworks.BillowPlane(k, b.dy), m); }
                double xs = k * FantasyVoyage.Reach; var f = FantasyVoyage.FeatureOf(k);
                var water = GameObject.CreatePrimitive(PrimitiveType.Plane); water.transform.SetParent(root.transform); var wm = new Material(lit); wm.SetColor("_BaseColor", new Color(0.1f, 0.3f, 0.4f)); water.GetComponent<MeshRenderer>().sharedMaterial = wm;
                water.transform.position = new Vector3((float)xs, (float)FantasyVoyage.Level(k - 1), (float)-FantasyVoyage.RiverZ(xs)); water.transform.localScale = new Vector3(100, 1, 100);
                int n = 0;
                foreach (var (back, h) in new[] { (80.0, 14.0), (160.0, 40.0) })
                {
                    double x = xs - back; double y = FantasyVoyage.PathY(x) + h;
                    cam.transform.position = new Vector3((float)x, (float)y, (float)-FantasyVoyage.RiverZ(x)); cam.transform.LookAt(new Vector3((float)(xs + 30), (float)((FantasyVoyage.Level(k) + FantasyVoyage.Level(k - 1)) / 2), (float)-FantasyVoyage.RiverZ(xs + 30)));
                    var rt = RenderTexture.GetTemporary(1280, 720, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
                    File.WriteAllBytes(Path.Combine(dir, $"ww_{k}_{f.name.Replace(' ', '-')}_{n++}.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
            EditorApplication.Exit(0);
        }

        /// <summary>The gorges (FOILLAB_SP_REACHES, default 1,7,6) with the real shaders: the walls, forest and falls, from the river looking downstream.</summary>
        public static void RunGorge()
        {
            var dir = Environment.GetEnvironmentVariable("FOILLAB_SHOT_DIR") ?? "Shots"; Directory.CreateDirectory(dir);
            var reaches = Array.ConvertAll((Environment.GetEnvironmentVariable("FOILLAB_SP_REACHES") ?? "1,7,6").Split(','), int.Parse);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Shader.SetGlobalFloat("uTime", 6f); Shader.SetGlobalVector("uSunDir", new Vector4(0.4f, 0.8f, 0.3f, 0)); Shader.SetGlobalVector("uSunCol", new Vector4(1.1f, 1.0f, 0.85f, 0)); Shader.SetGlobalVector("uAmbSky", new Vector4(0.45f, 0.55f, 0.7f, 0)); Shader.SetGlobalVector("uAmbGround", new Vector4(0.25f, 0.22f, 0.2f, 0));
            Shader.SetGlobalVector("uFogCol", new Vector4(0.6f, 0.75f, 0.9f, 0)); Shader.SetGlobalVector("uFogSun", new Vector4(0.3f, 0.25f, 0.15f, 0)); Shader.SetGlobalFloat("uFogDen", 0.0007f); Shader.SetGlobalFloat("uFogHeight", 0f); Shader.SetGlobalFloat("toneMappingExposure", 1f);
            var cam = new GameObject("cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.7f, 0.85f); cam.farClipPlane = 5000; cam.fieldOfView = 70;
            var gsh = Shader.Find("FoilLab/FantasyGorge"); var fsh = Shader.Find("FoilLab/FantasyFall"); var fx = Shader.Find("FoilLab/FantasyFx"); var lit = Shader.Find("Universal Render Pipeline/Lit");
            var styles = new System.Collections.Generic.Dictionary<string, (int, int, int, int, float)> { ["hero"] = (0x3a3634, 0x1c1a1c, 0x3f6a2c, 0x000000, 0f), ["abyss"] = (0x15161c, 0x07080b, 0x1b2a2a, 0x37e6ff, 1.2f), ["ice"] = (0xb9d4e6, 0x6f93ad, 0xf2f8ff, 0x9fd8ff, 0.15f) };
            Vector4 C(int h) { var c = new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f).linear; return new Vector4(c.r, c.g, c.b, 1); }
            foreach (int k in reaches)
            {
                var root = new GameObject("g"); var g = FantasyGorge.Build(k); if (g == null) continue;
                void Draw(Mesh m, Material mat) { if (m == null) return; var go = new GameObject(m.name); go.transform.SetParent(root.transform); go.AddComponent<MeshFilter>().sharedMesh = m; go.AddComponent<MeshRenderer>().sharedMaterial = mat; }
                var st = styles[g.style]; var wm = new Material(gsh); wm.SetVector("uRock", C(st.Item1)); wm.SetVector("uRock2", C(st.Item2)); wm.SetVector("uMoss", C(st.Item3)); wm.SetVector("uVein", C(st.Item4)); wm.SetFloat("uVeinAmt", st.Item5); Draw(g.walls, wm);
                if (g.trees != null) { var tm = new Material(fx); tm.SetVector("uColor", C(0x1c3a20)); tm.SetVector("uColor2", C(0x1c3a20)); Draw(g.trees, tm); }
                if (g.falls != null) { var fm = new Material(fsh); fm.SetVector("uTint", C(0xeaf4ff)); Draw(g.falls, fm); }
                var water = GameObject.CreatePrimitive(PrimitiveType.Plane); water.transform.SetParent(root.transform); var wmat = new Material(lit); wmat.SetColor("_BaseColor", new Color(0.1f, 0.3f, 0.4f)); water.GetComponent<MeshRenderer>().sharedMaterial = wmat;
                double xm = (k + 0.5) * FantasyVoyage.Reach; water.transform.position = new Vector3((float)xm, (float)FantasyVoyage.PathY(xm), (float)-FantasyVoyage.RiverZ(xm)); water.transform.localScale = new Vector3(120, 1, 120);
                int n = 0;
                foreach (var fx0 in new[] { 0.4, 0.7 })
                {
                    double x = k * FantasyVoyage.Reach + FantasyVoyage.Reach * fx0, y = FantasyVoyage.PathY(x);
                    cam.transform.position = new Vector3((float)x, (float)y + 6, (float)-FantasyVoyage.RiverZ(x)); cam.transform.LookAt(new Vector3((float)x + 80, (float)y + 60, (float)-FantasyVoyage.RiverZ(x + 80)));
                    var rt = RenderTexture.GetTemporary(1280, 720, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; RenderTexture.active = rt;
                    var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt);
                    File.WriteAllBytes(Path.Combine(dir, $"gorge_{k}_{g.style}_{n++}.png"), tex.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tex);
                }
                UnityEngine.Object.DestroyImmediate(root);
            }
            EditorApplication.Exit(0);
        }
    }
}
