// CityFacadeLibrary.cs — the packed city facade sets by name (made by Editor/CityPbrPacker.cs into Resources/CityFacadeLibrary.asset).
using System;
using UnityEngine;

namespace FoilLab
{
    public sealed class CityFacadeLibrary : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string name;        // source folder name, e.g. "redbrickbuildingforcity"
            public Texture2D albedo;   // sRGB
            public Texture2D normal;   // OpenGL tangent-space, linear
            public Texture2D mask;     // HDRP mask: R metallic, G AO, B detail mask, A smoothness
            public float realMetres;   // real-world metres one texture tile covers (square)
            public Color glassTint;    // linear rgb; a = how far it replaces the texture colour on glass panes
            public float tintRange;    // per-building wall tint: +-this fraction warm/cool (0 = the 0.10 default)
            public Color stoneTint;    // linear rgb; a = how far it replaces the texture colour on stone / mullions / brick
        }
        public Entry[] entries = new Entry[0];

        public int IndexOf(string n) { for (int i = 0; i < entries.Length; i++) if (entries[i].name == n && entries[i].albedo != null) return i; return -1; }
    }
}
