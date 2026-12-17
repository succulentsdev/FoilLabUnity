// FoilSim.Hull.cs — PhysicsModel.Realism hull (Phase 3 of PHYSICS_REFACTOR_PLAN.md): station-section hydrostatics and hull
// resistance. Each hull is cut into Stations slices; each slice's section (keel rocker, sheer, V/U/flat shape, flare, bow and
// transom taper) is clipped at Reset against a waterline at every heel 0–180° and every immersion, giving immersed area,
// centroid, wetted girth and waterline breadth. Per step one wave sample per station gives the slice's immersion; buoyancy
// acts at the true centroid (so form stability, the GZ peak and the angle of vanishing stability come from the shape and the
// CG), surfing is the sea's pressure gradient on each slice (both axes, fading with depth), with reserve buoyancy up to the
// deck and deck-wash drag beyond it. Friction is
// ITTC-57 on the wetted surface; wave-making is a residuary wall in Froude number scaled by slenderness. The section beam is
// scaled so each class floats exactly at its RestDraft. Tables are built once; the step allocates nothing.
using System;
using static FoilLab.Sim.SimMath;

namespace FoilLab.Sim
{
    public sealed partial class FoilSim
    {
        const int NPhi = 37, NDraft = 25, NVert = 11;   // heel 0–180° in 5° steps; immersion samples; heights per section side
        const double NuWater = 1.1e-6;                  // m²/s, kinematic viscosity (fresh, ~15 °C)

        int _nSt, _nHulls;
        double[] _stX = Array.Empty<double>(), _stU = Array.Empty<double>(), _stY0 = Array.Empty<double>(), _stDs = Array.Empty<double>(), _stB = Array.Empty<double>(), _stKeel = Array.Empty<double>();
        double[] _tA = Array.Empty<double>(), _tCy = Array.Empty<double>(), _tCz = Array.Empty<double>(), _tG = Array.Empty<double>();
        double[] _tPmin = Array.Empty<double>(), _tPmax = Array.Empty<double>();
        double[] _eta = Array.Empty<double>(), _etaW = Array.Empty<double>(), _kxL = Array.Empty<double>(), _kd = Array.Empty<double>();
        Contact[] _contactsR = Array.Empty<Contact>();
        double _wetRest = 1, _gMax, _latDmp, _hullScale, _canoeDepth, _stShift;
        double _residDrag, _fricDrag, _bowImm, _sternImm, _wetLen;
        double _buoyDesign;                                               // design buoyancy per hull, N (the load _gMax is set for)
        readonly double[] _buoyH = new double[2], _buoyHz = new double[2];   // per hull, this step: buoyancy, N; Σ buoyancy·z (level frame)
        double[] _hpEnv = Array.Empty<double>();                          // HullPlaneLiftK: per station, running max of ρπT²/2 from the bow aft (n + 1 entries)
        readonly double[] _hpSide = new double[2];                         // HullPlaneLiftK, per hull: lateral (boat z) force of its plane, N
        /// <summary>Lateral force of one hull's distributed lateral plane this step (HullPlaneLiftK; boat z, N; 0 when the class has none). Hull 0 is the port one.</summary>
        public double HullPlaneSideForce(int hull) => _hpSide[hull & 1];
        double _hpMx;
        /// <summary>Centre of the distributed lateral plane's force, m forward of the CG (HullPlaneLiftK classes; 0 with no force).</summary>
        public double HullPlaneClrX => Math.Abs(_hpSide[0] + _hpSide[1]) > 1 ? _hpMx / (_hpSide[0] + _hpSide[1]) : 0;
        readonly double[] _hlLift = new double[2], _hlWet = new double[2];   // HullPlaneLiftK, per hull: vertical part of the lateral force, N; ρ-free wetted plane area T·dx, m² (feed Out.LiftSide / WetSide)
        bool _hullBuiltSmallCat;
        HullWaterline _hullModel;   // Realism.HullFromModel: the sections are the boat model's own (HullWaterlines), not the section law
        double _hullBuiltRestDraft = double.NaN, _hullBuiltHalfBeam = double.NaN, _hullBuiltDesignMass = double.NaN;
        // clipping scratch (Reset only)
        readonly double[] _vy = new double[2 * NVert + 2], _vz = new double[2 * NVert + 2], _oy = new double[4 * NVert + 8], _oz = new double[4 * NVert + 8];
        int _nv;

