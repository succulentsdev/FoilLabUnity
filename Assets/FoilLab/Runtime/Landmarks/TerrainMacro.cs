// TerrainMacro.cs: loads Lake Garda's macro textures (Resources/TerrainMacro/garda-mid-macro.bytes, garda-far-macro.bytes, TextAssets so player builds ship them; contract in
// Docs/GARDA_ART_DIRECTION.md) and binds them to TerrainGround.shader (_FlMacroMid / _FlMacroWide / _FlMacroFar / _FlMacroOn / _FlMacroWideOn / _FlPrealpine; garda-wide-macro / -rock are the render-only +-22 km ring between mid and far).
// Rows are kept in the web's order (row j along +z at v = j / N, exactly as EnvironmentView.DecodeShorePng returns them), linear, mipmapped,
// trilinear, aniso 8, clamped. Also loads the 8 horizon maps (garda-mid|far-horizon0..3, bilinear, no mips) for _FlHorizonMid0..3 / _FlHorizonFar0..3 / _FlHorizonOn. Fails soft: a missing file leaves _FlMacroOn = 0 and the ground as it was. Every other lake clears it.
using UnityEngine;

namespace FoilLab
{
    public static class TerrainMacro
    {
        static Texture2D _mid, _wide, _far, _rockMid, _rockWide, _rockFar;   // rock material maps (_FlRockMid / _FlRockFar: R rock, G scree, B tone, A streaks; Tools/VenueBake/bake_venue_rock.py); missing = a black 1x1, so no rock
        static readonly Texture2D[] _hMid = new Texture2D[4], _hFar = new Texture2D[4];   // horizon maps (FoilLabTerrainShadow.hlsl): 4 RGBA8 each, 16 azimuths
        static string _lake;

        public static void Apply(string lake)
        {
            if (lake != "garda") { Clear(); return; }
            if (_lake != lake || _mid == null || _far == null)
            {
                Release();
                _mid = Load("TerrainMacro/garda-mid-macro", "garda macro mid");
                _wide = Load("TerrainMacro/garda-wide-macro", "garda macro wide");   // optional: without it mid blends straight into far
                _far = Load("TerrainMacro/garda-far-macro", "garda macro far");
                _rockWide = _wide != null ? Load("TerrainMacro/garda-wide-rock", "garda rock wide") ?? Blank() : null;
                _rockMid = Load("TerrainMacro/garda-mid-rock", "garda rock mid") ?? Blank();
                _rockFar = Load("TerrainMacro/garda-far-rock", "garda rock far") ?? Blank();
                _lake = lake;
            }
            if (_hMid[0] == null || _hFar[0] == null) LoadHorizon();
            bool ok = _mid != null && _far != null;
            Shader.SetGlobalTexture("_FlMacroMid", ok ? _mid : null);
            Shader.SetGlobalTexture("_FlMacroFar", ok ? _far : null);
            bool wideOk = ok && _wide != null;
            Shader.SetGlobalTexture("_FlMacroWide", wideOk ? _wide : null);
            Shader.SetGlobalTexture("_FlRockWide", wideOk ? _rockWide : null);
            Shader.SetGlobalFloat("_FlMacroWideOn", wideOk ? 1f : 0f);
            Shader.SetGlobalTexture("_FlRockMid", ok ? _rockMid : null);
            Shader.SetGlobalTexture("_FlRockFar", ok ? _rockFar : null);
            Shader.SetGlobalFloat("_FlMacroOn", ok ? 1f : 0f);
            Shader.SetGlobalFloat("_FlPrealpine", ok ? 1f : 0f);
            BindHorizon(ok);
        }

        // Horizon maps: bilinear, clamped, no mips (the shader samples LOD 0; the maps are magnified at every viewing distance). Fail soft: any missing file = no terrain shadows.
        static void LoadHorizon()
        {
            bool all = true;
            for (int i = 0; i < 4; i++)
            {
                if (_hMid[i] == null) _hMid[i] = Load("TerrainMacro/garda-mid-horizon" + i, "garda horizon mid " + i, false);
                if (_hFar[i] == null) _hFar[i] = Load("TerrainMacro/garda-far-horizon" + i, "garda horizon far " + i, false);
                all &= _hMid[i] != null && _hFar[i] != null;
            }
            if (!all) ReleaseHorizon();
        }

        static void BindHorizon(bool macroOk)
        {
            bool on = macroOk && _hMid[0] != null && _hFar[0] != null;
            for (int i = 0; i < 4; i++)
            {
                Shader.SetGlobalTexture("_FlHorizonMid" + i, on ? _hMid[i] : null);
                Shader.SetGlobalTexture("_FlHorizonFar" + i, on ? _hFar[i] : null);
            }
            Shader.SetGlobalFloat("_FlHorizonOn", on ? 1f : 0f);
        }

        static void ReleaseHorizon()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_hMid[i] != null) Object.Destroy(_hMid[i]);
                if (_hFar[i] != null) Object.Destroy(_hFar[i]);
                _hMid[i] = _hFar[i] = null;
            }
        }

        static void Clear()
        {
            Release(); ReleaseHorizon(); _lake = null;
            Shader.SetGlobalFloat("_FlMacroOn", 0f);
            Shader.SetGlobalFloat("_FlPrealpine", 0f);
            Shader.SetGlobalTexture("_FlMacroMid", null);
            Shader.SetGlobalTexture("_FlMacroFar", null);
            Shader.SetGlobalTexture("_FlMacroWide", null);
            Shader.SetGlobalTexture("_FlRockWide", null);
            Shader.SetGlobalFloat("_FlMacroWideOn", 0f);
            Shader.SetGlobalTexture("_FlRockMid", null);
            Shader.SetGlobalTexture("_FlRockFar", null);
            BindHorizon(false);
        }

        static void Release()
        {
            if (_mid != null) Object.Destroy(_mid);
            if (_far != null) Object.Destroy(_far);
            if (_wide != null) Object.Destroy(_wide);
            if (_rockWide != null) Object.Destroy(_rockWide);
            if (_rockMid != null) Object.Destroy(_rockMid);
            if (_rockFar != null) Object.Destroy(_rockFar);
            _mid = _wide = _far = _rockMid = _rockWide = _rockFar = null;
        }

        static Texture2D Blank()
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "garda rock none", wrapMode = TextureWrapMode.Clamp };
            t.SetPixel(0, 0, new Color(0, 0, 0, 0)); t.Apply(false, true);
            return t;
        }

        static Texture2D Load(string rel, string name, bool mips = true)
        {
            try
            {
                var ta = Resources.Load<TextAsset>(rel); var png = ta != null ? ta.bytes : null;
                if (png == null) { Debug.LogWarning("TerrainMacro: " + rel + " not found; Garda keeps the plain ground"); return null; }
                byte[] rgba = EnvironmentView.DecodeShorePng(png);   // RGBA8, web row order, exact
                int w = (int)System.Math.Round(System.Math.Sqrt(rgba.Length / 4.0));
                if (w < 2 || w * w * 4 != rgba.Length) { Debug.LogWarning("TerrainMacro: " + rel + " is not square"); return null; }
                var t = new Texture2D(w, w, TextureFormat.RGBA32, mips, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = mips ? FilterMode.Trilinear : FilterMode.Bilinear, anisoLevel = mips ? 8 : 0 };
                t.SetPixelData(rgba, 0);
                t.Apply(mips, true);
                return t;
            }
            catch (System.Exception ex) { Debug.LogWarning("TerrainMacro: " + rel + ": " + ex.Message); return null; }
        }
    }
}
