// TerrainMacro.cs: loads Lake Garda's macro textures (Resources/TerrainMacro/garda-mid-macro.bytes, garda-far-macro.bytes, TextAssets so player builds ship them; contract in
// Docs/GARDA_ART_DIRECTION.md) and binds them to TerrainGround.shader (_FlMacroMid / _FlMacroFar / _FlMacroOn / _FlPrealpine).
// Rows are kept in the web's order (row j along +z at v = j / N, exactly as EnvironmentView.DecodeShorePng returns them), linear, mipmapped,
// trilinear, aniso 8, clamped. Fails soft: a missing file leaves _FlMacroOn = 0 and the ground as it was. Every other lake clears it.
using UnityEngine;

namespace FoilLab
{
    public static class TerrainMacro
    {
        static Texture2D _mid, _far;
        static string _lake;

        public static void Apply(string lake)
        {
            if (lake != "garda") { Clear(); return; }
            if (_lake != lake || _mid == null || _far == null)
            {
                Release();
                _mid = Load("TerrainMacro/garda-mid-macro", "garda macro mid");
                _far = Load("TerrainMacro/garda-far-macro", "garda macro far");
                _lake = lake;
            }
            bool ok = _mid != null && _far != null;
            Shader.SetGlobalTexture("_FlMacroMid", ok ? _mid : null);
            Shader.SetGlobalTexture("_FlMacroFar", ok ? _far : null);
            Shader.SetGlobalFloat("_FlMacroOn", ok ? 1f : 0f);
            Shader.SetGlobalFloat("_FlPrealpine", ok ? 1f : 0f);
        }

        static void Clear()
        {
            Release(); _lake = null;
            Shader.SetGlobalFloat("_FlMacroOn", 0f);
            Shader.SetGlobalFloat("_FlPrealpine", 0f);
            Shader.SetGlobalTexture("_FlMacroMid", null);
            Shader.SetGlobalTexture("_FlMacroFar", null);
        }

        static void Release()
        {
            if (_mid != null) Object.Destroy(_mid);
            if (_far != null) Object.Destroy(_far);
            _mid = _far = null;
        }

        static Texture2D Load(string rel, string name)
        {
            try
            {
                var ta = Resources.Load<TextAsset>(rel); var png = ta != null ? ta.bytes : null;
                if (png == null) { Debug.LogWarning("TerrainMacro: " + rel + " not found; Garda keeps the plain ground"); return null; }
                byte[] rgba = EnvironmentView.DecodeShorePng(png);   // RGBA8, web row order, exact
                int w = (int)System.Math.Round(System.Math.Sqrt(rgba.Length / 4.0));
                if (w < 2 || w * w * 4 != rgba.Length) { Debug.LogWarning("TerrainMacro: " + rel + " is not square"); return null; }
                var t = new Texture2D(w, w, TextureFormat.RGBA32, true, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
                t.SetPixelData(rgba, 0);
                t.Apply(true, true);
                return t;
            }
            catch (System.Exception ex) { Debug.LogWarning("TerrainMacro: " + rel + ": " + ex.Message); return null; }
        }
    }
}
