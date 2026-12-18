// DeckLayouts.cs — which boats you can walk on, and a default deck for each: walk regions from the class's hull numbers, the helm
// seats from CameraModel's helm stations (the Helm camera's eye), and the stations the class's controls support. The regions are
// generous outlines; in Unity the deck height is measured from the boat's own model (DeckWalkController) and replaces their floors.
// Numbers are boat-local, sim frame (+x bow, +y up, +z starboard). Tune a boat by editing its case below.
using System;

namespace FoilLab.Sim
{
    public static class DeckLayouts
    {
        public static readonly string[] Walkable = { "jclass", "gitana17", "ac72", "ac75", "imoca", "ac50", "f50", "ac40", "corsairF27" };

        public static bool IsWalkable(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < Walkable.Length; i++) if (string.Equals(Walkable[i], id, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The default deck for a walkable class (null for any other).</summary>
        public static DeckLayout For(BoatParams b)
        {
            if (b == null || !IsWalkable(b.Id)) return null;
            var prof = CameraModel.ProfileFor(b);
            var L = new DeckLayout { ClassId = b.Id };
            var h = b.Hull;
            bool cant = b.Foil?.Cant != null, ride = b.Foil?.RideCtl != null;
            double fx = b.Foil != null ? b.Foil.X : 0;
            switch (b.Id)
            {
                case "imoca":
                    Mono(L, -8.75, 8.7, 2.85, h.DeckY, 0.02);
                    StepRing(L, "cockpit", prof.HelmDeckY, h.DeckY, -8.6, -4.8, 1.9, 1.6, true);
                    L.Regions.Add(new DeckRegion("cockpit", prof.HelmDeckY, -8.6, -1.9, -4.8, -1.6, -4.8, 1.6, -8.6, 1.9));
                    L.Blockers.Add(new DeckBlocker("coachroof", -4.8, -2.0, -1.3, 1.3, h.DeckY + 0.55));
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 0.9);
                    Add(L, DeckStationKind.MainSheet, "Grinder (main sheet)", -6.3, 0, 0.95, 0.35);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -5.4, -1.45, 0.8, 0.3, -1);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -5.4, 1.45, 0.8, 0.3, 1);
                    Add(L, DeckStationKind.JibFurl, "Jib furler", 7.9, 0, 0.55, 0.35);
                    Add(L, DeckStationKind.Autopilot, "Autopilot", -4.95, 0, 1.0, 0.3);
                    if (cant) { Add(L, DeckStationKind.FoilCant, "Port foil", fx, -2.3, 0.5, 0.4, -1); Add(L, DeckStationKind.FoilCant, "Starboard foil", fx, 2.3, 0.5, 0.4, 1); }
                    break;
                case "jclass":
                    // Topaz (2015), flush teak deck; final numbers from ArtSource/blend/j-class (deck.py, plan accuracy ~0.15 m).
                    Mono(L, -20.5, 20.5, 3.4, h.DeckY, 0.01);
                    L.Blockers.Add(new DeckBlocker("aft house", -12.1, -9.2, -1.16, 1.16, h.DeckY + 0.78));
                    L.Blockers.Add(new DeckBlocker("main house", -3.7, 0.0, -1.42, 1.42, h.DeckY + 1.00));
                    L.Blockers.Add(new DeckBlocker("main coaming", -7.3, -3.7, -1.42, 1.42, h.DeckY + 0.45));
                    L.Blockers.Add(new DeckBlocker("aft coaming", -15.3, -12.1, -1.10, 1.10, h.DeckY + 0.35));
                    L.Blockers.Add(new DeckBlocker("aft locker", -14.85, -14.15, -0.34, 0.34, h.DeckY + 0.33));
                    L.Blockers.Add(new DeckBlocker("helm pedestal", -8.67, -8.33, -0.17, 0.17, h.DeckY + 1.0));
                    L.Blockers.Add(new DeckBlocker("instrument tower", -7.98, -7.78, -0.1, 0.1, h.DeckY + 1.15));
                    foreach (int sd in new[] { -1, 1 })
                    {
                        L.Blockers.Add(new DeckBlocker("side box", -6.7, -3.5, sd * 1.42 - (sd < 0 ? 0.48 : 0), sd * 1.42 + (sd > 0 ? 0.48 : 0), h.DeckY + 0.42));
                        // aft deck winches
                        foreach (var w in new[] { (-16.0, 1.77), (-12.5, 1.52), (-11.65, 2.30), (-9.9, 1.66), (-8.7, 1.66), (-7.5, 1.77) })
                            Add(L, DeckStationKind.JibSheet, "Deck winch", w.Item1, sd * w.Item2, 0.8, 0.3, sd);
                        // abeam the mast
                        foreach (double wx in new[] { 1.7, 2.3, 2.9, 3.5 })
                            Add(L, DeckStationKind.JibSheet, "Mast winch", wx, sd * 1.5, 0.8, 0.28, sd);
                        Add(L, DeckStationKind.MainSheet, "Grinder", -14.0, sd * 0.64, 1.0, 0.35, sd);
                    }
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 1.0);   // single central wheel (prof.HelmRailZ 0), pedestal x -8.5
                    Add(L, DeckStationKind.MainSheet, "Traveller", -15.7, 0, 0.5, 0.5);
                    Add(L, DeckStationKind.JibSheet, "Halyard bank", 5.6, 0, 0.8, 0.8);
                    Add(L, DeckStationKind.JibFurl, "Headsail furler", 22.0, 0, 0.6, 0.4);   // bowsprit tip (~22.6)
                    Add(L, DeckStationKind.Autopilot, "Autopilot", -7.88, 0, 1.0, 0.3);     // instrument tower behind the wheel
                    break;
                case "ac75":
                    Mono(L, -10.4, 10.4, 2.5, h.DeckY, 0.0);
                    SunkPods(L, h.DeckY, -10.3, -10.0, -2.8, 0.75, 1.95, prof.HelmDeckY);
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 0.85, 1, 1);
                    CupPods(L, cant, ride, -1.31, 1.31, -6.4, -4.6, -7.4, -3.4);
                    break;
                case "ac40":
                    Mono(L, -5.95, 5.95, 1.69, h.DeckY, 0.0);
                    Pods(L, -5.4, -1.0, 0.45, 1.35, prof.HelmDeckY);
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 0.8, 1, 1);
                    CupPods(L, cant, ride, -0.95, 0.95, -3.0, -2.2, -3.6, -1.5);
                    break;
                case "ac50":
                case "f50":
                case "ac72":
                    Cat(L, b, prof);
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 0.85, 1, 1);
                    {
                        double z = prof.HelmRailZ, hx = prof.HelmX, step = CatStep(h);
                        for (int sd = -1; sd <= 1; sd += 2)
                        {
                            double zz = sd * z;
                            if (ride) Add(L, DeckStationKind.RideHeight, "Flight control", hx + 0.6 * step, zz, 0.8, 0.3, sd);
                            Add(L, DeckStationKind.MainSheet, "Wing trim", hx + step, zz, 0.8, 0.3, sd);
                            Add(L, DeckStationKind.JibSheet, "Jib trim", hx + 1.6 * step, zz, 0.8, 0.3, sd);
                            Add(L, DeckStationKind.Autopilot, "Autopilot", hx + 1.3 * step, zz, 0.7, 0.25, sd);
                            if (cant) Add(L, DeckStationKind.FoilCant, sd < 0 ? "Port daggerboard" : "Starboard daggerboard", fx, sd * h.CentreZ, 0.4, 0.45, sd);
                        }
                    }
                    break;
                case "gitana17":
                    Mono(L, -15.8, 15.8, 1.6, h.DeckY, 0.0);
                    L.Regions.Add(new DeckRegion("cockpit", prof.HelmDeckY, -9.0, -1.45, -5.0, -1.45, -5.0, 1.45, -9.0, 1.45));
                    Trimaran(L, h, 10.35, 0.9, -16.0, 14.5, h.DeckY - 0.6, new[] { 5.0, -4.5 }, 0.7);
                    Mast(L, b.Rig.MastX, 0, h.DeckY);
                    Helms(L, prof, 0.95);
                    Add(L, DeckStationKind.MainSheet, "Main sheet winch", -7.7, 0, 0.85, 0.35);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -5.6, -1.15, 0.85, 0.3, -1);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -5.6, 1.15, 0.85, 0.3, 1);
                    Add(L, DeckStationKind.JibFurl, "Jib furler", 15.0, 0, 0.55, 0.4);
                    Add(L, DeckStationKind.Autopilot, "Autopilot", -8.5, 0, 1.0, 0.3);
                    if (ride) Add(L, DeckStationKind.RideHeight, "Flight control", -6.2, 0, 1.0, 0.3);
                    if (cant) Add(L, DeckStationKind.FoilCant, "Foil hydraulics", -6.0, -1.2, 0.95, 0.3, -1);
                    break;
                case "corsairF27":
                    Mono(L, -4.05, 4.1, 1.2, h.DeckY, 0.03);
                    L.Regions.Add(new DeckRegion("cockpit", 0.8, -3.7, -0.75, -1.0, -0.8, -1.0, 0.8, -3.7, 0.75));
                    Trimaran(L, h, 2.655, 0.42, -3.1, 3.3, 0.9, null, 0);
                    L.Regions.Add(new DeckRegion("port net", h.TramY, -1.9, -0.6, 1.9, -0.6, 1.6, -2.65, -1.6, -2.65));
                    L.Regions.Add(new DeckRegion("starboard net", h.TramY, -1.9, 0.6, 1.9, 0.6, 1.6, 2.65, -1.6, 2.65));
                    L.Blockers.Add(new DeckBlocker("cabin", -1.0, 1.0, -0.75, 0.75, h.DeckY + 0.35));
                    Mast(L, b.Rig.MastX, 0, h.DeckY + 0.35);
                    {   // tiller boat: one helm station on the tiller, seats on either side deck
                        var s = new DeckStation { Kind = DeckStationKind.Helm, Label = "Tiller", X = -3.1, Z = 0, Height = 0.55, Radius = 0.35,
                            SeatX = prof.HelmX, SeatZ = prof.HelmRailZ, SeatEyeY = prof.HelmDeckY + prof.HelmEyeH, StandX = -2.6, StandZ = 0 };
                        L.Stations.Add(s);
                    }
                    Add(L, DeckStationKind.MainSheet, "Main sheet", -1.55, 0, 0.45, 0.3);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -1.25, -0.78, 0.55, 0.25, -1);
                    Add(L, DeckStationKind.JibSheet, "Jib winch", -1.25, 0.78, 0.55, 0.25, 1);
                    Add(L, DeckStationKind.JibFurl, "Jib furler", 3.75, 0, 0.45, 0.3);
                    Add(L, DeckStationKind.Autopilot, "Tiller pilot", -3.45, 0.5, 0.45, 0.25, 1);
                    break;
            }
            var helm = L.IndexOf(DeckStationKind.Helm);
            if (helm >= 0) { var s = L.Stations[helm]; L.SpawnX = s.StandX; L.SpawnZ = s.StandZ; }
            L.ResolveStations();
            return L;
        }

        // A monohull deck in plan: a convex outline, full aft, fine forward, with an optional sheer rise toward the bow.
        static void Mono(DeckLayout L, double xAft, double xBow, double halfBeam, double deckY, double sheer)
        {
            double len = xBow - xAft, w = halfBeam, mid = xAft + 0.45 * len;
            var r = new DeckRegion("deck", deckY,
                xAft, -0.82 * w, mid, -w, xAft + 0.7 * len, -0.88 * w, xAft + 0.86 * len, -0.5 * w, xBow, -Math.Max(0.12 * w, 0.35),
                xBow, Math.Max(0.12 * w, 0.35), xAft + 0.86 * len, 0.5 * w, xAft + 0.7 * len, 0.88 * w, mid, w, xAft, 0.82 * w);
            r.SlopeX = sheer; r.RefX = mid;
            L.Regions.Add(r);
        }

        const double StepRise = 0.30, StepRun = 0.34;   // a stair tread every 0.3 m of drop and 0.34 m of run: well under StepUp, so you walk in and out of a sunk cockpit

        // Treads between a deck and a sunk floor: bands stepped down from the deck, drawn before the sunk region itself so the floor overrides them. All four sides when
        // `allSides`; else the two ends and the inboard side only (the outboard side is the hull edge, never widened).
        static void Treads(DeckLayout L, string name, double deckY, double floorY, double x0, double x1, double zIn, double zOut, bool allSides, double xMin)
        {
            double drop = deckY - floorY; if (drop <= StepRise) return;
            int n = (int)Math.Ceiling(drop / StepRise) - 1; double step = drop / (n + 1);
            for (int k = n; k >= 1; k--)
            {
                double e = k * StepRun, y = floorY + k * step;
                double zi = zIn - e, zo = allSides ? zOut + e : zOut;   // zIn < zOut: the inboard edge moves toward the centreline
                if (zi < 0.05) zi = 0.05;
                L.Regions.Add(new DeckRegion(name + " step " + k + " port", y, Math.Max(x0 - e, xMin), -zi, x1 + e, -zi, x1 + e, -zo, Math.Max(x0 - e, xMin), -zo));
                L.Regions.Add(new DeckRegion(name + " step " + k + " starboard", y, Math.Max(x0 - e, xMin), zi, x1 + e, zi, x1 + e, zo, Math.Max(x0 - e, xMin), zo));
            }
        }

        // A centreline cockpit (IMOCA): one polygon ring a tread wide around it, at the middle level between the deck and the sole.
        static void StepRing(DeckLayout L, string name, double floorY, double deckY, double x0, double x1, double halfAft, double halfFwd, bool _)
        {
            double drop = deckY - floorY; if (drop <= StepRise) return;
            int n = (int)Math.Ceiling(drop / StepRise) - 1; double step = drop / (n + 1);
            for (int k = n; k >= 1; k--)
            {
                double e = k * StepRun, y = floorY + k * step;
                L.Regions.Add(new DeckRegion(name + " step " + k, y, x0 - 0.15, -(halfAft + e), x1 + e, -(halfFwd + e), x1 + e, halfFwd + e, x0 - 0.15, halfAft + e));
            }
        }

        // Cup pods with treads (the old Pods plus the steps in and out).
        static void SunkPods(DeckLayout L, double deckY, double xAftLimit, double x0, double x1, double zIn, double zOut, double floorY)
        {
            Treads(L, "pod", deckY, floorY, x0, x1, zIn, zOut, false, xAftLimit);
            Pods(L, x0, x1, zIn, zOut, floorY);
        }

        // The Cup monohulls' sunken crew pods, one each side, between |z| = zIn and zOut.
        static void Pods(DeckLayout L, double x0, double x1, double zIn, double zOut, double floorY)
        {
            L.Regions.Add(new DeckRegion("port pod", floorY, x0, -zIn, x1, -zIn, x1, -zOut, x0, -zOut));
            L.Regions.Add(new DeckRegion("starboard pod", floorY, x0, zIn, x1, zIn, x1, zOut, x0, zOut));
        }

        static void CupPods(DeckLayout L, bool cant, bool ride, double zP, double zS, double xMain, double xJib, double xRide, double xCant)
        {
            Add(L, DeckStationKind.MainSheet, "Mainsail trim", xMain, zP, 0.75, 0.28, -1);
            Add(L, DeckStationKind.MainSheet, "Mainsail trim", xMain, zS, 0.75, 0.28, 1);
            Add(L, DeckStationKind.JibSheet, "Jib trim", xJib, zP, 0.75, 0.28, -1);
            Add(L, DeckStationKind.JibSheet, "Jib trim", xJib, zS, 0.75, 0.28, 1);
            if (ride) { Add(L, DeckStationKind.RideHeight, "Flight control", xRide, zP, 0.75, 0.28, -1); Add(L, DeckStationKind.RideHeight, "Flight control", xRide, zS, 0.75, 0.28, 1); }
            if (cant) { Add(L, DeckStationKind.FoilCant, "Foil cant", xCant, zP, 0.75, 0.28, -1); Add(L, DeckStationKind.FoilCant, "Foil cant", xCant, zS, 0.75, 0.28, 1); }
            Add(L, DeckStationKind.Autopilot, "Autopilot", xRide - 0.6, 0, 0.6, 0.28);
        }

        // Catamaran: the two hull tops, the pods sunk in them, and the net / beams between the hulls.
        static void Cat(DeckLayout L, BoatParams b, BoatCameraProfile prof)
        {
            var h = b.Hull; double hl = h.HalfLength, cz = h.CentreZ, hw = Math.Max(0.4, 0.75 * (b.Realism?.HalfBeam ?? 0.06 * h.Length));
            for (int s = -1; s <= 1; s += 2)
            {
                double z = s * cz;
                L.Regions.Add(new DeckRegion(s < 0 ? "port hull" : "starboard hull", h.DeckY,
                    -hl + 0.2, z - hw, 0.55 * hl, z - hw, hl - 0.3, z - 0.3, hl - 0.3, z + 0.3, 0.55 * hl, z + hw, -hl + 0.2, z + hw));
                double p0 = Math.Max(prof.HelmX - 1.0, -hl + 0.3), p1 = prof.HelmX + 1.6 * CatStep(h) + 1.0;
                L.Regions.Add(new DeckRegion(s < 0 ? "port pod" : "starboard pod", prof.HelmDeckY, p0, z - 0.55, p1, z - 0.55, p1, z + 0.55, p0, z + 0.55));
            }
            L.Regions.Add(new DeckRegion("net", h.TramY, -0.45 * hl, -cz, 0.25 * hl, -cz, 0.25 * hl, cz, -0.45 * hl, cz));
        }

        static double CatStep(HullParams h) => Math.Max(0.9, 0.12 * h.Length);

        // Trimaran floats (decks at floatDeckY) and the crossbeams out to them.
        static void Trimaran(DeckLayout L, HullParams h, double floatZ, double floatHalf, double xAft, double xBow, double floatDeckY, double[] beamsX, double beamHalf)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                double z = s * floatZ;
                L.Regions.Add(new DeckRegion(s < 0 ? "port float" : "starboard float", floatDeckY,
                    xAft, z - floatHalf, 0.4 * xBow, z - floatHalf, xBow, z - 0.2, xBow, z + 0.2, 0.4 * xBow, z + floatHalf, xAft, z + floatHalf));
                if (beamsX == null) continue;
                foreach (var bx in beamsX)
                {
                    double z0 = s * 0.5, z1 = z;
                    var r = new DeckRegion(s < 0 ? "port beam" : "starboard beam", h.DeckY, bx - beamHalf, z0, bx + beamHalf, z0, bx + beamHalf, z1, bx - beamHalf, z1);
                    L.Regions.Add(r);
                }
            }
        }

        // The mast (and the deck hardware right round it): a box you can't climb, sized to the boat.
        static void Mast(DeckLayout L, double x, double z, double deckY)
        {
            double r = L.ClassId == "corsairF27" ? 0.12 : L.ClassId == "jclass" || L.ClassId == "gitana17" ? 0.3 : 0.22;
            L.Blockers.Add(new DeckBlocker("mast", x - r, x + r, z - r, z + r, deckY + 30));
        }

        // A helm station each side at the Helm camera's seat; you press E on the wheel / tiller just inboard of it.
        // stationZK / standZK: share of the helm's z for the wheel and the stand-up spot (cockpit boats inboard, pod boats in the pod).
        static void Helms(DeckLayout L, BoatCameraProfile prof, double height, double stationZK = 0.85, double standZK = 0.7)
        {
            bool centre = prof.HelmRailZ < 1e-6;   // a single central wheel (J-Class Topaz): one station, Side 0
            for (int s = -1; s <= 1; s += 2)
            {
                if (centre && s > 0) break;
                if (centre) s = 0;
                double z = s * prof.HelmRailZ;
                L.Stations.Add(new DeckStation
                {
                    Kind = DeckStationKind.Helm, Label = "Helm", Side = s, X = prof.HelmX + 0.55, Z = z * stationZK, Height = height, Radius = 0.4,
                    SeatX = prof.HelmX, SeatZ = z, SeatEyeY = prof.HelmDeckY + prof.HelmEyeH,
                    StandX = prof.HelmX + 1.1, StandZ = z * standZK,
                });
            }
        }

        static void Add(DeckLayout L, DeckStationKind k, string label, double x, double z, double height, double radius, int side = 0)
            => L.Stations.Add(new DeckStation { Kind = k, Label = label, X = x, Z = z, Height = height, Radius = radius, Side = side });
    }
}