        // ---------------------------------------------------------------- set-up
        void BuildHull()
        {
            var h = Boat.Hull; var R = Boat.Realism;
            _nSt = Math.Max(3, R.Stations);
            _nHulls = h.SpringPointsZ == null ? 2 : 1;
            ResetHullPressure(_nSt * _nHulls);
            int n = _nSt;
            if (_stX.Length != n)
            {
                _stX = new double[n]; _stU = new double[n]; _stY0 = new double[n]; _stDs = new double[n]; _stB = new double[n]; _stKeel = new double[n];
                _eta = new double[n]; _etaW = new double[n]; _kxL = new double[n]; _kd = new double[n];
                _tA = new double[n * NPhi * NDraft]; _tCy = new double[_tA.Length]; _tCz = new double[_tA.Length]; _tG = new double[_tA.Length];
                _tPmin = new double[n * NPhi]; _tPmax = new double[n * NPhi];
            }
            if (_contactsR.Length != n * _nHulls) _contactsR = new Contact[n * _nHulls];
            if (_hpEnv.Length != n + 1) _hpEnv = new double[n + 1];
            double halfBeam = R.HalfBeam ?? (_nHulls == 2 ? 0.06 * h.Length : 0.45 * h.BeamOverall);
            _hullScale = halfBeam;
            double need = (R.DesignMass ?? Boat.Mass.Total) / RHO_WATER;
            _hullModel = R.HullFromModel ? HullWaterlines.Find(Boat.Id, false) : null;
            if (_hullModel != null)
            {
                // the drawn hull as it is: its keel line, sections, bow and transom where the model has them. Not scaled to a
                // draft nor slid under the CG: she floats where her volume puts her and trims to where the crew sits.
                _hullScale = 1; _canoeDepth = 0; _stShift = 0;
                SetStations(0);
            }
            else if (R.UseNaturalHullGeometry)
            {
                _canoeDepth = 0; _stShift = 0;
                SetStations(0);
                double vol = UprightVolume();
                if (vol > 1e-6) _hullScale *= need / vol;
            }
            else
            {
                // canoe-body depth below the keel line (deepest midships) so that, at the real beam, she floats at RestDraft
                double lo = -0.8 * R.RestDraft, hi = Math.Max(0.5, 4 * R.RestDraft);
                SetStations(lo);
                if (UprightVolume() > need) { SetStations(lo); _hullScale *= need / UprightVolume(); _canoeDepth = lo; }   // already too full: narrow her
                else
                {
                    SetStations(hi);
                    if (UprightVolume() < need) { _hullScale *= need / UprightVolume(); _canoeDepth = hi; }        // cannot get deep enough: widen
                    else
                    {
                        for (int it = 0; it < 40; it++) { double mid = (lo + hi) / 2; SetStations(mid); if (UprightVolume() < need) lo = mid; else hi = mid; }
                        _canoeDepth = (lo + hi) / 2;
                    }
                }
                SetStations(_canoeDepth);
                // slide the hull fore/aft so the centre of buoyancy sits under the CG at rest (she floats at her drawn trim)
                _stShift = 0;
                for (int it = 0; it < 3; it++)
                {
                    double lcb = UprightLcb();
                    _stShift = Clamp(_stShift + (St.CgB.x - lcb), -0.12 * h.Length, 0.12 * h.Length);
                    SetStations(_canoeDepth);
                }
            }
            BuildTables();
            RestVolume(out double girth);
            _wetRest = Math.Max(1e-3, girth);
            double volHull = need / _nHulls, sr = h.Length / Math.Pow(volHull, 1.0 / 3);
            // residuary hump height: fuller (low L/∇^⅓) and beamier (high B/L, Michell's B²) hulls make bigger waves
            double bwlMax = 0;
            for (int i = 0; i < _nSt; i++) { Lookup(i, 0, R.RestDraft - _stY0[i], out _, out _, out _, out _, out double bw, out _); bwlMax = Math.Max(bwlMax, bw); }
            _gMax = 0.25 * Math.Pow(5 / sr, 1.5) * Clamp(bwlMax / h.Length / 0.25, 0.05, 2);
            _buoyDesign = need * RHO_WATER * G / _nHulls;   // the load _gMax is set for
            int nLegacy = h.SpringPointsX.Length * (h.SpringPointsZ != null ? h.SpringPointsZ.Length : 2);
            _latDmp = Boat.Hydro.BuoyDamp * nLegacy / (double)(n * _nHulls);
            _hullBuiltSmallCat = R.SmallCatRealistic;
            _hullBuiltRestDraft = R.RestDraft;
            _hullBuiltHalfBeam = halfBeam;
            _hullBuiltDesignMass = R.DesignMass ?? double.NaN;
        }

        void SetStations(double canoe)
        {
            var h = Boat.Hull; var R = Boat.Realism; int n = _nSt;
            if (_hullModel != null) { SetModelStations(); return; }
            for (int i = 0; i < n; i++)
            {
                double u = -1 + (2.0 * i + 1) / n;
                _stU[i] = u; _stX[i] = u * h.HalfLength + _stShift;
                _stKeel[i] = KeelY(_stX[i]) * R.RockerK;
                _stY0[i] = _stKeel[i] - canoe * (1 - u * u);
                _stDs[i] = Math.Max(0.1 * h.Depth, h.Depth * (1 + 0.25 * u * u) - _stY0[i]);
                double uk = Math.Pow(Math.Abs(u), R.BreadthPow);
                _stB[i] = u > 0 ? 1 - uk : 1 - (1 - R.TransomK) * uk;   // unit half-breadth profile
            }
        }

