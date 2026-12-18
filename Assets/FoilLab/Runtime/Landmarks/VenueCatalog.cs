// VenueCatalog.cs — the real-world harbour venues baked by Tools/VenueBake (San Diego Bay, Waitematā Harbour, Newport / East Passage,
// the Solent at Cowes, Kiel Fjord): frame, spawn, buoy routes, bridges and fixed obstacles, all from real lat / lon. One source for
// GeoFrame, VenueProps (landmark meshes), VenueRace (gates) and the EditMode tests (Tests/EditMode/VenueTests.cs).
// Frame: keep lat / lon / bearing in sync with Tools/VenueBake/venues.json (VenueTests.FramesMatchBakeConfig). The sim's wind always
// blows from web +z, i.e. FROM compass (bearing + 90), so each bearing is the venue's prevailing breeze - 90.
// Sydney Harbour and the Columbia Gorge already exist as areas (sydney, hoodriver), so Solent / Cowes and Kiel Fjord take their places.
using System.Collections.Generic;
using UnityEngine;

namespace FoilLab
{
    public sealed class VenueDef
    {
        public string Id, Name, Sub, Place, Region, View, Wind;
        public double Lat, Lon, Bearing;
        public double SpawnLat, SpawnLon;
        public VenueRoute[] Routes;
        public VenueBridge[] Bridges = new VenueBridge[0];
        /// <summary>Fixed things in the water a boat must not sail through (lighthouse rocks, moored carriers): lat, lon, radius (real m).</summary>
        public (double lat, double lon, double r, string name)[] Obstacles = new (double, double, double, string)[0];
        public GeoFrame Frame => new GeoFrame(Lat, Lon, Bearing);
    }

    public sealed class VenueRoute
    {
        public string Name;
        public (double lat, double lon, string name, string kind)[] Marks;   // kind: start, mark, finish
    }

    public enum VenueBridgeKind { Suspension, Girder, Truss }

    public sealed class VenueBridge
    {
        public string Name; public VenueBridgeKind Kind;
        public double Lat, Lon;               // navigation span centre (on water)
        public double AxisDeg;                // compass heading of the deck
        public double CurveDeg;               // girder only: total turn of the deck over its length (Coronado: a 90-degree sweep)
        public float NavSpan, Clearance, Width, MaxSpan;   // real m
        public SuspensionMesh.Spec Suspension;   // world m (x 0.7), suspension only
    }

