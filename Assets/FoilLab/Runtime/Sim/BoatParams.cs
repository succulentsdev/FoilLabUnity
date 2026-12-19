// BoatParams.cs — the structural constants of one boat (constants.js MASS / HULL / RIG / CREW / RUDDER and physics.js HYDRO).
// Frame: boat-local, three.js style: +x bow, +y up, +z starboard; metres, kg, s, rad. Origin = keel line, midships, centreline.
// A BoatParams instance is always complete: BoatClasses builds the Hobie values and applies a class's overrides on top,
// exactly as physics.setBoatClass does with its snapshot of the Hobie keys.
using System;
using System.Collections.Generic;

namespace FoilLab.Sim
{
    public enum CrewMode { Tramp, Hike, Trapeze }

    [Serializable]
    public sealed class MassParams
    {
        public double Total = 395 * SimMath.LB;   // 179.2 kg, boat + crew
        public double Crew = 68;                   // the player's sailor
        public double Ghost = 0;                   // the unseen second sailor of a two-up boat (GhostSkipper), live kg; part of Total
        public double GhostMax = 0;                // the class's second sailor, kg (the sim fades Ghost between 0 and this: SimControls.TwoUp)
        public double Ipitch = 330;                // kg·m² about the CG
        public double Iroll = 200;                 // boat alone; the sim adds the crew's share
        public double? Iyaw = null;                // null: Ipitch + Iroll
        public double Boat => Total - Crew - Ghost;
        public double DryMass => Total - Crew - Ghost;
        public double YawInertia => Iyaw ?? Ipitch + Iroll;
        public void SetMassSplit(double dryBoatMass, double crewMass)
        {
            Crew = Math.Max(0, crewMass);
            Total = Math.Max(1, dryBoatMass) + Crew + Ghost;
        }
    }

    [Serializable]
    public sealed class HullParams
    {
        public int Count = 2;
        public double Length = 4.27, HalfLength = 2.135;
        public double CentreZ = 0.92;              // hull centrelines at z = ±CentreZ
        public double BeamOverall = 2.34;
        public double Depth = 0.44, DeckY = 0.44, TramY = 0.58;
        public double? GlbWaterlineY = null;       // glb placement override (presentation only)
        public double RockerBow = 0.30, RockerStern = 0.16;
        public double SheerBow = 0.76, SheerStern = 0.57;
        public double MaxHalfWidth = 0.19, OutboardK = 1.15, InboardK = 0.62;
        public double[] CrossbarX = { 0.55, -1.55 };
        public double WaterplaneStiffness = 17658; // N/m, all hulls
        public double[] SpringPointsX = { 1.5, 0.0, -1.5 };
        public double[] SpringPointsZ = null;      // monohulls: lateral buoyancy points (null: the two hull centrelines)
        public double[] SpringPointsY = null;      // trimarans: per lateral point, the keel line's height above the main hull's (the floats)
        public FloatPoint[] Floats = null;         // sealed tubes off the hull (Moth wing frames, mast): buoyant points, both physics models
        public double[] SpringWeightsZ = null;     // share of the stiffness per lateral point (null: equal)
    }

    [Serializable]
    public sealed class SailPolar
    {
        public double ClMax = 1.30, AlphaPeak = 0.35, Cd0 = 0.05, KInduced = 0.075, LuffAlpha = 0.10;
        public static SailPolar Soft() => new SailPolar();
    }

    public enum SailTrim { Sheet, Awa }

    [Serializable]
    public sealed class RigParams
    {
        public string Type = null;                 // 'soft' | 'wing' | 'double-wing' (presentation)
        public SailTrim Trim = SailTrim.Sheet;     // Awa: the trimmers hold an angle of attack (foiling classes)
        public SailPolar Polar = null;             // null: soft Dacron
        public double? CdK = null;                 // sail drag factor (null: 1)
        public double? DepowerDeg = null;          // wing depower range (null: 35)
        public double MainStopDeg = 82;            // furthest the main can swing out: where the boom and sail fetch up on the leeward shroud
        public double MastX = 0.55, MastBaseY = 0.58, MastTopY = 7.36, HoundsY = 5.88;
        public double MainArea = 112 * SimMath.FT2;   // 10.41 m²
        public double JibArea = 34.44 * SimMath.FT2;  // 3.20 m²
        public V3 MainCE = new V3(-0.15, 3.18, 0);
        public V3 JibCE = new V3(1.15, 2.55, 0);
        // Downwind headsail (skiff gennaker): above GennakerFromTwa of true wind the jib slot is replaced by this larger, higher, further-forward
        // sail, blended in over GennakerSpanDeg (the crew hoist it by the course, not the apparent wind). 0 area = none (every other class).
        public double GennakerArea = 0, GennakerFromTwa = 100, GennakerSpanDeg = 20;
        public V3 GennakerCE = new V3(1.6, 3.2, 0);
        public double CeAftX = 0.25;               // helm balance (dynamic yaw only)
    }

