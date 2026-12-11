// FoilSim.Guard.cs — Realism-only bookkeeping around the step: seabed contact (Grounding against the ShelterGrid depth),
// the event buffer (splash, foil breach / reattach, slam, capsize / righted, grounding) and the non-finite guard that rolls
// a step back to the last good state instead of letting a NaN reach the view. Preallocated; nothing here allocates.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        /// <summary>Events noticed by the Realism model; the presentation reads and clears them each frame.</summary>
        public SimEventBuffer Events { get; } = new SimEventBuffer();
        /// <summary>Baked water depth for grounding (null: bottomless). Usually the WaveModel's ShelterGrid.</summary>
        public ShelterGrid Seabed { get; set; }

        const int GroundRefContacts = 8;
        readonly double[] _snap = new double[28];
        readonly bool[] _ventPrev = new bool[2];
        bool _capPrev, _wetPrev, _groundPrev;
        double _slamF, _dtStep;


        void ResetGuard()
        {
            _ventPrev[0] = _ventPrev[1] = false; _capPrev = false; _wetPrev = true; _groundPrev = false; _slamF = 0;
            Events.Clear();   // readers track the newest time they have seen; a reset rewinds time
            ResetLiftLag();
            Snapshot();
        }

        void ResetLiftLag()
        {
            for (int i = 0; i < _segsMain.Count; i++) _segsMain[i].ClLag = double.NaN;
            for (int i = 0; i < _segsRud.Count; i++) _segsRud[i].ClLag = double.NaN;
        }

        // ---------------------------------------------------------------- seabed
        void ApplyGrounding(Contact[] contacts, int ci, double m)
        {
            var bed = Seabed;
            if (bed == null) return;
            double maxPen = 0; V3 at = V3.Zero;
            for (int i = 0; i < ci; i++)
            {
                var pL = ToLevel(contacts[i].Local);
                double yDeep = Surf(pL) - contacts[i].Depth;   // the contact's deepest point (Depth is below the local surface)
                GroundPoint(bed, new V3(pL.x, yDeep, pL.z), m, ref maxPen, ref at);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var list = pass == 0 ? _segsMain : _segsRud;
                for (int i = 0; i < list.Count; i++)
                {
                    GroundPoint(bed, ToLevel(list[i].A), m, ref maxPen, ref at);
                    GroundPoint(bed, ToLevel(list[i].B), m, ref maxPen, ref at);
                }
            }
            bool grounded = maxPen > 0;
            if (grounded && !_groundPrev) Events.Push(SimEventKind.Grounding, St.T, WorldX(at), at.y, WorldZ(at), maxPen);
            _groundPrev = grounded;
        }

        void GroundPoint(ShelterGrid bed, V3 pL, double m, ref double maxPen, ref V3 at)
        {
            double depth = bed.DepthAt(WorldX(pL), WorldZ(pL), double.PositiveInfinity);
            if (double.IsInfinity(depth)) return;
            double pen = -depth - pL.y;
            if (!(pen > 0)) return;
            ApplyAt(pL, Grounding.Force(pen, VelAt(pL), m, GroundRefContacts));
            if (pen > maxPen) { maxPen = pen; at = pL; }
        }

        // ---------------------------------------------------------------- events
        void EmitEvents(Contact[] contacts, int ci, double m)
        {
            var st = St;
            bool wet = false; for (int i = 0; i < ci; i++) if (contacts[i].Depth > 0) { wet = true; break; }
            if (wet && !_wetPrev && st.Vy < -0.3) Events.Push(SimEventKind.Splash, st.T, st.Px, st.Yc, st.Pz, -st.Vy);
            _wetPrev = wet;
            for (int side = 0; side < 2; side++)
            {
                bool on = st.Vent[side].On;
                if (on != _ventPrev[side]) Events.Push(on ? SimEventKind.FoilBreach : SimEventKind.FoilReattach, st.T, st.Px, st.Yc, st.Pz, st.U, side);
                _ventPrev[side] = on;
            }
            if (_slamF > 0.5 * m * G) Events.Push(SimEventKind.Slam, st.T, st.Px, st.Yc, st.Pz, _slamF / (m * G));
            _slamF = 0;
            if (st.Capsized != _capPrev) Events.Push(st.Capsized ? SimEventKind.Capsize : SimEventKind.Righted, st.T, st.Px, st.Yc, st.Pz, Math.Abs(st.Ph) * R2D);
            _capPrev = st.Capsized;
        }

        // ---------------------------------------------------------------- non-finite guard
        void Snapshot()
        {
            var s = St; var a = _snap;
            a[0] = s.T; a[1] = s.U; a[2] = s.W; a[3] = s.Yc; a[4] = s.Vy; a[5] = s.Th; a[6] = s.Q; a[7] = s.Ph; a[8] = s.P; a[9] = s.R;
            a[10] = s.Psi; a[11] = s.Px; a[12] = s.Pz; a[13] = s.Flap; a[14] = s.FlapI; a[15] = s.FlapRoll; a[16] = s.Elev; a[17] = s.RollI;
            a[18] = s.MaSurge; a[19] = s.MaHeave; a[20] = s.MaSway; a[21] = s.MaRoll; a[22] = s.MaYaw; a[23] = s.MaPitch; a[24] = s.MaSwayRoll;
            a[25] = s.OmegaMax; a[26] = s.Delta; a[27] = s.HelmI;
        }

        bool StateFinite()
        {
            var s = St;
            return IsFinite(s.U) && IsFinite(s.W) && IsFinite(s.Yc) && IsFinite(s.Vy) && IsFinite(s.Th) && IsFinite(s.Q) && IsFinite(s.Ph)
                && IsFinite(s.P) && IsFinite(s.R) && IsFinite(s.Psi) && IsFinite(s.Px) && IsFinite(s.Pz) && IsFinite(s.Flap) && IsFinite(s.FlapI)
                && IsFinite(s.MaHeave) && IsFinite(s.MaRoll) && IsFinite(s.MaPitch) && IsFinite(s.Delta)
                && Math.Abs(s.U) < 200 && Math.Abs(s.Vy) < 100 && Math.Abs(s.P) < 60 && Math.Abs(s.Q) < 60 && Math.Abs(s.R) < 60;
        }

        /// <summary>Back to the last good state with the rotation and heave rates zeroed (the usual source of a blow-up), filters reset.</summary>
        void Restore()
        {
            var s = St; var a = _snap;
            s.T = a[0]; s.U = a[1]; s.W = a[2]; s.Yc = a[3]; s.Vy = 0; s.Th = a[5]; s.Q = 0; s.Ph = a[7]; s.P = 0; s.R = 0;
            s.Psi = a[10]; s.Px = a[11]; s.Pz = a[12]; s.Flap = a[13]; s.FlapI = 0; s.FlapRoll = a[15]; s.Elev = a[16]; s.RollI = 0;
            s.MaSurge = a[18]; s.MaHeave = a[19]; s.MaSway = a[20]; s.MaRoll = a[21]; s.MaYaw = a[22]; s.MaPitch = a[23]; s.MaSwayRoll = a[24];
            s.OmegaMax = a[25]; s.Delta = a[26]; s.HelmI = 0;
            if (!IsFinite(s.U)) s.U = 0; if (!IsFinite(s.W)) s.W = 0; if (!IsFinite(s.Th)) s.Th = 0; if (!IsFinite(s.Ph)) s.Ph = 0;
            if (!IsFinite(s.Yc)) s.Yc = 0; if (!IsFinite(s.Psi)) s.Psi = 0; if (!IsFinite(s.Px)) s.Px = 0; if (!IsFinite(s.Pz)) s.Pz = 0;
            if (!IsFinite(s.Flap)) s.Flap = 0; if (!IsFinite(s.Delta)) s.Delta = 0;
            if (!IsFinite(s.MaHeave) || !IsFinite(s.MaRoll) || !IsFinite(s.MaPitch)) s.MaSurge = s.MaHeave = s.MaSway = s.MaRoll = s.MaYaw = s.MaPitch = s.MaSwayRoll = 0;
            if (!IsFinite(s.OmegaMax)) s.OmegaMax = 0;
            ResetLiftLag();
            Events.Push(SimEventKind.NumericFault, s.T, s.Px, s.Yc, s.Pz, 0);
        }
    }
}
