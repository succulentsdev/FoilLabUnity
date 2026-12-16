// SailFabric.cs — which real fabric texture (Resources/SailCloth/cloth-*.png, packed from ArtSource/sailtextures: RG normal, B height, A AO) each boat's sails
// wear, and how it is laid on: tiles per metre, normal and occlusion strength, relief depth (parallax) and the roughness floor. The shaders (BoatLit's cloth,
// BoatSail) do the rest (FoilLabClothTex.hlsl). Educated picks: polyester for Dacron, twill for the soft battenless dinghy sail, nylon for spinnakers and
// gennakers, the vinyl film for laminate / membrane racing sails.
using UnityEngine;

namespace FoilLab
{
    internal static class SailFabric
    {
        public enum Kind { Polyester, Twill, Nylon, Laminate }
        static readonly Texture2D[] _tex = new Texture2D[4];
        static readonly bool[] _tried = new bool[4];

        static readonly string[] Names = { "polyester", "twill", "nylon", "laminate" };
        //                                  tiles/m  normal  AO    depth (m)
        static readonly Vector4[] Lay = { new Vector4(1.6f, 2.0f, 1.0f, 0.0060f), new Vector4(1.6f, 1.8f, 0.95f, 0.0050f), new Vector4(2.4f, 2.0f, 0.95f, 0.0040f), new Vector4(1.2f, 1.2f, 0.7f, 0.0020f) };
        static readonly float[] RoughFloor = { 0.62f, 0.66f, 0.46f, 0.36f };
        static readonly float[] Translucency = { 0.45f, 0.40f, 0.60f, 0.20f };   // light through the cloth (BoatLit _Cloth.w): thin Dacron and nylon glow, laminate film much less

        public static Kind ForClass(string id, bool jib, string meshName)
        {
            string n = (meshName ?? "").ToLowerInvariant();
            if (n.Contains("spin") || n.Contains("genn") || n.Contains("asym") || n.Contains("code")) return Kind.Nylon;
            switch (id)
            {
                case "hobie": case "hobie16": case "corsairF27": case "jclass": return Kind.Polyester;
                case "ilca": return Kind.Twill;
                default: return Kind.Laminate;   // 49er, skiff18, nacra17, imoca, persico69f, the wing boats' soft jibs
            }
        }

        public static Texture2D Texture(Kind k)
        {
            int i = (int)k;
            if (!_tried[i]) { _tried[i] = true; _tex[i] = Resources.Load<Texture2D>("SailCloth/cloth-" + Names[i]); }
            return _tex[i];
        }

        /// <summary>Put the fabric on a BoatLit or BoatSail material; false (and nothing changed) if the texture is missing.</summary>
        public static bool Apply(Material m, Kind k, bool boatLit)
        {
            var t = Texture(k); if (m == null || t == null || !m.HasProperty("_ClothTexP")) return false;
            m.SetTexture("_ClothTex", t); m.SetVector("_ClothTexP", Lay[(int)k]);
            if (boatLit && m.HasProperty("_Cloth")) { var c = m.GetVector("_Cloth"); c.z = RoughFloor[(int)k]; c.w = Translucency[(int)k]; m.SetVector("_Cloth", c); }
            return true;
        }
    }
}