    [Serializable]
    public sealed class AutoHikeParams
    {
        public double UpwindDeg, ReachDeg, Rate, Min;
        public double? FlyDeg;   // heel target once foiling (negative: heeled to windward, the Moth way); null: UpwindDeg/ReachDeg
        public double? FlyMin;   // Min once foiling (null: Min)
    }

    [Serializable]
    public sealed class CrewParams
    {
        public double LeverTramp = 0.6, LeverHike = 1.4, LeverTrapeze = 2.2;
        public double XMin = -1.3, XMax = 0.4;     // fore/aft slider range on the tramp
        public double? XMinFast = null;            // at speed the crew may go back past XMin to here (H16: the rear corner casting)
        public double XMinFastKt = 10;             // boat speed (kt) from which XMinFast opens (closes again 1 kt below)
        public double CgBoatX = -0.10, CgBoatY = 0.60;
        public double GhostX = -1.0;               // where the ghost skipper sits fore/aft (by the tiller), when Mass.Ghost > 0
        public double? GhostXAft = null;           // fast / bow-down: how far back the ghost goes (null: stays at GhostX)
        public double? GhostXFwd = null;           // light air: the ghost crews forward by the shrouds (null: stays at GhostX)
        public double GhostZLee = 0.6;             // light air: how far to leeward of the centreline the ghost sits
        public double ReactionK = 0;               // crew reaction on the hull (FoilSim.CrewReaction.cs): 1 = full −m·a_rel push-back when a crew member moves; 0 off
        public AutoHikeParams AutoHike = null;     // dinghy assist (the sailor hikes only as far as needed)
        public double Lever(CrewMode m) => m == CrewMode.Tramp ? LeverTramp : m == CrewMode.Hike ? LeverHike : LeverTrapeze;
    }

    [Serializable]
    public sealed class RudderParams
    {
        public double X = -2.195, Z = 0.92, TipY = -0.85;
        public double ElevatorSpan = 0.54, ElevatorChord = 0.095;
        public double ElevatorRake = -0.5 * Math.PI / 180;
        // Tiller load (plain rudder blades only; TillerArm 0 = off, nothing is computed). The blade turns about a vertical-ish stock axis at
        // PivotFrac of the chord from the leading edge; the centre of pressure sits at CpAttached·c and slides to CpStalled·c as the blade
        // stalls or ventilates. RakeDeg: the stock axis leans so the blade's lower part trails aft of it, moving the CP aft by depth·tan(rake).
        // TillerArm: the stock-to-crossbar link (m); TillerRatio: handle travel / crossbar travel (1 = tiller extension drives the crossbar 1:1).
        public double PivotFrac = 0.25, CpAttached = 0.25, CpStalled = 0.45, RakeDeg = 0, TillerArm = 0, TillerRatio = 1;
        // Plain-blade ventilation: a blade whose top is within VentEnterDepth·chord of the surface at |alpha| above VentAlphaDeg draws air
        // down and loses lift until alpha falls under ReattachDeg (0 = blades never ventilate, as before).
        public double VentAlphaDeg = 0, ReattachDeg = 6;
    }

    [Serializable]
    public sealed class PlaningParams
    {
        public double LiftK, FrStart, FrFull, XCP, Cl0, ClPitch, PitchMax;
        public double? PitchBias, TrimEq;          // null: 0 / 0.07
    }

    /// <summary>A sealed tube's share of buoyancy at one point (class frame, keel line y = 0): it lifts ρ g Vol once under, ramping in over
    /// ±R about the surface. Mirror: also at -z (a wing).</summary>
    [Serializable]
    public sealed class FloatPoint
    {
        public V3 P; public double Vol, R = 0.03; public bool Mirror;
        public FloatPoint(double x, double y, double z, double vol, bool mirror) { P = new V3(x, y, z); Vol = vol; Mirror = mirror; }
        /// <summary>A straight tube of outer diameter d from a to b as n points (its volume shared equally).</summary>
        public static IEnumerable<FloatPoint> Tube(V3 a, V3 b, double d, int n, bool mirror)
        {
            double vol = Math.PI * d * d / 4 * (b - a).Length / n;
            for (int i = 0; i < n; i++) { var p = a + (b - a) * ((i + 0.5) / n); yield return new FloatPoint(p.x, p.y, p.z, vol, mirror) { R = d / 2 }; }
        }
    }