    public static class VenueCatalog
    {
        public static readonly VenueDef[] All =
        {
            new VenueDef
            {
                Id = "sandiego", Name = "San Diego Bay", Sub = "Coronado Bridge and Point Loma", Place = "California, USA", Region = "North America", View = "west",
                Lat = 32.709, Lon = -117.182, Bearing = 202.5, Wind = "WNW sea breeze 10-16 kt", SpawnLat = 32.7178, SpawnLon = -117.1815,   // off the cruise ship piers, north-west of the Midway: heads SSE (160, see SimRunner) down the waterfront past the Midway, then the Marriott marina
                Routes = new[]
                {
                    new VenueRoute { Name = "North Bay loop", Marks = new[] {
                        (32.7090, -117.1820, "Embarcadero", "start"), (32.7195, -117.2000, "Harbor Island", "mark"),
                        (32.7205, -117.2160, "Shelter Island", "mark"), (32.7120, -117.1785, "Broadway Pier", "mark"), (32.7085, -117.1840, "Embarcadero", "finish") } },
                    new VenueRoute { Name = "Bay to Bridge", Marks = new[] {
                        (32.7060, -117.1780, "Navy Pier", "start"), (32.6990, -117.1660, "Coronado Ferry", "mark"),
                        (32.6897, -117.1527, "Under the Coronado Bridge", "mark"), (32.6720, -117.1400, "South Bay", "finish") } },
                    new VenueRoute { Name = "Point Loma channel sprint", Marks = new[] {
                        (32.6990, -117.2315, "Ballast Point", "start"), (32.6800, -117.2320, "Zuniga Jetty", "mark"),
                        (32.6600, -117.2350, "Point Loma", "mark"), (32.6500, -117.2300, "Sea buoy SD", "finish") } },
                },
                Bridges = new[]
                {
                    new VenueBridge { Name = "Coronado Bridge", Kind = VenueBridgeKind.Girder, Lat = 32.6905, Lon = -117.1535, AxisDeg = 50, CurveDeg = 60,   // NE-SW across the channel, sweeping east into Barrio Logan
                        NavSpan = 201, Clearance = 61, Width = 20, MaxSpan = 140 },
                },
                Obstacles = new[] { (32.7137, -117.1751, 160.0, "USS Midway") },
            },
            new VenueDef
            {
                Id = "auckland", Name = "Waitematā Harbour", Sub = "Rangitoto Channel and the Viaduct", Place = "Auckland, New Zealand", Region = "New Zealand", View = "nz",
                Lat = -36.836, Lon = 174.800, Bearing = 315, Wind = "NE sea breeze 14-22 kt", SpawnLat = -36.836, SpawnLon = 174.800,
                Routes = new[]
                {
                    new VenueRoute { Name = "Rangitoto Channel sprint", Marks = new[] {
                        (-36.8290, 174.8230, "North Head", "start"), (-36.8120, 174.8180, "Cheltenham", "mark"), (-36.7950, 174.8080, "Rangitoto Channel", "finish") } },
                    new VenueRoute { Name = "Inner Harbour triangle", Marks = new[] {
                        (-36.8360, 174.8000, "Committee boat", "start"), (-36.8290, 174.8180, "North Head", "mark"),
                        (-36.8360, 174.8280, "Bean Rock", "mark"), (-36.8330, 174.7680, "Viaduct", "mark"), (-36.8365, 174.8010, "Committee boat", "finish") } },
                },
                Bridges = new[]
                {
                    new VenueBridge { Name = "Auckland Harbour Bridge", Kind = VenueBridgeKind.Truss, Lat = -36.8306, Lon = 174.7460, AxisDeg = 8,
                        NavSpan = 244, Clearance = 43, Width = 20, MaxSpan = 190 },
                },
                Obstacles = new[] { (-36.8317, 174.8325, 25.0, "Bean Rock Lighthouse") },
            },
            new VenueDef
            {
                Id = "newport", Name = "Newport Harbor", Sub = "East Passage, Pell Bridge to Castle Hill", Place = "Rhode Island, USA", Region = "North America", View = "east",
                Lat = 41.485, Lon = -71.345, Bearing = 135, Wind = "SW thermal 12-18 kt", SpawnLat = 41.485, SpawnLon = -71.345,
                Routes = new[]
                {
                    new VenueRoute { Name = "East Passage reach", Marks = new[] {
                        (41.5020, -71.3500, "Pell Bridge", "start"), (41.4980, -71.3520, "Rose Island", "mark"),
                        (41.4800, -71.3520, "Fort Adams", "mark"), (41.4630, -71.3680, "Castle Hill", "finish") } },
                    new VenueRoute { Name = "Around Rose Island", Marks = new[] {
                        (41.4880, -71.3450, "Start", "start"), (41.4980, -71.3520, "Rose W", "mark"), (41.5000, -71.3415, "Rose N", "mark"),
                        (41.4970, -71.3330, "Rose E", "mark"), (41.4910, -71.3420, "Rose S", "mark"), (41.4875, -71.3455, "Finish", "finish") } },
                },
                Bridges = new[]
                {
                    new VenueBridge { Name = "Claiborne Pell Newport Bridge", Kind = VenueBridgeKind.Suspension, Lat = 41.5042, Lon = -71.3486, AxisDeg = 112,
                        NavSpan = 488, Clearance = 65, Width = 21, MaxSpan = 120,
                        Suspension = new SuspensionMesh.Spec { Main = 342f, Side = 147f, TowerH = 85f, DeckTop = 46f, DeckWidth = 15f, TowerSpacing = 15f, CableMid = 49f, LegSize = 3.6f,
                            Colour = new Color(0.17f, 0.20f, 0.18f, 1) } },
                },
                Obstacles = new (double, double, double, string)[0],
            },
            new VenueDef
            {
                Id = "solent", Name = "The Solent", Sub = "Cowes, the Squadron line and the Bramble", Place = "Isle of Wight, England", Region = "Europe", View = "europe",
                Lat = 50.780, Lon = -1.295, Bearing = 135, Wind = "SW 12-20 kt, tide-driven chop", SpawnLat = 50.780, SpawnLon = -1.295,
                Routes = new[]
                {
                    new VenueRoute { Name = "Squadron line round", Marks = new[] {
                        (50.7720, -1.3000, "Royal Yacht Squadron", "start"), (50.7720, -1.3300, "Gurnard", "mark"),
                        (50.8100, -1.3050, "Calshot", "mark"), (50.7730, -1.2990, "Royal Yacht Squadron", "finish") } },
                    new VenueRoute { Name = "Bramble Bank loop", Marks = new[] {
                        (50.7780, -1.2900, "Start", "start"), (50.7870, -1.2760, "East Bramble", "mark"), (50.7920, -1.3050, "West Bramble", "mark"), (50.7785, -1.2905, "Finish", "finish") } },
                },
            },
            new VenueDef
            {
                Id = "kiel", Name = "Kiel Fjord", Sub = "Kieler Woche: Schilksee to the city", Place = "Schleswig-Holstein, Germany", Region = "Europe", View = "europe",
                Lat = 54.422, Lon = 10.212, Bearing = 180, Wind = "W 12-20 kt", SpawnLat = 54.422, SpawnLon = 10.212,
                Routes = new[]
                {
                    new VenueRoute { Name = "Olympic windward-leeward", Marks = new[] {
                        (54.4180, 10.2050, "Leeward gate", "start"), (54.4320, 10.1850, "Windward", "mark"), (54.4180, 10.2050, "Leeward gate", "mark"),
                        (54.4320, 10.1850, "Windward", "mark"), (54.4185, 10.2060, "Finish", "finish") } },
                    new VenueRoute { Name = "Laboe to Kiel", Marks = new[] {
                        (54.4180, 10.2250, "Laboe", "start"), (54.3970, 10.1980, "Friedrichsort", "mark"), (54.3850, 10.1920, "Narrows", "mark"), (54.3750, 10.1850, "Holtenau", "mark"), (54.3550, 10.1650, "Kiel", "finish") } },
                },
                Obstacles = new[] { (54.3936, 10.1953, 30.0, "Friedrichsort Lighthouse") },
            },
        };

