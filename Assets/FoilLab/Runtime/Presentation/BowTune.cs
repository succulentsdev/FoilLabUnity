// BowTune.cs - runtime-tweakable look knobs for bow-wave variation testing. Read them every frame (NOT in constructors / const fields):
//   float lip = BowTune.Get("lipGain", 1.0f);   // the default is the shipped value; BowTestCapture overrides it per variant, no recompile
using System.Collections.Generic;

namespace FoilLab
{
    public static class BowTune
    {
        static readonly Dictionary<string, float> V = new Dictionary<string, float>();
        public static float Get(string key, float def) => V.TryGetValue(key, out var v) ? v : def;
        public static void Set(string key, float v) { V[key] = v; }
        public static void Clear() { V.Clear(); }
    }
}
