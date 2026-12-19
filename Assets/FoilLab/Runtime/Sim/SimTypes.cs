// SimTypes.cs — controls, state and diagnostics of FoilSim (physics.js ctl / st / out).
using System;
using System.Collections.Generic;

namespace FoilLab.Sim
{
    public enum YawMode { Dynamic, Classic }          // 'dynamic': yaw from forces and rudder | 'classic': heading slews to the TWA target
    public enum HelmMode { Twa, Rudder }              // 'twa': built-in helmsman | 'rudder': Controls.Rudder is the tiller
    public enum AutoEase { On, Late, Off }            // true | 'late' (Sim assist: last resort only) | false
    /// <summary>Legacy: the web build's model, bit-for-bit (golden parity). Realism: component inertia, geometric added mass, 6-DOF integrator.</summary>
    public enum PhysicsModel { Legacy, Realism }
    /// <summary>Who sets the foil cant / board height: Auto (the sim: windward foil up once she is fast enough), BothDown (both
    /// foils held down, e.g. the deck crew keeps them in), WindwardUp (windward foil held up at any speed). Default Auto.</summary>
    public enum CantHold { Auto, BothDown, WindwardUp }

    /// <summary>physics.js DEFAULTS + the optional keys the app sets (autoRake, jibHold, hullLatK).</summary>
    [Serializable]
    public sealed class SimControls
    {
        public double Tws = 15, Twa = 100, MainSheet = 78, JibSheet = 78, JibFurl = 1;
        public double CrewX = -0.8;
        public CrewMode CrewMode = CrewMode.Trapeze;
        public double Rake = 4.0;
        public FoilType Foil = FoilType.J;
        public YawMode Yaw = YawMode.Dynamic;
        public HelmMode Helm = HelmMode.Twa;
        public double Rudder = 0;                     // deg, + turns the bow toward port (ψ increasing)
        public AutoEase AutoEase = AutoEase.On;
        public double Gust = 0;                       // fraction of TWS a typical puff adds
        public double Shift = 0;                      // wind shift amplitude, deg (dynamic yaw only)
        public double WindSeed = 1;
        public bool AutoRake = false;                 // crew trims rake in flight (demo / course / app set it)
        public double? JibHold = null;                // deg past the wind the backed jib is held (null: Hydro.JibHoldDeg)
        public double? HullLatK = null;               // override of Hydro.HullLatK
        public bool SmallCatRealistic = false;        // opt-in realistic displacement & squat for small beach cats
        public double? CrewMassOverride = null;       // optional live crew mass (kg) for small beach cats
        public CantHold CantHold = CantHold.Auto;     // deck crew's foil cant hold (classes with Foil.Cant only)
        public TwoUp TwoUp = TwoUp.Auto;              // two-up boats (Mass.GhostMax > 0): the ghost skipper's weight

        public SimControls Clone() => (SimControls)MemberwiseClone();

        public bool SameAs(SimControls o) =>
            o != null && Tws == o.Tws && Twa == o.Twa && MainSheet == o.MainSheet && JibSheet == o.JibSheet && JibFurl == o.JibFurl && CrewX == o.CrewX
            && CrewMode == o.CrewMode && Rake == o.Rake && Foil == o.Foil && Yaw == o.Yaw && Helm == o.Helm && Rudder == o.Rudder && AutoEase == o.AutoEase
            && Gust == o.Gust && Shift == o.Shift && WindSeed == o.WindSeed && AutoRake == o.AutoRake && JibHold == o.JibHold && HullLatK == o.HullLatK
            && SmallCatRealistic == o.SmallCatRealistic && CrewMassOverride == o.CrewMassOverride && CantHold == o.CantHold && TwoUp == o.TwoUp;
    }

    /// <summary>A partial control update (physics.js setControls({...})): only the non-null fields are applied.</summary>
    public sealed class ControlPatch
    {
        public double? Tws, Twa, MainSheet, JibSheet, JibFurl, CrewX, Rake, Rudder, Gust, Shift, WindSeed, JibHold, HullLatK, CrewMassOverride;
        public CrewMode? CrewMode;
        public FoilType? Foil;
        public YawMode? Yaw;
        public HelmMode? Helm;
        public AutoEase? AutoEase;
        public bool? AutoRake, SmallCatRealistic;
        public CantHold? CantHold;
        public TwoUp? TwoUp;

