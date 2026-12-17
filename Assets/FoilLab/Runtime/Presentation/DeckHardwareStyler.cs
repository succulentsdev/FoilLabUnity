// DeckHardwareStyler.cs — close-range finishes for the first-person view: deck hardware, trampoline and running rigging on FoilLab/BoatLit
// materials (the project's HDRP-PBR boat shader), picked by renderer / material name. Applied after BoatMaterialDetails.ApplyTo
// (which leaves trampoline, rope, sheet and wire parts alone), so it only refines what that pass skips or leaves generic.
//   brushed / anodised alloy  metallic 0.90, smoothness 0.55   (traveler track, crossbeams, mast step, tiller crossbar)
//   stainless fittings        metallic 1.00, smoothness 0.86   (blocks, ratchets, cam cleats, chainplates, shackles, shrouds)
//   tiller extension grip     metallic 0.00, smoothness 0.30
//   trampoline                open-mesh detail (slope + roughness + cavity), smoothness 0.20, matte; sheen comes from wetness (_Wetness)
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

        static bool Has(string n, params string[] keys) { foreach (var k in keys) if (n.Contains(k)) return true; return false; }

        /// <summary>Which close-up part a renderer / material name describes (lower-cased match, hull / sail / crew / glass excluded).</summary>
        public static Part Classify(string rendererName, string materialName)
        {
            string n = ((rendererName ?? "") + " " + (materialName ?? "")).ToLowerInvariant();
            if (Has(n, "crew", "helmet", "skin", "sailor", "glass", "window", "visor", "sail", "gelcoat", "hull", "waterline", "antifoul", "decal")) return Part.None;
            if (Has(n, "extension", "hiking", "tiller_ext", "tillerext", "grip")) return Part.Grip;
            if (Has(n, "tramp", "webbing", "mesh_", "netting")) return Part.Trampoline;
            if (Has(n, "anodized", "anodised")) return Part.Alloy;   // anodised alloy is satin, never polished, whatever the part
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
                    BoatMaterialDetails.MetalFloor(m);
                    break;
                case Part.Stainless:   // polished 316: metallic 1.0, smoothness 0.86
                    m.SetFloat(_Metalness, 1f); m.SetFloat(_Roughness, 0.14f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.Dry));
                    m.SetVector(_Detail, new Vector4(0.008f, 20f, 0.10f, 0f));   // handling marks and water spots in the polish, so the mirror isn't uniform
                    BoatMaterialDetails.MetalFloor(m);
                    break;
                case Part.Grip:   // matte composite / foam grip: smoothness 0.30
                    m.SetFloat(_Metalness, 0f); m.SetFloat(_Roughness, 0.70f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.Stipple));
                    m.SetVector(_Detail, new Vector4(0.25f, 10f, 0.15f, 0.2f));
                    break;
                case Part.Trampoline:   // woven mesh: smoothness 0.20, weave slope + cavity; _Wetness (DeckWetnessController) adds the sheen
                    m.SetFloat(_Metalness, 0f); m.SetFloat(_Roughness, 0.80f); m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetTexture(_DetailMap, WeaveMap());
                    m.SetVector(_Detail, new Vector4(0.9f, 18f, 0.22f, 0.7f));   // 3.5 mm strand pitch; the open holes go dark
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

        /// <summary>The trampoline's open mesh (BoatMaterialDetails.Pattern.TrampMesh: its mips keep the weave rough at a distance instead of fading to a flat sheet).</summary>
        public static Texture2D WeaveMap() => BoatMaterialDetails.Get(BoatMaterialDetails.Pattern.TrampMesh);
    }
}
