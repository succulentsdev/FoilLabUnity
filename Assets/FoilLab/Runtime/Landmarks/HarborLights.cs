// HarborLights.cs — San Diego's golden-hour lights: warm amber lamp posts along the Embarcadero seawall and red aviation obstacle lights on the
// tallest crowns (Grand Hyatt, Marriott Marquis, One America Plaza). The builders (SanDiegoWaterfront, VenueHeroes) add points; VenueProps emits
// one mesh with the FoilLab/HarborLights shader, which fades them in under 12 degrees of sun by itself. Points are in the web frame (x, y, z).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class HarborLights
    {
        public static readonly Color Amber = new Color(1.0f, 0.48f, 0.15f, 0.7f), Red = new Color(1.0f, 0.03f, 0.02f, 0.95f);
        /// <summary>Crown towers (lat, lon): a hero within CrownRadius (web m) of one gets a red light on its roof.</summary>
        public static readonly (double lat, double lon)[] Crowns = { (32.709632, -117.167941), (32.708344, -117.165793), (32.716142, -117.168699) };
        public const float CrownRadius = 120f;
        static readonly List<(Vector3 p, float size, Color c)> Points = new List<(Vector3, float, Color)>();
        // thin light strips (square-section beams a->b, half-width r in web m): crown outlines from CrownLights. rgb may exceed 1 (a glow multiplier); the shader's _Gain keeps rgb*Gain*a under the 1.2 bloom threshold
        static readonly List<(Vector3 a, Vector3 b, float r, Color c)> Strips = new List<(Vector3, Vector3, float, Color)>();
        public static int Count => Points.Count + Strips.Count;
        public static void Clear() { Points.Clear(); Strips.Clear(); }
        public static void Strip(Vector3 a, Vector3 b, float halfWidth, Color c) => Strips.Add((a, b, halfWidth, c));
        public static void Lamp(Vector3 webPos) => Points.Add((webPos, 0.7f, Amber));
        public static void Crown(Vector3 webPos) => Points.Add((webPos, 1.1f, Red));
        public static readonly Color WarmWhite = new Color(1f, .82f, .55f, .7f), Cool = new Color(.65f, .8f, 1f, .6f);
        /// <summary>A light of any colour and size (web frame): storefronts and windows along the waterline.</summary>
        public static void Point(Vector3 webPos, float size, Color c) => Points.Add((webPos, size, c));

        static Material _mat;
        public static void Emit(Action<string, Mesh, float, Material> add)
        {
            if (Points.Count == 0 && Strips.Count == 0) return;
            var sh = Shader.Find("FoilLab/HarborLights"); if (sh == null) return;
            if (_mat == null) _mat = new Material(sh) { name = "FoilLab HarborLights", renderQueue = 3000 };
            var k = new MeshKit(); var ranges = new List<(int s, int e)>(Points.Count + Strips.Count);
            foreach (var (p, size, c) in Points) { int s = k.Verts; k.BoxYaw(p, 0f, Vector3.one * (size * 0.5f), c); ranges.Add((s, k.Verts)); }
            foreach (var (a, b, r, c) in Strips) { int s = k.Verts; k.Beam(a, b, r, c); ranges.Add((s, k.Verts)); }
            var mesh = k.ToMesh("harbor lights");
            // uv0 = each light's centre (object space) for the mirror pass: HarborLights.shader grows a light about it into a streak there
            var v = mesh.vertices; var uv = new List<Vector4>(v.Length); for (int i = 0; i < v.Length; i++) uv.Add(Vector4.zero);
            foreach (var (s, e) in ranges)
            {
                if (e <= s) continue;
                Vector3 cen = Vector3.zero; for (int i = s; i < e; i++) cen += v[i]; cen /= e - s;
                for (int i = s; i < e; i++) uv[i] = new Vector4(cen.x, cen.y, cen.z, 1f);
            }
            mesh.SetUVs(0, uv);
            mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one * 400f);   // the mirror pass grows the lights (streaks up to ~150 m tall far out): never cull them early
            add("harbor lights", mesh, 0.0004f, _mat);
        }
    }
}
