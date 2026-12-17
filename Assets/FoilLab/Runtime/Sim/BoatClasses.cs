// BoatClasses.cs — constants.js BOAT_CLASSES. Each class starts from the Hobie 14 Turbo values and overrides keys in place,
// as physics.setBoatClass does (Object.assign over the Hobie snapshot). Sources and reasoning for every number are in the
// comments of constants.js; they are repeated here only where the port needs them.
using System;

namespace FoilLab.Sim
{
    public static class BoatClasses
    {
        public static readonly string[] Ids = { "hobie", "hobie16", "corsairF27", "nacra17", "ilca", "49er", "skiff18", "persico69f", "imoca", "gitana17", "ac75", "ac40", "ac50", "f50", "ac72", "jclass", "moth" };

        /// <summary>A complete parameter set for a class id (unknown ids fall back to the Hobie, as setBoatClass does).</summary>
        public static BoatParams Create(string id)
        {
            BoatParams p;
            switch (id)
            {
                case "hobie16": p = Hobie16(); break;
                case "ilca": p = Ilca(); break;
                case "ac75": p = Ac75(); break;
                case "ac50": p = Ac50(); break;
                case "nacra17": p = Nacra17(); break;
                case "imoca": p = Imoca(); break;
                case "49er": p = FortyNiner(); break;
                case "skiff18": p = Skiff18(); break;
                case "jclass": p = JClass(); break;
                case "ac40": p = Ac40(); break;
                case "f50": p = F50(); break;
                case "ac72": p = Ac72(); break;
                case "corsairF27": p = CorsairF27(); break;
                case "gitana17": p = Gitana17(); break;
                case "persico69f": p = Persico69f(); break;
                case "moth": p = Moth(); break;
                default: p = new BoatParams(); p.Realism.RigLeadX = 0.15; break;   // Hobie 14: CE a little ahead of Legacy's (CeAftX 0.25 aft)
            }
            // scaling rule: heave damping per buoyancy point from the point stiffness and the mass it carries (ζ ≈ 0.5)
            double? zeta = p.Hydro.BuoyZeta;
            if (zeta.HasValue && zeta.Value != 0)
            {
                int nz = p.Hull.SpringPointsZ != null ? p.Hull.SpringPointsZ.Length : 2;
                int n = p.Hull.SpringPointsX.Length * nz;
                double kPt = p.Hull.WaterplaneStiffness / n;
                p.Hydro.BuoyDamp = 2 * zeta.Value * Math.Sqrt(kPt * p.Mass.Total / n);
            }
            return p;
        }

        static double[][] ZY(params double[][] pts) => pts;
        static double[] P(double z, double y) => new[] { z, y };
        const FoilKind S = FoilKind.Strut, W = FoilKind.Wing;

        static BoatParams Hobie16()
        {
            var p = new BoatParams { Id = "hobie16", Name = "Hobie 16", Short = "H16", Sub = "Beach cat, no foils", Mode = "displacement" };
            // two-up with one player: a 70 kg ghost skipper (GhostSkipper) rides aft on the player's side, so she has a two-up
            // boat's weight and righting moment (class crews ~130–150 kg)
            p.Mass.Total = 213 + 70; p.Mass.Crew = 68; p.Mass.Ghost = 70; p.Mass.GhostMax = 70; p.Mass.Ipitch = 550; p.Mass.Iroll = 285;
            var h = p.Hull; h.Count = 2; h.Length = 5.04; h.HalfLength = 2.52; h.CentreZ = 1.005; h.BeamOverall = 2.41; h.Depth = 0.57; h.DeckY = 0.57; h.TramY = 0.85;
            h.RockerBow = 0.18; h.RockerStern = 0.185; h.WaterplaneStiffness = 19000; h.SpringPointsX = new[] { 1.6, 0.0, -1.6 }; h.CrossbarX = new[] { 0.49, -1.52 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 13.94; r.JibArea = 5.12; r.MainStopDeg = 72;   // the leeward shroud: chainplate ~0.3 m aft of the mast, ~1.0 m out
            r.MainCE = new V3(-0.36, 3.97, 0); r.JibCE = new V3(1.24, 3.1, 0); r.MastX = 0.49; r.MastBaseY = 0.90; r.MastTopY = 8.96; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 0.7; c.LeverHike = 1.5; c.LeverTrapeze = 2.3; c.XMin = -1.5; c.XMax = 0.3; c.CgBoatX = -0.15; c.CgBoatY = 0.75; c.GhostX = -0.7; c.GhostXAft = -1.75; c.GhostXFwd = 0.2; c.GhostZLee = 0.6; c.XMinFast = -1.75; c.ReactionK = 1;   // 10 kt+: one foot on the corner casting, one on the hull
            var u = p.Rudder; u.X = -2.59; u.Z = 1.005; u.TipY = -0.45; u.ElevatorSpan = 0; u.ElevatorChord = 0.095; u.ElevatorRake = 0;
            // Tiller load. Assumptions (no published drawings, tuned so helm loads read as the class's light 2-8 kgf): cassette blade pinned
            // ahead of its quarter chord (pivot 0.20 c), 2 deg of rake, 0.20 m tiller arm on each stock to the crossbar, extension drives it 1:1.
            // The blade ventilates above ~10 deg when its top is at the surface.
            u.PivotFrac = 0.20; u.RakeDeg = 2; u.TillerArm = 0.20; u.TillerRatio = 1; u.VentAlphaDeg = 10;
            p.Hydro.HullWetAreaPt = 0.62; p.Hydro.PlatformCdA = 1.3; p.Hydro.GhostCdA = 0.5;
            // Asymmetric hulls, curved outboard and flat inboard: the model's waterline mean line bows ~25 mm outboard (0.6 % of
            // LWL), a thin-airfoil zero-lift angle of 0.4–1.1° over drafts 0.10–0.22 m. So the loaded leeward hull lifts slightly to
            // leeward at zero leeway (Grant 2026-12-17: follow the physics, not the "lifts to windward" folklore).
            p.Hydro.HullCamberDeg = 0.7;
            // the struts are the hulls' lateral plane (no boards): immersed span ~0.4 m on a 1.3 m chord is aspect ratio ~0.3; the
            // hull's sides and the surface lift it to ~1.5× that. Slope ~0.7/rad (not a board's 3.6), crossflow Cd 1 (round-bilge V)
            p.Hydro.HullStrutArK = 1.5; p.Hydro.HullCrossflowCd = 1.0;
            // ...but the grip is spread over the 15 hull stations (slender-body lift from each station's live draft), the strut then
            // only marking its piercing point. HullPlaneLiftK is one overall factor on Jones' ½ρU²·πT²·α at the max section's draft
            // (the model's ~0.2 m deep, rockered hulls grip like the old strut model at 1.6: a sharp-keeled hull's sides and the
            // surface give more than a double-body of the same draft); calibrated so 12 / 15 kt TWA 50 keep the strut model's leeway
            p.Hydro.HullPlaneLiftK = 1.6;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = 0.49, Main = new[] { ZY(P(0.83, 0.20), P(0.83, -0.22)) }, Chords = new[] { new[] { 1.3 } }, Kinds = new[] { new[] { S } },
                RudderX = -2.59, RudderZ = 1.005, RudderYTop = 0.25, RudderTipY = -0.45, RudderChord = 0.22, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.62, FPlatform = 0.13, FMast = 0.09, FSail = 0.07, FAppend = 0.09, HeaveCv = 0.7, SwayCh = 0.9, MunkK = 0.2, HalfBeam = 0.19, RestDraft = 0.17,
                // Buoyancy is the model hull's own (hobie-16/Hull waterlines, 15 stations): LWL 4.6 m, fine bow and full transom, banana
                // rocker. The empty boat's LCB is x -0.15 (= CgBoatX: she floats level); with crew she trims stern-down. 0.17 m: the model's
                // level draft at 213 kg. The section-law values below only feed what still reads them (emitters, hull look)
                HullFromModel = true, Stations = 15, PerHullWave = true, HullInterference = 1,
                // speed calibration 2026-12-17 (no published H16 polar; anchors: ~22.5 kt advertised top speed, 20–22 kt GPS reports):
                // sails at 1.15 of the VPP lift, and wave drag that keeps climbing past the hump
                SailClK = 1.15, ResidRise = 1.0, DownwindFullK = 0.4,
                SprayCdHull = 0.06, SprayTrimK = 0, SprayCdRudder = 0.24, RudderSprayT = 0.026,   // spray off the bows and rudders: holds reaching in a breeze to the chart
                // dynamic lift past the hump, bow-weighted: towed, she squats ~6 cm by Fr 0.6, is back at her rest draft by ~Fr 1.2 and
                // trims a little bow-up beyond, as slender semi-displacement hulls do. Without it she trimmed bow-down with speed and
                // pitchpoled broad reaching in 20 kt
                DynLift = 0.6, DynLiftFwd = 1.0,
                RockerK = 0.4, BreadthPow = 4, TransomK = 0.7, ChineK = 0.4, Flare = 1.5 };   // SwayCh 0.9: each station's own sway added mass (ρπT²/2 per metre) on its live draft; the lift is built on it too (HullPlaneLiftK).
                // MunkK 0.2 (was 0.3): the distributed lift is bow-weighted where the draft grows and already turns the bow across the
                // flow, which is most of what the ideal-fluid Munk moment does to a hull; the explicit term keeps the remainder
            return p;
        }

