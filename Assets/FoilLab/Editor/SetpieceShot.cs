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
    }
}
