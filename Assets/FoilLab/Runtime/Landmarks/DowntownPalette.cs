// DowntownPalette.cs — per-building colour for downtown San Diego seen from the bay. The OSM2World detail meshes, the remaining FLSK boxes and the hero
// facades all came out one warm tan; real downtown is a mix of white / cream concrete, blue-grey / green / teal glass and a few dark and grey slabs.
// No bake change, no new materials: detail meshes are recoloured in their vertex colours (a building = a connected component of the mesh, same weld
// as VenueDetail.SplitFacades), boxes get a multiplier on their facade tint, and a hero's facade look is overridden by name. Everything is keyed by
// position or name, deterministic, and limited to the downtown box, so other venues and the far field are untouched.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public static class DowntownPalette
    {
        public static bool Enabled = true;
        const float S = (float)TerrainQueries.S;

        // downtown box (real lat / lon) that gets the mixed palette
        const double LatS = 32.7000, LatN = 32.7260, LonW = -117.1850, LonE = -117.1480;
        const float MinHeight = 25f;   // real metres: shorter buildings keep their own colour

        // linear albedo buckets. Real-world mix: cream / white precast and paint, blue-grey, green and teal curtain wall, charcoal, concrete grey, tan
        static readonly Color[] Opaque =
        {
            new Color(.52f, .49f, .43f), new Color(.50f, .50f, .49f),   // cream precast, pale grey concrete (no pure white: real precast is ~.5 linear)
            new Color(.40f, .34f, .27f),                                 // tan
            new Color(.30f, .31f, .32f), new Color(.30f, .31f, .32f), new Color(.24f, .25f, .27f), new Color(.38f, .37f, .35f),   // concrete greys
        };
        static readonly Color[] Glass =
        {
            new Color(.10f, .15f, .20f), new Color(.12f, .18f, .24f),   // blue-grey
            new Color(.08f, .16f, .14f),                                 // green
            new Color(.07f, .19f, .24f),                                 // teal
            new Color(.07f, .075f, .085f),                               // charcoal / dark
        };

        /// <summary>Explicit per-building colours (linear albedo of the wall), matched by building centroid within RadiusM (real metres).</summary>
        public readonly struct Zone
        {
            public readonly string Name; public readonly double Lat, Lon; public readonly float RadiusM; public readonly Color Albedo;
            public Zone(string name, double lat, double lon, float radiusM, Color albedo) { Name = name; Lat = lat; Lon = lon; RadiusM = radiusM; Albedo = albedo; }
        }
        public static readonly Zone[] Overrides =
        {
            new Zone("Rise (green-glass slab, 93 m)", 32.71425, -117.17162, 42f, new Color(.06f, .19f, .25f)),   // teal glass, bluer than the old olive read
            new Zone("Navy HQ block", 32.7132, -117.1718, 38f, new Color(.40f, .41f, .42f)),                       // light grey 4-wing block
        };

        // ---- shared helpers ---------------------------------------------------------------------------------------------------------------

        static uint H(uint h) { h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16; return h; }

        static bool InBox(GeoFrame g, Vector2 web, float margin = 0f)
        {
            var a = g.ToWeb(LatS, LonW); var b = g.ToWeb(LatN, LonE);
            return web.x >= Mathf.Min(a.x, b.x) - margin && web.x <= Mathf.Max(a.x, b.x) + margin && web.y >= Mathf.Min(a.y, b.y) - margin && web.y <= Mathf.Max(a.y, b.y) + margin;
        }

        /// <summary>The wall albedo (linear) for a downtown building of this real height and web-frame centroid; deterministic.</summary>
        public static Color Albedo(GeoFrame g, Vector2 web, float realHeight, uint salt) => Albedo(g, web, realHeight, salt, out _, out _, out _);

        /// <summary>As Albedo, plus whether the building reads as glass, a palette bucket id (stable per base colour, brightness variation excluded) and that base colour.</summary>
        public static Color Albedo(GeoFrame g, Vector2 web, float realHeight, uint salt, out bool isGlass, out int bucket, out Color baseColor)
        {
            for (int zi = 0; zi < Overrides.Length; zi++)
            {
                var z = Overrides[zi];
                if (Vector2.Distance(web, g.ToWeb(z.Lat, z.Lon)) < z.RadiusM * S) { isGlass = zi == 0; bucket = 100 + zi; baseColor = z.Albedo; return z.Albedo; }
            }
            uint h = H((uint)(Mathf.RoundToInt(web.x) * 73856093) ^ (uint)(Mathf.RoundToInt(web.y) * 19349663) ^ (salt * 2654435761u));
            bool glass = realHeight > 60f ? (h & 3) != 0 : realHeight > 40f ? (h & 3) == 0 : false;   // tall towers are mostly glass, mid-rise mostly concrete
            var set = glass ? Glass : Opaque; int ci = (int)((h >> 4) % (uint)set.Length); var c = set[ci];
            isGlass = glass; bucket = (glass ? 50 : 0) + ci; baseColor = c;
            float v = 0.90f + ((h >> 12) & 15) / 15f * 0.20f;   // +-10 % brightness
            return new Color(c.r * v, c.g * v, c.b * v, 1f);
        }

        /// <summary>Real height (m) from which a downtown detail building takes the window-grid facade skin (VenueDetail.SplitFacades). Was 40 m; the skin is also what draws
        /// FL_Interior's lit rooms, and every building left on OSM2World plaster + window decals stays a dark gap at night (the refs: nearly every downtown block is speckled with
        /// warm windows). 12 m = about 3 storeys: mid- and low-rise take the punched-window sets (Concrete / Office; glass only above 40 m, see Albedo). Raise to bring
        /// the daytime plaster look back for shorter blocks (at the cost of dark gaps at night).</summary>
        public const float TowerMinHeight = 12f;
        /// <summary>Shoreline mid-rises outside the downtown box (Coronado, Harbor/Shelter Island, Barrio Logan, Chula Vista...) of this height take the facade skin too.</summary>
        public const float ShoreMinHeight = 14f;
        const double ShLatS = 32.560, ShLatN = 32.790, ShLonW = -117.260, ShLonE = -117.090;
        static bool InShore(GeoFrame g, Vector2 web)
        {
            var a = g.ToWeb(ShLatS, ShLonW); var b = g.ToWeb(ShLatN, ShLonE);
            return web.x >= Mathf.Min(a.x, b.x) && web.x <= Mathf.Max(a.x, b.x) && web.y >= Mathf.Min(a.y, b.y) && web.y <= Mathf.Max(a.y, b.y);
        }

        /// <summary>A downtown detail tower (>= TowerMinHeight, inside the downtown box): its palette albedo, glass flag, bucket and base colour. Same salt as Recolor so the colours agree.</summary>
        public static bool Tower(GeoFrame g, Vector2 web, float realHeight, uint salt, out Color albedo, out bool isGlass, out int bucket, out Color baseColor)
        {
            albedo = baseColor = default; isGlass = false; bucket = 0;
            if (!Enabled) return false;
            bool dt = InBox(g, web);
            if (dt ? realHeight < TowerMinHeight : realHeight < ShoreMinHeight || !InShore(g, web)) return false;
            albedo = Albedo(g, web, realHeight, salt, out isGlass, out bucket, out baseColor); return true;
        }

        // ---- OSM2World detail meshes ------------------------------------------------------------------------------------------------------

        // mean linear albedo of the plaster texture the bake divides the wall colour by (Plaster002; the bake stores colour / texture mean)
        static readonly Color PlasterMean = new Color(.695f, .668f, .644f);

        static bool Paintable(VenueDetail.Part p) { string t = p.Texture ?? ""; return !p.Overlay && (t.Length == 0 || t.Contains("Plaster") || t.Contains("Concrete")); }

        /// <summary>Recolours the downtown towers of a Unity-frame detail mesh in place: walls take the building's palette albedo (as a tint over the texture), roofs a light or dark gravel factor.
        /// Returns the number of buildings recoloured. Meshes outside the downtown box, or with other textures, are not touched.</summary>
        public static int Recolor(Mesh m, VenueDetail.Part part, GeoFrame g)
        {
            if (!Enabled || !Paintable(part)) return 0;
            var bnd = m.bounds;
            var lo = new Vector2(bnd.min.x, -bnd.max.z); var hi = new Vector2(bnd.max.x, -bnd.min.z);
            var ga = g.ToWeb(LatS, LonW); var gb = g.ToWeb(LatN, LonE);
            if (hi.x < Mathf.Min(ga.x, gb.x) || lo.x > Mathf.Max(ga.x, gb.x) || hi.y < Mathf.Min(ga.y, gb.y) || lo.y > Mathf.Max(ga.y, gb.y)) return 0;

            var v = MeshIo.Verts(m); var nrm = MeshIo.Normals(m); var col = MeshIo.Colors(m); var idx = MeshIo.Tris(m); int nv = v.Count;
            if (col.Count != nv || nrm.Count != nv) return 0;
            var pid = new int[nv]; var map = new Dictionary<long, int>(nv);
            for (int i = 0; i < nv; i++)
            {
                long key = VenueDetail.WeldKey(v[i]);
                if (!map.TryGetValue(key, out int q)) map[key] = q = map.Count;
                pid[i] = q;
            }
            int P = map.Count; var par = new int[P]; for (int i = 0; i < P; i++) par[i] = i;
            int Find(int a) { while (par[a] != a) { par[a] = par[par[a]]; a = par[a]; } return a; }
            for (int t = 0; t < idx.Count; t += 3) { int a = Find(pid[idx[t]]), b = Find(pid[idx[t + 1]]), c = Find(pid[idx[t + 2]]); par[b] = a; par[Find(c)] = a; }
            var minY = new float[P]; var maxY = new float[P]; var sx = new float[P]; var sz = new float[P]; var cnt = new int[P];
            for (int i = 0; i < P; i++) { minY[i] = float.MaxValue; maxY[i] = float.MinValue; }
            for (int i = 0; i < nv; i++)
            {
                int r = Find(pid[i]); minY[r] = Mathf.Min(minY[r], v[i].y); maxY[r] = Mathf.Max(maxY[r], v[i].y); sx[r] += v[i].x; sz[r] += v[i].z; cnt[r]++;
            }
            var wall = new Color[P]; var roof = new float[P]; var paint = new bool[P]; int n = 0;
            for (int r = 0; r < P; r++)
            {
                if (par[r] != r || cnt[r] == 0) continue;
                float realH = (maxY[r] - Mathf.Max(minY[r], 0f)) / S; if (realH < MinHeight) continue;
                var web = new Vector2(sx[r] / cnt[r], -sz[r] / cnt[r]); if (!InBox(g, web)) continue;
                uint salt = (uint)Mathf.RoundToInt(minY[r] * 4f);
                var a = Albedo(g, web, realH, salt);
                wall[r] = new Color(Mathf.Min(a.r / PlasterMean.r, 4f), Mathf.Min(a.g / PlasterMean.g, 4f), Mathf.Min(a.b / PlasterMean.b, 4f), 1f);
                uint h = H((uint)Mathf.RoundToInt(web.x * 3f) * 2246822519u ^ (uint)Mathf.RoundToInt(web.y * 3f) * 3266489917u);
                roof[r] = (h & 3) == 0 ? 1.2f : (h & 3) == 1 ? 0.6f : 0.85f;   // light gravel / dark membrane / as baked
                paint[r] = true; n++;
            }
            if (n == 0) return 0;
            for (int i = 0; i < nv; i++)   // recolours the shared read-back list in place (element i is read before it is written)
            {
                int r = Find(pid[i]); var c = col[i];
                if (!paint[r]) continue;
                if (nrm[i].y >= 0.5f) { float f = roof[r]; col[i] = new Color(Mathf.Min(c.r * f, 4f), Mathf.Min(c.g * f, 4f), Mathf.Min(c.b * f, 4f), 1f); }
                else col[i] = wall[r];
            }
            m.SetColors(col);
            return n;
        }

        // ---- box skyline (FLSK) -----------------------------------------------------------------------------------------------------------

        /// <summary>Multiplier for a downtown box tower's facade tint (or, with no facade library, its plain colour via Box). False outside downtown / under MinHeight.</summary>
        public static bool Box(GeoFrame g, Vector2 web, float realHeight, int index, out Color albedo)
        {
            albedo = default;
            if (!Enabled || realHeight < MinHeight || !InBox(g, web)) return false;
            albedo = Albedo(g, web, realHeight, (uint)index);
            return true;
        }

        /// <summary>A facade-set tint multiplier from an albedo: relative to a mid tan (capped at 1.3x) so cream brightens a little, glass and dark slabs darken.</summary>
        public static Color Mul(Color albedo) => new Color(Mathf.Clamp(albedo.r / .42f, .35f, 1.3f), Mathf.Clamp(albedo.g / .38f, .35f, 1.3f), Mathf.Clamp(albedo.b / .32f, .35f, 1.3f), 1f);

        // ---- heroes -----------------------------------------------------------------------------------------------------------------------

        /// <summary>A hero's look override: wall multiplier on the vertex colours, plus optional curtain-wall glass / stone tints (linear; glass a = blend).</summary>
        public sealed class HeroTint
        {
            public Color WallMul = Color.white; public bool HasGlass, HasStone; public Color Glass, Stone; public float Refl = -1f;
        }

        static readonly HeroTint HarborClub = new HeroTint
        {   // real Harbor Club towers: near-black glass and dark brown-black brick
            WallMul = new Color(.10f, .09f, .085f, 1f), HasGlass = true, Glass = new Color(.004f, .005f, .006f, 1f), HasStone = true, Stone = new Color(.05f, .045f, .04f, 1f), Refl = .85f,
        };
        static readonly HeroTint Grande = new HeroTint
        {   // The Grande North / South: pale blue-green glass over light grey-green spandrel
            WallMul = new Color(.88f, 1f, .97f, 1f), HasGlass = true, Glass = new Color(.10f, .20f, .19f, .95f), HasStone = true, Stone = new Color(.58f, .66f, .63f, 1f), Refl = .9f,
        };
        static readonly HeroTint Hilton = new HeroTint
        {   // Hilton Bayfront: dark blue glass
            WallMul = new Color(.55f, .62f, .75f, 1f), HasGlass = true, Glass = new Color(.008f, .022f, .05f, 1f), HasStone = true, Stone = new Color(.20f, .24f, .30f, 1f), Refl = .95f,
        };

        // facade families (linear): wall = multiplier on the vertex colours of stone / concrete / sand / stucco walls, glass = pane tint, stone = spandrel / precast tint
        static HeroTint Fam(Color wall, Color glass, Color stone, float refl = .9f) => new HeroTint { WallMul = wall, HasGlass = true, Glass = glass, HasStone = true, Stone = stone, Refl = refl };
        static Color K(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);
        static readonly HeroTint BlueGlass = Fam(K(.78f, .86f, 1f), K(.016f, .034f, .070f), K(.30f, .33f, .38f, .85f));
        static readonly HeroTint GreyGlass = Fam(K(.80f, .82f, .84f), K(.030f, .036f, .042f), K(.34f, .35f, .36f, .85f));
        static readonly HeroTint TealGlass = Fam(K(.72f, .88f, .90f), K(.008f, .046f, .052f), K(.25f, .32f, .33f, .85f));
        static readonly HeroTint GreenGlass = Fam(K(.75f, .88f, .80f), K(.014f, .056f, .042f), K(.24f, .29f, .26f, .85f));
        static readonly HeroTint DarkGlass = Fam(K(.45f, .46f, .48f), K(.006f, .008f, .011f), K(.14f, .15f, .16f));
        static readonly HeroTint Concrete = Fam(K(.68f, .68f, .67f), K(.020f, .028f, .036f), K(.40f, .40f, .39f, .85f), .8f);
        static readonly HeroTint PaleGranite = Fam(K(.85f, .85f, .83f), K(.030f, .036f, .042f), K(.58f, .58f, .56f, .85f));
        static readonly HeroTint Cream = Fam(K(.92f, .90f, .84f), K(.020f, .034f, .052f), K(.58f, .54f, .47f), .8f);
        static readonly HeroTint Tan = Fam(K(1f, .92f, .78f), K(.020f, .034f, .052f), K(.60f, .52f, .40f), .8f);
        static readonly HeroTint HyattCream = new HeroTint { WallMul = K(.98f, 1f, 1.06f) };   // pale beige precast (x the sand tint; a warm multiplier here read copper in golden-hour sun); glazing and spandrels keep the Look() defaults
        static readonly HeroTint SeaportPlaster = new HeroTint { WallMul = K(1.40f, 1.40f, 1.38f) };   // white plaster

        // name prefix -> look, first match wins (tall downtown towers by their real facade: glass-dominant mix, grey concrete, pale cream precast, few tan)
        static readonly (string prefix, HeroTint t)[] Named =
        {
            ("Harbor Club", HarborClub), ("Downtown Tower Pacific Hwy North", Grande), ("Downtown Tower Pacific Hwy South", Grande), ("Hilton San Diego Bayfront", Hilton),
            ("Manchester Grand Hyatt", HyattCream), ("Seaport Village", SeaportPlaster),
            ("One America Plaza", PaleGranite), ("Emerald Plaza", GreenGlass), ("Symphony Towers", GreyGlass), ("Marriott Marquis", BlueGlass), ("InterContinental", BlueGlass),
            ("Omni San Diego", Cream), ("Imperial Bank Tower", DarkGlass), ("Wells Fargo Plaza", GreyGlass), ("Advanced Equities Plaza", BlueGlass), ("Koll Center", Concrete),
            ("First National Bank Center", GreyGlass), ("AT&T", Concrete), ("West (Broadway tower)", GreyGlass), ("Tower 180", BlueGlass), ("NBC San Diego", Concrete),
            ("Rise", TealGlass), ("Navy Region", Concrete), ("BD Navy Broadway", Concrete), ("Core", GreyGlass), ("Vida", Cream), ("Park Place", Cream),
            ("Downtown Tower Pacific Hwy at Broadway", Cream), ("Downtown Tower Broadway curved", BlueGlass), ("Downtown Tower Ash and Kettner", Cream),
            ("Downtown Slab Kettner", Concrete), ("Downtown Stepped Tower", GreyGlass),
            ("Pinnacle Tower", BlueGlass), ("Pinnacle on the Park", GreenGlass), ("Park 12", GreyGlass), ("K1 San Diego", BlueGlass), ("Spire", BlueGlass), ("The Legend", GreyGlass),
            ("The Alexan", Concrete), ("The Mark", Cream), ("Icon", GreyGlass), ("Strata", Concrete), ("800 Broadway", Concrete), ("Park & Market", Cream), ("Marriott Gaslamp", Cream),
            ("The Torrey", Cream), ("Savina", Cream), ("Sapphire Tower", BlueGlass), ("Simone", Concrete), ("Vantage Pointe", Cream), ("Andia", Cream), ("Meridian", Cream),
            ("Horizons Tower", Cream), ("Ariel Suites", Cream), ("Lane Field", Cream), ("Treo", Cream), ("CityFront Terrace", Cream), ("Ralphs", Concrete), ("Allegro", Cream),
            ("Carter & Keep Courthouse", Cream), ("San Diego Central Courthouse", Cream), ("County Administration Center", Tan), ("Metropolitan Correctional", Concrete),
            ("Harbor Drive Parking", Concrete), ("Hilton Bayfront Parking", Concrete), ("Union-Tribune", Concrete),
        };

        /// <summary>The override for a hero by name (prefix match, first hit; names come from the FLHS bake), or false.</summary>
        public static bool Hero(string name, out HeroTint t)
        {
            t = null; if (!Enabled || name == null) return false;
            if (name.Contains("Grande")) { t = Grande; return true; }
            foreach (var e in Named) if (name.StartsWith(e.prefix)) { t = e.t; return true; }
            return false;
        }
    }
}