    [Serializable]
    public sealed class HydroParams
    {
        public double WingSlope = 4.6, WingCL0 = 0.18, StrutSlope = 3.6, StallDeg = 13, Cd0 = 0.012, KInduced = 0.07;
        /// <summary>Asymmetric hulls: the zero-lift angle (deg) of each off-centre lateral-plane strut, lifting toward its hull's
        /// curved outboard side. Thin-airfoil value of the model's waterline mean line; 0 for symmetric hulls.</summary>
        public double HullCamberDeg = 0;
        /// <summary>> 0: the class's main struts are its hulls' lateral plane (no boards: Hobie 16), not foils. They then lift as a
        /// low-aspect-ratio body: Helmbold slope at an effective aspect ratio of this × immersed span / chord, plus crossflow
        /// (HullCrossflowCd·sin²α), no stall, the normal force's rearward part as their only drag (the hull model already has
        /// their friction, so no profile drag).</summary>
        public double HullStrutArK = 0;
        public double HullCrossflowCd = 1.0;
        /// <summary>> 0 (with HullStrutArK > 0): the hulls' lateral plane is distributed over the Realism hull stations instead of
        /// the one strut per hull (FoilSim.Hull.cs, HullRealism): slender-body lift U·v·d(a22)/dx from each station's live immersed
        /// draft (heel-aware), carried to the transom past the max section (viscous separation keeps it; no negative aft lift), plus
        /// crossflow drag ½ρCd·T·dx·v|v|. This is the one overall lift factor on Jones' ½ρU²·πT²·α (calibrated to the strut model's
        /// upwind leeway); the fitted HullLatK / HullClrFwd damper is then off for the class. 0: the strut and damper as before.</summary>
        public double HullPlaneLiftK = 0;
        public double VentEnterDepth = 0.25, VentExitDepth = 0.60, VentExitTime = 0.40, VentLiftFactor = 0.12, PierceVentAlphaDeg = 10;
        public double HullCf = 0.0065, HullWetAreaPt = 0.55;
        public double WaveHump = 0.02, WaveHumpFr = 0.64, WaveHumpW = 0.16, WaveBase = 0.0;
        /// <summary>Share of the wave orbital velocity the Realism hull and foils see (Legacy: OrbitalBlend, the web build's).
        /// 1 = full linear-wave orbital velocity, the physics (Grant 2026-12-17). Known cost: the small cats' hulls trip the 6 g
        /// impulse clamp more often in a steep sea and the H14 J-foil ventilates more in 15 kt chop (accepted).</summary>
        public double RealismOrbitalBlend = 1.0;
        public double OrbitalBlend = 0.42, ReentryHeaveDamp = 2.5, ReentryPitchDamp = 3.0, ReentryTime = 0.4;
        public double BuoyFrK = 0.7, BuoyDamp = 330;
        public double? BuoyZeta = null;            // per-class derived heave damping (null: keep BuoyDamp)
        public double PlatformCdA = 1.1, RefDraft = 0.10;
        public double GhostCdA = 0;                // windage of the ghost skipper's body (m²) at its full weight (Mass.GhostMax)
        public double YawRateMax = 0.35, TurnHeelGain = 0;
        public PlaningParams Planing = null;
        public double AutoEaseStartDeg = 8.5;
        public double? AutoEaseDispDeg = null;     // easer start while hull-down (null: AutoEaseStartDeg)
        public double TwistCE = 0.3, EaseRateK = 1.5;
        public double FlapEff = 1;                 // dα/dδ of the main-foil ride flap (1: the flap angle is all incidence)
        public double HullClrFwd = 0.8, HullLatK = 0.2, HullGripRefU = 4.0, HullGripMin = 0.25;
        public double RudderMaxDeg = 30, RudderRateDeg = 120, RudderRateKt = 12, RudderStallCd = 1.8;
        public double HelmKpsi = 1.5, HelmWc = 3.0, HelmWi = 1.2;
        public double EaseLateDeg = 6, EaseLateGain = 0.5;
        public double HelmFF = 2.0, HelmKd = 4.0, HelmIMaxDeg = 8;
        public double JibHoldDeg = 25, ReverseCd = 0.12, VentOnTau = 0.12, VentOffTau = 0.35;
    }