        /// <summary>Stations spread evenly over the model hull; keel = the model's bottom, depth = up to its sheer; _stB the
        /// station's widest half-breadth (with _hullScale 1, as the transom and deck-wash terms read it).</summary>
        void SetModelStations()
        {
            var w = _hullModel; int n = _nSt;
            double mid = 0.5 * (w.X0 + w.X1), half = 0.5 * (w.X1 - w.X0), minDs = 0.1 * Boat.Hull.Depth;
            for (int i = 0; i < n; i++)
            {
                double u = -1 + (2.0 * i + 1) / n, x = mid + u * half;
                double y0 = Math.Min(w.BottomY(x), w.TopY - minDs), top = y0, bMax = 0;
                for (int k = 0; k <= 60; k++)
                {
                    double y = y0 + (w.TopY - y0) * k / 60.0, b = w.HalfBreadth(x, y);
                    if (b > 1e-3) top = y;
                    if (b > bMax) bMax = b;
                }
                _stU[i] = u; _stX[i] = x;
                _stY0[i] = y0; _stKeel[i] = y0;
                _stDs[i] = Math.Max(minDs, top - y0);
                _stB[i] = bMax;
            }
        }

        /// <summary>Upright displaced volume at RestDraft straight from the section polygons (no tables).</summary>
        double UprightVolume()
        {
            double dx = Boat.Hull.Length / _nSt, v = 0;
            for (int i = 0; i < _nSt; i++)
            {
                BuildPolygon(i);
                Clip(1, 0, Boat.Realism.RestDraft - _stY0[i], out double a, out _, out _, out _);
                v += a * dx;
            }
            return v * _nHulls;
        }

        double UprightLcb()
        {
            double v = 0, mx = 0;
            for (int i = 0; i < _nSt; i++)
            {
                BuildPolygon(i);
                Clip(1, 0, Boat.Realism.RestDraft - _stY0[i], out double a, out _, out _, out _);
                v += a; mx += a * _stX[i];
            }
            return v > 0 ? mx / v : 0;
        }

        void BuildPolygon(int i)
        {
            _nv = 0;
            double ds = _stDs[i];
            for (int k = 0; k < NVert; k++) { double hk = ds * Math.Pow(k / (NVert - 1.0), 1.5); _vy[_nv] = hk; _vz[_nv] = HalfBreadth(i, hk); _nv++; }
            for (int k = NVert - 1; k >= 1; k--) { double hk = ds * Math.Pow(k / (NVert - 1.0), 1.5); _vy[_nv] = hk; _vz[_nv] = -HalfBreadth(i, hk); _nv++; }
        }

        /// <summary>Upright displaced volume (all hulls) at RestDraft; girth: the wetted surface there.</summary>
        double RestVolume(out double wet)
        {
            double dx = Boat.Hull.Length / _nSt, v = 0; wet = 0;
            for (int i = 0; i < _nSt; i++)
            {
                Lookup(i, 0, Boat.Realism.RestDraft - _stY0[i], out double a, out _, out _, out double g, out _, out _);
                v += a * dx; wet += g * dx;
            }
            wet *= _nHulls;
            return v * _nHulls;
        }

        /// <summary>Half-breadth of station i at height hgt above its keel.</summary>
        double HalfBreadth(int i, double hgt)
        {
            if (_hullModel != null) return _hullModel.HalfBreadth(_stX[i], _stY0[i] + Math.Min(hgt, _stDs[i]));
            var R = Boat.Realism; double ds = _stDs[i], hc = Math.Max(1e-3, R.ChineK * ds);
            double t = Math.Min(hgt / hc, 1);
            double q = R.SectionQ > 0 ? Math.Pow(Math.Max(t, 0), R.SectionQ) : 1;
            return _hullScale * _stB[i] * q * (1 + R.Flare * Math.Max(0, hgt - hc) / ds);
        }

        void BuildTables()
        {
            for (int i = 0; i < _nSt; i++)
            {
                // section polygon (y up from the keel, z starboard): starboard side up, port side down, closed across the deck
                BuildPolygon(i);
                for (int p = 0; p < NPhi; p++)
                {
                    double phi = Math.PI * p / (NPhi - 1), ny = Math.Cos(phi), nz = -Math.Sin(phi);
                    double pmin = double.PositiveInfinity, pmax = double.NegativeInfinity;
                    for (int k = 0; k < _nv; k++) { double pr = ny * _vy[k] + nz * _vz[k]; pmin = Math.Min(pmin, pr); pmax = Math.Max(pmax, pr); }
                    int row = i * NPhi + p;
                    _tPmin[row] = pmin; _tPmax[row] = pmax;
                    for (int s = 0; s < NDraft; s++)
                    {
                        double d = pmin + (pmax - pmin) * s / (NDraft - 1);
                        Clip(ny, nz, d, out double a, out double cy, out double cz, out double g);
                        int idx = row * NDraft + s;
                        if (a < 1e-12)
                        {   // nothing immersed: park the centroid on the deepest vertex so interpolation stays sane
                            int kd = 0; double best = double.PositiveInfinity;
                            for (int k = 0; k < _nv; k++) { double pr = ny * _vy[k] + nz * _vz[k]; if (pr < best) { best = pr; kd = k; } }
                            a = 0; cy = _vy[kd]; cz = _vz[kd]; g = 0;
                        }
                        _tA[idx] = a; _tCy[idx] = cy; _tCz[idx] = cz; _tG[idx] = g;
                    }
                }
            }
        }

