// BoatMaterialDetails.cs — the close-up surface of the boats (Docs/HDRP_BOAT_MATERIALS.md). Builds three small tileable detail maps once,
// on first use, and caches them for the session (no assets, nothing paid, nothing on disk):
//   - non-skid deck: raised diamond grip on a 6 mm pitch with sand grit, rough and pitted
//   - carbon / aramid weave: a 2x2 twill of 2 mm tows, the tows lying across each other trading roughness (the carbon "checker")
//   - gelcoat: broad, soft mould waviness (no grain), for liquid-smooth white fibreglass; dry: a faint stipple for satin paint and wraps
// Each is 256² linear RGBA with its own mip chain: RG the height slope, B a roughness offset (both 0.5-centred), A cavity (1 = open).
// The mips are filtered here, not by the GPU: a mip's roughness grows by the slope variance it averaged away (Toksvig), so grit and
// weave turn into a duller surface at a distance instead of fading back to plastic. Uploaded once and made non-readable.
// ApplyTo(root) then sets FoilLab/BoatLit's detail, clear coat and albedo cap on a boat's materials by what each part is (its renderer
// and material names first, the baked colour / roughness / metalness signature when unnamed): painted hull and coachroof, non-skid deck
// and pads, carbon spars and foils, anodised alloy, laminate sails. Crew, glass, nets, rope, wire and hardware are left alone.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class BoatMaterialDetails
    {
        public enum Pattern { NonSkid, CarbonWeave, Gelcoat, Dry, Stipple, Pebble, Braid, SailWeave, OrangePeel, TrampMesh }
        public enum Kind { None, Gelcoat, Paint, NonSkid, Carbon, Anodized, Sail, Metal, Foil, Rope }

        public const int Size = 256;

        static Texture2D _nonSkid, _carbon, _gelcoat, _dry, _stipple, _pebble, _braid, _sailWeave, _orangePeel, _trampMesh;

        static readonly int _BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int _Macro = Shader.PropertyToID("_Macro");
        static readonly int _Roughness = Shader.PropertyToID("_Roughness");
        static readonly int _Metalness = Shader.PropertyToID("_Metalness");
        static readonly int _Cloth = Shader.PropertyToID("_Cloth");
        static readonly int _DetailMap = Shader.PropertyToID("_DetailMap");
        static readonly int _Detail = Shader.PropertyToID("_Detail");
        static readonly int _Coat = Shader.PropertyToID("_Coat");
        static readonly int _Transmit = Shader.PropertyToID("_Transmit");
        static readonly int _DeckMap = Shader.PropertyToID("_DeckMap");
        static readonly int _Deck = Shader.PropertyToID("_Deck");
        static readonly int _PeelMap = Shader.PropertyToID("_PeelMap");
        static readonly int _Peel = Shader.PropertyToID("_Peel");
        static readonly int _PrintMap = Shader.PropertyToID("_PrintMap");
        static readonly int _Print = Shader.PropertyToID("_Print");

        /// <summary>The cached map for a pattern, built on first use (and again if something destroyed it).</summary>
        public static Texture2D Get(Pattern p)
        {
            switch (p)
            {
                case Pattern.NonSkid: return _nonSkid != null ? _nonSkid : (_nonSkid = Build(p));
                case Pattern.CarbonWeave: return _carbon != null ? _carbon : (_carbon = Build(p));
                case Pattern.Dry: return _dry != null ? _dry : (_dry = Build(p));
                case Pattern.Stipple: return _stipple != null ? _stipple : (_stipple = Build(p));
                case Pattern.Pebble: return _pebble != null ? _pebble : (_pebble = Build(p));
                case Pattern.Braid: return _braid != null ? _braid : (_braid = Build(p));
                case Pattern.SailWeave: return _sailWeave != null ? _sailWeave : (_sailWeave = Build(p));
                case Pattern.OrangePeel: return _orangePeel != null ? _orangePeel : (_orangePeel = Build(p));
                case Pattern.TrampMesh: return _trampMesh != null ? _trampMesh : (_trampMesh = Build(p));
                default: return _gelcoat != null ? _gelcoat : (_gelcoat = Build(p));
            }
        }

        // ---- materials --------------------------------------------------------------------------------------------------------------

        /// <summary>Give every FoilLab/BoatLit material under root its close-up surface. Shared materials are set once; a material that
        /// any crew renderer uses (under a "Group" node, as the class bakes put the sailors) is left alone, and so is a part that
        /// Classify can't place. Safe to call again: parts already set classify as they are or as None, which changes nothing.</summary>
        public static void ApplyTo(Transform root)
        {
            if (root == null) return;
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var crew = new HashSet<Material>();
            foreach (var r in renderers)
                if (UnderCrew(r.transform, root)) foreach (var m in r.sharedMaterials) if (m != null) crew.Add(m);
            var kinds = new Dictionary<Material, Kind>();
            var partNames = new Dictionary<Material, string>();
            foreach (var r in renderers)
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || crew.Contains(m) || !m.HasProperty(_Detail)) continue;   // BoatLit only
                    var k = Classify(r.gameObject.name, m);
                    if (!partNames.ContainsKey(m)) partNames[m] = r.gameObject.name;
                    if (!kinds.TryGetValue(m, out var prev) || prev == Kind.None) kinds[m] = k;
                }
            foreach (var kv in kinds) if (kv.Value != Kind.None) Set(kv.Key, kv.Value);
            var lib = BoatPbrLibrary.Load();
            if (lib != null && Environment.GetEnvironmentVariable("FOILLAB_NO_PBR") != "1")   // FOILLAB_NO_PBR=1: the procedural maps, for before / after captures
                foreach (var kv in kinds)
                {
                    if (Environment.GetEnvironmentVariable("FOILLAB_PBR_LOG") == "1") Debug.Log("PBRLOG " + root.name + " | " + kv.Key.name + " | " + kv.Value);
                    if (!ApplyPbr(kv.Key, lib, partNames.TryGetValue(kv.Key, out var pn) ? pn : null) && kv.Value == Kind.Gelcoat) ApplyGelcoatScan(kv.Key, lib);
                }
        }

        /// <summary>White fibreglass (every Kind.Gelcoat part): the scanned "fiberglass" map under the same full clear coat as before, so the gloss
        /// stays and the surface gains real orange-peel and polish variation.</summary>
        static void ApplyGelcoatScan(Material m, BoatPbrLibrary lib)
        {
            if (!lib.TryGet("fiberglass", out var e)) return;
            m.SetTexture(_DetailMap, e.detail);
            // authentic hand-laid gelcoat: no fine grain. One broad tile (1.8 / m, ~0.55 m): a slope of 0.02 bends reflected horizon lines a little (mould waviness),
            // and the scan's roughness (+-0.018 about its mean) x1.5 gives +-0.05-0.08 of dried water spots and wax streaks. Cavity is left almost alone.
            m.SetVector(_Detail, new Vector4(0.04f, 1.8f, 0.8f, 0f));
        }

        // ---- scanned PBR maps (Editor/BoatLitPbrPacker.cs) ----------------------------------------------------------------------------
        // One rule per boat material name (substring, lower case): the packed map, tint, target smoothness, normal strength, tiles per metre,
        // roughness amplitude, metalness (-1 = leave) and whether the scan's albedo replaces the colour. Order matters: first match wins.
        struct PbrRule
        {
            public string Key, Map; public Color Tint; public float Smooth, Bump, Tiles, RoughAmp, Metal, Cavity; public bool Albedo, Coat;
            public PbrRule(string key, string map, Color tint, float smooth, float bump, float tiles, float rough = 0.5f, float metal = -1f, float cavity = 0.25f, bool albedo = false, bool coat = false)
            { Key = key; Map = map; Tint = tint; Smooth = smooth; Bump = bump; Tiles = tiles; RoughAmp = rough; Metal = metal; Cavity = cavity; Albedo = albedo; Coat = coat; }
        }

        static readonly Color Keep = new Color(-1f, 0f, 0f, 0f);   // r < 0: keep the material's own colour
        // Scan rules follow the same principles as the gelcoat: tiles are dense (a scan is ~5-25 cm of real surface, so 8-40 per metre, never a few per boat),
        // gains are high (scans have low contrast), and nothing is sampled through the mesh UVs (they stretch): detail is triplanar in metres on the object.
        // The IMOCA 60 rules (grip, satin grey, solar, rope, stainless) were removed: it is back on the procedural matte maps. Add rules here to opt a material into a scan.
        static readonly PbrRule[] PbrRules =
        {
            // metal masts and booms: the scanned matte metal, tinted per boat (smoothness ~0.4, metal 0.9, a 20 cm tile of fine brushed grain)
            new PbrRule("mast_anodized_black", "mattemetal", new Color(0.125f, 0.13f, 0.14f, 1f), 0.42f, 0.5f, 5f, 1.5f, 0.85f, 0.2f),   // Hobie 16: black-anodised alloy
            new PbrRule("f27_brushedmetal", "mattemetal", new Color(0.74f, 0.76f, 0.78f, 1f), 0.45f, 0.5f, 5f, 1.5f, 0.9f, 0.2f),       // Corsair F27: natural mill-finish alloy mast, boom, diamonds
            new PbrRule("anodized_spar", "mattemetal", new Color(0.70f, 0.72f, 0.75f, 1f), 0.45f, 0.5f, 5f, 1.5f, 0.88f, 0.2f),         // Laser / ILCA: silver anodised alloy
            // catamaran trampolines (Hobie 14 "tramp" mesh, GLB "Trampoline_Mesh" / "Trampoline_Net" / F27_TrampolineMesh): the scanned woven fabric, scan colour kept
            // Hobie 16 master: hems, lacing, webbing and grommets on the trampoline keep their own colour (they would match " tramp" by part name below).
            new PbrRule("mat_trampoline_lacing", "alttrampolinefabric", Keep, 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f),
            new PbrRule("mat_tramp_hem", "alttrampolinefabric", Keep, 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f),
            new PbrRule("mat_webbing_black", "alttrampolinefabric", Keep, 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f),
            new PbrRule("mat_grommet_metal", "polishedaluminum", Keep, 0.8f, 0.15f, 14f, 2f, 0.95f, 0.2f),
            new PbrRule("trampoline_mesh", "alttrampolinefabric", new Color(1f, 1f, 1f, 1f), 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f, true),
            new PbrRule("trampoline_net", "alttrampolinefabric", new Color(1f, 1f, 1f, 1f), 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f, true),
            new PbrRule(" tramp", "alttrampolinefabric", new Color(1f, 1f, 1f, 1f), 0.2f, 0.9f, 28f, 1.5f, 0f, 0.5f, true),
            new PbrRule("lifeline", "steelcable", Keep, 0.55f, 0.6f, 40f, 2f, 0.9f, 0.3f),
            new PbrRule("shroud", "steelcable", Keep, 0.55f, 0.6f, 40f, 2f, 0.9f, 0.3f),
            new PbrRule("stanchion", "polishedaluminum", Keep, 0.8f, 0.15f, 14f, 2f, 0.95f, 0.2f),
        };

        /// <summary>If the material is one the scanned library covers, swap its procedural detail for the packed map (smoothness, tint and
        /// normal strength per rule). Returns whether a rule applied.</summary>
        public static bool ApplyPbr(Material m, BoatPbrLibrary lib, string partName = null)
        {
            if (m == null || lib == null || !m.HasProperty(_Detail)) return false;
            string n = ((m.name ?? "") + " " + (partName ?? "")).ToLowerInvariant();
            foreach (var r in PbrRules)
            {
                if (n.IndexOf(r.Key, StringComparison.Ordinal) < 0 || !lib.TryGet(r.Map, out var e)) continue;
                m.SetTexture(_DetailMap, e.detail);
                m.SetVector(_Detail, new Vector4(r.Bump, r.Tiles, r.RoughAmp, r.Cavity));
                m.SetFloat(_Roughness, 1f - r.Smooth);
                if (r.Metal >= 0f) m.SetFloat(_Metalness, r.Metal);
                // A trampoline that ships its own cloth map (Hobie 16: black woven mesh) keeps that map and its colour; the scan only adds relief.
                var own = r.Albedo ? m.GetTexture("_BaseMap") : null;
                bool ownCloth = own != null && own.name.IndexOf("_tramp_", StringComparison.OrdinalIgnoreCase) >= 0;
                if (r.Tint.r >= 0f && !ownCloth) m.SetColor(_BaseColor, r.Tint);
                if (r.Albedo && e.albedo != null && !ownCloth)
                {   // the scan's own colour, tiled over the mesh UVs at the same density as the detail (a 5-25 cm weave)
                    m.SetTexture("_BaseMap", e.albedo);
                    m.SetTextureScale("_BaseMap", new Vector2(r.Tiles, r.Tiles));
                }
                m.SetVector(_Coat, r.Coat ? new Vector4(1f, 0.95f, 1f, 0.5f) : new Vector4(0f, 0.95f, 1f, 0f));
                return true;
            }
            return false;
        }

        static bool UnderCrew(Transform t, Transform root)
        {
            for (var p = t; p != null && p != root; p = p.parent)
                if (p.name == "Group" || p.name.IndexOf("crew", StringComparison.OrdinalIgnoreCase) >= 0 || p.name.IndexOf("sailor", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static bool Has(string s, params string[] keys)
        {
            foreach (var k in keys) if (s.IndexOf(k, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        /// <summary>What a boat part is, from its renderer and material names, else from the baked colour / roughness / metalness.</summary>
        public static Kind Classify(string rendererName, Material m)
        {
            var k = ClassifyPart(rendererName, m);
            if (k != Kind.Paint) return k;
            string n = ((rendererName ?? "") + " " + (m.name ?? "")).ToLowerInvariant();
            Color c = m.HasProperty(_BaseColor) ? m.GetColor(_BaseColor) : Color.white;
            // unpainted white fibreglass: a light hull / coachroof / topside, or named for it; coloured and dark panels, graphics and wraps stay satin paint
            return Has(n, "gelcoat") || (Has(n, "hull", "coach", "cabin", "topside", "transom") && Mathf.Min(c.r, Mathf.Min(c.g, c.b)) >= 0.55f) ? Kind.Gelcoat : Kind.Paint;
        }

        static Kind ClassifyPart(string rendererName, Material m)
        {
            if (m.HasProperty(_Cloth) && m.GetVector(_Cloth).x > 0.5f) return Kind.Sail;   // ClassBoatView's sail cloth
            string n = ((rendererName ?? "") + " " + (m.name ?? "")).ToLowerInvariant();
            Color c = m.HasProperty(_BaseColor) ? m.GetColor(_BaseColor) : Color.white;
            float lum = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float rough = m.HasProperty(_Roughness) ? m.GetFloat(_Roughness) : 0.5f;
            float metal = m.HasProperty(_Metalness) ? m.GetFloat(_Metalness) : 0f;

            if (Has(n, "f27_whitegelcoat")) return Kind.Gelcoat;   // Corsair F27 set: glossy white fibreglass on the floats, beams and cabin parts (not satin paint)
            if (Has(n, "f27_brushedmetal")) return Kind.Metal;
            if (Has(n, "f27_blackanodized")) return Kind.Anodized;
            if (Has(n, "braid") && !Has(n, "crew")) return Kind.Rope;   // dyneema running rigging on deck (before the generic rope / line / sheet exclusion)
            if (Has(n, "cabingelcoat", "livery_navy")) return Kind.Gelcoat;   // the IMOCA coachroof: glossy white fibreglass (before the generic "cabin" paint rule)
            if (Has(n, "crew", "helmet", "skin", "sailor", "glass", "window", "screen", "visor", "tint", "tramp", "net", "webbing", "mesh_",
                    "rope", "sheet", "line", "wire", "rigging", "shroud", "stay", "light", "lamp", "decal", "tell", "windex",
                    "shelter", "interior", "antifoul", "fallback")) return Kind.None;
            if (Has(n, "ac40_metalhardware")) return Kind.Metal;   // AC40 cockpit hardware: track car, latches, wheel hubs, hinges (before the "deck" / "gear" name rules)
            if (Has(n, "steel", "titanium", "chrome", "winch", "block", "cleat", "pedestal", "grinder", "stanchion", "lifeline", "fairlead", "shackle", "stainless") && !Has(n, "carbon")) return Kind.Metal;
            if (Has(n, "mat_deck_nonskid")) return Kind.Gelcoat;   // Hobie 16 master: the deck is the same smooth moulded gelcoat as the hull sides, not a gritty grip (the grit read as dirt speckle)
            if (Has(n, "nonskid", "non_skid", "non-skid", "eva", "grip") || n.StartsWith("pad") || Has(n, "_pad", " pad")) return Kind.NonSkid;
            if (Has(n, "foilarm", "foil_arm", "rudder", "foil_himod", "foil_hi", "keel", "appendage") && !Has(n, "pocket", "slot")) return Kind.Foil;   // wet-sanded composite foils, ahead of the generic carbon rule
            if (Has(n, "carbon", "hi_mod", "himod", "wing_flap")) return Kind.Carbon;
            if (Has(n, "mast", "boom", "spar", "spreader", "pole", "bowsprit", "tiller", "extension"))
                return metal >= 0.5f || Has(n, "alloy", "alu") ? Kind.Anodized : lum < 0.08f ? Kind.Carbon : Kind.Paint;
            if (Has(n, "frame", "rack", "beam", "crossbar", "alloy", "alu")) return metal >= 0.5f || Has(n, "alloy", "alu") ? Kind.Anodized : Kind.Paint;
            if (Has(n, "trim", "gloss", "livery", "coach", "cabin", "hull", "stripe", "topside", "transom", "paint", "gelcoat")) return Kind.Paint;
            if (Has(n, "foil", "rudder", "board", "keel", "fin", "appendage", "flap", "wing")) return Kind.Foil;
            if (Has(n, "deck", "cockpit", "floor", "walk")) return Kind.NonSkid;
            if (Has(n, "metal", "hardware", "fitting", "part")) return Kind.None;
            // unnamed baked parts: the classBoats.js carbon signature (near-black, a little metal, satin)
            if (lum < 0.06f && metal >= 0.15f && metal <= 0.45f && rough <= 0.42f) return Kind.Carbon;
            if (lum < 0.05f && metal < 0.1f && rough >= 0.42f && rough <= 0.55f) return Kind.Carbon;   // the Cup bakes' unnamed spars (mast, boom): near-black, no metal, satin
            return Kind.None;
        }

        /// <summary>Set one material's detail, coat and albedo cap for its kind (Kind.None clears them back to the plain look).</summary>
        public static void Set(Material m, Kind k)
        {
            if (m == null || !m.HasProperty(_Detail)) return;
            if (m.HasProperty(_Macro)) m.SetVector(_Macro, new Vector4(0f, 1.2f, 0f, 0f));
            if (m.HasProperty(_Deck)) m.SetVector(_Deck, Vector4.zero);   // only a gelcoat hull turns its upward faces into deck
            if (m.HasProperty(_Peel)) { m.SetVector(_Peel, Vector4.zero); m.SetVector(_Print, Vector4.zero); }   // only gelcoat has orange peel and print-through
            switch (k)
            {
                case Kind.Gelcoat:   // moulded white fibreglass: liquid-glossy under a full clear coat, faint roughness breakup (water spots, buffing streaks), normals near flat; albedo capped ~0.82
                    m.SetTexture(_DetailMap, Get(Pattern.Gelcoat));
                    m.SetVector(_Detail, new Vector4(0.04f, 4f, 0.16f, 0f));   // mould waviness slope 0.04
                    m.SetFloat(_Roughness, 0.28f); m.SetFloat(_Metalness, 0f);   // resin base smoothness 0.72 under the glaze
                    m.SetVector(_Coat, new Vector4(1f, 0.84f, 0.66f, 1f));   // 0.84: sharp enough for the orange peel below to break the highlight up (0.75 was an even satin glaze: porcelain)
                    if (m.HasProperty(_Peel))
                    {   // sprayed gelcoat up close: 4 mm orange-peel dimples in the coat (slope 0.035, 30% reaching the base) with fine scuff dulling, the woven roving's
                        // 1 cm print-through under it, and a warm subsurface wrap at the terminator (polyester is translucent, porcelain is not)
                        m.SetTexture(_PeelMap, Get(Pattern.OrangePeel)); m.SetVector(_Peel, new Vector4(0.008f, 5f, 0.04f, 0.1f));   // was 0.035 / 0.10 / 0.3: under a low sun the dimples glittered as speckle
                        m.SetTexture(_PrintMap, Get(Pattern.SailWeave)); m.SetVector(_Print, new Vector4(0.010f, 12.5f, 0.45f, 0f));
                    }
                    // the coat is broken up +-0.07 by _Macro.w below (salt-dulled .. fresh wax); albedo capped at 0.66 linear (sRGB #D2D4D0), the true white-paint range
                    if (m.name.IndexOf("gelcoat", System.StringComparison.OrdinalIgnoreCase) >= 0 && m.HasProperty(_BaseColor))
                        m.SetColor(_BaseColor, new Color(0.63f, 0.645f, 0.62f, 1f));   // marine gelcoat off-white, linear 0.63 = sRGB ~#D0D2CE (was 0.84 = #ECECE9, which clipped the midday tonemapper and flattened the curves)
                    else if (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") != null) { }   // a painted livery map (Hobie 16 hull): the shader's own cap (_Coat.z) already holds its whites at 0.66, a second clamp here only greyed the stripes and lettering
                    else if (m.HasProperty(_BaseColor))   // any other white hull / coachroof (e.g. Livery_Hull): never pure white, clamp the baked base to the same 0.66 linear ceiling
                    {
                        var bc = m.GetColor(_BaseColor);
                        m.SetColor(_BaseColor, new Color(Mathf.Min(bc.r, 0.66f), Mathf.Min(bc.g, 0.67f), Mathf.Min(bc.b, 0.66f), bc.a));
                    }
                    if (m.HasProperty(_Macro)) m.SetVector(_Macro, new Vector4(0.045f, 1.8f, 0.02f, 0.07f));   // w: clear-coat smoothness +-0.07; faint broad wax-streak / water-spot roughness (+-0.03) over ~0.5-1.5 m
                    if (m.name.IndexOf("f27_whitegelcoat", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // Corsair F27: a cooler, cleaner white (sRGB ~#D5D8D9) so sail shade doesn't turn it clay-grey, a touch more sky in the gloss and fill, +-0.04 roughness breakup
                        m.SetColor(_BaseColor, new Color(0.67f, 0.69f, 0.70f, 1f));
                        m.SetFloat("_EnvIntensity", 1.25f);
                        if (m.HasProperty(_Macro)) m.SetVector(_Macro, new Vector4(0.04f, 1.8f, 0.02f, 0.07f));
                    }
                    break;
                case Kind.Paint:     // satin marine enamel / vinyl wrap: diffuse-dominant (smoothness ~0.42), no clear coat, a faint dry micro-texture
                    m.SetTexture(_DetailMap, Get(Pattern.Dry));
                    m.SetVector(_Detail, new Vector4(0.01f, 5f, 0.2f, 0f));
                    m.SetFloat(_Roughness, 0.58f); m.SetFloat(_Metalness, 0f);
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    if (m.name.IndexOf("satingrey", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // IMOCA secondary deck, seams and line hoods: a clean satin slate grey (smoothness ~0.38), flat normals, only broad +-0.07 weathering
                        m.SetVector(_Detail, new Vector4(0.10f, 12f, 0.28f, 0.22f));   // fine matte-paint micro-grain: scatters grazing highlights, not bumpy
                        m.SetFloat(_Roughness, 0.75f);                                    // smoothness ~0.25, still sleeker than the dead-matte pads
                        if (m.HasProperty(_Macro)) m.SetVector(_Macro, new Vector4(0.16f, 3f, 0.05f, 0f));   // +-0.16 over ~0.3-1 m patches plus fore-aft wipe streaks
                    }
                    break;
                case Kind.NonSkid:   // moulded diamond grip with grit: rough (smoothness ~0.3), no coat, pits a little darker
                    if (m.name.IndexOf("coarse", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // raised 3D non-skid pads (IMOCA foredeck): dead matte (smoothness ~0.16), a tactile pebble / sand grit, salt and wear blotching in the roughness
                        m.SetTexture(_DetailMap, Get(Pattern.Pebble));
                        m.SetVector(_Detail, new Vector4(0.8f, 4f, 0.30f, 0.3f));   // one tile = 25 cm: fine pebbles ~2.5 mm / 1.3 mm, subtle micro-relief that shows through the light, not sandpaper
                        m.SetFloat(_Roughness, 0.84f); m.SetFloat(_Metalness, 0f);
                        m.SetVector(_Coat, new Vector4(0f, 0.95f, 0.84f, 0f));
                        break;
                    }
                    if (m.name.IndexOf("deck", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // a racing yacht's painted charcoal deck (IMOCA foredeck photos): satin (smoothness ~0.22), fine random grit, no lattice
                        m.SetTexture(_DetailMap, Get(Pattern.Stipple));
                        m.SetVector(_Detail, new Vector4(0.34f, 9f, 0.20f, 0.3f));   // tight pebbled grit; pads read matte (smoothness ~0.18) against the satin-carbon seams
                        m.SetFloat(_Roughness, 0.82f); m.SetFloat(_Metalness, 0f);
                        m.SetVector(_Coat, new Vector4(0f, 0.95f, 0.84f, 0f));
                        break;
                    }
                    if (m.name.IndexOf("f27_greynonskid", System.StringComparison.OrdinalIgnoreCase) >= 0 && m.HasProperty(_BaseColor))
                        m.SetColor(_BaseColor, new Color(0.50f, 0.515f, 0.525f, 1f));   // F27 pads follow the gelcoat down (was 0.66-0.69 under 0.84): the same grey-to-white step
                    m.SetTexture(_DetailMap, Get(Pattern.NonSkid));
                    m.SetVector(_Detail, new Vector4(0.45f, 18f, 0.22f, 0.4f));
                    m.SetFloat(_Roughness, m.name.IndexOf("ac40_nonskid", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 0.79f : 0.75f); m.SetFloat(_Metalness, 0f);   // AC40 EVA pads: smoothness 0.21
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 0.84f, 0f));
                    break;
                case Kind.Carbon:    // 2x2 twill, satin (smoothness ~0.52), no wet clear coat, flat normals: the weave shows in roughness (±0.28) and 7% tone
                    m.SetTexture(_DetailMap, Get(Pattern.CarbonWeave));
                    m.SetVector(_Detail, new Vector4(0.03f, 62.5f, 0.28f, 0.07f));
                    m.SetFloat(_Roughness, m.name.IndexOf("ac40_carbonsatin", System.StringComparison.OrdinalIgnoreCase) >= 0 ? 0.46f : 0.48f); m.SetFloat(_Metalness, 0f);   // AC40 satin carbon: smoothness 0.54
                    m.SetVector(_Coat, new Vector4(0f, 0.93f, 1f, 0f));
                    if (m.name.IndexOf("imoca_carbonsatin", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // IMOCA structural deck / line hoods: weathered marine satin (smoothness ~0.32, never a mirror blob), flat normals, a 6 mm twill readable at 1.5-3 m, plus 0.8 m salt / scuff breakup
                        m.SetVector(_Detail, new Vector4(0.03f, 16f, 0.22f, 0.12f));
                        m.SetFloat(_Roughness, 0.68f);
                        m.SetVector(_Coat, new Vector4(0f, 0.9f, 1f, 0f));
                        if (m.HasProperty(_Macro)) m.SetVector(_Macro, new Vector4(0.12f, 1.25f, 0.10f, 0f));
                    }
                    if (m.HasProperty(_Deck) && m.name.IndexOf("livery", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {   // a Cup hull in one carbon mesh: its upward-facing deck is matte woven grey cloth over glossy black topsides (AC75 deck photos)
                        m.SetTexture(_DeckMap, Get(Pattern.CarbonWeave)); m.SetVector(_Deck, new Vector4(1f, 14f, 0.2f, 1.25f));
                    }
                    break;
                case Kind.Anodized:  // anodised alloy (the Hobie's spars): keeps its metal, a faint grain and a thin sealed layer
                    m.SetTexture(_DetailMap, Get(Pattern.Dry));
                    m.SetVector(_Detail, new Vector4(0.02f, 6f, 0.06f, 0f));
                    m.SetFloat(_Roughness, Mathf.Clamp(m.GetFloat(_Roughness), 0.32f, 0.42f));   // brushed satin: smoothness 0.58-0.68
                    m.SetFloat(_Metalness, Mathf.Max(m.GetFloat(_Metalness), 0.9f));
                    MetalFloor(m);
                    m.SetVector(_Coat, new Vector4(0.5f, 0.85f, 1f, 0f));
                    break;
                case Kind.Metal:     // deck hardware (winches, blocks, cleats, pedestals, rails): satin stainless / alloy, metallic, a faint brushing grain, smoothness ~0.66
                    m.SetTexture(_DetailMap, Get(Pattern.Dry));
                    m.SetVector(_Detail, new Vector4(0.02f, 8f, 0.1f, 0.05f));
                    m.SetFloat(_Roughness, 0.34f); m.SetFloat(_Metalness, 0.92f);
                    MetalFloor(m);
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    break;
                case Kind.Rope:      // braided dyneema line: matte, a tight diagonal plait in the normal and roughness
                    m.SetTexture(_DetailMap, Get(Pattern.Braid));
                    m.SetVector(_Detail, new Vector4(0.9f, 70f, 0.22f, 0.25f));
                    m.SetFloat(_Roughness, 0.85f); m.SetFloat(_Metalness, 0f);
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    break;
                case Kind.Foil:      // wet-sanded composite foils and rudders: smoothness ~0.88 under a full clear coat, near-flat normals, a faint polish breakup
                    m.SetTexture(_DetailMap, Get(Pattern.Gelcoat));
                    m.SetVector(_Detail, new Vector4(0.006f, 3f, 0.08f, 0f));
                    m.SetFloat(_Roughness, 0.12f); m.SetFloat(_Metalness, 0f);
                    m.SetVector(_Coat, new Vector4(1f, 0.95f, 1f, 0.5f));
                    break;
                case Kind.Sail:      // sail cloth (Dacron / laminate / mylar): plain weave, not carbon checker, readable at trapezed-out distance
                {
                    m.SetTexture(_DetailMap, Get(Pattern.SailWeave));
                    m.SetVector(_Detail, new Vector4(0.20f, 14f, 0.32f, 0.40f));
                    var cloth = m.GetVector(_Cloth); cloth.z = Mathf.Min(cloth.z, 0.42f); m.SetVector(_Cloth, cloth);
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetVector(_Transmit, new Vector4(0.06f, 0.045f, 0.03f, 0.6f));
                    break;
                }
                default:
                    m.SetVector(_Detail, Vector4.zero);
                    m.SetVector(_Coat, new Vector4(0f, 0.95f, 1f, 0f));
                    m.SetVector(_Transmit, Vector4.zero);
                    break;
            }
        }

        /// <summary>A metal's base colour is its mirror reflectance: black-anodised or dark-baked alloy below ~0.13 reflects no more than black plastic.
        /// Lift it to a cool dark grey, keeping the hue, so the sky and the sun show in it.</summary>
        public static void MetalFloor(Material m)
        {
            if (m == null || !m.HasProperty(_BaseColor)) return;
            var c = m.GetColor(_BaseColor); float lum = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (lum >= 0.13f) return;
            m.SetColor(_BaseColor, lum < 1e-3f ? new Color(0.125f, 0.13f, 0.14f, c.a) : new Color(c.r * 0.13f / lum, c.g * 0.13f / lum, Mathf.Min(1f, c.b * 0.14f / lum), c.a));
        }

        // ---- maps ------------------------------------------------------------------------------------------------------------------

        static Texture2D Build(Pattern p)
        {
            var levels = GenerateMips(p, Size);
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, levels.Count, true)
            {
                name = "BoatDetail_" + p, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 16, mipMapBias = p == Pattern.Pebble ? -0.5f : p == Pattern.CarbonWeave || p == Pattern.SailWeave || p == Pattern.TrampMesh ? -0.4f : 0f,
                hideFlags = HideFlags.DontSave
            };
            for (int i = 0; i < levels.Count; i++) t.SetPixels32(levels[i], i);
            t.Apply(false, true);   // mips are ours; upload once, drop the CPU copy
            return t;
        }

        /// <summary>The map's pixels at every mip (level 0 first), as uploaded. For tests and tools; Get() is the cached texture.</summary>
        public static List<Color32[]> GenerateMips(Pattern p, int size)
        {
            Generate(p, size, out var sx, out var sy, out var rough, out var cav);
            var m2 = new float[size * size];
            for (int i = 0; i < m2.Length; i++) m2[i] = sx[i] * sx[i] + sy[i] * sy[i];
            var levels = new List<Color32[]>();
            int s = size;
            while (true)
            {
                var px = new Color32[s * s];
                for (int i = 0; i < px.Length; i++)
                {
                    float var = Mathf.Max(0f, m2[i] - sx[i] * sx[i] - sy[i] * sy[i]);   // slope variance averaged away (Toksvig)
                    px[i] = new Color32(Enc(sx[i]), Enc(sy[i]), Enc(Mathf.Clamp(rough[i] + 0.6f * var, -1f, 1f)), (byte)Mathf.RoundToInt(Mathf.Clamp01(cav[i]) * 255f));
                }
                levels.Add(px);
                if (s == 1) break;
                int h = s / 2;
                sx = Down(sx, s); sy = Down(sy, s); rough = Down(rough, s); cav = Down(cav, s); m2 = Down(m2, s);
                s = h;
            }
            return levels;
        }

        static byte Enc(float v) => (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + 0.5f * v) * 255f);

        static float[] Down(float[] a, int s)
        {
            int h = s / 2; var o = new float[h * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < h; x++)
                    o[y * h + x] = 0.25f * (a[(2 * y) * s + 2 * x] + a[(2 * y) * s + 2 * x + 1] + a[(2 * y + 1) * s + 2 * x] + a[(2 * y + 1) * s + 2 * x + 1]);
            return o;
        }

        /// <summary>Level 0 of a pattern: slopes (normalised so the steepest is 1), roughness offset (-1..1), cavity (0..1). Seamless:
        /// every feature repeats a whole number of times across the tile and the slopes are taken with wrap-around differences.</summary>
        public static void Generate(Pattern p, int size, out float[] sx, out float[] sy, out float[] rough, out float[] cav)
        {
            int n = size * size;
            var h = new float[n]; rough = new float[n]; cav = new float[n];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    int i = y * size + x;
                    switch (p)
                    {
                        case Pattern.NonSkid: NonSkidAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.CarbonWeave: CarbonAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.Dry: DryAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.Stipple: StippleAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.Pebble: PebbleAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.Braid: BraidAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.SailWeave: SailWeaveAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.OrangePeel: OrangePeelAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        case Pattern.TrampMesh: TrampMeshAt(u, v, out h[i], out rough[i], out cav[i]); break;
                        default: GelcoatAt(u, v, out h[i], out rough[i], out cav[i]); break;
                    }
                }
            float mean = 0f;
            for (int i = 0; i < n; i++) mean += rough[i];
            mean /= n;
            for (int i = 0; i < n; i++) rough[i] = Mathf.Clamp(rough[i] - mean, -1f, 1f);   // the material's roughness stays the average
            sx = new float[n]; sy = new float[n];
            float max = 1e-6f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int xp = (x + 1) % size, xm = (x + size - 1) % size, yp = (y + 1) % size, ym = (y + size - 1) % size;
                    int i = y * size + x;
                    sx[i] = 0.5f * (h[y * size + xp] - h[y * size + xm]);
                    sy[i] = 0.5f * (h[yp * size + x] - h[ym * size + x]);
                    max = Mathf.Max(max, Mathf.Max(Mathf.Abs(sx[i]), Mathf.Abs(sy[i])));
                }
            for (int i = 0; i < n; i++) { sx[i] /= max; sy[i] /= max; }
        }

        // diamond grip: raised diamonds on a 45° lattice (8 per tile edge), worn smoother on top, grit everywhere, dirt in the grooves
        static void NonSkidAt(float u, float v, out float h, out float r, out float c)
        {
            const int N = 8;
            float a = Frac((u + v) * N), b = Frac((u - v) * N);
            float d = Mathf.Max(Mathf.Abs(a - 0.5f), Mathf.Abs(b - 0.5f));          // 0 at a diamond's centre, 0.5 at the groove
            float plateau = 1f - Smooth(0.26f, 0.42f, d);
            float grit = Fbm(u, v, 64, 2, 11) - 0.5f;
            float sand = Noise(u, v, 128, 29) - 0.5f;
            h = 0.6f * plateau + 0.5f * grit + 0.3f * sand;
            r = Mathf.Clamp(0.45f * (1f - plateau) - 0.25f * plateau + 0.5f * grit + 0.3f * sand, -1f, 1f);
            c = Mathf.Clamp01(0.55f + 0.45f * plateau + 0.3f * grit);
        }

        // painted non-skid (IMOCA / race decks): a random stipple of grit in satin paint, no lattice: sparse raised grains over a fine sand, broad faint mottling
        static void StippleAt(float u, float v, out float h, out float r, out float c)
        {
            float coarse = Noise(u, v, 96, 53), fine = Noise(u, v, 192, 67), sand = Noise(u, v, 256, 71) - 0.5f;
            float grain = Smooth(0.62f, 0.78f, coarse) * 0.8f + Smooth(0.7f, 0.9f, fine) * 0.5f;   // sparse raised grains
            float mottle = Fbm(u, v, 6, 3, 83) - 0.5f;
            h = 0.55f * grain + 0.3f * sand;
            r = Mathf.Clamp(0.5f * grain + 0.35f * sand + 0.25f * mottle, -1f, 1f);
            c = Mathf.Clamp01(0.8f - 0.35f * grain + 0.25f * sand + 0.2f * mottle);
        }

        // raised non-skid pads (IMOCA foredeck): an even, manufactured fine-pebble pattern (~5 mm and ~2.5 mm rounded grains, tightly packed and uniform),
        // with only a faint salt / wear variation in the roughness; no broad blotches in height or cavity, so it reads as moulded grip, not asphalt
        static void PebbleAt(float u, float v, out float h, out float r, out float c)
        {
            float big = Smooth(0.30f, 0.75f, Noise(u, v, 64, 91)), mid = Smooth(0.30f, 0.75f, Noise(u, v, 128, 93));
            float wear = Fbm(u, v, 3, 2, 101) - 0.5f;
            float grain = Smooth(0.35f, 0.8f, Noise(u, v, 20, 103)) - 0.5f;   // ~12 px clusters in roughness and cavity only: the contrast that survives mips 1-3
            h = 0.75f * big + 0.45f * mid;
            r = Mathf.Clamp(0.45f * (big - 0.5f) + 0.3f * (mid - 0.5f) + 0.35f * grain + 0.12f * wear, -1f, 1f);
            c = Mathf.Clamp01(0.75f - 0.3f * big - 0.15f * mid - 0.3f * grain + 0.05f * wear);
        }

        // braided rope (dyneema double braid): diagonal plaits both ways, 6 per tile, a faint fuzz; the slope reads as a tight repeating braid on a 15 mm line
        static void BraidAt(float u, float v, out float h, out float r, out float c)
        {
            float a = Mathf.Abs(Frac(6f * (u + v)) - 0.5f) * 2f, b = Mathf.Abs(Frac(6f * (u - v)) - 0.5f) * 2f;
            bool over = ((Mathf.FloorToInt(6f * (u + v)) + Mathf.FloorToInt(6f * (u - v))) & 1) == 0;
            float ridge = over ? 1f - a * a : 1f - b * b;
            float fuzz = Noise(u, v, 192, 109) - 0.5f;
            h = 0.7f * ridge + 0.15f * fuzz;
            r = Mathf.Clamp(0.5f * (1f - ridge) + 0.35f * fuzz, -1f, 1f);
            c = Mathf.Clamp01(0.55f + 0.45f * ridge);
        }

        // 2x2 twill: 8 tows each way per tile; a tow passes over two and under two, stepping one each row, so the floats line up on a
        // diagonal. Warp on top reads smoother than weft (fibres along vs across the light), the tows' edges and gaps rougher and darker.
        static void CarbonAt(float u, float v, out float h, out float r, out float c)
        {
            const int T = 8;
            float tu = u * T, tv = v * T;
            int i = Mathf.FloorToInt(tu), j = Mathf.FloorToInt(tv);
            float fu = tu - i, fv = tv - j;
            bool warp = (((i - j) % 4) + 4) % 4 < 2;
            float across = warp ? fv : fu, along = warp ? fu : fv;
            float bulge = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * across)));
            float dip = 0.85f + 0.15f * Mathf.Sin(Mathf.PI * along);
            float fibre = Striation(warp ? v : u, warp ? i : j);
            h = 0.4f + 0.6f * bulge * dip + 0.05f * fibre;
            r = Mathf.Clamp((warp ? -0.45f : 0.45f) + 0.6f * (1f - bulge) + 0.2f * fibre, -1f, 1f);
            c = Mathf.Clamp01(0.45f + 0.55f * bulge);
        }

        // fine fibre lines across a tow (periodic in the tile), a different phase per tow
        static float Striation(float across, int tow)
        {
            float x = across * Size;
            int k = Mathf.FloorToInt(x); float f = x - k;
            float a = Hash(k % Size, tow & 7, 41), b = Hash((k + 1) % Size, tow & 7, 41);
            return 2f * Mathf.Lerp(a, b, f * f * (3f - 2f * f)) - 1f;
        }

        // plain weave for sail cloth: warp/weft alternate every tow (no carbon twill diagonal), soft pillow, moderate cavity
        static void SailWeaveAt(float u, float v, out float h, out float r, out float c)
        {
            const int T = 8;
            float tu = u * T, tv = v * T;
            int i = Mathf.FloorToInt(tu), j = Mathf.FloorToInt(tv);
            float fu = tu - i, fv = tv - j;
            bool warp = ((i + j) & 1) == 0;
            float across = warp ? fv : fu, along = warp ? fu : fv;
            float bulge = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.PI * across)));
            float dip = 0.88f + 0.12f * Mathf.Sin(Mathf.PI * along);
            h = 0.35f + 0.65f * bulge * dip;
            r = Mathf.Clamp((warp ? -0.25f : 0.25f) + 0.5f * (1f - bulge), -1f, 1f);
            c = Mathf.Clamp01(0.5f + 0.5f * bulge);
        }

        // sprayed-gelcoat orange peel: rounded dimples, 48 and 96 per tile (4 mm and 2 mm at 5 tiles per m); roughness carries fine scuffs and chalking in
        // patches, never in the dimples' own pattern, so the highlight wobbles on a clean coat and dulls where the boat has been handled
        static void OrangePeelAt(float u, float v, out float h, out float r, out float c)
        {
            float a = Noise(u, v, 48, 131), b = Noise(u, v, 96, 137);
            h = 0.72f * Smooth(0.15f, 0.85f, a) + 0.28f * b;
            float patch = Fbm(u, v, 5, 3, 139), speck = Noise(u, v, 128, 149);
            r = 0.75f * (2f * Smooth(0.35f, 0.75f, patch) - 1f) + 0.25f * (2f * speck - 1f);
            c = 1f;
        }

        // catamaran trampoline mesh (vinyl-coated polyester, open weave): 16 strands each way per tile with square holes between them, each strand passing over
        // one and under the next. Strand crowns are smooth vinyl, the holes are open (cavity near 0: they read as the dark water under the tramp)
        static void TrampMeshAt(float u, float v, out float h, out float r, out float c)
        {
            const int T = 16;
            float tu = u * T, tv = v * T;
            int i = Mathf.FloorToInt(tu), j = Mathf.FloorToInt(tv);
            float fu = tu - i, fv = tv - j;
            float warp = Strand(fv), weft = Strand(fu);                      // a strand along u (profile across v) and one along v
            bool over = ((i + j) & 1) == 0;
            float a = warp * (over ? 1f : 0.62f), b = weft * (over ? 0.62f : 1f);
            h = Mathf.Max(a, b);
            float fuzz = Noise(u, v, 128, 157) - 0.5f;
            r = Mathf.Clamp(0.7f * (1f - Mathf.Max(warp, weft)) - 0.3f * h + 0.25f * fuzz, -1f, 1f);
            c = Mathf.Clamp01(0.06f + 1.1f * h);
        }

        // a strand's rounded cross-section: it fills the middle 64% of its cell, the rest is the gap to the next strand
        static float Strand(float f)
        {
            float t = (f - 0.18f) / 0.64f;
            return t <= 0f || t >= 1f ? 0f : Mathf.Pow(Mathf.Sin(Mathf.PI * t), 0.6f);
        }

        // orange peel: very low, broad undulation; roughness varies in separate, larger blotches
        static void GelcoatAt(float u, float v, out float h, out float r, out float c)
        {
            h = Fbm(u, v, 2, 2, 5);   // 2 and 4 cells per tile: at 0.5 tiles/m, 1-2 m undulations, nothing fine
            // roughness only: faint water spots and salt film (blotches ~1/8 of a tile) and fine buffing streaks, a few percent
            float streak = Noise(u + 0.15f * Noise(u, v, 6, 53), v, 96, 61);
            r = 0.7f * (2f * Fbm(u, v, 16, 2, 17) - 1f) + 0.3f * (2f * streak - 1f); c = 1f;
        }

        // dry paint / wrap film: a faint fine stipple, rough only, no gloss
        static void DryAt(float u, float v, out float h, out float r, out float c)
        {
            h = Fbm(u, v, 32, 2, 23);
            r = 0.6f * (2f * Fbm(u, v, 4, 3, 31) - 1f) + 0.4f * (2f * Noise(u, v, 48, 37) - 1f);   // broad salt / wear blotches under a fine stipple
            c = 1f;
        }

        // ---- periodic noise (lattice period = cells, so a tile wraps exactly) --------------------------------------------------------

        static float Frac(float x) => x - Mathf.Floor(x);
        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        static float Noise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int x0 = ((ix % cells) + cells) % cells, y0 = ((iy % cells) + cells) % cells, x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
            float a = Hash(x0, y0, seed), b = Hash(x1, y0, seed), c = Hash(x0, y1, seed), d = Hash(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float u, float v, int cells, int octaves, int seed)
        {
            float s = 0f, w = 0.5f, tw = 0f;
            for (int o = 0; o < octaves; o++) { s += w * Noise(u, v, cells << o, seed + o * 7); tw += w; w *= 0.5f; }
            return s / tw;
        }
    }
}
