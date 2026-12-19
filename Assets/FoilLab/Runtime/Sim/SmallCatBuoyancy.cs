// SmallCatBuoyancy.cs — Realistic mass-to-displacement, natural narrow-hull section shaping, hydrodynamic squat & stern drag
// profiles scoped strictly to small beach catamarans ("hobie", "hobie16", "nacra17"). Pure C# (no UnityEngine).
using System;

namespace FoilLab.Sim
{
    public sealed class SmallCatProfile
    {
        public string ClassId;
        public double DryBoatMass, DefaultCrewMass, DesignMass, BaseTotalMass, BaseIpitch, BaseIroll;
        public double DesignDraft, HalfBeam;
        public int Stations;
        public double RockerK, SectionQ, ChineK, Flare, BreadthPow, TransomK;
        public double HeaveZeta, HeaveCv, SurfK;
        public double SquatK, TransomDragCd, DeckCd;
        public double DynLift, DynLiftFwd = 0.3;   // dynamic hull lift past the hump (Realism.DynLift / DynLiftFwd)
        public bool AlwaysRealistic;               // the class's only hull: realistic whatever SimControls.SmallCatRealistic says
        public double TrampHalfZ, RailZ, MinCrewMass, MaxCrewMass;
    }

    public static class SmallCatBuoyancy
    {
        public static bool IsSmallCat(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            return string.Equals(id, "hobie", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "hobie16", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "nacra17", StringComparison.OrdinalIgnoreCase);
        }

        static readonly SmallCatProfile Hobie14Profile = new SmallCatProfile
        {
            ClassId = "hobie",
            DryBoatMass = 111.2,
            DefaultCrewMass = 80.0,
            DesignMass = 191.2,
            BaseTotalMass = 395 * SimMath.LB,
            BaseIpitch = 330.0,
            BaseIroll = 200.0,
            DesignDraft = 0.172,   // model hull's level draft at 191 kg (the hull itself comes from the model: Realism.HullFromModel); the section law's 0.29 was a fat stand-in
            HalfBeam = 0.171,
            Stations = 15,
            RockerK = 0.62,
            SectionQ = 0.72,
            ChineK = 0.55,
            Flare = 0.22,
            BreadthPow = 2.5,
            TransomK = 0.42,
            HeaveZeta = 0.85,
            HeaveCv = 0.85,
            SurfK = 0.80,
            SquatK = 0.15,
            TransomDragCd = 0.95,
            DeckCd = 1.45,
            TrampHalfZ = 0.84,
            RailZ = 1.00,
            MinCrewMass = 0.0,
            MaxCrewMass = 220.0,
        };

        static readonly SmallCatProfile Hobie16Profile = new SmallCatProfile
        {
            ClassId = "hobie16",
            DryBoatMass = 145.0,
            DefaultCrewMass = 80.0,
            DesignMass = 225.0,
            BaseTotalMass = 213.0,
            BaseIpitch = 550.0,
            BaseIroll = 285.0,
            DesignDraft = 0.18,   // model hull's level draft at 225 kg (the hull itself comes from the model: Realism.HullFromModel)
            HalfBeam = 0.190,
            Stations = 15,
            RockerK = 0.65,
            SectionQ = 0.72,
            ChineK = 0.55,
            Flare = 0.25,
            BreadthPow = 2.6,
            TransomK = 0.42,
            HeaveZeta = 0.85,
            HeaveCv = 0.85,
            SurfK = 0.80,
            SquatK = 0.16,
            TransomDragCd = 0.2,   // the H16's small, high transom (was 0.85): downwind it was dragging her down at 6–10 kt
            DeckCd = 1.45,
            TrampHalfZ = 0.92,
            RailZ = 1.08,
            DynLift = 0.6,
            DynLiftFwd = 1.0,
            AlwaysRealistic = true,   // Grant 2026-12-17: the realistic hull is the Hobie 16 (the standard one flew a hull at 12 kt on half the wetted area)
            MinCrewMass = 0.0,
            MaxCrewMass = 260.0,
        };