        static BoatParams Ilca()
        {
            var p = new BoatParams { Id = "ilca", Name = "ILCA 7 (Laser)", Short = "ILCA", Sub = "Dinghy, no foils", Mode = "displacement-planing" };
            p.Mass.Total = 138; p.Mass.Crew = 79; p.Mass.Ipitch = 180; p.Mass.Iroll = 120;
            var h = p.Hull; h.Count = 1; h.Length = 4.23; h.HalfLength = 2.115; h.CentreZ = 0; h.BeamOverall = 1.39; h.Depth = 0.40; h.DeckY = 0.40; h.TramY = 0.40;
            h.RockerBow = 0.16; h.RockerStern = 0.03; h.WaterplaneStiffness = 24000; h.SpringPointsX = new[] { 1.3, 0.0, -1.4 };
            h.SpringPointsZ = new[] { -0.42, 0, 0.42 }; h.SpringWeightsZ = new[] { 0.16, 0.68, 0.16 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 7.06; r.JibArea = 0; r.MainCE = new V3(-0.25, 2.75, 0); r.JibCE = new V3(0.8, 1.5, 0); r.MastX = 0.75; r.MastTopY = 6.45; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 0.25; c.LeverHike = 0.95; c.LeverTrapeze = 1.25; c.XMin = -1.5; c.XMax = 0.1; c.CgBoatX = -0.1; c.CgBoatY = 0.25;
            c.AutoHike = new AutoHikeParams { UpwindDeg = 13, ReachDeg = 4, Rate = 0.12, Min = 0.2 };
            var u = p.Rudder; u.X = -2.15; u.Z = 0; u.TipY = -0.68; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.045; y.WaveHumpFr = 0.42; y.WaveHumpW = 0.12; y.WaveBase = 0.008; y.HullWetAreaPt = 0.32; y.RefDraft = 0.08; y.BuoyZeta = 0.5;
            y.PlatformCdA = 0.70; y.AutoEaseStartDeg = 18; y.YawRateMax = 0.5; y.TurnHeelGain = 0.5;
            y.Planing = new PlaningParams { LiftK = 1.6, FrStart = 0.45, FrFull = 0.75, XCP = 0.1, Cl0 = 0.06, ClPitch = 0.8, PitchMax = 0.14, PitchBias = 0.5, TrimEq = 0.07 };
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = 0.10, Main = new[] { ZY(P(0, 0.05), P(0, -0.82)) }, Chords = new[] { new[] { 0.26 } }, Kinds = new[] { new[] { S } },
                RudderX = -2.15, RudderZ = 0, RudderYTop = 0.15, RudderTipY = -0.68, RudderChord = 0.22, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.72, FPlatform = 0, FMast = 0.12, FSail = 0.06, FAppend = 0.10, HeaveCv = 1.0, PlaneWetPow = 1.8, ResidK = 0.75, HalfBeam = 0.62, RestDraft = 0.088, SectionQ = 0.35, ChineK = 0.35, Flare = 0.15, TransomK = 0.85 };
            return p;
        }