        /// <summary>The part of the section below the line n·p = d: area, centroid and wetted girth (hull boundary only).</summary>
        void Clip(double ny, double nz, double d, out double area, out double cy, out double cz, out double girth)
        {
            int no = 0; girth = 0;
            for (int k = 0; k < _nv; k++)
            {
                int k1 = (k + 1) % _nv;
                double ay = _vy[k], az = _vz[k], by = _vy[k1], bz = _vz[k1];
                double sa = ny * ay + nz * az - d, sb = ny * by + nz * bz - d;
                bool ia = sa <= 0, ib = sb <= 0;
                if (ia && ib) { _oy[no] = by; _oz[no] = bz; no++; girth += Hypot(by - ay, bz - az); }
                else if (ia != ib)
                {
                    double t = sa / (sa - sb), iy = ay + (by - ay) * t, iz = az + (bz - az) * t;
                    if (ia) { _oy[no] = iy; _oz[no] = iz; no++; girth += Hypot(iy - ay, iz - az); }
                    else { _oy[no] = iy; _oz[no] = iz; no++; _oy[no] = by; _oz[no] = bz; no++; girth += Hypot(by - iy, bz - iz); }
                }
            }
            double a2 = 0, sy = 0, sz = 0;
            for (int k = 0; k < no; k++)
            {
                int k1 = (k + 1) % no;
                double cr = _oy[k] * _oz[k1] - _oy[k1] * _oz[k];
                a2 += cr; sy += (_oy[k] + _oy[k1]) * cr; sz += (_oz[k] + _oz[k1]) * cr;
            }
            area = Math.Abs(a2) / 2;
            if (Math.Abs(a2) > 1e-14) { cy = sy / (3 * a2); cz = sz / (3 * a2); } else { cy = 0; cz = 0; }
        }

        // ---------------------------------------------------------------- lookup
        void Row(int row, double d, out double a, out double cy, out double cz, out double g, out double slope)
        {
            double pmin = _tPmin[row], pmax = _tPmax[row], span = Math.Max(1e-9, pmax - pmin);
            int b = row * NDraft;
            if (d <= pmin) { a = 0; cy = _tCy[b]; cz = _tCz[b]; g = 0; slope = 0; return; }
            if (d >= pmax) { int e = b + NDraft - 1; a = _tA[e]; cy = _tCy[e]; cz = _tCz[e]; g = _tG[e]; slope = 0; return; }
            double f = (d - pmin) / span * (NDraft - 1);
            int s0 = Math.Min((int)f, NDraft - 2); double t = f - s0; int i0 = b + s0, i1 = i0 + 1;
            a = _tA[i0] + (_tA[i1] - _tA[i0]) * t;
            cy = _tCy[i0] + (_tCy[i1] - _tCy[i0]) * t;
            cz = _tCz[i0] + (_tCz[i1] - _tCz[i0]) * t;
            g = _tG[i0] + (_tG[i1] - _tG[i0]) * t;
            slope = (_tA[i1] - _tA[i0]) / (span / (NDraft - 1));   // dA/dd = waterline breadth
        }

        /// <summary>Section i at heel phi (any angle) immersed d above its keel along the up-normal.</summary>
        void Lookup(int i, double phi, double d, out double a, out double cy, out double cz, out double g, out double bwl, out double pmax)
        {
            double ph = WrapPi(phi); bool neg = ph < 0; if (neg) ph = -ph;
            double fp = ph / Math.PI * (NPhi - 1);
            int p0 = Math.Min((int)fp, NPhi - 2); double tp = fp - p0;
            int r0 = i * NPhi + p0;
            Row(r0, d, out double a0, out double y0, out double z0, out double g0, out double s0);
            Row(r0 + 1, d, out double a1, out double y1, out double z1, out double g1, out double s1);
            a = a0 + (a1 - a0) * tp; cy = y0 + (y1 - y0) * tp; cz = z0 + (z1 - z0) * tp; g = g0 + (g1 - g0) * tp; bwl = s0 + (s1 - s0) * tp;
            pmax = _tPmax[r0] + (_tPmax[r0 + 1] - _tPmax[r0]) * tp;
            if (neg) cz = -cz;
        }