        /// <summary>Every field of a full control set (createSim's initial controls, demo start).</summary>
        public static ControlPatch From(SimControls c) => new ControlPatch
        {
            Tws = c.Tws, Twa = c.Twa, MainSheet = c.MainSheet, JibSheet = c.JibSheet, JibFurl = c.JibFurl, CrewX = c.CrewX, Rake = c.Rake,
            Rudder = c.Rudder, Gust = c.Gust, Shift = c.Shift, WindSeed = c.WindSeed, JibHold = c.JibHold, HullLatK = c.HullLatK,
            CrewMassOverride = c.CrewMassOverride, CrewMode = c.CrewMode, Foil = c.Foil, Yaw = c.Yaw, Helm = c.Helm,
            AutoEase = c.AutoEase, AutoRake = c.AutoRake, SmallCatRealistic = c.SmallCatRealistic, CantHold = c.CantHold, TwoUp = c.TwoUp,
        };

        public void ApplyTo(SimControls c)
        {
            if (Tws.HasValue) c.Tws = Tws.Value; if (Twa.HasValue) c.Twa = Twa.Value;
            if (MainSheet.HasValue) c.MainSheet = MainSheet.Value; if (JibSheet.HasValue) c.JibSheet = JibSheet.Value;
            if (JibFurl.HasValue) c.JibFurl = JibFurl.Value; if (CrewX.HasValue) c.CrewX = CrewX.Value; if (Rake.HasValue) c.Rake = Rake.Value;
            if (Rudder.HasValue) c.Rudder = Rudder.Value; if (Gust.HasValue) c.Gust = Gust.Value; if (Shift.HasValue) c.Shift = Shift.Value;
            if (WindSeed.HasValue) c.WindSeed = WindSeed.Value; if (JibHold.HasValue) c.JibHold = JibHold.Value; if (HullLatK.HasValue) c.HullLatK = HullLatK.Value;
            if (CrewMassOverride.HasValue) c.CrewMassOverride = CrewMassOverride.Value;
            if (CrewMode.HasValue) c.CrewMode = CrewMode.Value; if (Foil.HasValue) c.Foil = Foil.Value; if (Yaw.HasValue) c.Yaw = Yaw.Value;
            if (Helm.HasValue) c.Helm = Helm.Value; if (AutoEase.HasValue) c.AutoEase = AutoEase.Value; if (AutoRake.HasValue) c.AutoRake = AutoRake.Value;
            if (SmallCatRealistic.HasValue) c.SmallCatRealistic = SmallCatRealistic.Value;
            if (CantHold.HasValue) c.CantHold = CantHold.Value;
            if (TwoUp.HasValue) c.TwoUp = TwoUp.Value;
        }
    }

    /// <summary>Optional start pose / speed for FoilSim.Reset (physics.js reset's px, pz, tackSide, u0).</summary>
    public sealed class ResetOptions
    {
        public ControlPatch Controls;
        public double? U0, Px, Pz;
        public int? TackSide;
        public PhysicsModel? Model;           // null: keep the sim's current model
    }

    public enum VentKind { None, Flat, Pierce }

    public sealed class VentState
    {
        public bool On; public double T, K, Alpha; public VentKind Kind;
    }

    /// <summary>A two-up boat sailed by one player (Mass.GhostMax > 0): the ghost skipper's weight. Auto fades it in with the
    /// wind (GhostSkipper.FadeFromKt .. FadeToKt), so she floats light in light air and has two-up righting moment in a breeze.</summary>
    public enum TwoUp { Off, Auto, Always }

    public struct CrewPos { public double x, y, z, lever; }

    /// <summary>Direct boat-local crew override fed by CatamaranCrewController / CatamaranCrewModel (alloc-free).</summary>
    public struct DirectCrewInput
    {
        public bool Active;
        public double X, Y, Z, Lever;
        public int Side;
        public CrewMode Mode;
        public int Stance;
        public double ForeAftNorm, LateralNorm, WireExtension, Crouch;
        public bool TrapezeHooked, CanHookTrapeze;
    }

    /// <summary>Integrator and controller state (physics.js st). Public so tools and tests can read or pose it.</summary>
    public sealed class SimState
    {
        public double T, U, W, Yc, Vy, Th, Q, Ph, P, R, Psi, PsiTarget, Px, Pz;
        public int TackSide = 1, TackCmd = 1, JibTack = 1;
        // sail swing through a tack / gybe (FoilSim.SmoothBoom): the drawn boom / jib angles, their speeds, the swing span, time since a gybe slam
        public double Boom, BoomVel, BoomSpan, JibBoom, JibBoomVel, JibSpan, SlamT = 9; public bool BoomInit, MainSwing, JibSwing; public int Maneuver;
        public double Ease, EaseI, Hike = 1;
        public CrewPos Crew;
        public CrewPos Ghost; public double GhostTrap;   // the ghost skipper (Mass.Ghost > 0): its position, its wire share 0..1
        public double GhostKg, GhostWindKt;              // its live weight, and the slow-averaged wind that sets it (TwoUp.Auto)
        public V3 CgB;
        public bool Capsized;
        public double ReT; public bool WasWet, WasVent;
        public double RakeTrim, RakeUsed, Flap, FlapI, FlapRoll, Elev, CantUp, RollI;
        public double SheetM = double.NaN, SheetJ = double.NaN;   // Realism: the sheets as they are, trailing the helm's setting (NaN: take it at once)
        public double[] Cant, CantVel;        // null until the first reset (cgBoat reads it before reset clears it)
        public double TackT; public bool CantDisp;
        public double Delta, HelmI;           // rudder angle (rad), helmsman integral (rad)
        public double Accum;
        public WindField Wind; public double WindSeed = double.NaN; public double WindN, TwsNow, ShiftNow;
        public double RudX, RudK;
        public VentState[] Vent = { new VentState(), new VentState() }, VentRud = { new VentState(), new VentState() };
        // Realism: filtered hydrodynamic added mass (kg, kg·m²) and the stiffness estimate the substep count reads
        public double MaSurge, MaHeave, MaSway, MaRoll, MaYaw, MaPitch, MaSwayRoll, OmegaMax, LiftVertPrev;
    }

