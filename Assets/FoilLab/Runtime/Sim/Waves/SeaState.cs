// SeaState.cs — the three sea states (Lake, Bay, Open Ocean) as pure data. A SeaStateParams says which wave bands a sea has
// (local wind sea, remote swell, normal-only detail), the wavelength range each band's slots span, the swell's height, period
// and heading, and the directional spread. The amplitudes are not here: SeaField integrates them from the spectra for the
// live wind speed, fetch and depth (SeaConditions), so wind, fetch and depth drive every regime.
//
//   Lake   fetch-limited JONSWAP chop only, λ 1.5–18 m, narrow-ish spread, capillary detail (cat's-paws in the shader)
//   Bay    bimodal: a refracted swell (λ 20–60 m) at an angle to the wind chop (λ 2–15 m); shoals on the bay's depth
//   Ocean  fully developed JONSWAP / Pierson-Moskowitz wind sea (λ 3–150 m, wide spread) plus a long swell (λ 60–260 m)
//
// Slot wavelengths are fixed per regime (geometric between the band limits), so a change of wind only changes amplitudes and
// never makes the waves jump. Pure C#, no UnityEngine.
using System;

namespace FoilLab.Sim
{
    public enum SeaRegime { Lake = 0, Bay = 1, Ocean = 2 }

    public struct SeaStateParams
    {
        public SeaRegime Regime;

        /// <summary>Local wind sea: slot count, wavelength range (m), JONSWAP peak enhancement, ± directional spread (deg).</summary>
        public int WindSlots;
        public double WindLamMin, WindLamMax, WindGamma, WindSpreadDeg;

        /// <summary>Remote swell (0 slots = none): wavelength range (m), significant height (m), peak period (s), peak
        /// enhancement, ± spread (deg), and its heading as an angle from the wind's (deg) unless SwellTowardRad is set.</summary>
        public int SwellSlots;
        public double SwellLamMin, SwellLamMax, SwellHs, SwellTp, SwellGamma, SwellSpreadDeg, SwellAngleFromWindDeg;
        /// <summary>World angle (atan2(z, x), web frame) the swell travels toward; NaN = follow the wind at SwellAngleFromWindDeg.</summary>
        public double SwellTowardRad;

        /// <summary>Normal-only detail (capillary ripples and short chop the mesh cannot carry): never displaces the surface, so it
        /// cannot open a gap between the drawn and the ridden waterline. DetailMinWindMs keeps light-air ripples alive.</summary>
        public int DetailSlots;
        public double DetailLamMin, DetailLamMax, DetailMinWindMs;

        /// <summary>Horizontal (Gerstner) amplitude over vertical (1 = trochoidal), and the cap on Σ k·ha over the displaced slots
        /// (kept under 1 so the surface never folds; SeaField's Newton inversion stays well conditioned at 0.8).</summary>
        public double Choppiness, MaxKH;
        /// <summary>Secondary cross-swell: one mid-band swell slot turned this far (deg) off the swell heading, carrying this
        /// fraction of its band energy (the rest of the swell is scaled up so SwellHs holds). 0 = none.</summary>
        public double CrossSwellDeg, CrossSwellEnergy;
        /// <summary>Wave groups: amplitude of each of the two envelope terms per band (the band's amplitude varies by up to
        /// ±2·GroupAmp over 80–250 m patches, so crests are finite). 0 = infinite straight crests.</summary>
        public double GroupAmp;
        /// <summary>Fraction of WindSpreadDeg kept at the wind sea's spectral peak (the spread opens to the full value 2.5x off the
        /// peak). Real seas keep ~0.5-0.7 there; 0.35 (the old value) runs the dominant waves as parallel rows. 0 = the old 0.35.</summary>
        public double PeakSpreadFrac;
        /// <summary>Wind-sea height multiplier on the growth law, independent of the swell (0 = 1). Sizes the chop without
        /// touching the wind that drives the micro detail.</summary>
        public double WindSeaScale;

        public int Displaced => WindSlots + SwellSlots;
        public int Total => WindSlots + SwellSlots + DetailSlots;

        public static SeaStateParams Lake() => new SeaStateParams
        {
            Regime = SeaRegime.Lake,
            WindSlots = 18, WindLamMin = 1.5, WindLamMax = 18, WindGamma = 3.3, WindSpreadDeg = 40,
            SwellSlots = 0, SwellTowardRad = double.NaN,
            DetailSlots = 8, DetailLamMin = 0.08, DetailLamMax = 1.4, DetailMinWindMs = 1.2,
            Choppiness = 1.2, MaxKH = 0.8, GroupAmp = 0.17, PeakSpreadFrac = 0.6, WindSeaScale = 1,
        };

        public static SeaStateParams Bay() => new SeaStateParams
        {
            Regime = SeaRegime.Bay,
            WindSlots = 16, WindLamMin = 2, WindLamMax = 15, WindGamma = 3.3, WindSpreadDeg = 42,
            SwellSlots = 6, SwellLamMin = 20, SwellLamMax = 60, SwellHs = 0.5, SwellTp = 5.2, SwellGamma = 5, SwellSpreadDeg = 14,
            SwellAngleFromWindDeg = 55, SwellTowardRad = double.NaN,
            DetailSlots = 8, DetailLamMin = 0.1, DetailLamMax = 1.8, DetailMinWindMs = 1.5,
            Choppiness = 1.2, MaxKH = 0.8, CrossSwellDeg = 32, CrossSwellEnergy = 0.45, GroupAmp = 0.17, PeakSpreadFrac = 0.6, WindSeaScale = 1,
        };