        double PminAt(int i, double phi)
        {
            double ph = Math.Abs(WrapPi(phi)), fp = ph / Math.PI * (NPhi - 1);
            int p0 = Math.Min((int)fp, NPhi - 2); double tp = fp - p0; int r0 = i * NPhi + p0;
            return _tPmin[r0] + (_tPmin[r0 + 1] - _tPmin[r0]) * tp;
        }

        // ---------------------------------------------------------------- per step
        /// <summary>Hull buoyancy, damping, lateral grip, friction and deck-wash for every station; fills the station contacts.</summary>
        void HullRealism(bool dyn, bool hullPressure, ref int ci, out double buoy, out double wetArea, out int nWet)
        {
            var st = St; var H = Boat.Hydro; var hull = Boat.Hull; var R = Boat.Realism;
            double m = Boat.Mass.Total;
            buoy = 0; wetArea = 0; nWet = 0; _fricDrag = 0; _gzM = 0; _clrM = 0; _clrF = 0; _rudStall = false;
            _hlLift[0] = _hlLift[1] = 0; _hlWet[0] = _hlWet[1] = 0; _hpSide[0] = _hpSide[1] = 0; _hpMx = 0;
            _bowImm = 0; _sternImm = 0; _wetLen = 0;
            _buoyH[0] = _buoyH[1] = 0; _buoyHz[0] = _buoyHz[1] = 0;
            int n = _nSt; double dx = hull.Length / n, cth = Math.Max(0.3, _cth), cph = Math.Cos(st.Ph);
            double re = Math.Max(1e5, Math.Abs(st.U) * hull.Length / NuWater), lg = Math.Log10(re) - 2;
            double cf = 0.075 / (lg * lg) * (1 + R.FormK);
            double grip = dyn ? Clamp(Hypot(st.U, st.W) / H.HullGripRefU, H.HullGripMin, 1.5) : 1;
            double latK = dyn ? (Ctl.HullLatK ?? H.HullLatK) : 1;
            // distributed lateral plane (Hobie 16): the stations carry the grip, so the fitted damper below is off
            bool plane = dyn && H.HullPlaneLiftK > 0 && n > 2;
            double mShare = (m + st.MaHeave) / (n * _nHulls);
            double fr = Math.Abs(st.U) / Math.Sqrt(G * hull.Length);
            double frLift = Clamp(fr - 0.35, 0, 1.2);
            double frSquat = R.SquatK > 0 ? Clamp((fr - 0.22) / 0.40, 0, 1) * (1 - 0.55 * Clamp((fr - 0.85) / 0.60, 0, 1)) : 0;
            _sprayHull = _sprayRudder = 0;
            for (int hIdx = 0; hIdx < _nHulls; hIdx++)
            {
                double wl = 0, spB = 0; V3 spAt = V3.Zero; bool aftWet = false;
                double z0 = _nHulls == 2 ? (hIdx == 0 ? -hull.CentreZ : hull.CentreZ) : 0;
                for (int i = 0; i < n; i++)
                {
                    var pB = new V3(_stX[i], _stY0[i], z0);
                    var pL = ToLevel(pB);
                    double eta = Surf(pL);
                    _eta[i] = eta; _etaW[i] = WakeAt(pL); _kxL[i] = pL.x; _kd[i] = (eta - pL.y) / cth;
                    // the deepest point of the heeled section, not the centreline keel (a flat bottom heels onto its bilge)
                    _contactsR[ci++] = new Contact { Local = pB, Depth = (_kd[i] - PminAt(i, st.Ph)) * cth };
                    double imm = Math.Max(0, _kd[i] * cth);
                    if (_stU[i] >= 0.5 && imm > _bowImm) _bowImm = imm;
                    if (_stU[i] <= -0.5 && imm > _sternImm) _sternImm = imm;
                    if (imm > 0.003) wl += dx;
                }
                if (wl > _wetLen) _wetLen = wl;
                if (plane)
                {
                    // sectional added mass ρπT²/2 on the live heel-aware draft, as a running maximum from the bow aft: the lift builds
                    // where it grows going aft and is kept (never turned negative) once past the max section: the flow separates
                    // off the run and transom, the Kutta-like practice for ship hulls, so total lift = U·v·(max section's a22)
                    double env = 0; _hpEnv[n] = 0;
                    for (int j = n - 1; j >= 0; j--)
                    {
                        double Tj = Clamp(_kd[j] * Math.Abs(cph), 0, _stDs[j]);
                        env = Math.Max(env, 0.5 * RHO_WATER * Math.PI * Tj * Tj);
                        _hpEnv[j] = env;
                    }
                }
                for (int i = 0; i < n; i++)
                {
                    Lookup(i, st.Ph, _kd[i], out double a, out double cy, out double cz, out double g, out double bwl, out double pmax);
                    int pressureIndex = hIdx * n + i;
                    if (a <= 1e-9)
                    {
                        if (hullPressure) _hullPressureHead[pressureIndex] = 0;
                        continue;
                    }
                    nWet++;
                    var cL = ToLevel(new V3(_stX[i], _stY0[i] + cy, z0 + cz));
                    double fb = RHO_WATER * G * a * dx;
                    // dynamic lift on a fast hull (Legacy's BuoyFrK): the pressure peak sits forward of the CG at moderate speed, so she rises and trims bow-up
                    double fd = fb * R.DynLift * H.BuoyFrK * frLift * Math.Max(0, 1 + R.DynLiftFwd * _stU[i]);
                    double fSquat = 0;
                    if (R.SquatK > 0 && frSquat > 0 && bwl > 0)
                    {
                        double aftBias = 1.0 - 0.45 * _stU[i];
                        fSquat = -Math.Min(0.45 * fb, R.SquatK * 0.5 * RHO_WATER * st.U * st.U * bwl * dx * frSquat * aftBias);
                    }
                    int i0 = i > 0 ? i - 1 : i, i1 = i < n - 1 ? i + 1 : i;
                    double ddx = _kxL[i1] - _kxL[i0];
                    double wakeSlope = Math.Abs(ddx) > 1e-6 ? (_etaW[i1] - _etaW[i0]) / ddx : 0;
                    var v = RelVel(cL);
                    // Surfing (Froude–Krylov): the sea's pressure gradient on this section's displaced water, ρ·V·∂u/∂t at its
                    // centroid, so it fades with depth as e^{k·y} and pushes along and across the hull; the wakes, with no
                    // velocity field, by their along-hull slope. Capped at 0.5 g, about the steepest unbroken face.
                    var acc = WaterAcc(cL);
                    double surfM = RHO_WATER * a * dx * R.SurfK, capA = 0.5 * G;
                    double surfX = surfM * Clamp(acc.x, -capA, capA) - fb * Clamp(wakeSlope, -0.5, 0.5) * R.SurfK;
                    double surfZ = surfM * Clamp(acc.z, -capA, capA);
                    double kI = RHO_WATER * G * Math.Max(bwl, 0) * dx;
                    double cI = 2 * R.HeaveZeta * Math.Sqrt(kI * mShare);
                    double T = Clamp(_kd[i] * Math.Abs(cph), 0, _stDs[i]);
                    double gw = dyn ? latK * Math.Max(0.1, 1 + H.HullClrFwd * _stU[i]) * grip : 1;
                    double tGrip = Math.Max(0, (_kd[i] + _stY0[i] - _stKeel[i]) * Math.Abs(cph));   // lateral plane: hull plus its class keel line
                    double cLat = plane ? 0 : _latDmp * 2.5 * gw * Math.Min(1, tGrip / H.RefDraft);
                    V3 fLat = new V3(0, 0, -cLat * v.z);
                    if (plane)
                    {
                        // slender-body lateral plane at this station, in the boat frame (heel and pitch projected out of the flow)
                        var vb = V3.RotT(v, _cth, _sth, _cph, _sph);
                        double ux = vb.x, vz = vb.z, vv = ux * ux + vz * vz;
                        double dm = _hpEnv[i] - _hpEnv[i + 1];   // ≥ 0 by construction
                        double lf = Clamp((ux - 0.2) / 0.6, 0, 1); lf = lf * lf * (3 - 2 * lf);   // no lift below ~0.2 m/s: crossflow drag only
                        // incidence = flow angle + the asymmetric hull's camber, lifting toward each hull's curved outboard side
                        double alpha = Math.Atan2(-vz, Math.Max(ux, 1e-3)) + H.HullCamberDeg * D2R * (hIdx == 0 ? -1 : 1);
                        double lift = H.HullPlaneLiftK * lf * vv * dm * Math.Sin(alpha) * Math.Cos(alpha);   // = K·U·v·Δa22 at small angles
                        double crossCd = 0.5 * RHO_WATER * H.HullCrossflowCd * T * dx;
                        double fn = lift - crossCd * vz * Math.Abs(vz);
                        fLat = V3.Rot(new V3(0, 0, fn), _cth, _sth, _cph, _sph);
                        // linearised for the implicit sway / yaw / roll damping: dFn/dvz
                        cLat = (H.HullPlaneLiftK * lf * Math.Max(ux, 0) * dm + 2 * crossCd * Math.Abs(vz)) * cph * cph;
                        _hlLift[hIdx] += fLat.y; _hlWet[hIdx] += T * dx; _hpSide[hIdx] += fn; _hpMx += fn * (cL.x - _cgPos.x);
                    }
                    double fyMin = -0.7 * m * G / (n * _nHulls);
                    double vertical = fb + fd + fSquat - cI * v.y;
                    double fy = Math.Max(vertical, fyMin);
                    if (hullPressure)
                        fy += HullPressureAt(pressureIndex, cL, v.y, bwl * dx, cI, m * G / (n * _nHulls), vertical - fyMin);
                    ApplyAt(cL, new V3(surfX + fLat.x, fy + fLat.y, surfZ + fLat.z));
                    buoy += fb; _buoyH[hIdx] += fb; _buoyHz[hIdx] += fb * cL.z;
                    _gzM += fb * (cL.z - _cgPos.z); double fz = fLat.z; _clrM += fz * (cL.x - _cgPos.x); _clrF += fz;   // HUD: righting arm, CLR
                    double sw = g * dx; wetArea += sw;
                    double ff = 0.5 * RHO_WATER * v.x * Math.Abs(v.x) * sw * cf;
                    ApplyAt(cL, new V3(-ff, 0, 0)); _fricDrag += ff;
                    if (i == 0 && R.TransomDragCd > 0 && Math.Abs(cph) > 0.4)
                    {
                        double aftDepth = Math.Max(0, _kd[i] - 0.15 * _stDs[i]);
                        if (aftDepth > 0)
                        {
                            double w2 = 2 * _hullScale * _stB[i];
                            double tArea = Math.Min(a * 0.35, w2 * aftDepth * 0.35);
                            double washFactor = 1.0 + 1.2 * Math.Max(0, _kd[i] - pmax) / Math.Max(0.1, _stDs[i]);
                            // a wetted transom drags its dead water (base drag, ∝ V²); past a transom depth Froude number of ~2–4.5 the
                            // flow leaves it clean and it runs dry, losing only its hydrostatic push (½ρg·T·A, not growing with speed)
                            double fnT = Math.Abs(v.x) / Math.Sqrt(G * aftDepth), dry = Clamp((fnT - 2.0) / 2.5, 0, 1);
                            double fTrans = (1 - dry) * 0.5 * RHO_WATER * R.TransomDragCd * tArea * v.x * Math.Abs(v.x) * washFactor
                                + dry * 0.5 * RHO_WATER * G * aftDepth * tArea * Math.Sign(v.x);
                            double aftWash = _kd[i] > pmax ? -0.18 * RHO_WATER * G * Math.Min(_kd[i] - pmax, _stDs[i]) * w2 * dx : 0;
                            ApplyAt(cL, new V3(-fTrans, aftWash, 0));
                            _fricDrag += Math.Abs(fTrans);
                        }
                    }
                    double e = _kd[i] - pmax;   // green water over the deck
                    if (e > 0 && _stU[i] > -0.2 && Math.Abs(cph) > 0.5)   // a buried bow (not a hull on its side)
                    {
                        double w2 = 2 * _hullScale * _stB[i], ee = Math.Min(e, _stDs[i]);
                        var dL = ToLevel(new V3(_stX[i], _stY0[i] + _stDs[i], z0));
                        ApplyAt(dL, new V3(-0.5 * RHO_WATER * R.DeckCd * ee * w2 * v.x * Math.Abs(v.x), -0.3 * RHO_WATER * G * ee * w2 * dx, 0));
                    }
                    // the same damping spread across the waterline breadth also damps roll (two edges at ±b/2)
                    double cR = cI * Math.Max(bwl, 0) * Math.Max(bwl, 0) / 4;
                    _M = new V3(_M.x - cR * st.P, _M.y, _M.z);
                    _cRoll += cR;
                    AccStation(cL, a * dx, T, dx, cI, cLat, kI);
                    if (_stU[i] > 0.2 && _stU[i] < 0.8 && bwl > spB) { spB = bwl; spAt = cL; }   // the bow shoulder: the spray root
                    if (_stU[i] < -0.6) aftWet = true;
                }
                // spray (FoilSim.Spray.cs): each hull's bow sheet, and its rudder blade's rooster tail while the hull is down aft
                if (R.SprayCdHull > 0 && spB > 0)
                {
                    // the spray root is the hull's running waterline beam, no wider than its design beam: a bow driven into a wave
                    // face is the deck-wash term's (DeckCd), not a wider spray sheet
                    double d = SprayDrag(Math.Abs(st.U), Math.Min(spB, R.HalfBeam.HasValue ? 2 * R.HalfBeam.Value : spB), fr, -st.Th * R2D * R.SprayTrimK, R.SprayCdHull);
                    ApplyAt(spAt, new V3(-d * Math.Sign(st.U), 0, 0)); _sprayHull += d;
                }
                if (R.SprayCdRudder > 0 && aftWet && Boat.Rudder != null)
                {
                    double d = SprayDrag(Math.Abs(st.U), R.RudderSprayT, fr, 0, R.SprayCdRudder);
                    ApplyAt(ToLevel(new V3(Boat.Rudder.X, 0, z0)), new V3(-d * Math.Sign(st.U), 0, 0)); _sprayRudder += d;
                }
            }
        }
        double _sprayHull, _sprayRudder;
        /// <summary>Spray drag of the hulls and of the rudder blades in the last step (N).</summary>
        public double SprayDragHulls => _sprayHull;
        public double SprayDragRudders => _sprayRudder;