        public static VenueDef Find(string id) { foreach (var v in All) if (v.Id == id) return v; return null; }

        /// <summary>Gates of a route in the web frame (world m), for R2akCourse.</summary>
        public static R2akCourse.Gate[] Gates(VenueDef v, VenueRoute r)
        {
            var g = v.Frame; var gates = new R2akCourse.Gate[r.Marks.Length];
            for (int i = 0; i < gates.Length; i++) { var p = g.ToWeb(r.Marks[i].lat, r.Marks[i].lon); gates[i] = new R2akCourse.Gate { X = p.x, Z = p.y, Name = r.Marks[i].name, Kind = r.Marks[i].kind }; }
            return gates;
        }

        /// <summary>Every circle in the water a boat must clear (web frame, world m): fixed obstacles plus each bridge's piers and towers on water.</summary>
        public static List<(Vector2 c, float r, string name)> Hazards(VenueDef v, TerrainQueries q)
        {
            var g = v.Frame; var list = new List<(Vector2, float, string)>();
            foreach (var o in v.Obstacles) list.Add((g.ToWeb(o.lat, o.lon), (float)(o.r * TerrainQueries.S), o.name));
            foreach (var b in v.Bridges)
                foreach (var p in VenueBridges.Piers(q, g, b)) if (q.IsWater(p.c.x, p.c.y)) list.Add((p.c, p.r, b.Name));
            return list;
        }
    }
}
