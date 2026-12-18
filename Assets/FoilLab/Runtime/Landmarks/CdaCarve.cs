// CdaCarve.cs — floods the modelled wetlands (Cougar Bay marsh) so a boat can sail into them: the "carve" block of any
// landmarks/cda-waterfront/*.json (ArtSource/blend/cougar-bay/cougar_prep.py) gives, in the web frame (x, z), the marsh outline
// and its reed beds. Inside the marsh: the baked ground mesh is pushed under the water, the DEM levels are marked water (so the
// props and trees keep out and IsWater holds), and the shore field is rewritten from the reed beds — the channels get a signed
// distance that the bathymetry curve turns into ~0.8-1.3 m of water (grounding uses it), the reed beds read as land (they stop
// the boat as real reeds would). The reed walls, deadwood and pilings themselves are the glb CdaWaterfront loads.
// CdA only; a missing folder or no carve block changes nothing.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FoilLab
{
    public static class CdaCarve
    {
        /// <summary>World m: the ground under the flooded marsh (the drawn lake bed elsewhere sits at -2.1).</summary>
        public const float GroundY = -1.4f;
        /// <summary>Signed shore distance (world m) at a reed edge: BathyCurve(11) ~ 0.8 m of water there, ~1.3 m 10 m out.</summary>
        const float ChannelBase = 11f;

        [Serializable] sealed class Poly { public float[] p; }
        [Serializable] sealed class Carve { public float[] marsh; public Poly[] reeds; }
        [Serializable] sealed class Manifest { public int version; public Carve carve; }

        sealed class Region { public Vector2[] Marsh; public Rect Bb; public List<Vector2[]> Reeds = new List<Vector2[]>(); public List<Rect> ReedBb = new List<Rect>(); }

        static bool _tried;
        static readonly List<Region> _regions = new List<Region>();
        static readonly HashSet<object> _done = new HashSet<object>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void Reset() { _tried = false; _regions.Clear(); _done.Clear(); }

        static bool Active
        {
            get
            {
                if (FoilLabLaunch.Lake != "cda" || CdaWaterfront.Disabled) return false;
                if (!_tried)
                {
                    _tried = true;
                    string dir = Path.Combine(Application.streamingAssetsPath, CdaWaterfront.Folder);
                    if (Directory.Exists(dir))
                        foreach (var j in Directory.GetFiles(dir, "*.json"))
                        {
                            try
                            {
                                var m = JsonUtility.FromJson<Manifest>(File.ReadAllText(j));
                                if (m == null || m.carve == null || m.carve.marsh == null || m.carve.marsh.Length < 6) continue;
                                var r = new Region { Marsh = Pts(m.carve.marsh) }; r.Bb = CdaCity.BoundsOf(r.Marsh);
                                if (m.carve.reeds != null) foreach (var q in m.carve.reeds) if (q != null && q.p != null && q.p.Length >= 6) { var pp = Pts(q.p); r.Reeds.Add(pp); r.ReedBb.Add(CdaCity.BoundsOf(pp)); }
                                _regions.Add(r);
                            }
                            catch (Exception ex) { Debug.LogWarning("CdaCarve: " + j + ": " + ex.Message); }
                        }
                    if (_regions.Count > 0) Debug.Log($"CdaCarve: {_regions.Count} flooded wetland(s)");
                }
                return _regions.Count > 0;
            }
        }

        static Vector2[] Pts(float[] f) { var p = new Vector2[f.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new Vector2(f[i * 2], f[i * 2 + 1]); return p; }

        static Region RegionAt(float x, float z)
        {
            foreach (var r in _regions)
                if (x >= r.Bb.xMin && x <= r.Bb.xMax && z >= r.Bb.yMin && z <= r.Bb.yMax && CdaCity.Inside(new Vector2(x, z), r.Marsh)) return r;
            return null;
        }

        /// <summary>Signed distance (world m) from the reed beds: positive in open water, negative inside a bed.</summary>
        static float ReedDistance(Region r, Vector2 p)
        {
            float best = 1e9f;
            for (int k = 0; k < r.Reeds.Count; k++)
            {
                var bb = r.ReedBb[k];
                if (p.x < bb.xMin - best || p.x > bb.xMax + best || p.y < bb.yMin - best || p.y > bb.yMax + best) continue;
                float d = CdaCity.EdgeDist(p, r.Reeds[k]);
                if (CdaCity.Inside(p, r.Reeds[k])) return -d;
                best = Mathf.Min(best, d);
            }
            return best;
        }

        /// <summary>Ground-mesh vertex height (web frame x, z; world m y): pushed under the water inside a marsh.</summary>
        public static float GroundY_At(float x, float y, float z)
        {
            if (y <= GroundY || !Active) return y;
            return RegionAt(x, z) != null ? GroundY : y;
        }

        /// <summary>Marks the DEM cells inside each marsh as water with their ground under it.</summary>
        public static void ApplyLevels(TerrainQueries q)
        {
            if (q == null || !Active || !_done.Add(q)) return;
            int n = 0;
            foreach (var g in q.Levels)
                foreach (var r in _regions)
                {
                    int i0 = Mathf.Max(0, (int)Math.Floor((r.Bb.xMin + g.Half) / g.Px)), i1 = Mathf.Min(g.W - 1, (int)Math.Floor((r.Bb.xMax + g.Half) / g.Px));
                    int j0 = Mathf.Max(0, (int)Math.Floor((r.Bb.yMin + g.Half) / g.Px)), j1 = Mathf.Min(g.H - 1, (int)Math.Floor((r.Bb.yMax + g.Half) / g.Px));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            var c = new Vector2((float)(-g.Half + (i + 0.5) * g.Px), (float)(-g.Half + (j + 0.5) * g.Px));
                            if (!CdaCity.Inside(c, r.Marsh)) continue;
                            int k = j * g.W + i; g.Water[k] = 1; g.Wf[k] = 1f; g.Hgt[k] = Mathf.Min(g.Hgt[k], GroundY); g.E[k] = (float)g.WaterY; n++;
                        }
                }
            Debug.Log($"CdaCarve: {n} DEM cells flooded");
        }

        /// <summary>Rewrites the shore field inside each marsh from its reed beds (signed distance + the RGBA the water shader reads).</summary>
        public static void ApplyShore(ShoreField sf)
        {
            if (sf == null || !Active || !_done.Add(sf)) return;
            double texel = ShoreField.Size / ShoreField.Res, x0 = ShoreField.CentreX - ShoreField.Size / 2, z0 = ShoreField.CentreZ - ShoreField.Size / 2;
            int n = 0;
            foreach (var r in _regions)
            {
                int i0 = Math.Max(0, (int)((r.Bb.xMin - x0) / texel)), i1 = Math.Min(ShoreField.Res - 1, (int)((r.Bb.xMax - x0) / texel));
                int j0 = Math.Max(0, (int)((r.Bb.yMin - z0) / texel)), j1 = Math.Min(ShoreField.Res - 1, (int)((r.Bb.yMax - z0) / texel));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        var p = new Vector2((float)(x0 + (i + 0.5) * texel), (float)(z0 + (j + 0.5) * texel));
                        if (!CdaCity.Inside(p, r.Marsh)) continue;
                        float d = ReedDistance(r, p), sd = d >= 0 ? ChannelBase + d : d - 0.5f;
                        int k = j * ShoreField.Res + i, o = k * 4;
                        sf.Sdf[k] = sd;
                        sf.Rgba[o] = (byte)(sd > 0 ? Mathf.Clamp(Mathf.RoundToInt(sd), 1, 255) : 0);
                        sf.Rgba[o + 1] = 0;
                        sf.Rgba[o + 2] = (byte)(sd < 0 ? Mathf.Clamp(Mathf.RoundToInt(-sd), 1, 255) : 0);
                        sf.Rgba[o + 3] = 0;
                        n++;
                    }
            }
            Debug.Log($"CdaCarve: {n} shore-field texels rewritten");
        }
    }
}