        /// <summary>Residuary (wave-making) resistance: buoyant weight × a wall in Froude number, softened by slenderness.
        /// Realism.PerHullWave (cats): each hull pays for its own load. The wall's slenderness law, Rr/Δ ∝ (L/∇^⅓)^-1.5, read per
        /// hull at its live displacement gives Rr ∝ Δ^1.5: a lee hull carrying the whole boat (windward hull flying) makes about
        /// 1.4× the wave drag the two hulls made between them, and each hull's share acts on its own side (a yaw moment).
        /// Realism.HullInterference: both hulls in the water add the Insel/Molland catamaran interference factor (InterferenceFactor, Fn on
        /// hull length, s/L from the hull spacing and Hull.Length), faded out as one hull flies (InterferenceWeight).</summary>
        double ResidualDrag(double buoy, double fr, double originY)
        {
            double s = fr / 0.45, s2 = s * s, s6 = s2 * s2 * s2;
            double g = s6 / (1 + s6);
            if (Boat.Realism.ResidRise > 0) g *= 1 + Boat.Realism.ResidRise * Clamp(fr - 0.6, 0, 1.2);
            var pl = Boat.Hydro.Planing;   // a planing hull breaks through the hump: the wave system falls behind her
            if (pl != null) g *= 1 - Boat.Realism.PlaneBreak * Clamp((fr - pl.FrStart) / Math.Max(1e-3, pl.FrFull - pl.FrStart), 0, 1);
            double k = Boat.Realism.ResidK * _gMax * g, sgn = Sign(St.U);
            if (!Boat.Realism.PerHullWave || _nHulls != 2 || _buoyDesign <= 0)
            {
                _residDrag = buoy * k;
                ApplyAt(new V3(_cgPos.x, originY, 0), new V3(-_residDrag * sgn, 0, 0));
                return _residDrag * sgn;
            }
            // each hull's load: its share of the buoyancy times the boat's weight (squat suction is part of the wave system the
            // wall already prices, so it does not count as load). Both hulls down at design mass: exactly the old wall.
            _residDrag = 0;
            double tau = Boat.Realism.HullInterference > 0
                ? Boat.Realism.HullInterference * InterferenceFactor(fr, 2 * Boat.Hull.CentreZ / Math.Max(1e-6, Boat.Hull.Length)) * InterferenceWeight(_buoyH[0], _buoyH[1]) : 0;
            double wK = Boat.Mass.Total * G / Math.Max(1e-6, buoy * _buoyDesign);
            for (int h = 0; h < 2; h++)
            {
                double b = _buoyH[h];
                if (b <= 0) continue;
                double r = HullWaveLoad(b * wK), d = b * k * r * (1 + tau);
                _residDrag += d;
                ApplyAt(new V3(_cgPos.x, originY, _buoyHz[h] / b), new V3(-d * sgn, 0, 0));
            }
            return _residDrag * sgn;
        }

