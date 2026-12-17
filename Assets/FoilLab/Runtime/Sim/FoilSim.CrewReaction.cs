// FoilSim.CrewReaction.cs — the crew's reaction on the boat. A crew member (the player's St.Crew, the ghost skipper's St.Ghost)
// is a point mass that moves across the boat by easing its boat-frame position; without this file that move shoves nothing.
//
// How a crew move is treated: the state (U, W, Vy, P, Q) is the hull's, the hull origin stays put when the crew moves
// (StepCore re-derives Yc / CgB around a fixed origin), and the crew mass only enters through the CG and the inertia. So
// the sim neither recoils the hull (no momentum of the hull-crew pair is exchanged) nor feels the crew's angular momentum.
// Adding the crew's reaction −m·a_rel at the crew's position is exactly what restores that exchange, and it does not
// double count because nothing else moves the hull when the crew does: the force gives the hull the recoil velocity (the
// water then resists it through hull drag, added mass and buoyancy like any other push), and its moment about the CG is
// d/dt of the crew's angular momentum about the CG. The sum is internal to boat + crew: it is applied with the weight of the
// pair (translation scaled by M/(M−m), because the recoiling body is the boat without that crew member, not the whole system).
// Only the dynamic part is added: the crew's weight and its static CG offset are already in the model.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        public const double CrewReactTau = 0.06;      // s, filter on the crew's velocity and again on its acceleration (second difference of a smoothed track)
        public const double CrewReactCapG = 1.5;      // × body weight: the hardest a person can push off the boat
        public const double CrewReactAccMax = 40;     // m/s², guard on the filtered acceleration
        public const double CrewReactTeleport = 0.5;  // m in one step: a jump, not a move
        public const int CrewReactWarm = 3;           // steps after a reset with no reaction

        struct CrewTrack
        {
            public V3 p, v, a; public int warm;
            public V3 f;                               // force on the hull, boat frame (zero while warming)
        }
        CrewTrack _ctP, _ctG;
        double _ctCrewKg = double.NaN;
        double _crFx, _crFy, _crFz;                   // total crew reaction on the hull, N, boat frame (telemetry)

        void ResetCrewReaction()
        {
            _ctP = new CrewTrack { warm = CrewReactWarm }; _ctG = new CrewTrack { warm = CrewReactWarm };
            _ctCrewKg = Boat.Mass.Crew;
            _crFx = _crFy = _crFz = 0;
        }

        /// <summary>One crew member: filtered boat-frame acceleration of the point mass at c, and the reaction −K·m·a on the hull.</summary>
        void TrackCrew(ref CrewTrack t, CrewPos c, double mass, double dt)
        {
            var pn = new V3(c.x, c.y, c.z);
            t.f = V3.Zero;
            var d = pn - t.p;
            if (t.warm > 0 || d.x * d.x + d.y * d.y + d.z * d.z > CrewReactTeleport * CrewReactTeleport)
            {
                if (t.warm > 0) t.warm--;
                t.p = pn; t.v = V3.Zero; t.a = V3.Zero;
                return;
            }
            double k = 1 - Math.Exp(-dt / CrewReactTau);
            V3 vRaw = d * (1 / dt);
            V3 vNew = t.v + (vRaw - t.v) * k;
            V3 aRaw = (vNew - t.v) * (1 / dt);
            V3 aNew = t.a + (aRaw - t.a) * k;
            double al = Math.Sqrt(aNew.x * aNew.x + aNew.y * aNew.y + aNew.z * aNew.z);
            if (al > CrewReactAccMax) aNew = aNew * (CrewReactAccMax / al);
            t.p = pn; t.v = vNew; t.a = aNew;
            if (!(mass > 0)) return;
            V3 f = aNew * (-Boat.Crew.ReactionK * mass);
            double fm = Math.Sqrt(f.x * f.x + f.y * f.y + f.z * f.z), cap = CrewReactCapG * mass * G;
            if (fm > cap) f = f * (cap / fm);
            t.f = f;
        }

        /// <summary>Per step, after St.Crew / St.Ghost have moved. Computes the reaction forces (boat frame); ApplyCrewReaction adds them.</summary>
        void StepCrewReaction(double dt)
        {
            _crFx = _crFy = _crFz = 0;
            if (!(Boat.Crew.ReactionK > 0) || !(dt > 0))
            {
                if (_ctP.warm < CrewReactWarm) { _ctP.warm = CrewReactWarm; _ctG.warm = CrewReactWarm; }
                _ctP.f = _ctG.f = V3.Zero; _ctP.p = _ctG.p = V3.Zero;
                return;
            }
            if (Math.Abs(Boat.Mass.Crew - _ctCrewKg) > 1e-6) ResetCrewReaction();
            TrackCrew(ref _ctP, St.Crew, Boat.Mass.Crew, dt);
            if (Boat.Mass.Ghost > 1e-6) TrackCrew(ref _ctG, St.Ghost, Boat.Mass.Ghost, dt); else { _ctG.f = V3.Zero; _ctG.warm = CrewReactWarm; }
        }

        void ApplyCrewReaction()
        {
            if (!(Boat.Crew.ReactionK > 0)) return;
            double M = Boat.Mass.Total;
            AddCrewReaction(_ctP, St.Crew, Boat.Mass.Crew, M);
            if (Boat.Mass.Ghost > 1e-6) AddCrewReaction(_ctG, St.Ghost, Boat.Mass.Ghost, M);
        }

        void AddCrewReaction(in CrewTrack t, CrewPos c, double mass, double M)
        {
            if (t.f.x == 0 && t.f.y == 0 && t.f.z == 0) return;
            V3 fL = V3.Rot(t.f, _cth, _sth, _cph, _sph);
            ApplyAt(ToLevel(new V3(c.x, c.y, c.z)), fL);                                  // force and its moment about the CG
            double rec = Clamp(M / Math.Max(M - mass, 1e-6), 1, 1.5) - 1;                  // the recoiling mass excludes this crew member
            _F = _F + fL * rec;
            _crFx += t.f.x; _crFy += t.f.y; _crFz += t.f.z;
        }
    }
}