    /// <summary>physics.js RAKE_FLY: the passive foilers' flight-rake schedule (crew takes rake off once flying).</summary>
    [Serializable]
    public sealed class RakeFlyParams
    {
        public double Min = 0.8, FromKt = 10.5, SpanKt = 4.5, Tau = 1.5, RideT = 0.42, KI = 3.0;
        public double? KD = 6;   // deg per m/s of heave
        public static readonly RakeFlyParams Default = new RakeFlyParams();
    }

    /// <summary>
    /// PhysicsModel.Realism data (Legacy ignores it). Mass split: fractions of the boat's own mass (Mass.Boat less any cant
    /// arms) placed on the class geometry when the sim resets; the parts are then moved as a block so their centroid is exactly
    /// Crew.CgBoatX / CgBoatY, so trim and flotation are unchanged and only the spread (the inertia) is new.
    /// </summary>
    [Serializable]
    public sealed class RealismParams
    {
        public double FHull = 0.60, FPlatform = 0.14, FMast = 0.09, FSail = 0.07, FAppend = 0.10, FBallast = 0;
        public double BallastDepthK = 0.8;    // ballast centroid as a fraction of the main appendage's tip depth
        public double HullMassLengthK = 1.0;  // hull-shell length / Hull.Length (overhangs: J-Class 1.4)
        public double? PlatformWidth = null;  // beams / racks / deck span, m (null: cats 2·CentreZ, monohulls 0.7·beam)
        // added mass
        public double HeaveCv = 0.7;          // hull heave added mass / displaced mass, fully immersed sections
        public double SwayCh = 0.9;           // 3-D correction on the strip-theory sway added mass ρπT²/2 per metre
        public double SurgeK = 0.04;          // hull surge added mass / displaced mass
        public double MunkK = 0.3;            // share of the ideal-fluid Munk moment: the forward-biased hull grip (HullClrFwd) already
                                              // carries most of it; above ~0.5 the IMOCA helmsman can no longer hold 45° after a tack
        public double AddedTau = 0.05;        // s, low-pass on added mass as immersion changes
        // hull sections (Phase 3): 7 stations per hull; half-breadth at height h above the keel = b·min(h/hc, 1)^q·(1 + flare·…)
        public int Stations = 7;
        public double PlaneWetPow = 1.5;      // planing lift ∝ (wetted girth share)^this: lift falls fast as she rises
        public double PlaneBreak = 0.85;
        // Phase 4: sails
        public double CrewInDeg = 5;          // windward heel at which the crew start coming in (fully in 15° later)
        public double ShearAlpha = 0.11;
        public double RotWindK = 1;           // share of the rig's own rotation (ω × r) felt in its apparent wind (1 = physical)      // wind shear exponent, V(h) = TWS·(h/10 m)^α (open sea ≈ 0.11, lake ≈ 0.14)
        public double RigLeadX = 0;           // designed lead: sail CEs moved forward (m) so CE sits ahead of the CLR as the class is drawn (replaces CeAftX)
        public double SailClK = 1.3;          // sail lift vs the Legacy polar: Legacy's ClMax 1.3 saw wind at the rig, Realism the 10 m wind (VPP mains/jibs reach 1.4–1.7)
        public double TwistMatch = 0.8;       // share of the steady apparent-wind twist (shear) the trimmers take out with sail twist
        public double TwistMaxDeg = 12;       // most twist a rig can set between bands
        public double SheetSeconds = 0;       // s for the sheets to travel their whole range when trimming in with no load (0 = the sail follows the setting at once)
        public double SheetLoadK = 3;         // trimming in against load is slower by 1 + this × sail load (0..1); easing is 4× faster than trimming
        public double SailFillTau = 0;        // s: first-order sail-fill / circulation lag on the sail lift (0 = off: the sail is full at once). A sail that starts empty, or crosses to the other side, fills over this
        public double SailFillWeight = 0.5;   // share of a lift change that waits for the fill lag (the rest acts at once; 1 = all of it)
        public double SailFillStart = 0.6;    // how full the sails are on a fresh start (0 empty, 1 full)
        public double LiftLagChords = 1;      // sail lift builds over this many mean chords of apparent-wind travel
        public double StallHystDeg = 2;       // a stalled band reattaches only this far below the stall angle
        public double StallClK = 0.8;         // lift of a still-separated band, share of ClMax
        public double FlatK = 0.25;           // soft-rig flattening / head twist per band past the heel target (full at +15°)
        public double DynLift = 0;            // share of Legacy's dynamic hull lift (BuoyFrK) a fast planing hull gets; slender hulls squat instead
        public double DynLiftFwd = 0.3;       // dynamic hull lift (Hydro.BuoyFrK) weighted forward: 1 + this·u along the hull (u = +1 at the bow)      // share of the residuary hump a planing hull sheds once fully on the plane
        public double? HalfBeam = null;       // max hull half-breadth, m (null: cats 0.06·L per hull, monohulls 0.45·beam)
        public double RestDraft = 0.203;      // origin depth at rest, m: the section beam is scaled so she floats exactly here
        public double SectionQ = 0.7;         // 1 = V, 0.5 = round, 0.3 = flat (planing)
        public double ChineK = 1.0;           // chine height / section depth
        public double Flare = 0.0;            // topside flare above the chine
        public double TransomK = 0.5;
        public double BreadthPow = 2;         // waterplane plan shape: half-breadth ∝ 1 − |u|^BreadthPow (2 parabolic; higher = fuller ends)
        public double RockerK = 1;            // keel rocker under water, as a share of the class's (Legacy) rocker         // stern half-breadth at the transom / max (bow always fines to the stem)
        public double HeaveZeta = 0.5;        // heave radiation damping ratio per station
        public double SurfK = 1.0;            // Froude–Krylov share of the along-hull wave slope (surfing)
        // resistance (Phase 3)
        public double FormK = 0.15;           // ITTC-57 form factor k: friction = (1 + k)·C_f·½ρV²S
        public double ResidK = 1.0;           // scale on the residuary (wave-making) wall
        public double ResidRise = 0;          // residuary past the hump: the wall grows by 1 + this·(Fr_L − 0.6) (to Fr_L 1.8) instead of levelling off
        public double DownwindFullK = 0;      // downwind sail shape: mast fully rotated, outhaul and downhaul eased, so the leeward
        public double DownwindFromDeg = 60, DownwindSpanDeg = 30;   // sails carry this much more lift and drag from this AWA (full over the span)
        public double SprayCdHull = 0;        // spray drag of each hull's bow sheet, on ½ρV²·bwl² (FoilSim.SprayDrag; 0 = off)
        public double SprayTrimK = 1;         // how strongly bow-down trim grows the hull spray (1: 5° bow down doubles it)
        public double SprayCdRudder = 0;      // a surface-piercing rudder's spray, on ½ρV²·t² (Hoerner: ~0.24 for a strut)
        public double RudderSprayT = 0.026;   // rudder blade thickness at the waterline (m)
        public bool PerHullWave = false;      // cats: wave drag per hull at its own live load (Rr ∝ Δ^1.5), so flying a hull costs drag
        public double HullInterference = 0;   // cats (PerHullWave): scale on the Insel/Molland hull-to-hull wave interference τ(Fn, s/L); 0 = off
        public double DeckCd = 1.0;           // drag of water over a buried bow deck
        public double CrewTau = 0.45;         // s, crew reaction to a heel change (hike / trapeze moves)
        // small-cat realistic mode (all defaults neutral so existing classes stay untouched)
        public bool SmallCatRealistic = false;
        public bool UseNaturalHullGeometry = false;
        public bool HullFromModel = false;    // sections from the boat model's baked waterlines (HullWaterlines), not the section law above
        public double? DesignMass = null;
        public double SquatK = 0;
        public double TransomDragCd = 0;
        // live tuning (BoatTuningPreset)
        public double InertiaK = 1.0, AddedMassK = 1.0;
        public double AddedSurgeK = 1, AddedHeaveK = 1, AddedSwayK = 1, AddedRollK = 1, AddedPitchK = 1, AddedYawK = 1;   // per-axis tuning on top of AddedMassK (sway–roll coupling: √(sway·roll))
        public RealismParams Clone() => (RealismParams)MemberwiseClone();
    }

    [Serializable]
    public sealed class BoatParams
    {
        public string Id = "hobie", Name = "Hobie 14 Turbo", Short = "Hobie", Sub = "Foiling cat", Mode = null;
        public MassParams Mass = new MassParams();
        public HullParams Hull = new HullParams();
        public RigParams Rig = new RigParams();
        public CrewParams Crew = new CrewParams();
        public RudderParams Rudder = new RudderParams();
        public HydroParams Hydro = new HydroParams();
        public RealismParams Realism = new RealismParams();
        /// <summary>Class appendages (null: the Hobie and its J/Z/T/N foil choice).</summary>
        public ClassFoil Foil = null;
    }
}