        /// <summary>Per-hull wave-drag factor on Rr/Δ for a hull carrying `load` × its design displacement: √load (the wall's
        /// (L/∇^⅓)^-1.5 slenderness law), capped at 3× design so a wave slam cannot spike it.</summary>
        public static double HullWaveLoad(double load) => Math.Sqrt(Clamp(load, 0, 3));

        /// <summary>A heeled-over rig dragging through the water (knock-down / capsize).</summary>
        void RigImmersion()
        {
            var rig = Boat.Rig; double mh = rig.MastTopY - rig.MastBaseY;
            double width = 0.25 + 0.5 * rig.MainArea / Math.Max(0.5, mh);
            for (int k = 1; k <= 3; k++)
            {
                double y = rig.MastBaseY + mh * (k - 0.5) / 3;
                var pL = ToLevel(new V3(rig.MastX, y, 0));
                double depth = Surf(pL) - pL.y;
                if (depth <= 0) continue;
                var v = RelVel(pL); double sp = v.Length, ar = width * mh / 3 * Math.Min(1, depth / 0.5);
                double c = 0.5 * RHO_WATER * 1.2 * ar * sp;   // quadratic drag as a linear damper, so the integrator takes it implicitly
                ApplyAt(pL, v * -c);
                var r = pL - _cgPos;
                _cHeave += c; _cSway += c; _cRoll += c * (r.y * r.y + r.z * r.z); _cYaw += c * r.x * r.x; _cPitch += c * (r.x * r.x + r.y * r.y);
            }
        }

        /// <summary>Foil cavitation: lift falls off once the cavitation number drops below the section's inception value.</summary>
        static double Cavitation(double cl, double depth, double v2)
        {
            double q = 0.5 * RHO_WATER * v2;
            if (q < 1) return 1;
            double sigma = (101325 + RHO_WATER * G * Math.Max(0, depth) - 2300) / q, si = 0.25 + 0.8 * Math.Abs(cl);
            return sigma >= si ? 1 : Math.Max(0.4, sigma / si);
        }
    }
}