        static readonly SmallCatProfile Nacra17Profile = new SmallCatProfile
        {
            ClassId = "nacra17",
            DryBoatMass = 141.0,
            DefaultCrewMass = 130.0,   // two sailors: the class sails mixed pairs of ~130 kg together (constants.js); 80 kg floated her 50 kg light
            DesignMass = 271.0,
            BaseTotalMass = 271.0,
            BaseIpitch = 760.0,
            BaseIroll = 446.0,
            DesignDraft = 0.19,   // model hull's level draft at 271 kg (Realism.HullFromModel); was 0.31 on the section law
            HalfBeam = 0.176,
            Stations = 15,
            RockerK = 0.75,
            SectionQ = 0.65,
            ChineK = 0.50,
            Flare = 0.10,
            BreadthPow = 2.4,
            TransomK = 0.45,
            HeaveZeta = 0.82,
            HeaveCv = 0.82,
            SurfK = 0.82,
            SquatK = 0.12,
            TransomDragCd = 0.80,
            DeckCd = 1.35,
            TrampHalfZ = 1.03,
            RailZ = 1.19,
            MinCrewMass = 0.0,
            MaxCrewMass = 260.0,
        };

        /// <summary>True for a class whose realistic hull is its only hull (Hobie 16).</summary>
        public static bool AlwaysRealistic(string id) => ProfileFor(id)?.AlwaysRealistic ?? false;

        public static SmallCatProfile ProfileFor(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (string.Equals(id, "hobie", StringComparison.OrdinalIgnoreCase)) return Hobie14Profile;
            if (string.Equals(id, "hobie16", StringComparison.OrdinalIgnoreCase)) return Hobie16Profile;
            if (string.Equals(id, "nacra17", StringComparison.OrdinalIgnoreCase)) return Nacra17Profile;
            return null;
        }

        public static bool ApplyTo(BoatParams boat, double? dryMassOverride = null, double? crewMassOverride = null,
            double squatDelta = 0.0, double dampingDelta = 0.0, double reserveBuoyancyDelta = 0.0)
        {
            if (boat == null || !IsSmallCat(boat.Id)) return false;
            var prof = ProfileFor(boat.Id);
            if (prof == null) return false;

            double dry = dryMassOverride.HasValue && dryMassOverride.Value > 1.0 ? dryMassOverride.Value : prof.DryBoatMass;
            double crew = crewMassOverride.HasValue && crewMassOverride.Value >= 0.0
                ? Clamp(crewMassOverride.Value, prof.MinCrewMass, prof.MaxCrewMass)
                : prof.DefaultCrewMass;

            boat.Mass.SetMassSplit(dry, crew);
            double massRatio = Math.Max(0.6, (boat.Mass.Total - boat.Mass.Ghost) / Math.Max(1.0, prof.BaseTotalMass));   // the ghost's own inertia comes from its position
            boat.Mass.Ipitch = prof.BaseIpitch * massRatio;
            boat.Mass.Iroll = prof.BaseIroll * massRatio;

            var R = boat.Realism;
            R.SmallCatRealistic = true;
            R.UseNaturalHullGeometry = true;
            R.DesignMass = prof.DesignMass;
            R.RestDraft = prof.DesignDraft;
            R.Stations = prof.Stations;
            R.HalfBeam = prof.HalfBeam * Clamp(1.0 + reserveBuoyancyDelta, 0.7, 1.4);
            R.RockerK = prof.RockerK;
            R.SectionQ = prof.SectionQ;
            R.ChineK = prof.ChineK;
            R.Flare = Math.Max(0.02, prof.Flare * Clamp(1.0 + reserveBuoyancyDelta, 0.4, 2.0));
            R.BreadthPow = prof.BreadthPow;
            R.TransomK = prof.TransomK;
            R.HeaveZeta = Clamp(prof.HeaveZeta + dampingDelta, 0.35, 1.5);
            R.HeaveCv = prof.HeaveCv;
            R.SurfK = prof.SurfK;
            R.DynLift = prof.DynLift;
            R.DynLiftFwd = prof.DynLiftFwd;
            R.SquatK = Math.Max(0.0, prof.SquatK + squatDelta);
            R.TransomDragCd = prof.TransomDragCd;
            R.DeckCd = prof.DeckCd;
            return true;
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }
}