        public static SeaStateParams Ocean() => new SeaStateParams
        {
            Regime = SeaRegime.Ocean,
            WindSlots = 18, WindLamMin = 3, WindLamMax = 150, WindGamma = 2, WindSpreadDeg = 45,
            SwellSlots = 6, SwellLamMin = 60, SwellLamMax = 260, SwellHs = 1.6, SwellTp = 11, SwellGamma = 4, SwellSpreadDeg = 15,
            SwellAngleFromWindDeg = 25, SwellTowardRad = double.NaN,
            DetailSlots = 8, DetailLamMin = 0.15, DetailLamMax = 2.6, DetailMinWindMs = 2,
            Choppiness = 1.2, MaxKH = 0.8, CrossSwellDeg = 40, CrossSwellEnergy = 0.4, GroupAmp = 0.17, PeakSpreadFrac = 0.6, WindSeaScale = 1,
        };

        public static SeaStateParams For(SeaRegime r) => r == SeaRegime.Bay ? Bay() : r == SeaRegime.Ocean ? Ocean() : Lake();

        /// <summary>Clamp the slot counts to what SeaField and the shader hold, and every range to sane values.</summary>
        public SeaStateParams Sanitized()
        {
            var p = this;
            p.SwellSlots = Math.Max(0, Math.Min(p.SwellSlots, SeaField.MaxSwell));
            p.WindSlots = Math.Max(2, Math.Min(p.WindSlots, SeaField.MaxDisplaced - p.SwellSlots));
            p.DetailSlots = Math.Max(0, Math.Min(p.DetailSlots, SeaField.MaxSlots - p.WindSlots - p.SwellSlots));
            p.WindLamMin = Math.Max(0.5, Num(p.WindLamMin, 1.5)); p.WindLamMax = Math.Max(p.WindLamMin * 1.01, Num(p.WindLamMax, 18));
            p.SwellLamMin = Math.Max(1, Num(p.SwellLamMin, 20)); p.SwellLamMax = Math.Max(p.SwellLamMin * 1.01, Num(p.SwellLamMax, 60));
            p.DetailLamMin = Math.Max(0.02, Num(p.DetailLamMin, 0.1)); p.DetailLamMax = Math.Max(p.DetailLamMin * 1.01, Num(p.DetailLamMax, 1.4));
            p.SwellHs = Math.Max(0, Num(p.SwellHs, 0)); p.SwellTp = Math.Max(1, Num(p.SwellTp, 8));
            p.WindGamma = Math.Max(1, Num(p.WindGamma, 3.3)); p.SwellGamma = Math.Max(1, Num(p.SwellGamma, 3.3));
            p.Choppiness = SimMath.Clamp(Num(p.Choppiness, 0.9), 0, 1.5); p.MaxKH = SimMath.Clamp(Num(p.MaxKH, 0.7), 0.05, 0.95);
            p.CrossSwellDeg = SimMath.Clamp(Num(p.CrossSwellDeg, 0), -90, 90); p.CrossSwellEnergy = SimMath.Clamp(Num(p.CrossSwellEnergy, 0), 0, 1);
            p.GroupAmp = SimMath.Clamp(Num(p.GroupAmp, 0), 0, 0.3);
            p.DetailMinWindMs = Math.Max(0, Num(p.DetailMinWindMs, 0));
            p.PeakSpreadFrac = p.PeakSpreadFrac > 0 ? SimMath.Clamp(Num(p.PeakSpreadFrac, 0.35), 0.1, 1) : 0.35;
            p.WindSeaScale = p.WindSeaScale > 0 ? SimMath.Clamp(Num(p.WindSeaScale, 1), 0.05, 3) : 1;
            return p;
        }

        /// <summary>Deep-water peak period (s) of a wave of this length (m): T = sqrt(2πλ/g).</summary>
        public static double TpFromWavelength(double lam) => Math.Sqrt(2 * Math.PI * Math.Max(1, lam) / SimMath.G);

        /// <summary>A copy with a remote swell of significant height hs (m) peaking at wavelengthM, heading angleFromWindDeg off
        /// the wind. Adds a 6-slot swell band when the regime had none (taken from the wind sea's slots, so the totals still fit).
        /// hs &lt;= 0 removes the swell's energy but keeps the layout.</summary>
        public SeaStateParams WithSwell(double hs, double wavelengthM, double angleFromWindDeg)
        {
            var p = this;
            double lam = SimMath.Clamp(Num(wavelengthM, 60), 8, 400);
            p.SwellHs = Math.Max(0, Num(hs, 0));
            p.SwellTp = TpFromWavelength(lam);
            p.SwellLamMin = lam * 0.5; p.SwellLamMax = lam * 1.9;
            p.SwellAngleFromWindDeg = Num(angleFromWindDeg, 0);
            p.SwellTowardRad = double.NaN;
            if (p.SwellGamma < 1) p.SwellGamma = 4;
            if (p.SwellSpreadDeg <= 0) p.SwellSpreadDeg = 15;
            if (p.SwellSlots == 0 && p.SwellHs > 0)
            {
                p.SwellSlots = 6;
                p.WindSlots = Math.Min(p.WindSlots, SeaField.MaxDisplaced - p.SwellSlots);
            }
            // the wind sea must stay shorter than the swell band, or the two would double count the same wavelengths
            if (p.SwellSlots > 0 && p.WindLamMax > p.SwellLamMin) p.WindLamMax = Math.Max(p.WindLamMin * 1.5, p.SwellLamMin);
            return p;
        }

        static double Num(double v, double fallback) => double.IsNaN(v) || double.IsInfinity(v) ? fallback : v;
    }
}
