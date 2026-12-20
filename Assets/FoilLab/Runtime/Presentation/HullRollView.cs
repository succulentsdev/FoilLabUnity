// HullRollView.cs - a continuous band of 3D-looking foam attached to each wet hull's side, just above the waterline.
//
// One dynamic mesh (allocated once) of overlapping quads per wet hull side. Each quad lies in the plane of the hull side
// (along-hull tangent x leaned vertical), pushed outboard a few cm so it does not clip the hull, with its bottom edge on the
// local sea so the atlas water line (12% of the cell height) sits on the surface. It plays a baked, six-way-lit flipbook of a
// low churning roll of whitewater (HullRoll.shader). The strip travels with the hull: nothing is world-fixed, nothing is
// emitted, so the boat never leaves it behind (the baked wake grains carry the foam on past the transom).
//
// Direction: every quad's uv u increases AFTER along the hull on both sides, so the roll's flow (the cell's +X) runs aft on
// the port and the starboard strip alike. No UV mirroring is needed: seen from outboard the starboard side is the mirror
// image of the port side, which is what a real hull does. The cell's "toward camera" face is the outboard face.
//
// Phase: each quad has a stable random offset (hash of hull, side, station index) plus 1/LoopSeconds of time, minus
// (along-hull distance / (U * LoopSeconds)) so the roll pattern travels aft at flow speed along the strip.
//
// Stations: the hull's wet waterline from about 8% behind the stem to the transom, Catmull-Rom over the driver's sections
// exactly as ChineSprayView.Gather does for its non-contact path (d.SprayEdges / d.SprayExposure over d.RenderHullSections,
// stern k = 0 ... bow). d.ContactLine is NOT used: it only spans 35%..100% of the wet length from the stern, and the strip
// has to reach the transom. The sea height under each quad comes from waves.SampleWave (every third quad, linear between),
// as ChineSprayView does.
//
// Hook-up lives in WakeParticleView (creates, SetSurface-forwards, pushes, clears and disposes this). No toggle key.
// Use Enabled / Gain. Default OFF: Grant flips it on after review.
//
// Textures (Resources/, 2048 or 4096 square, 8x8 frames, linear): FoilLabHullRoll_RLT.png and FoilLabHullRoll_BBF.png, channels as
// FoilLabSprayClumps_*. If either is missing one warning is logged and nothing is drawn. Optional third atlas
// FoilLabHullRoll_NCM.png (linear; rg = normal, b = clear-water mask): bound as _NCM with _HasNCM = 1, absent = all white foam.
// Optional FoilLabHullRoll_MV.png (linear; rg = flow f -> f+1 in cell uv, 0.5 + flow/0.25): bound as _MV with _HasMV = 1, absent = plain crossfade.
//
// The old world-fixed GPU card pool (HullRollParticles.compute) is no longer used; the file stays in Resources for now.
// The bow-sheet landing hook (LandingCountSource / LandingSource) still compiles but the strip ignores it.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class HullRollView : System.IDisposable
    {
        /// <summary>A/B switch for the layer: off = nothing built, nothing drawn.</summary>
        public static bool Enabled = true;   // hull-attached strip (2026-12-19); the old world-fixed puffs read as separate blobs
        /// <summary>Opacity multiplier (1 = tuned); 0 hides the layer.</summary>
        public static float Gain = 1f;
        /// <summary>Seconds the baked flipbook takes to loop (set to the bake's real duration).</summary>
        public static float LoopSeconds = 1.28f;

        /// <summary>Kept for the bow sheet's hook-up: unused by the hull-attached strip (no world-fixed puffs are spawned).</summary>
        public static System.Func<int> LandingCountSource;
        /// <summary>Kept for the bow sheet's hook-up: unused by the hull-attached strip.</summary>
        public static Vector4[] LandingSource;

        // Ramp (keep): nothing below SlowSpeed, full by FullSpeed (m/s relative to the water).
        public const float SlowSpeed = 1.8f, FullSpeed = 4.5f;
        const float AtlasWaterLine = 0.12f;

        // Strip geometry.
        const int MaxQuads = 64;                       // per hull side
        const int Line = 40;                           // polyline samples over the wet span
        const float StartFraction = 0.08f;             // the strip starts this share of the wet length behind the stem
        const float MinSpacing = 0.08f;                // m; quads are spaced at half their cell (50% overlap)
        const float Outboard = 0.045f;                    // m outboard of the skin
        const float LeanRad = 0.19f;                   // face tilts up/out 11 degrees (bottom outboard, top toward the hull)
        const float SeaStepQuads = 3f;
        const int Hulls = FoilSim.MaxHullEmitters, Quads = Hulls * 2 * MaxQuads, Verts = Quads * 4;

        public bool Supported { get; private set; }
        public readonly Material Material;
        /// <summary>Quads drawn this frame (for stats).</summary>
        public int Emitted;

        readonly int _layer;
        readonly Texture2D _rlt, _bbf, _ncm, _mv;
        readonly Mesh _mesh;
        readonly Vector3[] _pos = new Vector3[Verts], _nrm = new Vector3[Verts];
        readonly Vector4[] _tan = new Vector4[Verts], _uv0 = new Vector4[Verts], _uv1 = new Vector4[Verts];
        readonly Vector3[] _pp = new Vector3[Line];
        readonly float[] _pe = new float[Line], _pl = new float[Line];
        readonly float[] _qy = new float[MaxQuads];
        readonly float[] _uS = new float[Hulls], _scroll = new float[Hulls];
        readonly bool[] _uInit = new bool[Hulls];
        int _lastUsed;
        static bool _warned, _warnedNcm, _warnedMv;
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Enabled = true; Gain = 1f; LoopSeconds = 1.28f; _warned = false; _warnedNcm = false; _warnedMv = false; LandingCountSource = null; LandingSource = null; }

        // cs is accepted for the existing call site and not used any more.
        public HullRollView(int layer, ComputeShader cs, Shader shader)
        {
            _layer = layer;
            var sh = shader != null ? shader : Shader.Find("FoilLab/HullRoll");
            Supported = sh != null && sh.isSupported;
            if (!Supported) { Debug.LogWarning("[FoilLab] Hull rolls OFF: shader=" + (sh != null && sh.isSupported)); return; }

            _rlt = Resources.Load<Texture2D>("FoilLabHullRoll_RLT");
            _bbf = Resources.Load<Texture2D>("FoilLabHullRoll_BBF");
            if (_rlt == null || _bbf == null)
            {
                if (!_warned) { _warned = true; Debug.LogWarning("[FoilLab] Hull roll flipbooks not found (Resources/FoilLabHullRoll_RLT.png, _BBF.png): hull rolls draw nothing."); }
                Supported = false;
                return;
            }

            Material = new Material(sh) { name = "FoilLab Hull Rolls (runtime)", hideFlags = HideFlags.HideAndDontSave };
            Material.SetTexture("_RollRLT", _rlt);
            Material.SetTexture("_RollBBF", _bbf);
            Material.SetFloat("_HasTex", 1f);
            _ncm = Resources.Load<Texture2D>("FoilLabHullRoll_NCM");
            if (_ncm != null)
            {
                Material.SetTexture("_NCM", _ncm);
                if (UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(_ncm.graphicsFormat) && !_warnedNcm)
                { _warnedNcm = true; Debug.LogWarning("[FoilLab] FoilLabHullRoll_NCM is imported as sRGB: untick sRGB (it holds linear normals)."); }
            }
            else if (!_warnedNcm) { _warnedNcm = true; Debug.Log("[FoilLab] FoilLabHullRoll_NCM not found: hull rolls stay all white foam."); }
            Material.SetFloat("_HasNCM", _ncm != null ? 1f : 0f);

            // Optional flow atlas FoilLabHullRoll_MV: rg = 0.5 + flow/0.25 (cell uv per frame step), a = coverage.
            _mv = Resources.Load<Texture2D>("FoilLabHullRoll_MV");
            if (_mv != null) Material.SetTexture("_MV", _mv);
            else if (!_warnedMv) { _warnedMv = true; Debug.Log("[FoilLab] FoilLabHullRoll_MV not found: hull roll frames crossfade without flow."); }
            Material.SetFloat("_HasMV", _mv != null ? 1f : 0f);

            var idx = new int[Quads * 6];
            for (int q = 0; q < Quads; q++)
            {
                int v = q * 4, o = q * 6;
                idx[o] = v; idx[o + 1] = v + 1; idx[o + 2] = v + 2; idx[o + 3] = v + 2; idx[o + 4] = v + 1; idx[o + 5] = v + 3;
            }
            _mesh = new Mesh { name = "FoilLab Hull Roll Strip", indexFormat = Verts > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _mesh.MarkDynamic();
            _mesh.vertices = _pos;
            _mesh.normals = _nrm;
            _mesh.tangents = _tan;
            _mesh.SetUVs(0, _uv0);
            _mesh.SetUVs(1, _uv1);
            _mesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            _mesh.bounds = Huge;
            _mesh.hideFlags = HideFlags.HideAndDontSave;
        }

        public void Clear()
        {
            for (int i = 0; i < Hulls; i++) _uInit[i] = false;
            if (_mesh != null && _lastUsed > 0) { ClearFrom(0); _lastUsed = 0; Upload(); }
        }

        /// <summary>Forwarded from WakeParticleView.SetSurface: unused now (the strip reads the sea on the CPU).</summary>
        public void SetSurface(int hulls, Vector4[] bow, Vector4[] span, float debug) { }

        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        /// <summary>Height (m) of the foam roll itself at speed U (m/s) and wet-length fraction s (0 stem .. 1 transom).</summary>
        public static float StripHeight(float u, float s)
        {
            float h = Mathf.Clamp(0.06f + 0.012f * Mathf.Pow(Mathf.Max(u, 0f), 1.3f), 0.06f, 0.18f);
            float taper = s < 0.35f ? Mathf.Lerp(0.4f, 1f, Smooth(StartFraction, 0.35f, s)) : Mathf.Lerp(1f, 0.7f, Smooth(0.35f, 1f, s));
            return h * taper;
        }

        /// <summary>Square cell size (m) that shows a roll of height h: one baked cell is 0.40 m of real foam whose roll
        /// stands ~0.12 m, so the cell scales by h / 0.12 and is never stretched along the flow.</summary>
        public static float CellSize(float h) => h * (BakeCellMetres / BakeRollMetres);
        const float BakeCellMetres = 0.40f, BakeRollMetres = 0.12f;

        static uint Hash(uint a, uint b, uint c)
        {
            uint x = a * 0x9E3779B1u ^ b * 0x85EBCA77u ^ c * 0xC2B2AE3Du;
            x ^= x >> 15; x *= 0x2C1B3C6Du; x ^= x >> 12; x *= 0x297A2D39u; x ^= x >> 15;
            return x;
        }
        static float Hash01(uint a, uint b, uint c) => (Hash(a, b, c) & 0xFFFFFFu) / 16777216f;

        static float Noise1(float x, uint seed)
        {
            float f = Mathf.Floor(x);
            int i = (int)f;
            float t = x - f; t = t * t * (3f - 2f * t);
            return Mathf.Lerp(Hash01((uint)i, seed, 11u), Hash01((uint)(i + 1), seed, 11u), t);
        }

        /// <summary>Per frame, after WakeParticleView has run its own pools.</summary>
        public void Push(WaterUniformDriver d, WaveModel waves, FftOceanUpload fft, float dt, Bounds bounds)
        {
            if (!Supported || d == null) return;
            if (!Enabled || Gain <= 0f || d.CamUnder)
            {
                for (int i = 0; i < Hulls; i++) _uInit[i] = false;
                if (_lastUsed > 0) { ClearFrom(0); _lastUsed = 0; Upload(); }
                Emitted = 0;
                return;
            }

            double t = d.SeaTime;
            float loop = Mathf.Max(0.05f, LoopSeconds);
            int q = 0;
            for (int h = 0; h < d.HullFxCount && h < Hulls; h++)
            {
                var hull = d.Hulls[h];
                if (!hull.Wet || hull.Speed < SlowSpeed) { _uInit[h] = false; continue; }
                float uRaw = (float)hull.Speed;
                if (!_uInit[h]) { _uInit[h] = true; _uS[h] = uRaw; }
                else _uS[h] += (uRaw - _uS[h]) * (1f - Mathf.Exp(-Mathf.Max(dt, 0f) / 0.5f));
                float us = _uS[h];
                float ramp = Smooth(SlowSpeed, FullSpeed, us) * Mathf.Min(Gain, 1.5f);
                if (ramp <= 0.001f) continue;
                _scroll[h] = (_scroll[h] + 0.55f * 0.4f * us * Mathf.Max(dt, 0f)) % 10000f;

                Vector3 rightU = SimToUnity.Direction(hull.Right);
                rightU.y = 0f;
                rightU = rightU.sqrMagnitude > 1e-8f ? rightU.normalized : Vector3.right;
                Vector3 fwdU = SimToUnity.Direction(hull.Fwd);
                fwdU.y = 0f;
                fwdU = fwdU.sqrMagnitude > 1e-8f ? fwdU.normalized : Vector3.forward;

                for (int sd = 0; sd < 2; sd++)
                {
                    float side = sd == 0 ? -1f : 1f;
                    if (!BuildLine(d, h, sd, out float total) || total < 0.5f) continue;
                    q = BuildSide(h, sd, side, q, total, us, ramp, rightU, fwdU, t, loop, waves);
                }
            }

            Emitted = q;
            if (q < _lastUsed) ClearFrom(q);
            if (q == 0 && _lastUsed == 0) return;
            _lastUsed = q;
            Upload();
            if (q == 0) return;

            Material.SetFloat("_Opacity", 0.95f);
            Material.SetFloat("_WaterLine", AtlasWaterLine);
            Graphics.RenderMesh(new RenderParams(Material)
            {
                worldBounds = bounds,
                layer = _layer,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            }, _mesh, 0, Matrix4x4.identity);
        }

        // Fills _pp / _pe / _pl for one hull side: Line stations stem -> transom, Catmull-Rom over the driver's sections as
        // ChineSprayView.Gather does (stern k = 0 ... bow, neighbours clamped to the wet span).
        bool BuildLine(WaterUniformDriver d, int h, int sd, out float total)
        {
            total = 0f;
            var sec = d.RenderHullSections;
            int b0 = h * FoilSim.SectionCount, lo = -1, hi = -1;
            for (int k = 0; k < FoilSim.SectionCount; k++)
                if (sec[b0 + k].Area > 0 && sec[b0 + k].HalfBeam > 0) { if (lo < 0) lo = k; hi = k; }
            if (lo < 0 || hi - lo < 3) return false;
            int face = sd;   // 0 = port, 1 = starboard
            for (int j = 0; j < Line; j++)
            {
                double f = hi - (double)j / (Line - 1) * (hi - lo);
                int k = System.Math.Max(lo, System.Math.Min((int)f, hi - 1));
                double w = f - k;
                int k0 = System.Math.Max(lo, k - 1), k3 = System.Math.Min(hi, k + 2);
                var e0 = d.SprayEdges[2 * (b0 + k0) + face]; var e1 = d.SprayEdges[2 * (b0 + k) + face];
                var e2 = d.SprayEdges[2 * (b0 + k + 1) + face]; var e3 = d.SprayEdges[2 * (b0 + k3) + face];
                var edge = new V3(ChineSpray.CatmullRom(e0.x, e1.x, e2.x, e3.x, w), ChineSpray.CatmullRom(e0.y, e1.y, e2.y, e3.y, w),
                                  ChineSpray.CatmullRom(e0.z, e1.z, e2.z, e3.z, w));
                _pp[j] = SimToUnity.Point(edge);
                _pe[j] = (float)((1 - w) * d.SprayExposure[b0 + k] + w * d.SprayExposure[b0 + k + 1]);
                if (j == 0) _pl[0] = 0f;
                else
                {
                    float dx = _pp[j].x - _pp[j - 1].x, dz = _pp[j].z - _pp[j - 1].z;
                    _pl[j] = _pl[j - 1] + Mathf.Sqrt(dx * dx + dz * dz);
                }
            }
            total = _pl[Line - 1];
            return true;
        }

        void At(float m, out Vector3 pos, out float ex)
        {
            int seg = 0;
            while (seg < Line - 2 && _pl[seg + 1] < m) seg++;
            float a = _pl[seg], b = _pl[seg + 1];
            float u = b > a ? Mathf.Clamp01((m - a) / (b - a)) : 0f;
            pos = Vector3.Lerp(_pp[seg], _pp[seg + 1], u);
            ex = Mathf.Lerp(_pe[seg], _pe[seg + 1], u);
        }

        int BuildSide(int h, int sd, float side, int q, float total, float us, float ramp, Vector3 rightU, Vector3 fwdU,
            double t, float loop, WaveModel waves)
        {
            float m0 = StartFraction * total;
            float Spacing = Mathf.Max(MinSpacing, 0.5f * CellSize(StripHeight(us, 0.35f)));
            int count = Mathf.Min(MaxQuads, Mathf.FloorToInt((total - m0) / Spacing) + 1);
            if (count < 2) return q;
            uint hs = (uint)(h * 2 + sd + 1);

            // Sea height under each quad centre: every third quad sampled, linear between.
            int prev = 0; float prevY = 0f;
            for (int i = 0; i < count; i++)
            {
                At(m0 + i * Spacing, out var c, out _);
                if (waves == null) { _qy[i] = c.y; continue; }
                if (i != 0 && i % (int)SeaStepQuads != 0 && i != count - 1) continue;
                waves.SampleWave(c.x, -c.z, t, false, out var sample);
                float y = (float)sample.Height;
                _qy[i] = y;
                for (int k = i == 0 ? 0 : prev + 1; k < i; k++) _qy[k] = Mathf.Lerp(prevY, y, (float)(k - prev) / (i - prev));
                prev = i; prevY = y;
            }

            float cosL = Mathf.Cos(LeanRad), sinL = Mathf.Sin(LeanRad);
            float uCl = Mathf.Max(us, 1.5f);
            float scroll = _scroll[h];
            for (int i = 0; i < count; i++)
            {
                float m = m0 + i * Spacing;
                float s = Mathf.Clamp01(m / total);
                At(m, out var c, out float ex);
                At(m - 0.12f, out var pa, out _);
                At(m + 0.12f, out var pb, out _);
                Vector3 aft = pb - pa; aft.y = 0f;
                aft = aft.sqrMagnitude > 1e-8f ? aft.normalized : -fwdU;
                Vector3 outDir = rightU * side;
                outDir -= aft * Vector3.Dot(outDir, aft);
                outDir = outDir.sqrMagnitude > 1e-8f ? outDir.normalized : rightU * side;

                float hc = CellSize(StripHeight(us, s));
                float lq = hc;
                Vector3 upL = Vector3.up * cosL - outDir * sinL;      // in-plane up: the top leans toward the hull
                Vector3 nrm = outDir * cosL + Vector3.up * sinL;      // outward, tilted to the sky
                Vector3 baseP = new Vector3(c.x, _qy[i], c.z) + outDir * Outboard;
                Vector3 bottom = baseP - upL * (AtlasWaterLine * hc);
                Vector3 top = bottom + upL * hc;
                Vector3 half = aft * (0.5f * lq);

                // Alpha: speed ramp, wetness, ends, low-frequency patches that travel aft.
                float expo = Smooth(0.05f, 0.5f, ex);
                float head = Smooth(StartFraction, 0.22f, s);
                float tail = 1f - Smooth(0.90f, 1.0f, s);
                float nx = m * 0.55f - scroll;
                float nz = Noise1(nx, hs * 7u) * 0.65f + Noise1(nx * 2.3f + 5.1f, hs * 13u) * 0.35f;
                float patch = 0.12f + 0.88f * Smooth(0.30f, 0.60f, nz);
                patch = Mathf.Lerp(1f, patch, Smooth(0.12f, 0.40f, s));
                float alpha = ramp * expo * head * tail * patch;

                // Flipbook phase: stable random offset + time, minus the aft travel time of the flow along the strip.
                float jitter = 0.3f * Hash01((uint)h, (uint)sd, (uint)i);
                double ph = jitter + t / loop - m / (uCl * loop);
                float phase = (float)(ph - System.Math.Floor(ph));
                float seed = Hash01((uint)h + 17u, (uint)sd + 5u, (uint)i + 3u);

                int v = q * 4;
                _pos[v] = bottom - half; _pos[v + 1] = bottom + half; _pos[v + 2] = top - half; _pos[v + 3] = top + half;
                for (int k = 0; k < 4; k++)
                {
                    _nrm[v + k] = nrm;
                    _tan[v + k] = new Vector4(aft.x, aft.y, aft.z, 1f);
                    _uv0[v + k] = new Vector4(k & 1, k >> 1, phase, alpha);
                    _uv1[v + k] = new Vector4(seed, hc, 0f, 0f);
                }
                q++;
            }
            return q;
        }

        void ClearFrom(int firstQuad)
        {
            int from = firstQuad * 4, to = System.Math.Min(_lastUsed * 4, Verts);
            for (int v = from; v < to; v++)
            {
                _pos[v] = Vector3.zero; _uv0[v] = Vector4.zero;
            }
        }

        void Upload()
        {
            _mesh.SetVertices(_pos, 0, Verts, Quiet);
            _mesh.SetNormals(_nrm, 0, Verts, Quiet);
            _mesh.SetTangents(_tan, 0, Verts, Quiet);
            _mesh.SetUVs(0, _uv0, 0, Verts, Quiet);
            _mesh.SetUVs(1, _uv1, 0, Verts, Quiet);
            _mesh.bounds = Huge;
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (Material != null) Object.Destroy(Material);
        }
    }
}
