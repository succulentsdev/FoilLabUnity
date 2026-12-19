// FoilSim.Aero.cs — PhysicsModel.Realism sails (Phase 4 of PHYSICS_REFACTOR_PLAN.md). Each sail is a triangle from its foot to
// its head (the class CE sits at its centroid), cut into three height bands. Every band sees its own apparent wind: the true
// wind sheared with height above the water (power law, TWS quoted at 10 m), plus the band's own motion (V_CG + ω × r, so roll,
// pitch and yaw rates all pump the rig). The flow is resolved in the heeled sail plane (tan β_eff = tan β·cos φ, Kerwin)
// instead of scaling the force by cos φ. Lift builds with a first-order lag of a few chord-lengths of travel (a big soft sail
// answers a gust in ~1 s, a wing in ~0.1 s; half the change is immediate, as Wagner's function has it) and a stalled band only reattaches ~2° below the stall angle. Past the class's
// heel target a soft rig flattens and twists off its head. The CE is wherever the band forces put it; CeAftX is not used.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        const int NBand = 3;
        // a triangle (foot at t = 0, head at t = 1) cut into equal-height bands: area share and centroid height of each
        static readonly double[] BandArea = { 5.0 / 9, 3.0 / 9, 1.0 / 9 };
        static readonly double[] BandT = BandCentroids();
        readonly double[] _clLag = new double[2 * NBand];
        readonly double[] _fill = new double[2 * NBand];   // sail-fill lag state (RealismParams.SailFillTau)
        readonly bool[] _stall = new bool[2 * NBand];
        readonly double[] _aoaBand = new double[2 * NBand];   // last angle of attack per band, for the telltales (TelltaleMath)
        readonly double[] _lsPrev = new double[2];
        bool _aeroValid;
        double _awaCg, _twX, _twZ, _twsRef, _etaMean, _flat, _ceMoment, _ceForce, _ceXM, _ceXF;
        double _gzM, _clrM, _clrF; bool _rudStall;   // HUD diagnostics (hull righting moment, lateral-resistance centre, rudder stall)

        static double[] BandCentroids()
        {
            var t = new double[NBand];
            for (int k = 0; k < NBand; k++)
            {
                double a = (double)k / NBand, b = (k + 1.0) / NBand;
                double m1 = (b * b / 2 - b * b * b / 3) - (a * a / 2 - a * a * a / 3);   // ∫ t(1 − t) dt
                double m0 = (b - b * b / 2) - (a - a * a / 2);                           // ∫ (1 − t) dt
                t[k] = m1 / m0;
            }
            return t;
        }

        void ResetAero() { _aeroValid = false; Array.Clear(_fill, 0, _fill.Length); Array.Clear(_clLag, 0, _clLag.Length); Array.Clear(_stall, 0, _stall.Length); }

        /// <summary>Per-step wind set-up for the banded sails: true-wind direction, the reference speed and the sea level.</summary>
        void BeginAero(double tws, double twaS, double heelLee, double awaAbs)
        {
            _awaCg = awaAbs;
            _twsRef = tws; _twX = Math.Cos(twaS); _twZ = Math.Sin(twaS);
            double e = 0; for (int i = 0; i < _nSt; i++) e += _eta[i];
            _etaMean = _nSt > 0 ? e / _nSt : 0;
            _flat = Boat.Rig.Trim == SailTrim.Sheet ? Boat.Realism.FlatK * Clamp((heelLee - Boat.Hydro.AutoEaseStartDeg) / 15, 0, 1) : 0;
            _ceMoment = 0; _ceForce = 0; _ceXM = 0; _ceXF = 0;
        }

        void SailForceRealism(int slot, double dt, double sheetAng, double area, V3 ce, double headY, double ls, double twistK, double wingDp, SailPolar SP)
        {
            var st = St; var R = Boat.Realism;
            if (!_aeroValid) _lsPrev[slot] = ls;
            double footY = Math.Max(Boat.Rig.MastBaseY, (3 * ce.y - headY) / 2), span = Math.Max(0.1, headY - footY);
            double chord = area / span;   // mean chord of the triangle
            double cph = Math.Cos(st.Ph), sph = Math.Sin(st.Ph);
            // the trimmers twist the sail to the steady (shear) twist of the apparent wind, judged at the middle band
            double awaMid = SteadyAwa(ce, footY, span, 1, twistK, cph);
            // an AWA-trimmed rig (wings, foilers) is trimmed to the angle its own middle band sees, not the wind at the CG
            if (Boat.Rig.Trim == SailTrim.Awa && ls == _lee) sheetAng = Clamp(sheetAng + (-ls * awaMid - _awaCg), 2 * D2R, 82 * D2R);
            for (int k = 0; k < NBand; k++)
            {
                var pL = ToLevel(new V3(ce.x + R.RigLeadX, (footY + span * BandT[k]) * twistK, ce.z));
                var r = pL - _cgPos;
                var vRot = V3.Cross(_omega, r) * R.RotWindK;
                double hgt = Math.Max(0.3, pL.y - _etaMean);
                double tw = _twsRef * Math.Pow(hgt / 10, R.ShearAlpha);
                double fx = tw * _twX + st.U + _cu + vRot.x, fz = tw * _twZ + st.W + _cw + vRot.z, fy = st.Vy + vRot.y;
                double fn = fz * cph - fy * sph;                       // crossflow in the heeled sail plane
                double aws = Math.Max(1e-6, Hypot(fx, fn)), awaS = Math.Atan2(fn, fx);
                double dTw = -ls * (SteadyAwa(ce, footY, span, k, twistK, cph) - awaMid);
                double aoa = -ls * awaS - sheetAng - Clamp(R.TwistMatch * dTw, -R.TwistMaxDeg * D2R, R.TwistMaxDeg * D2R);
                double CL, CD;
                int j = slot * NBand + k;
                _aoaBand[j] = aoa;
                if (aoa > -0.1 || ls == _lee)
                {
                    SailCoeffs(aoa, SP, out CL, out CD, out _);
                    CL *= R.SailClK; CD += SP.KInduced * CL * CL * (1 - 1 / (R.SailClK * R.SailClK));   // VPP-level lift, its induced drag
                    double ap = SP.AlphaPeak;
                    if (aoa > ap) _stall[j] = true; else if (aoa < ap - R.StallHystDeg * D2R) _stall[j] = false;
                    if (_stall[j] && aoa <= ap) { CL = Math.Min(CL, R.StallClK * R.SailClK * SP.ClMax); CD += 0.05; }   // still separated
                }
                else
                {
                    double a = Math.Min(-aoa, Math.PI / 2), sa = Math.Sin(a);
                    CL = -1.2 * sa * Math.Cos(a); CD = SP.Cd0 + 1.2 * (sa * sa);   // backed: flat plate
                    _stall[j] = false;
                }
                if (R.DownwindFullK > 0 && ls == _lee)
                {   // off the wind the crew make the main full and deep (mast rotated right round, outhaul and downhaul off): more
                    // lift and more drag together, from DownwindFromDeg of apparent wind (a beam reach at speed stays below it)
                    double t = Clamp((_awaCg * R2D - R.DownwindFromDeg) / R.DownwindSpanDeg, 0, 1), w = t * t * (3 - 2 * t);
                    CL *= 1 + R.DownwindFullK * w; CD *= 1 + R.DownwindFullK * w;
                }
                // flattening / head twist past the heel target: the upper bands give up their lift first
                double fk = Math.Max(0, 1 - _flat * k);
                CL *= fk; CD *= 1 - 0.5 * _flat * k / (NBand - 1.0);
                // lift lag (Wagner): half of a change in angle acts at once, the circulation brings the rest over a few chord-lengths
                if (!_aeroValid || dt <= 0 || ls != _lsPrev[slot] || CL < 0) _clLag[j] = CL;   // a sail that has just filled on its new side starts fresh
                else _clLag[j] += (CL - _clLag[j]) * (1 - Math.Exp(-dt * aws / (R.LiftLagChords * chord)));
                CL = 0.5 * (CL + _clLag[j]);
                if (R.SailFillTau > 0)
                {   // sail fill: the circulation around a sail that starts empty or has just crossed builds over SailFillTau, not at once
                    if (!_aeroValid) _fill[j] = R.SailFillStart * Math.Max(CL, 0);   // a fresh start: the sails begin part-full
                    else if (ls != _lsPrev[slot]) _fill[j] = 0.3 * Math.Max(CL, 0);
                    else if (dt > 0) _fill[j] += (CL - _fill[j]) * (1 - Math.Exp(-dt / R.SailFillTau));
                    CL += R.SailFillWeight * (_fill[j] - CL);   // the rest of the change builds over SailFillTau (weight 0.5: half acts at once, as the Wagner lag above)
                }
                double q = 0.5 * RHO_AIR * aws * aws, ab = area * BandArea[k] * wingDp;
                double L = q * ab * CL, D = q * ab * CD * (Boat.Rig.CdK ?? 1);
                double wx = -fx / aws, wn = -fn / aws;
                double px = ls * wn, pn = -ls * wx;
                double Fx = D * wx + L * px, Fn = D * wn + L * pn;
                _drive += Fx; _sideF += Fn * cph * _lee;
                ApplyAt(pL, new V3(Fx, -Fn * sph, Fn * cph));
                double fm = Hypot(Fx, Fn); _ceMoment += fm * (pL.y - _etaMean); _ceForce += fm;
                double fs = Fn * cph; _ceXM += fs * (pL.x - _cgPos.x); _ceXF += fs;
            }
            _lsPrev[slot] = ls;
        }

        /// <summary>Apparent-wind angle of band k from the sheared true wind and the boat's own speed only (no rotation).</summary>
        double SteadyAwa(V3 ce, double footY, double span, int k, double twistK, double cph)
        {
            var pL = ToLevel(new V3(ce.x + Boat.Realism.RigLeadX, (footY + span * BandT[k]) * twistK, ce.z));
            double tw = _twsRef * Math.Pow(Math.Max(0.3, pL.y - _etaMean) / 10, Boat.Realism.ShearAlpha);
            return Math.Atan2((tw * _twZ + St.W + _cw) * cph, tw * _twX + St.U + _cu);
        }

        void EndAero() { _aeroValid = true; }
    }
}