    /// <summary>Station in web metres. Signed velocities relative to the moving sea, in m/s.</summary>
    public struct HullSection
    {
        public double X, Z, HalfBeam, Area, Down, Surge, Sway, Spacing;
    }

    public struct Contact { public V3 Local; public double Depth; }

    /// <summary>One hull or ama as a water-deflection source (bow wave, wake, bow sheet, whisker spray). Boat frame (x bow, y up,
    /// z starboard); BowLocal / SternLocal sit on the hull's keel line where it enters and leaves the water. Immersion is 0 (and
    /// Wet false) once no part of this hull is below its local surface: a flown hull or a foiling boat makes no bow wave.</summary>
    public struct HullEmitter
    {
        public V3 BowLocal, SternLocal;
        public double CentreZ, Length;
        /// <summary>Deepest keel point below the local wave surface, m (0 when clear of the water).</summary>
        public double Immersion;
        /// <summary>Horizontal speed through the water at mid-hull, m/s.</summary>
        public double Speed;
        /// <summary>Speed at Froude 0.4 on this hull's length, m/s: the bow wave is fully formed from here on.</summary>
        public double HullSpeed;
        /// <summary>Waterline half-beam, m, and slenderness 0 (full monohull bow) … 1 (wave-piercing cat or ama bow).</summary>
        public double HalfBeam, Sharpness;
        // Local velocity through the water at entry, and depth just behind it.
        public double ShoulderBeam, MidBeam, ExitBeam; // wet half breadths, metres
        public double BowSurge, BowSway, EntryDepth, EntryHalfBeam;
        public double EntryArea, EntryDown; // submerged cross section (m²), closing velocity into local water (m/s)
        public bool Wet, Ama;
    }
    public struct Piercing { public V3 Local; public FoilSegment Seg; }