        static BoatParams Ac75()
        {
            var p = new BoatParams { Id = "ac75", Name = "AC75", Short = "AC75", Sub = "Foiling monohull", Mode = "active-foil" };
            p.Mass.Total = 6900; p.Mass.Crew = 700; p.Mass.Ipitch = 240000; p.Mass.Iroll = 95000;
            var h = p.Hull; h.Count = 1; h.Length = 20.7; h.HalfLength = 10.35; h.CentreZ = 0; h.BeamOverall = 5.0; h.Depth = 1.8; h.DeckY = 1.8; h.TramY = 1.9;
            h.RockerBow = 0.9; h.RockerStern = 0.12; h.WaterplaneStiffness = 300000; h.SpringPointsX = new[] { 7.0, 0.0, -7.5 };
            h.SpringPointsZ = new[] { -1.75, 0, 1.75 }; h.SpringWeightsZ = new[] { 0.15, 0.70, 0.15 };
            var r = p.Rig; r.Type = "double-wing"; r.Trim = SailTrim.Awa; r.MainArea = 145; r.JibArea = 85; r.MainCE = new V3(-1.0, 13.0, 0); r.JibCE = new V3(5.8, 9.5, 0);
            r.MastX = 1.8; r.MastTopY = 28.5; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.65, AlphaPeak = 0.28, Cd0 = 0.028, KInduced = 0.048, LuffAlpha = 0.03 };
            var c = p.Crew; c.LeverTramp = 1.45; c.LeverHike = 1.45; c.LeverTrapeze = 1.45; c.XMin = -3.0; c.XMax = 1.0; c.CgBoatX = -0.6; c.CgBoatY = 1.2;
            var u = p.Rudder; u.X = -10.0; u.Z = 0; u.TipY = -2.8; u.ElevatorSpan = 2.1; u.ElevatorChord = 0.28; u.ElevatorRake = 0;
            var y = p.Hydro; y.HullLatK = 1.0;
            y.WaveHump = 0.02; y.WaveHumpFr = 0.55; y.WaveHumpW = 0.20; y.WaveBase = 0.0; y.HullWetAreaPt = 6.7; y.RefDraft = 0.35; y.BuoyZeta = 0.5;
            y.PlatformCdA = 4.2; y.Cd0 = 0.0045; y.KInduced = 0.045; y.WingCL0 = 0.25; y.AutoEaseStartDeg = 3.5; y.AutoEaseDispDeg = 16; y.TwistCE = 0.6; y.YawRateMax = 0.18; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = 1.0,
                Cant = new CantSpec { Arms = true, UpKt = 12, DownKt = 8, Travel = 2.0, BothDownT = 2.5, ArmMass = 1350 },
                RideCtl = new RideCtlParams { Target = 1.45, Kp = 0.10, Kd = 0.08, Ki = 0.04, Kh = 0, Max = 0.14, Rake0 = 2, HeelT = 0, PitchT = 0.8 },
                Main = new[] { ZY(P(2.3, 0.5), P(2.8, -0.567), P(3.3, -1.633), P(3.8, -2.7)), ZY(P(1.8, -2.7), P(3.8, -2.7), P(5.8, -2.7)) },
                Chords = new[] { new[] { 0.6, 0.6, 0.6 }, new[] { 0.5, 0.5 } }, Kinds = new[] { new[] { S, S, S }, new[] { W, W } },
                RudderX = -10.0, RudderZ = 0, RudderYTop = 0.4, RudderTipY = -2.8, RudderChord = 0.45, ElevSpan = 2.1, ElevChord = 0.28,
            });
            p.Realism = new RealismParams { FHull = 0.62, FPlatform = 0.14, FMast = 0.10, FSail = 0.06, FAppend = 0.08, HeaveCv = 0.9, HalfBeam = 2.3, RestDraft = 0.438, SectionQ = 0.4, ChineK = 0.4, Flare = 0.1, TransomK = 0.7 };   // arms: Cant.ArmMass
            return p;
        }

        static BoatParams Ac50()
        {
            var p = new BoatParams { Id = "ac50", Name = "AC50", Short = "AC50", Sub = "Foiling wing cat", Mode = "active-foil" };
            p.Mass.Total = 2400; p.Mass.Crew = 550; p.Mass.Ipitch = 42000; p.Mass.Iroll = 28000;
            var h = p.Hull; h.Count = 2; h.Length = 15.0; h.HalfLength = 7.5; h.CentreZ = 3.9; h.BeamOverall = 8.48; h.Depth = 1.3; h.DeckY = 1.3; h.TramY = 1.35;
            h.RockerBow = 0.5; h.RockerStern = 0.1; h.WaterplaneStiffness = 165000; h.SpringPointsX = new[] { 5.2, 0.0, -5.4 };
            var r = p.Rig; r.Type = "wing"; r.Trim = SailTrim.Awa; r.MainArea = 102; r.JibArea = 28; r.MainCE = new V3(-0.5, 11.5, 0); r.JibCE = new V3(4.5, 8.0, 0);
            r.MastX = 1.0; r.MastTopY = 23.6; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.75, AlphaPeak = 0.28, Cd0 = 0.025, KInduced = 0.045, LuffAlpha = 0.02 };
            var c = p.Crew; c.LeverTramp = 3.6; c.LeverHike = 3.9; c.LeverTrapeze = 4.1; c.XMin = -2.5; c.XMax = 1.0; c.CgBoatX = -0.4; c.CgBoatY = 1.2;
            var u = p.Rudder; u.X = -7.2; u.Z = 3.9; u.TipY = -2.2; u.ElevatorSpan = 1.2; u.ElevatorChord = 0.22; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.02; y.WaveHumpFr = 0.60; y.WaveHumpW = 0.18; y.WaveBase = 0.0; y.HullWetAreaPt = 9; y.RefDraft = 0.25; y.BuoyZeta = 0.5;
            y.PlatformCdA = 3.2; y.Cd0 = 0.0045; y.KInduced = 0.045; y.WingCL0 = 0.22; y.AutoEaseStartDeg = 5; y.AutoEaseDispDeg = 9; y.TwistCE = 0.6; y.YawRateMax = 0.25; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = 1.0,
                Cant = new CantSpec { Arms = false, YOffset = 2.4, UpKt = 12, DownKt = 9, Travel = 1.5, BothDownT = 1.0 },
                RideCtl = new RideCtlParams { Target = 1.25, Kp = 0.12, Kd = 0.08, Ki = 0.05, Kh = 0, Max = 0.14, Rake0 = 2, HeelT = 2, PitchT = 0.8 },
                Main = new[] { ZY(P(3.9, 0.6), P(3.9, -0.8), P(3.9, -2.2)), ZY(P(3.9, -2.2), P(2.95, -2.25), P(2.0, -2.3)) },
                Chords = new[] { new[] { 0.42, 0.42 }, new[] { 0.42, 0.42 } }, Kinds = new[] { new[] { S, S }, new[] { W, W } },
                RudderX = -7.2, RudderZ = 3.9, RudderYTop = 0.3, RudderTipY = -2.2, RudderChord = 0.3, ElevSpan = 1.2, ElevChord = 0.22,
            });
            p.Realism = new RealismParams { FHull = 0.50, FPlatform = 0.16, FMast = 0.14, FSail = 0.06, FAppend = 0.14, HeaveCv = 0.7, SailClK = 1.0, HalfBeam = 0.90, RestDraft = 0.274 };   // mast + sail = the wing
            return p;
        }

        // AC40: the AC75 scaled to 11.8 m for four crew; canting T-foil arms on battery hydraulics, flap ride controller (constants.js for sources)
        static BoatParams Ac40()
        {
            var p = new BoatParams { Id = "ac40", Name = "AC40", Short = "AC40", Sub = "Four-crew foiling mono", Mode = "active-foil" };
            p.Mass.Total = 2350; p.Mass.Crew = 340; p.Mass.Ipitch = 26500; p.Mass.Iroll = 14800;
            var h = p.Hull; h.Count = 1; h.Length = 11.8; h.HalfLength = 5.9; h.CentreZ = 0; h.BeamOverall = 3.38; h.Depth = 1.56; h.DeckY = 1.56; h.TramY = 1.6;
            h.RockerBow = 0.52; h.RockerStern = 0.07; h.WaterplaneStiffness = 116000; h.SpringPointsX = new[] { 4.0, 0.0, -4.3 };
            h.SpringPointsZ = new[] { -1.18, 0, 1.18 }; h.SpringWeightsZ = new[] { 0.15, 0.70, 0.15 };
            var r = p.Rig; r.Type = "double-wing"; r.Trim = SailTrim.Awa; r.MainArea = 63; r.JibArea = 32; r.MainCE = new V3(-0.6, 8.4, 0); r.JibCE = new V3(3.5, 6.1, 0);
            r.MastX = 0.4; r.MastTopY = 19.1; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.65, AlphaPeak = 0.28, Cd0 = 0.028, KInduced = 0.048, LuffAlpha = 0.03 };
            var c = p.Crew; c.LeverTramp = 1.0; c.LeverHike = 1.0; c.LeverTrapeze = 1.0; c.XMin = -2.0; c.XMax = 0.6; c.CgBoatX = -0.4; c.CgBoatY = 1.0;
            var u = p.Rudder; u.X = -6.02; u.Z = 0; u.TipY = -2.4; u.ElevatorSpan = 1.3; u.ElevatorChord = 0.15; u.ElevatorRake = 0;
            var y = p.Hydro; y.HullLatK = 1.0;
            y.WaveHump = 0.02; y.WaveHumpFr = 0.55; y.WaveHumpW = 0.20; y.WaveBase = 0.0; y.HullWetAreaPt = 2.2; y.RefDraft = 0.2; y.BuoyZeta = 0.5;
            y.PlatformCdA = 1.7; y.Cd0 = 0.0045; y.KInduced = 0.045; y.WingCL0 = 0.25; y.AutoEaseStartDeg = 3.5; y.AutoEaseDispDeg = 16; y.TwistCE = 0.6; y.YawRateMax = 0.25; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = -0.05,
                Cant = new CantSpec { Arms = true, UpKt = 12, DownKt = 8, Travel = 1.5, BothDownT = 2.0, ArmMass = 400 },
                RideCtl = new RideCtlParams { Target = 1.0, Kp = 0.10, Kd = 0.08, Ki = 0.04, Kh = 0, Max = 0.14, Rake0 = 2, HeelT = 0, PitchT = 0.8 },
                Main = new[] { ZY(P(1.172, 0.56), P(1.62, -0.75), P(2.07, -2.05), P(2.518, -3.35)), ZY(P(1.27, -3.35), P(2.518, -3.35), P(3.77, -3.35)) },
                Chords = new[] { new[] { 0.6, 0.57, 0.53 }, new[] { 0.34, 0.34 } }, Kinds = new[] { new[] { S, S, S }, new[] { W, W } },
                RudderX = -6.02, RudderZ = 0, RudderYTop = 0.7, RudderTipY = -2.4, RudderChord = 0.3, ElevSpan = 1.3, ElevChord = 0.15,
            });
            p.Realism = new RealismParams { FHull = 0.62, FPlatform = 0.14, FMast = 0.10, FSail = 0.06, FAppend = 0.08, HeaveCv = 0.9, HalfBeam = 1.5, SectionQ = 0.4, ChineK = 0.4, Flare = 0.1, TransomK = 0.7, RestDraft = 0.324 };   // arms: Cant.ArmMass
            return p;
        }

        // F50 (SailGP, T-foil era): the AC50 as a strict one-design, T-foil boards that retract, flap ride controller
        static BoatParams F50()
        {
            var p = new BoatParams { Id = "f50", Name = "F50 (SailGP)", Short = "F50", Sub = "T-foil wing cat", Mode = "active-foil" };
            p.Mass.Total = 2840; p.Mass.Crew = 438; p.Mass.Ipitch = 49700; p.Mass.Iroll = 33100;
            var h = p.Hull; h.Count = 2; h.Length = 15.0; h.HalfLength = 7.5; h.CentreZ = 3.94; h.BeamOverall = 8.8; h.Depth = 1.38; h.DeckY = 1.38; h.TramY = 1.45;
            h.RockerBow = 0.5; h.RockerStern = 0.1; h.WaterplaneStiffness = 170000; h.SpringPointsX = new[] { 5.2, 0.0, -5.4 };
            var r = p.Rig; r.Type = "wing"; r.Trim = SailTrim.Awa; r.MainArea = 100; r.JibArea = 28; r.MainCE = new V3(-0.5, 11.8, 0); r.JibCE = new V3(3.9, 8.0, 0);
            r.MastX = 0.55; r.MastTopY = 25.4; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.75, AlphaPeak = 0.28, Cd0 = 0.025, KInduced = 0.045, LuffAlpha = 0.02 };
            var c = p.Crew; c.LeverTramp = 3.7; c.LeverHike = 3.95; c.LeverTrapeze = 4.15; c.XMin = -2.5; c.XMax = 1.0; c.CgBoatX = -0.4; c.CgBoatY = 1.25;
            var u = p.Rudder; u.X = -7.7; u.Z = 3.94; u.TipY = -2.05; u.ElevatorSpan = 1.5; u.ElevatorChord = 0.27; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.02; y.WaveHumpFr = 0.60; y.WaveHumpW = 0.18; y.WaveBase = 0.0; y.HullWetAreaPt = 9; y.RefDraft = 0.25; y.BuoyZeta = 0.5;
            y.PlatformCdA = 3.2; y.Cd0 = 0.0045; y.KInduced = 0.045; y.WingCL0 = 0.22; y.AutoEaseStartDeg = 5; y.AutoEaseDispDeg = 9; y.TwistCE = 0.6; y.YawRateMax = 0.25; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = 1.55,
                Cant = new CantSpec { Arms = false, YOffset = 2.4, UpKt = 12, DownKt = 9, Travel = 1.5, BothDownT = 1.0 },
                RideCtl = new RideCtlParams { Target = 1.3, Kp = 0.12, Kd = 0.08, Ki = 0.05, Kh = 0, Max = 0.14, Rake0 = 2, HeelT = 2, PitchT = 0.8 },
                Main = new[] { ZY(P(3.84, 0.6), P(3.84, -0.98), P(3.84, -2.55)), ZY(P(5.02, -2.55), P(3.84, -2.55), P(2.66, -2.55)) },
                Chords = new[] { new[] { 0.55, 0.52 }, new[] { 0.47, 0.47 } }, Kinds = new[] { new[] { S, S }, new[] { W, W } },
                RudderX = -7.7, RudderZ = 3.94, RudderYTop = 0.3, RudderTipY = -2.05, RudderChord = 0.37, ElevSpan = 1.5, ElevChord = 0.27,
            });
            p.Realism = new RealismParams { FHull = 0.50, FPlatform = 0.16, FMast = 0.14, FSail = 0.06, FAppend = 0.14, HeaveCv = 0.7, SailClK = 1.0, HalfBeam = 0.90, RestDraft = 0.295 };   // as the AC50
            return p;
        }

        // AC72 (34th America's Cup, 2013): box-rule wing cat, L boards on manual hydraulic rake (the ride controller stands in for the crew)
        static BoatParams Ac72()
        {
            var p = new BoatParams { Id = "ac72", Name = "AC72", Short = "AC72", Sub = "2013 Cup wing cat", Mode = "active-foil" };
            p.Mass.Total = 6900; p.Mass.Crew = 990; p.Mass.Ipitch = 260000; p.Mass.Iroll = 210000;
            var h = p.Hull; h.Count = 2; h.Length = 22.0; h.HalfLength = 11.0; h.CentreZ = 6.3; h.BeamOverall = 14.0; h.Depth = 2.06; h.DeckY = 2.06; h.TramY = 2.1; h.GlbWaterlineY = 0.42;
            h.RockerBow = 0.7; h.RockerStern = 0.15; h.WaterplaneStiffness = 356000; h.SpringPointsX = new[] { 7.6, 0.0, -7.9 };
            var r = p.Rig; r.Type = "wing"; r.Trim = SailTrim.Awa; r.MainArea = 260; r.JibArea = 90; r.MainCE = new V3(-1.0, 19.5, 0); r.JibCE = new V3(6.8, 13.0, 0);
            r.MastX = 0.7; r.MastTopY = 40.3; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.75, AlphaPeak = 0.28, Cd0 = 0.025, KInduced = 0.045, LuffAlpha = 0.02 };
            var c = p.Crew; c.LeverTramp = 5.9; c.LeverHike = 6.3; c.LeverTrapeze = 6.5; c.XMin = -4.0; c.XMax = 1.5; c.CgBoatX = -0.6; c.CgBoatY = 1.8;
            var u = p.Rudder; u.X = -11.3; u.Z = 6.3; u.TipY = -2.63; u.ElevatorSpan = 1.9; u.ElevatorChord = 0.3; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.02; y.WaveHumpFr = 0.60; y.WaveHumpW = 0.18; y.WaveBase = 0.0; y.HullWetAreaPt = 14; y.RefDraft = 0.35; y.BuoyZeta = 0.5;
            y.PlatformCdA = 6.0; y.Cd0 = 0.0045; y.KInduced = 0.045; y.WingCL0 = 0.22; y.AutoEaseStartDeg = 5; y.AutoEaseDispDeg = 9; y.TwistCE = 0.6; y.YawRateMax = 0.2; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = -0.75,
                Cant = new CantSpec { Arms = false, YOffset = 3.5, UpKt = 12, DownKt = 9, Travel = 2.0, BothDownT = 1.5 },
                RideCtl = new RideCtlParams { Target = 1.6, Kp = 0.10, Kd = 0.08, Ki = 0.04, Kh = 0, Max = 0.14, Rake0 = 2, HeelT = 2, PitchT = 0.8 },
                Main = new[] { ZY(P(6.02, 1.0), P(6.07, -1.54), P(6.12, -4.08)), ZY(P(6.12, -4.08), P(4.69, -3.88), P(3.25, -3.68)) },
                Chords = new[] { new[] { 1.0, 0.98 }, new[] { 0.82, 0.58 } }, Kinds = new[] { new[] { S, S }, new[] { W, W } },
                RudderX = -11.3, RudderZ = 6.3, RudderYTop = 0.4, RudderTipY = -2.63, RudderChord = 0.37, ElevSpan = 1.9, ElevChord = 0.3,
            });
            p.Realism = new RealismParams { FHull = 0.50, FPlatform = 0.16, FMast = 0.14, FSail = 0.06, FAppend = 0.14, HeaveCv = 0.7, SailClK = 1.0, HalfBeam = 1.3, RestDraft = 0.374 };
            return p;
        }

        /// <summary>Test hook for GoldenParityTests: true gives the F27 the web build's rig layout (mast 1.62, daggerboard 1.12) that its recorded traces
        /// were run with. The shipped F27 has the mast and board moved aft to the Corsair plan/profile drawing, so this stays false outside that test.</summary>
        public static bool CorsairF27WebRigLayout;

        // Corsair F27 (Farrier 1985): folding displacement trimaran; the floats' keel sits 0.33 m above the main hull's
        // Rig layout (vs the web build): mast and boom 0.55 m aft (1.62 -> 1.07, main CE with them), daggerboard 0.65 m aft (1.12 -> 0.47), jib CE 0.4 m aft,
        // all measured from the Corsair F27 plan/profile drawing (mast on the forward end of the trunk, board just aft of it); F27_master.blend and glb-boats.json carry the same.
        static BoatParams CorsairF27()
        {
            double dMast = CorsairF27WebRigLayout ? 0 : -0.55, dBoard = CorsairF27WebRigLayout ? 0 : -0.65, dJib = CorsairF27WebRigLayout ? 0 : -0.4;
            var p = new BoatParams { Id = "corsairF27", Name = "Corsair F27", Short = "F27", Sub = "Folding trimaran", Mode = "displacement" };
            p.Mass.Total = 1400; p.Mass.Crew = 225; p.Mass.Ipitch = 3800; p.Mass.Iroll = 3200;
            var h = p.Hull; h.Count = 1; h.Length = 8.0; h.HalfLength = 4.0; h.CentreZ = 0; h.BeamOverall = 5.82; h.Depth = 1.1; h.DeckY = 1.1; h.TramY = 1.0; h.GlbWaterlineY = 0.36;
            h.RockerBow = 0.3; h.RockerStern = 0.1; h.WaterplaneStiffness = 76000; h.SpringPointsX = new[] { 2.6, 0.0, -2.8 };
            h.SpringPointsZ = new[] { -2.655, 0, 2.655 }; h.SpringPointsY = new[] { 0.33, 0, 0.33 }; h.SpringWeightsZ = new[] { 0.25, 0.5, 0.25 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 24.45; r.JibArea = 17.18; r.MainCE = new V3(0.3 + dMast, 5.6, 0); r.JibCE = new V3(2.9 + dJib, 4.3, 0); r.MastX = 1.62 + dMast; r.MastBaseY = 1.74; r.MastTopY = 12.74; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 1.0; c.LeverHike = 2.0; c.LeverTrapeze = 2.5; c.XMin = -3.0; c.XMax = 0.5; c.CgBoatX = -0.3; c.CgBoatY = 0.6;   // sitting out on the windward net
            c.AutoHike = new AutoHikeParams { UpwindDeg = 10, ReachDeg = 6, Rate = 0.2, Min = 0.2 };
            var u = p.Rudder; u.X = -4.15; u.Z = 0; u.TipY = -0.46; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.HullWetAreaPt = 1.0; y.PlatformCdA = 1.8; y.AutoEaseStartDeg = 10; y.YawRateMax = 0.4; y.TurnHeelGain = 0.3;   // slender hulls: the cats' wave drag
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = 1.12 + dBoard, Main = new[] { ZY(P(0, 0.4), P(0, -1.14)) }, Chords = new[] { new[] { 0.34 } }, Kinds = new[] { new[] { S } },
                RudderX = -4.15, RudderZ = 0, RudderYTop = 0.6, RudderTipY = -0.46, RudderChord = 0.28, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.60, FPlatform = 0.16, FMast = 0.08, FSail = 0.05, FAppend = 0.11, HeaveCv = 0.8, RestDraft = 0.404 };
            return p;
        }

        // Gitana 17 (Ultim, Verdier 2017): 16 t flying trimaran; float L foils (windward raised), centreboard halves that stay down, float T rudders
        static BoatParams Gitana17()
        {
            var p = new BoatParams { Id = "gitana17", Name = "Gitana 17 (Ultim)", Short = "G17", Sub = "Flying offshore trimaran", Mode = "active-foil" };
            p.Mass.Total = 16000; p.Mass.Crew = 500; p.Mass.Ipitch = 1.28e6; p.Mass.Iroll = 1.32e6;
            var h = p.Hull; h.Count = 1; h.Length = 32.0; h.HalfLength = 16.0; h.CentreZ = 0; h.BeamOverall = 22.8; h.Depth = 3.2; h.DeckY = 3.2; h.TramY = 3.3; h.GlbWaterlineY = 0.78;
            h.RockerBow = 1.6; h.RockerStern = 0.3; h.WaterplaneStiffness = 4.0e5; h.SpringPointsX = new[] { 10.0, 0.0, -11.0 };
            h.SpringPointsZ = new[] { -10.35, 0, 10.35 }; h.SpringPointsY = new[] { 0.5, 0, 0.5 }; h.SpringWeightsZ = new[] { 0.25, 0.5, 0.25 };
            var r = p.Rig; r.Type = "double-wing"; r.Trim = SailTrim.Awa; r.MainArea = 280; r.JibArea = 170; r.MainCE = new V3(-0.3, 15.5, 0); r.JibCE = new V3(9.5, 12.0, 0);
            r.MastX = 4.2; r.MastBaseY = 3.52; r.MastTopY = 38.5; r.CeAftX = 0;
            r.Polar = new SailPolar { ClMax = 1.5, AlphaPeak = 0.28, Cd0 = 0.04, KInduced = 0.05, LuffAlpha = 0.03 };   // wing mast + main: a draggier AC75 polar
            var c = p.Crew; c.LeverTramp = 0.5; c.LeverHike = 1.0; c.LeverTrapeze = 1.0; c.XMin = -4.0; c.XMax = 1.0; c.CgBoatX = -0.5; c.CgBoatY = 2.5;
            var u = p.Rudder; u.X = -14.5; u.Z = 10.35; u.TipY = -1.65; u.ElevatorSpan = 1.7; u.ElevatorChord = 0.3; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.03; y.WaveHumpFr = 0.55; y.WaveHumpW = 0.18; y.WaveBase = 0.0; y.HullWetAreaPt = 8; y.RefDraft = 0.5; y.BuoyZeta = 0.5;
            y.PlatformCdA = 10; y.Cd0 = 0.006; y.KInduced = 0.045; y.WingCL0 = 0.22; y.AutoEaseStartDeg = 6; y.AutoEaseDispDeg = 12; y.TwistCE = 0.6; y.YawRateMax = 0.1; y.TurnHeelGain = 0.3; y.HullCf = 0.003;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = 2.9,
                Cant = new CantSpec { Arms = false, YOffset = 2.5, UpKt = 14, DownKt = 10, Travel = 4.0, BothDownT = 3.0, FixedLines = new[] { 2 } },
                RideCtl = new RideCtlParams { Target = 1.8, Kp = 0.08, Kd = 0.08, Ki = 0.03, Kh = 0, Max = 0.12, Rake0 = 2, HeelT = 2, PitchT = 0.8 },
                Main = new[] { ZY(P(10.1, 3.0), P(10.1, 0.6), P(10.1, -1.07), P(9.94, -1.46), P(9.55, -1.62)), ZY(P(9.55, -1.62), P(8.33, -1.53), P(7.1, -1.45)),
                    ZY(P(0.02, 0.6), P(0.02, -3.72), P(1.3, -3.84)) },
                Chords = new[] { new[] { 0.9, 0.9, 0.88, 0.86 }, new[] { 0.77, 0.6 }, new[] { 0.5, 0.6 } }, Kinds = new[] { new[] { S, S, S, S }, new[] { W, W }, new[] { S, W } },
                RudderX = -14.5, RudderZ = 10.35, RudderYTop = 2.5, RudderTipY = -1.65, RudderChord = 0.3, ElevSpan = 1.7, ElevChord = 0.3,
            });
            p.Realism = new RealismParams { FHull = 0.60, FPlatform = 0.16, FMast = 0.10, FSail = 0.05, FAppend = 0.09, HeaveCv = 0.8, SailClK = 1.0, RestDraft = 0.987 };
            return p;
        }

        // Persico 69F: one-design foiling mono; fixed V foils (the flap sets the ride), crew on the racks, T rudder
        static BoatParams Persico69f()
        {
            var p = new BoatParams { Id = "persico69f", Name = "Persico 69F", Short = "69F", Sub = "Foiling one-design mono", Mode = "foil" };
            p.Mass.Total = 650; p.Mass.Crew = 270; p.Mass.Ipitch = 2600; p.Mass.Iroll = 700;
            var h = p.Hull; h.Count = 1; h.Length = 6.9; h.HalfLength = 3.45; h.CentreZ = 0; h.BeamOverall = 2.1; h.Depth = 0.72; h.DeckY = 0.6; h.TramY = 0.65; h.GlbWaterlineY = 0.15;
            h.RockerBow = 0.15; h.RockerStern = 0.04; h.WaterplaneStiffness = 41000; h.SpringPointsX = new[] { 2.1, 0.0, -2.3 };
            h.SpringPointsZ = new[] { -0.74, 0, 0.74 }; h.SpringWeightsZ = new[] { 0.16, 0.68, 0.16 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 25.5; r.JibArea = 14.0; r.MainCE = new V3(-0.6, 4.7, 0); r.JibCE = new V3(1.7, 3.4, 0); r.MastX = 0.27; r.MastBaseY = 0.56; r.MastTopY = 11.55; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 0.9; c.LeverHike = 1.75; c.LeverTrapeze = 2.0; c.XMin = -2.0; c.XMax = 0.3; c.CgBoatX = -0.5; c.CgBoatY = 0.75;   // trapeze = full hike out on the racks
            c.AutoHike = new AutoHikeParams { UpwindDeg = 8, ReachDeg = 4, Rate = 0.25, Min = 0 };
            var u = p.Rudder; u.X = -3.48; u.Z = 0; u.TipY = -1.13; u.ElevatorSpan = 1.13; u.ElevatorChord = 0.13; u.ElevatorRake = -2 * Math.PI / 180;
            var y = p.Hydro; y.HullWetAreaPt = 0.55; y.RefDraft = 0.08; y.PlatformCdA = 1.8; y.AutoEaseStartDeg = 9; y.YawRateMax = 0.5; y.TurnHeelGain = 0.4;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = -0.07,
                Main = new[] { ZY(P(0.52, 0.87), P(0.70, 0.56), P(0.93, 0.17), P(1.20, -0.25), P(1.43, -0.57), P(1.60, -0.77), P(1.85, -0.91), P(2.11, -0.79), P(2.40, -0.55), P(2.72, -0.29)),
                    ZY(P(0.02, 0.0), P(0.02, -1.55)) },
                Chords = new[] { new[] { 0.22, 0.22, 0.22, 0.22, 0.22, 0.22, 0.21, 0.19, 0.16 }, new[] { 0.11 } },
                Kinds = new[] { new[] { S, S, S, W, W, W, W, W, W }, new[] { S } },
                RudderX = -3.48, RudderZ = 0, RudderYTop = 0.3, RudderTipY = -1.13, RudderChord = 0.2, ElevSpan = 1.13, ElevChord = 0.13,
            });
            p.Realism = new RealismParams { FHull = 0.55, FPlatform = 0.10, FMast = 0.10, FSail = 0.07, FAppend = 0.18, HeaveCv = 0.9, HalfBeam = 0.95, SectionQ = 0.4, ChineK = 0.4, RestDraft = 0.194 };
            return p;
        }

        // International Moth (modern foiler, Mach2-style): IMCA rules cap LOA 3355 mm, beam 2250 mm, sail 8.25 m², mast 6.25 m; rigged
        // boat 30–45 kg (class site), 75 kg sailor. T main foil 0.95 × 0.12 m and 0.70 m T rudder (class foiling guide: 0.85–1.15 m main,
        // rudder ≈ 75–80 % of its area). Ride height is mechanical: a bow wand drives the main flap through a pushrod, i.e. a proportional
        // height loop with no integrator (Ki 0) and a little paddle damping; Ctl.Rake is the sailor's ride-height adjuster. The rudder
        // elevator is set by the helm (tiller twist), so the pitch assist is kept small. Takeoff ~7–8 kt boat speed in ~6–8 kt of wind,
        // top speeds past 30 kt (35.9 kt GPS record, Mach2 2014). Geometry and hydrostatics are the international-moth master's
        // (ArtSource/blend/international-moth): keel 0.054 m below the glb's y 0; with 110 kg aboard the hull floats 0.14 m above the keel,
        // displacing 0.107 m³, LCB x −0.30, waterplane 1.03 m² (10.3 kN/m), BM only 0.08 m: unstable at rest without the sailor, like the real boat.
        static BoatParams Moth()
        {
            var p = new BoatParams { Id = "moth", Name = "International Moth", Short = "Moth", Sub = "Foiling singlehander", Mode = "foil" };
            p.Mass.Total = 110; p.Mass.Crew = 75; p.Mass.Ipitch = 105; p.Mass.Iroll = 95;
            var h = p.Hull; h.Count = 1; h.Length = 3.355; h.HalfLength = 1.6775; h.CentreZ = 0; h.BeamOverall = 2.25; h.Depth = 0.39; h.DeckY = 0.39; h.TramY = 0.95; h.GlbWaterlineY = 0.054;
            h.RockerBow = 0.12; h.RockerStern = 0.01; h.WaterplaneStiffness = 10300; h.SpringPointsX = new[] { 1.1, 0.0, -1.2 };
            h.SpringPointsZ = new[] { -0.12, 0, 0.12 }; h.SpringWeightsZ = new[] { 0.16, 0.68, 0.16 };
            {   // sealed carbon tubes (master .blend): 50 mm wing frames at 41° dihedral, ~6.8 L a side; the 6.24 m mast, ~55 mm, ~15 L.
                // Too little to hold her up with the sailor aboard (the real boat falls onto a wing too), but she lies on her side, not turtled.
                V3 rootF = new V3(-0.20, 0.39, 0.17), rootA = new V3(-1.14, 0.39, 0.17), tipF = new V3(-0.63, 1.195, 1.105), tipA = new V3(-1.50, 1.195, 1.105);
                var fl = new System.Collections.Generic.List<FloatPoint>();
                fl.AddRange(FloatPoint.Tube(rootF, tipF, 0.05, 4, true)); fl.AddRange(FloatPoint.Tube(tipF, tipA, 0.05, 3, true)); fl.AddRange(FloatPoint.Tube(rootA, tipA, 0.05, 4, true));
                fl.AddRange(FloatPoint.Tube(new V3(0.717, 0.42, 0), new V3(0.717, 6.66, 0), 0.055, 10, false));
                h.Floats = fl.ToArray();
            }
            var r = p.Rig; r.Type = "soft"; r.MainArea = 8.25; r.JibArea = 0; r.MainCE = new V3(-0.05, 2.75, 0); r.JibCE = new V3(0.8, 1.5, 0);
            r.MastX = 0.717; r.MastBaseY = 0.42; r.MastTopY = 6.66; r.HoundsY = 4.7; r.CeAftX = 0;   // deck-sweeper: the foot seals on the deck
            var c = p.Crew; c.LeverTramp = 1.0; c.LeverHike = 1.6; c.LeverTrapeze = 1.6; c.XMin = -0.9; c.XMax = 0.1; c.CgBoatX = -0.1; c.CgBoatY = 0.35;   // sat on the wing edge (1.1 m out) at its front, just aft of the main foil, torso outboard: CG ~1.6 m out; no trapeze
            c.AutoHike = new AutoHikeParams { UpwindDeg = 0, ReachDeg = 0, Rate = 3, Min = -1, FlyMin = -0.4, FlyDeg = -8 };   // the sailor is her only roll stiffness (GM < 0 at rest): he moves fast, sits on either wing to hold her upright hull-down, and flying holds her heeled to windward when he can (foil lift to windward, sail force lifting), crossing at most 0.4 of the way to leeward
            var u = p.Rudder; u.X = -2.0275; u.Z = 0; u.TipY = -0.93; u.ElevatorSpan = 0.70; u.ElevatorChord = 0.11; u.ElevatorRake = -1.5 * Math.PI / 180;
            var y = p.Hydro; y.HullWetAreaPt = 0.13; y.RefDraft = 0.12; y.PlatformCdA = 0.6; y.Cd0 = 0.009; y.AutoEaseStartDeg = 0; y.AutoEaseDispDeg = 8; y.TwistCE = 0.9; y.YawRateMax = 0.6; y.TurnHeelGain = 0.4;   // wetted hull ~1.2 m² at rest (9 points × 0.13); flying, eased only once she heels to leeward (the sailor holds her flat or to windward); vang/cunningham twist the head off (CE drops) as she eases
            y.FlapEff = Foils.FlapEffectiveness(0.30);   // 30 % chord flap: ≈ 0.56
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = 0.24, ArFromGeometry = true,   // main T AR 7.9, elevator AR 6.4
                RideCtl = new RideCtlParams { Mechanical = true, Target = 0.5, Kp = 1.45, Kd = 0.27, Ki = 0, Kh = 0, Max = 0.21, Rake0 = 4, HeelT = 0,
                    Kr = 0, Krd = 0, Kri = 0, RollMax = 0, PitchT = 0.8, KpP = 1.0, KdP = 0.2, ElevMax = 0.07, TuneKt = 15, RateMaxDeg = 90, ActuatorTau = 0.06 },
                Main = new[] { ZY(P(0, 0.40), P(0, -1.0)), ZY(P(-0.475, -1.0), P(0, -1.0), P(0.475, -1.0)) },
                Chords = new[] { new[] { 0.13 }, new[] { 0.12, 0.12 } }, Kinds = new[] { new[] { S }, new[] { W, W } },
                RudderX = -2.0275, RudderZ = 0, RudderYTop = 0.37, RudderTipY = -0.93, RudderChord = 0.13, ElevSpan = 0.70, ElevChord = 0.11,
            });
            p.Realism = new RealismParams { FHull = 0.40, FPlatform = 0.20, FMast = 0.12, FSail = 0.08, FAppend = 0.20, HeaveCv = 0.7, HalfBeam = 0.175, RestDraft = 0.14, SectionQ = 0.5, ChineK = 0.5, Flare = 0, TransomK = 0.6, CrewInDeg = 14 };   // the sailor stays out while she is flown heeled to windward
            return p;
        }

        static BoatParams Nacra17()
        {
            var p = new BoatParams { Id = "nacra17", Name = "Nacra 17", Short = "N17", Sub = "Foiling Olympic cat", Mode = "foil" };
            p.Mass.Total = 271; p.Mass.Crew = 130; p.Mass.Ipitch = 760; p.Mass.Iroll = 446;
            var h = p.Hull; h.Count = 2; h.Length = 5.25; h.HalfLength = 2.625; h.CentreZ = 1.115; h.BeamOverall = 2.59; h.Depth = 0.53; h.DeckY = 0.53; h.TramY = 0.62;
            h.RockerBow = 0.15; h.RockerStern = 0.12; h.WaterplaneStiffness = 29000; h.SpringPointsX = new[] { 1.7, 0.0, -1.7 }; h.CrossbarX = new[] { 0.03, -2.1 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 14.65; r.JibArea = 4.0; r.MainCE = new V3(-0.85, 3.95, 0); r.JibCE = new V3(1.4, 2.9, 0); r.MastX = 0.03; r.MastBaseY = 0.60; r.MastTopY = 9.2; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 0.8; c.LeverHike = 1.4; c.LeverTrapeze = 2.1; c.XMin = -1.6; c.XMax = 0.3; c.CgBoatX = -0.6; c.CgBoatY = 0.75;
            var u = p.Rudder; u.X = -2.685; u.Z = 1.115; u.TipY = -0.85; u.ElevatorSpan = 0.80; u.ElevatorChord = 0.10; u.ElevatorRake = -3.5 * Math.PI / 180;
            var y = p.Hydro; y.HullWetAreaPt = 0.6; y.PlatformCdA = 1.3; y.AutoEaseStartDeg = 8.5; y.YawRateMax = 0.4; y.TurnHeelGain = 0.3;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = -0.62,
                Main = new[] { ZY(P(1.132, 0.41), P(1.132, -0.15), P(1.109, -0.335), P(1.040, -0.510), P(0.930, -0.662), P(0.787, -0.781), P(0.618, -0.862), P(0.434, -0.898)) },
                Chords = new[] { new[] { 0.15, 0.21, 0.21, 0.21, 0.21, 0.21, 0.21 } }, Kinds = new[] { new[] { S, W, W, W, W, W, W } },
                RudderX = -2.685, RudderZ = 1.115, RudderYTop = 0.32, RudderTipY = -0.85, RudderChord = 0.18, ElevSpan = 0.80, ElevChord = 0.10,
            });
            p.Realism = new RealismParams { FHull = 0.52, FPlatform = 0.14, FMast = 0.08, FSail = 0.06, FAppend = 0.20, HeaveCv = 0.7, RigLeadX = 0.3, HalfBeam = 0.27, RestDraft = 0.135 };
            return p;
        }

        static BoatParams Imoca()
        {
            var p = new BoatParams { Id = "imoca", Name = "IMOCA 60", Short = "IMOCA", Sub = "Foiling ocean racer", Mode = "foil" };
            p.Mass.Total = 8500; p.Mass.Crew = 3000; p.Mass.Ipitch = 2.4e5; p.Mass.Iroll = 1.4e5;
            var h = p.Hull; h.Count = 1; h.Length = 17.6; h.HalfLength = 8.8; h.CentreZ = 0; h.BeamOverall = 5.7; h.Depth = 2.2; h.DeckY = 2.2; h.TramY = -3.5; h.GlbWaterlineY = 0.40;
            h.RockerBow = 1.08; h.RockerStern = 0.26; h.WaterplaneStiffness = 4.3e5; h.SpringPointsX = new[] { 5.5, 0.0, -6.5 };
            h.SpringPointsZ = new[] { -2.0, 0, 2.0 }; h.SpringWeightsZ = new[] { 0.2, 0.6, 0.2 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 170; r.JibArea = 130; r.MainCE = new V3(-4.1, 12.0, 0); r.JibCE = new V3(2.4, 10.5, 0); r.MastX = -0.75; r.MastBaseY = 2.4; r.MastTopY = 29.6; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 0.1; c.LeverHike = 1.6; c.LeverTrapeze = 2.65; c.XMin = -1.8; c.XMax = -1.4; c.CgBoatX = -1.0; c.CgBoatY = 2.0;
            c.AutoHike = new AutoHikeParams { UpwindDeg = 15, ReachDeg = 12, Rate = 0.15, Min = 0 };   // = the canting ram
            var u = p.Rudder; u.X = -9.3; u.Z = 1.55; u.TipY = -1.6; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.04; y.WaveHumpFr = 0.42; y.WaveHumpW = 0.12; y.WaveBase = 0.010; y.HullWetAreaPt = 4.5; y.RefDraft = 0.4; y.BuoyZeta = 0.5;
            y.PlatformCdA = 12; y.AutoEaseStartDeg = 22; y.AutoEaseDispDeg = 22; y.YawRateMax = 0.15; y.TurnHeelGain = 0.3; y.HullCf = 0.0055; y.Cd0 = 0.013;
            y.Planing = new PlaningParams { LiftK = 1.4, FrStart = 0.45, FrFull = 0.85, XCP = -0.5, Cl0 = 0.05, ClPitch = 0.6, PitchMax = 0.08, PitchBias = 0.5, TrimEq = 0.04 };
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                X = -0.1,
                Cant = new CantSpec { Arms = false, YOffset = 2.0, UpKt = 6, DownKt = 4, Travel = 4.0, BothDownT = 3.0 },
                Main = new[]
                {
                    ZY(P(2.774, 1.113), P(3.174, 0.272), P(3.826, -0.381), P(4.724, -0.559), P(5.523, -0.144), P(5.912, 0.487), P(6.081, 1.211), P(6.15, 1.829)),
                    ZY(P(0.02, 0.0), P(0.02, -4.1)),
                },
                Chords = new[] { new[] { 0.62, 0.62, 0.60, 0.55, 0.51, 0.45, 0.37 }, new[] { 0.40 } },
                Kinds = new[] { new[] { W, W, W, W, W, W, W }, new[] { S } },
                RudderX = -9.3, RudderZ = 1.55, RudderYTop = 0.95, RudderTipY = -1.6, RudderChord = 0.45, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.62, FPlatform = 0.12, FMast = 0.10, FSail = 0.05, FAppend = 0.11, HeaveCv = 1.0, DynLift = 1, FormK = 0.0, ResidK = 0.7, PlaneWetPow = 0.8, HalfBeam = 2.7, RestDraft = 0.45, SectionQ = 0.3, ChineK = 0.3, Flare = 0.1, TransomK = 0.9 };   // bulb + fin ride as the "crew"
            return p;
        }

        static BoatParams FortyNiner()
        {
            var p = new BoatParams { Id = "49er", Name = "49er", Short = "49er", Sub = "Twin-trapeze skiff", Mode = "displacement-planing" };
            p.Mass.Total = 280; p.Mass.Crew = 155; p.Mass.Ipitch = 500; p.Mass.Iroll = 200;
            var h = p.Hull; h.Count = 1; h.Length = 4.6; h.HalfLength = 2.3; h.CentreZ = 0; h.BeamOverall = 1.93; h.Depth = 0.47; h.DeckY = 0.47; h.TramY = 0.50;
            h.RockerBow = 0.18; h.RockerStern = 0.02; h.WaterplaneStiffness = 25000; h.SpringPointsX = new[] { 1.4, 0.0, -1.6 };
            h.SpringPointsZ = new[] { -0.68, 0, 0.68 }; h.SpringWeightsZ = new[] { 0.16, 0.68, 0.16 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 16.1; r.JibArea = 5.1; r.MainCE = new V3(-0.35, 3.7, 0); r.JibCE = new V3(1.45, 2.6, 0); r.MastX = 0.60; r.MastBaseY = 0.47; r.MastTopY = 8.2; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 1.0; c.LeverHike = 1.45; c.LeverTrapeze = 2.2; c.XMin = -1.6; c.XMax = 0.4; c.CgBoatX = -0.3; c.CgBoatY = 0.45;
            c.AutoHike = new AutoHikeParams { UpwindDeg = 6, ReachDeg = 3, Rate = 0.25, Min = 0 };
            var u = p.Rudder; u.X = -2.5; u.Z = 0; u.TipY = -0.95; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.045; y.WaveHumpFr = 0.42; y.WaveHumpW = 0.12; y.WaveBase = 0.008; y.HullWetAreaPt = 0.36; y.RefDraft = 0.08; y.BuoyZeta = 0.5;
            y.PlatformCdA = 0.85; y.AutoEaseStartDeg = 10; y.YawRateMax = 0.6; y.TurnHeelGain = 0.5;
            y.Planing = new PlaningParams { LiftK = 1.9, FrStart = 0.40, FrFull = 0.70, XCP = 0.1, Cl0 = 0.06, ClPitch = 0.8, PitchMax = 0.14, PitchBias = 0.5, TrimEq = 0.06 };
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = 0.35, Main = new[] { ZY(P(0, 0.05), P(0, -1.36)) }, Chords = new[] { new[] { 0.30 } }, Kinds = new[] { new[] { S } },
                RudderX = -2.5, RudderZ = 0, RudderYTop = 0.15, RudderTipY = -0.95, RudderChord = 0.22, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.58, FPlatform = 0.12, FMast = 0.10, FSail = 0.08, FAppend = 0.12, PlatformWidth = 2.9, HeaveCv = 1.0, ResidK = 0.6, HalfBeam = 0.80, RestDraft = 0.148, SectionQ = 0.35, ChineK = 0.35, Flare = 0.15, TransomK = 0.85 };
            return p;
        }

        static BoatParams Skiff18()
        {
            var p = new BoatParams { Id = "skiff18", Name = "18ft Skiff", Short = "18ft", Sub = "Three-trapeze skiff", Mode = "displacement-planing" };
            p.Mass.Total = 430; p.Mass.Crew = 255; p.Mass.Ipitch = 1000; p.Mass.Iroll = 600;
            var h = p.Hull; h.Count = 1; h.Length = 5.49; h.HalfLength = 2.745; h.CentreZ = 0; h.BeamOverall = 1.86; h.Depth = 0.58; h.DeckY = 0.58; h.TramY = 0.62;
            h.RockerBow = 0.20; h.RockerStern = 0.02; h.WaterplaneStiffness = 40000; h.SpringPointsX = new[] { 1.7, 0.0, -1.9 };
            h.SpringPointsZ = new[] { -0.65, 0, 0.65 }; h.SpringWeightsZ = new[] { 0.16, 0.68, 0.16 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 20.0; r.JibArea = 9.3; r.MainCE = new V3(-0.9, 4.4, 0); r.JibCE = new V3(1.6, 3.2, 0); r.MastX = 0.30; r.MastBaseY = 0.60; r.MastTopY = 10.3; r.CeAftX = 0;
            var c = p.Crew; c.LeverTramp = 1.3; c.LeverHike = 2.0; c.LeverTrapeze = 2.9; c.XMin = -2.0; c.XMax = 0.5; c.CgBoatX = -0.4; c.CgBoatY = 0.55;
            c.AutoHike = new AutoHikeParams { UpwindDeg = 6, ReachDeg = 3, Rate = 0.25, Min = 0 };
            var u = p.Rudder; u.X = -3.4; u.Z = 0; u.TipY = -1.0; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.045; y.WaveHumpFr = 0.42; y.WaveHumpW = 0.12; y.WaveBase = 0.008; y.HullWetAreaPt = 0.5; y.RefDraft = 0.09; y.BuoyZeta = 0.5;
            y.PlatformCdA = 1.25; y.AutoEaseStartDeg = 10; y.YawRateMax = 0.5; y.TurnHeelGain = 0.5;
            y.Planing = new PlaningParams { LiftK = 2.4, FrStart = 0.40, FrFull = 0.70, XCP = 0.1, Cl0 = 0.06, ClPitch = 0.8, PitchMax = 0.14, PitchBias = 0.5, TrimEq = 0.06 };
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = -0.25, Main = new[] { ZY(P(0, 0.05), P(0, -1.40)) }, Chords = new[] { new[] { 0.32 } }, Kinds = new[] { new[] { S } },
                RudderX = -3.4, RudderZ = 0, RudderYTop = 0.2, RudderTipY = -1.0, RudderChord = 0.24, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.50, FPlatform = 0.15, FMast = 0.10, FSail = 0.10, FAppend = 0.15, PlatformWidth = 4.2, HeaveCv = 1.0, ResidK = 0.6, HalfBeam = 0.85, RestDraft = 0.149, SectionQ = 0.35, ChineK = 0.35, Flare = 0.15, TransomK = 0.85 };
            return p;
        }

        static BoatParams JClass()
        {
            var p = new BoatParams { Id = "jclass", Name = "J-Class (Rainbow)", Short = "J", Sub = "40 m keelboat", Mode = "displacement" };
            p.Mass.Total = 170000; p.Mass.Crew = 2250; p.Mass.Ipitch = 1.5e7; p.Mass.Iroll = 4.7e6; p.Mass.Iyaw = 1.4e7;
            var h = p.Hull; h.Count = 1; h.Length = 27.4; h.HalfLength = 13.7; h.CentreZ = 0; h.BeamOverall = 6.4; h.Depth = 3.0; h.DeckY = 2.8; h.TramY = 2.9; h.GlbWaterlineY = 1.30;
            h.RockerBow = 1.3; h.RockerStern = 1.3; h.WaterplaneStiffness = 1.76e6; h.SpringPointsX = new[] { 7.0, 0.0, -7.5 };
            h.SpringPointsZ = new[] { -2.24, 0, 2.24 }; h.SpringWeightsZ = new[] { 0.13, 0.74, 0.13 };
            var r = p.Rig; r.Type = "soft"; r.MainArea = 590; r.JibArea = 330; r.MainCE = new V3(-4.4, 19.8, 0); r.JibCE = new V3(6.9, 17.2, 0); r.MastX = 2.4; r.MastBaseY = 2.8; r.MastTopY = 50.8; r.CeAftX = -2.5;
            var c = p.Crew; c.LeverTramp = 2.9; c.LeverHike = 2.9; c.LeverTrapeze = 2.9; c.XMin = -4.0; c.XMax = 4.0; c.CgBoatX = -0.8; c.CgBoatY = -0.6;
            var u = p.Rudder; u.X = -8.2; u.Z = 0; u.TipY = -3.3; u.ElevatorSpan = 0; u.ElevatorChord = 0.1; u.ElevatorRake = 0;
            var y = p.Hydro; y.WaveHump = 0.05; y.WaveHumpFr = 0.52; y.WaveHumpW = 0.14; y.WaveBase = 0.004; y.HullWetAreaPt = 20; y.RefDraft = 1.0; y.BuoyZeta = 0.5;
            y.PlatformCdA = 14; y.AutoEaseStartDeg = 22; y.AutoEaseDispDeg = 22; y.YawRateMax = 0.08; y.TurnHeelGain = 0.3;
            y.StrutSlope = 3.2; y.HullCf = 0.0025; y.Cd0 = 0.006;
            p.Foil = Foils.BuildClassFoil(new ClassFoilSpec
            {
                Centre = true, X = 0.5, Main = new[] { ZY(P(0, 0.0), P(0, -3.2)) }, Chords = new[] { new[] { 9.0 } }, Kinds = new[] { new[] { S } },
                RudderX = -8.2, RudderZ = 0, RudderYTop = 0.75, RudderTipY = -3.3, RudderChord = 1.6, ElevSpan = 0, ElevChord = 0,
            });
            p.Realism = new RealismParams { FHull = 0.28, FPlatform = 0.09, FMast = 0.02, FSail = 0.015, FAppend = 0.03, FBallast = 0.565, BallastDepthK = 0.8, HullMassLengthK = 1.4, HeaveCv = 0.8, RigLeadX = 1.5, SwayCh = 0.6, ResidK = 0.6, HalfBeam = 3.0, RestDraft = 1.28, SectionQ = 0.6, ChineK = 0.7, Flare = 0.1, TransomK = 0.3 };   // ~95 t lead
            return p;
        }
    }
}
