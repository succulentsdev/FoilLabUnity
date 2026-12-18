// ChineSprayView.cs — draws ChineSpray's sheets (ChineSpray.shader). Each frame it reads the hull sections the water driver
// already measures (waterline half-breadth, relative velocity) at stations over the forward 60 % of each wet hull, feeds
// both sides to ChineSpray and uploads one dynamic mesh. Vertex positions are absolute Unity world space, so the object
// sits at the origin with huge bounds. Arrays are allocated once.
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class ChineSprayView : System.IDisposable
    {
        const int Columns = ChineSpray.Columns, Rows = ChineSpray.Rows, PerSheet = ChineSpray.PerSheet;
        const int Hulls = FoilSim.MaxHullEmitters, Sheets = Hulls * ChineSpray.Sides;
        // Stations span this share of the wet length, measured from the stern.
        const double Aft = 0.35, Fore = 0.95;
        // One sea query per this many stations, interpolated between.
        const int SeaStep = 8;

        public readonly Material Material;
        /// <summary>Scales the sheets' opacity (1 = tuned); 0 hides them.</summary>
        public float Gain = 1f;
        /// <summary>Hull speed (m/s, relative to the water) below which nothing is thrown.</summary>
        public double MinSpeed = 0.55;
        /// <summary>Scales the drops torn off the sheets' edges into FoilSpray (1 = tuned); 0 sheds none.</summary>
        public float DropletGain = 1f;
        // Drops tried per second for each metre of wet hull at gain 1 (about one in seven leaves).
        const double DropsPerMetre = 90;
        readonly ChineSpray.Drop[] _drops = new ChineSpray.Drop[32];
        readonly Mulberry32 _rand = new Mulberry32(0x5EA5F0A1u);

        readonly ChineSpray _spray = new ChineSpray(Hulls);
        internal ChineSpray SheetsNow => _spray;
        readonly ChineSpray.Station[] _stations = new ChineSpray.Station[Columns];
        readonly bool[] _drawn = new bool[Sheets];
        readonly Mesh _mesh;
        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Vector3[] _pos = new Vector3[Sheets * PerSheet];
        readonly Vector4[] _uv0 = new Vector4[Sheets * PerSheet], _uv1 = new Vector4[Sheets * PerSheet], _uv2 = new Vector4[Sheets * PerSheet];
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        public ChineSprayView(Transform parent, Shader shader, int layer)
        {
            Material = new Material(shader) { name = "FoilLab Chine Spray (runtime)", hideFlags = HideFlags.HideAndDontSave };
            SprayFoamBinder.Bind(Material);
            var idx = new int[Sheets * (Rows - 1) * (Columns - 1) * 6];
            int n = 0;
            for (int s = 0; s < Sheets; s++)
                for (int r = 0; r < Rows - 1; r++)
                    for (int c = 0; c < Columns - 1; c++)
                    {
                        int a = s * PerSheet + r * Columns + c, b = a + Columns;
                        idx[n++] = a; idx[n++] = a + 1; idx[n++] = b + 1; idx[n++] = a; idx[n++] = b + 1; idx[n++] = b;
                    }
            _mesh = new Mesh { name = "FoilLab Chine Spray", indexFormat = Sheets * PerSheet > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            _mesh.SetVertices(_pos); _mesh.SetUVs(0, _uv0); _mesh.SetUVs(1, _uv1); _mesh.SetUVs(2, _uv2);
            _mesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            _mesh.bounds = Huge;
            _go = new GameObject("ChineSpray") { layer = layer };
            _go.transform.SetParent(parent, false);
            _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _r = _go.AddComponent<MeshRenderer>();
            _r.sharedMaterial = Material;
            _r.shadowCastingMode = ShadowCastingMode.Off;
            _r.receiveShadows = false;
            _r.lightProbeUsage = LightProbeUsage.Off;
            _r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _r.enabled = false;
        }

        public void Push(WaterUniformDriver d, Material water, WaveModel waves)
        {
            bool any = false;
            double t = d.SeaTime;
            if (d.Reset) _spray.Reset();
            for (int h = 0; h < Hulls; h++)
            {
                var hull = h < d.HullFxCount ? d.Hulls[h] : default;
                bool hullOn = hull.Wet && !d.CamUnder && Gain > 0 && hull.Speed > MinSpeed;
                var info = new ChineSpray.Hull { Fwd = hull.Fwd, Right = hull.Right, Bias = Bias(hull) };
                for (int side = -1; side <= 1; side += 2)
                {
                    info.Wet = hullOn && Gather(d, h, side, hull, waves, t);
                    _spray.Step(t, h, side, info, _stations, Gain);
                    int sheet = h * 2 + (side < 0 ? 0 : 1);
                    if (DropletGain > 0 && d.Spray != null && _spray.Live[sheet])
                    {
                        int n = _spray.Shed(h, side, t, d.Dt, DropsPerMetre * WhiteWater.WetLength(hull) * DropletGain, _rand, _drops);
                        for (int i = 0; i < n; i++) d.Spray.SheetDrop(_drops[i].P, _drops[i].V, _drops[i].Flight);
                    }
                    if (_spray.Live[sheet]) { Copy(sheet); any = _drawn[sheet] = true; }
                    else if (_drawn[sheet]) { Clear(sheet); _drawn[sheet] = false; }
                }
            }
            _r.enabled = any;
            if (!any) return;
            _mesh.SetVertices(_pos, 0, _pos.Length, Quiet);
            _mesh.SetUVs(0, _uv0, 0, _uv0.Length, Quiet);
            _mesh.SetUVs(1, _uv1, 0, _uv1.Length, Quiet);
            _mesh.SetUVs(2, _uv2, 0, _uv2.Length, Quiet);
            _mesh.bounds = Huge;
            var m = Material;
            m.SetFloat(BowSheetIds.uTime, (float)t);
            if (water != null)
            {
                m.SetFloat(BowSheetIds._Brightness, water.GetFloat(BowSheetIds._Brightness));
                m.SetFloat(BowSheetIds.uTM, water.HasProperty(BowSheetIds.uTM) ? water.GetFloat(BowSheetIds.uTM) : Shader.GetGlobalFloat(BowSheetIds.uTM));
                m.SetFloat(BowSheetIds.uAtmExposure, water.HasProperty(BowSheetIds.uAtmExposure) ? water.GetFloat(BowSheetIds.uAtmExposure) : Shader.GetGlobalFloat(BowSheetIds.uAtmExposure));
            }
        }

        static double Bias(in WaterUniformDriver.HullFx hull)
        {
            double p = hull.PortContact.EntryDepth, s = hull.StarboardContact.EntryDepth;
            return (s - p) / (s + p + 0.02);
        }

        // Stations from the driver's sections (stern k = 0 … bow), Catmull-Rom interpolated over the wet span so the waterline,
        // and with it the sheet's leading edge, is a curve and not a polyline. Sections are evenly spaced, so uniform
        // Catmull-Rom is safe; the neighbours clamp to the wet span.
        bool Gather(WaterUniformDriver d, int h, int side, in WaterUniformDriver.HullFx hull, WaveModel waves, double t)
        {
            if (d.HobieContact)
            {
                int first = (2 * h + (side > 0 ? 1 : 0)) * Columns;
                System.Array.Copy(d.ContactLine, first, _stations, 0, Columns);
                return true;
            }
            var sec = d.RenderHullSections;
            int b0 = h * FoilSim.SectionCount, lo = -1, hi = -1;
            for (int k = 0; k < FoilSim.SectionCount; k++)
                if (sec[b0 + k].Area > 0 && sec[b0 + k].HalfBeam > 0) { if (lo < 0) lo = k; hi = k; }
            if (lo < 0 || hi - lo < 3) return false;
            int face = side < 0 ? 0 : 1;
            // The solved waterline edges and section data are Catmull-Rom interpolated (neighbours clamped to the wet
            // span). Exposure stays linear: it only gates which stations are wet.
            for (int c = 0; c < Columns; c++)
            {
                double u = (double)c / (Columns - 1);
                double f = lo + (Aft + (Fore - Aft) * u) * (hi - lo);
                int k = System.Math.Min((int)f, hi - 1);
                double w = f - k;
                int k0 = System.Math.Max(lo, k - 1), k3 = System.Math.Min(hi, k + 2);
                var s0 = sec[b0 + k0]; var s1 = sec[b0 + k]; var s2 = sec[b0 + k + 1]; var s3 = sec[b0 + k3];
                int j = b0 + k;
                var e0 = d.SprayEdges[2 * (b0 + k0) + face]; var e1 = d.SprayEdges[2 * j + face];
                var e2 = d.SprayEdges[2 * (j + 1) + face]; var e3 = d.SprayEdges[2 * (b0 + k3) + face];
                var edge = new V3(ChineSpray.CatmullRom(e0.x, e1.x, e2.x, e3.x, w), ChineSpray.CatmullRom(e0.y, e1.y, e2.y, e3.y, w),
                                  ChineSpray.CatmullRom(e0.z, e1.z, e2.z, e3.z, w));
                double exposed = (1 - w) * d.SprayExposure[j] + w * d.SprayExposure[j + 1];
                double beam = System.Math.Max(0, ChineSpray.CatmullRom(s0.HalfBeam, s1.HalfBeam, s2.HalfBeam, s3.HalfBeam, w));
                double flare = -ChineSpray.CatmullRom(Slope(sec, b0, k0, lo, hi), Slope(sec, b0, k, lo, hi),
                                 Slope(sec, b0, k + 1, lo, hi), Slope(sec, b0, k3, lo, hi), w);
                _stations[c] = new ChineSpray.Station {
                    Edge = edge, Wet = exposed > 0.025 && beam > 0.005,
                    Surge = ChineSpray.CatmullRom(s0.Surge, s1.Surge, s2.Surge, s3.Surge, w),
                    Sway = ChineSpray.CatmullRom(s0.Sway, s1.Sway, s2.Sway, s3.Sway, w),
                    Down = ChineSpray.CatmullRom(s0.Down, s1.Down, s2.Down, s3.Down, w), Flare = flare, Exposure = exposed
                };
            }
            if (waves == null) return true;
            // A steep face meeting a moving hull redirects horizontal speed upward. Sample the wave normal with the height
            // at every SeaStep-th station and the last one, linear between.
            WaveSample prior = default;
            int ca = 0;
            for (int c = 0; c < Columns; c++)
            {
                if (c != 0 && c % SeaStep != 0 && c != Columns - 1) continue;
                var point = _stations[c].Edge;
                waves.SampleWave(point.x, point.z, t, false, out var sample);
                if (c == 0) prior = sample;
                for (int i = c == 0 ? 0 : ca + 1; i <= c; i++)
                {
                    double q = c == ca ? 1.0 : (double)(i - ca) / (c - ca);
                    ref var station = ref _stations[i];
                    var normal = prior.Normal + (sample.Normal - prior.Normal) * q;
                    station.Edge = new V3(station.Edge.x, prior.Height + (sample.Height - prior.Height) * q, station.Edge.z);
                    var horizontal = hull.Fwd * station.Surge + hull.Right * station.Sway;
                    station.Down = station.Down * normal.y - V3.Dot(horizontal, normal);
                }
                prior = sample; ca = c;
            }
            return true;
        }

        // Change of waterline half-breadth per metre forward at section k, centred inside the wet span.
        static double Slope(HullSection[] sec, int b0, int k, int lo, int hi)
        {
            int a = System.Math.Max(lo, k - 1), b = System.Math.Min(hi, k + 1);
            if (b <= a) return 0;
            var p = sec[b0 + a];
            var q = sec[b0 + b];
            double dx = q.X - p.X, dz = q.Z - p.Z, ds = System.Math.Sqrt(dx * dx + dz * dz);
            return ds > 1e-4 ? (q.HalfBeam - p.HalfBeam) / ds : 0;
        }

        void Copy(int sheet)
        {
            int o = sheet * PerSheet;
            for (int i = o; i < o + PerSheet; i++)
            {
                _pos[i] = SimToUnity.Point(_spray.Position[i]);
                var root = SimToUnity.Point(_spray.Root[i]);
                int q = i * 4;
                _uv0[i] = new Vector4((float)_spray.Uv0[q], (float)_spray.Uv0[q + 1], (float)_spray.Uv0[q + 2], (float)_spray.Uv0[q + 3]);
                _uv1[i] = new Vector4((float)_spray.Uv1[q], (float)_spray.Uv1[q + 1], (float)_spray.Uv1[q + 2], (float)_spray.Uv1[q + 3]);
                _uv2[i] = new Vector4(root.x, root.y, root.z, 0);
            }
        }

        void Clear(int sheet)
        {
            System.Array.Clear(_pos, sheet * PerSheet, PerSheet);
            System.Array.Clear(_uv1, sheet * PerSheet, PerSheet);
        }

        public void Dispose()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (Material != null) Object.Destroy(Material);
        }
    }
}
