// DeckHardwareStyler.cs — close-range finishes for the first-person view: deck hardware, trampoline and running rigging on FoilLab/BoatLit
// materials (the project's HDRP-PBR boat shader), picked by renderer / material name. Applied after BoatMaterialDetails.ApplyTo
// (which leaves trampoline, rope, sheet and wire parts alone), so it only refines what that pass skips or leaves generic.
//   brushed / anodised alloy  metallic 0.90, smoothness 0.55   (traveler track, crossbeams, mast step, tiller crossbar)
//   stainless fittings        metallic 1.00, smoothness 0.86   (blocks, ratchets, cam cleats, chainplates, shackles, shrouds)
//   tiller extension grip     metallic 0.00, smoothness 0.30
//   trampoline                woven-mesh detail (slope + roughness + cavity), smoothness 0.20, matte; sheen comes from wetness (_Wetness)
//   braided rope              braid detail, smoothness 0.20
// Idempotent and allocation-free after the first call for a given material. Crew, sails, glass and the hull gelcoat are never touched.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class DeckHardwareStyler
    {
        public enum Part { None, Alloy, Stainless, Grip, Trampoline, Rope }

        static readonly int _Roughness = Shader.PropertyToID("_Roughness");
        static readonly int _Metalness = Shader.PropertyToID("_Metalness");
        static readonly int _DetailMap = Shader.PropertyToID("_DetailMap");
        static readonly int _Detail = Shader.PropertyToID("_Detail");
        static readonly int _Coat = Shader.PropertyToID("_Coat");
        static readonly int _Cloth = Shader.PropertyToID("_Cloth");
        static readonly int _Glass = Shader.PropertyToID("_Glass");
        static readonly int _EnvIntensity = Shader.PropertyToID("_EnvIntensity");

        static Texture2D _weave;

        static bool Has(string n, params string[] keys) { foreach (var k in keys) if (n.Contains(k)) return true; return false; }

        /// <summary>Which close-up part a renderer / material name describes (lower-cased match, hull / sail / crew / glass excluded).</summary>
        public static Part Classify(string rendererName, string materialName)
        {
            string n = ((rendererName ?? "") + " " + (materialName ?? "")).ToLowerInvariant();
            if (Has(n, "crew", "helmet", "skin", "sailor", "glass", "window", "visor", "sail", "gelcoat", "hull", "waterline", "antifoul", "decal")) return Part.None;
            if (Has(n, "extension", "hiking", "tiller_ext", "tillerext", "grip")) return Part.Grip;
            if (Has(n, "tramp", "webbing", "mesh_", "netting")) return Part.Trampoline;
            if (Has(n, "block", "cleat", "ratchet", "chainplate", "shackle", "stainless", "shroud", "stay", "fairlead", "ring", "pin", "fitting", "hardware")) return Part.Stainless;
            if (Has(n, "rope", "sheet", "halyard", "braid", "trapeze", "line", "dyneema", "control")) return Part.Rope;
            if (Has(n, "traveler", "traveller", "track", "crossbeam", "beam", "crossbar", "tiller", "mast", "step", "alloy", "alu", "frame", "boom")) return Part.Alloy;
            return Part.None;
        }

        /// <summary>Restyle every BoatLit material under root by what its parts are. Safe to call repeatedly.</summary>
        public static void ApplyTo(Transform root)
        {
            if (root == null) return;
            var seen = new HashSet<Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !seen.Add(m) || !m.HasProperty(_Detail)) continue;
                    if ((m.HasProperty(_Cloth) && m.GetVector(_Cloth).x > 0.5f) || (m.HasProperty(_Glass) && m.GetVector(_Glass).x > 0.5f)) continue;
                    Style(m, Classify(r.gameObject.name, m.name));
                }
            }
        }

        public static void Style(Material m, Part p)
        {
            if (m == null || p == Part.None) return;
            switch (p)
            {
                case Part.Alloy:   // brushed / anodised aluminium: metallic 0.90, smoothness 0.55
                    m.SetFloat(_Metalness, 0.90f); m.SetFloat(_Roughness, 0.45f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.Dry));
                    m.SetVector(_Detail, new Vector4(0.02f, 14f, 0.12f, 0.05f));   // fine brushed grain
                    break;
                case Part.Stainless:   // polished 316: metallic 1.0, smoothness 0.86
                    m.SetFloat(_Metalness, 1f); m.SetFloat(_Roughness, 0.14f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetVector(_Detail, Vector4.zero);
                    break;
                case Part.Grip:   // matte composite / foam grip: smoothness 0.30
                    m.SetFloat(_Metalness, 0f); m.SetFloat(_Roughness, 0.70f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.Stipple));
                    m.SetVector(_Detail, new Vector4(0.25f, 10f, 0.15f, 0.2f));
                    break;
                case Part.Trampoline:   // woven mesh: smoothness 0.20, weave slope + cavity; _Wetness (DeckWetnessController) adds the sheen
                    m.SetFloat(_Metalness, 0f); m.SetFloat(_Roughness, 0.80f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, WeaveMap());
                    m.SetVector(_Detail, new Vector4(0.9f, 22f, 0.18f, 0.45f));
                    m.SetFloat(_EnvIntensity, 0.7f);
                    break;
                case Part.Rope:   // braided line: smoothness 0.20
                    m.SetFloat(_Metalness, 0f); m.SetFloat(_Roughness, 0.80f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.Braid));
                    m.SetVector(_Detail, new Vector4(0.8f, 40f, 0.15f, 0.35f));
                    m.SetFloat(_EnvIntensity, 0.8f);
                    break;
            }
        }

        /// <summary>Tileable 2x2 basket weave, 8 px per strand pair: RG slope (0.5-centred), B roughness offset, A cavity (gaps between strands dark).</summary>
        public static Texture2D WeaveMap()
        {
            if (_weave != null) return _weave;
            const int N = 128, cell = 8;
            var h = new float[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x / cell, cy = y / cell;
                    float fx = ((x % cell) + 0.5f) / cell, fy = ((y % cell) + 0.5f) / cell;
                    bool over = ((cx + cy) & 1) == 0;
                    float rib = over ? Mathf.Sin(Mathf.PI * fx) : Mathf.Sin(Mathf.PI * fy);   // a strand's round cross-section
                    h[y * N + x] = Mathf.Pow(Mathf.Max(rib, 0f), 0.6f) * (over ? 1f : 0.7f);
                }
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float hx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
                    float hy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
                    float v = h[y * N + x];
                    px[y * N + x] = new Color(Mathf.Clamp01(0.5f + hx * 0.8f), Mathf.Clamp01(0.5f + hy * 0.8f), Mathf.Clamp01(0.5f + (0.5f - v) * 0.4f), 0.45f + 0.55f * v);
                }
            _weave = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "FoilLab trampoline weave", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            _weave.SetPixels(px); _weave.Apply(true, true);
            return _weave;
        }
    }
}