    /// <summary>Last-step diagnostics for the UI and visuals (physics.js out).</summary>
    public sealed class SimOutput
    {
        public double T, Ride, U, W, Pitch, Roll, Heading, Px, Pz, SpeedKt, LeewayDeg;
        public double LiftVert, LiftMain, LiftRudder, PlaneLift, LiftPct, Buoy, WaveDrag, FoilDrag, Drive, SideF;
        public double? RideTarget;
        public readonly double[] LiftSide = new double[2], WetSide = new double[2], Cant = new double[2], VentK = new double[2];
        public readonly bool[] Ventilating = new bool[2], VentRudder = new bool[2];
        public double Aws, Awa, Tws, MainAngle, JibAngle, Ease, MainLuff, JibLuff, MainLoad, JibLoad, JibFurl;
        /// <summary>Telltale flow per height band, foot to head (TelltaleMath): per-band apparent wind in Realism, the CG-level angle
        /// on every band in Legacy. JibFlow is invalid while the jib is furled away.</summary>
        public readonly SailFlow[] MainFlow = new SailFlow[3], JibFlow = new SailFlow[3];
        /// <summary>Sail-angle change that puts each sail on its best angle of attack, degrees: + ease, − trim in.</summary>
        public double MainEaseDeg, JibEaseDeg;
        /// <summary>0 none, 1 a tack (sails crossing close to the wind), 2 a gybe (running: the boom swings across fast).</summary>
        public int Maneuver;
        /// <summary>How fast the main boom is swinging, rad/s (0 when set): audio / VFX read it for the flog and the gybe slam.</summary>
        public double BoomSwingRate;
        /// <summary>True for ~0.1 s after a gybing boom fetches up on its sheet (long enough for any frame to see it).</summary>
        public bool GybeSlam;
        public Contact[] Contacts = Array.Empty<Contact>();
        public readonly List<Piercing> Piercings = new List<Piercing>(16);
        public double Flight, HullDepthMax;
        public double GhostX, GhostY, GhostZ, GhostTrap, GhostKg;   // the ghost skipper (Mass.Ghost > 0), boat-local; for a future second sailor model
        public double CrewX, CrewY, CrewLever; public int CrewSide; public CrewMode CrewMode;
        public double CrewZ, CrewForeAftNorm, CrewLateralNorm, TrapezeExtension, CrewCrouch;
        public double CrewReactX, CrewReactY, CrewReactZ;   // N, boat frame (+x bow, +y up, +z starboard): the crew's reaction on the hull when moving (FoilSim.CrewReaction.cs)
        public int CrewStance; public bool TrapezeHooked, CanHookTrapeze, SmallCatRealisticActive;
        public double BowImmersion, SternImmersion;
        /// <summary>Bow/stern immersion plus water-deflection inputs. Zero while the hulls are clear of the water.</summary>
        public double HullWettedLength;          // m of hull length touching the water (0 flying)
        /// <summary>Factor on the emitter section areas that makes their volume match this step's buoyancy (1: unscaled).</summary>
        public double HullVolumeScale = 1;
        public double BowVerticalEntrySpeed;     // m/s the bow is plunging into the surface (>0 down; filtered)
        public double SlamIntensity;             // 0..1 spike on a bow plunge, decays over ~0.3 s
        public double FoilStrutSpeed;            // m/s through the water while a strut/rudder pierces the surface
        public double FoilStrutImmersion;        // m of the deepest piercing strut below the surface (approx.)
        public double AirFlowX, AirFlowZ;        // apparent-wind air velocity in the boat's heading frame (+x bow, +z starboard), m/s
        // Hull-major, stern to bow. Dry stations retain their world position.
        public readonly HullSection[] HullSections = new HullSection[FoilSim.MaxHullEmitters * FoilSim.SectionCount];
        /// <summary>Per hull / ama water-deflection sources (FoilSim.FillHullEmitters), port to starboard; HullCount are valid.</summary>
        public readonly HullEmitter[] Hulls = new HullEmitter[FoilSim.MaxHullEmitters];
        public int HullCount;
        public double WindKt, WindShiftDeg, Puff, RudderDeg, YawRate, TwaTrue, Myaw;
        /// <summary>Water's hinge moment about the rudder stocks (Nm, both blades; + = pushes the tiller toward larger RudderDeg), the same as a force
        /// at the tiller extension (N, TillerForceN; the helmsman holds it with the opposite push), and the tiller angle (deg) at which the wet blades
        /// would sit aligned with their local flow (zero hinge moment; NaN: no blade in the water or no tiller model).</summary>
        public double RudderHingeNm, TillerForceN, RudderTrailDeg = double.NaN;
        public bool HasTillerModel;   // the class models tiller load (Rudder.TillerArm > 0)
        public bool Capsized;
        public FoilType Foil; public string BoatClass;
        public double Flap, CantUp, Fr, Rake; public bool AutoRake;
        // Realism diagnostics (zero in Legacy): rigid-body inertia about the CG, filtered added mass, integrator health
        public PhysicsModel Model;
        public double Ixx, Iyaw, Ipitch;
        public double AddedSurge, AddedHeave, AddedSway, AddedRoll, AddedYaw, AddedPitch, AddedSwayRoll;
        public int Substeps, ClampHits;
        public double Mroll, ResidDrag, FrictionDrag, WetArea;   // roll moment about the CG (N·m), hull resistance parts (N), wetted surface (m²)
        public int Regime;                                       // 0 displacement, 1 semi-planing, 2 planing, 3 foiling
        public double CeX, ClrX, Gz;                            // sail CE / lateral-resistance centre, m forward of the CG; hull righting arm (m, + rights her)
        public bool RudderStall;
        public double CeHeight;                                  // force-weighted sail centre of effort above the water (m)
    }

    /// <summary>A force segment of a foil at runtime (physics.js buildSegs entries): template + side, normal and cant pose.</summary>
    public sealed class FoilSegment
    {
        public V3 A, B, N, Span, A0, B0, N0;
        public double Chord, LenFull, RollSgn;
        public double Ar;       // > 0: own aspect ratio (lift slope, induced drag); 0: the class HydroParams
        public double MaFull;   // Realism: added mass of the whole segment immersed, normal to its plane (kg)
        public double ClLag = double.NaN;   // Realism: lagged section CL (NaN: take the quasi-steady value next step)
        public FoilKind Kind;
        public bool IsWing, Flat, Rudder, Elevator, Flap;
        public int Side;   // 0 port, 1 starboard
        public int Line;   // class main foil: which ClassFoilSpec.Main polyline it came from
    }
}
