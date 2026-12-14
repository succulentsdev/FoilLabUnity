// WakeMaskView.cs — the world-space wake mask: every frame the foam trail ribbons (FoamTrails.cs) are drawn top-down by
// WakeMask.shader into one RGBA8 target that follows the boat, and the water
// (WaterRealistic, Include/FoilLabWake.hlsl) turns it into the two wake layers: a turquoise bubble trail under crisp
// world-space foam lace that erodes with age. The ribbon is no longer drawn on screen while the realistic water pass is
// on, so its quads, its 5-vertex width and its ribbon-local pattern never show; the web pass (FoilLab/Water's own) still
// gets the old visible ribbon. EnvironmentView owns it. Everything is allocated once: no per-frame GC.
//
// The mask draws its own mesh over the trails' vertex arrays (no copy of positions), with its own triangles and strengths:
//  - a trail broken by a frame hitch (FoamTrails starts a new run when a feed comes more than 0.5 s late) is bridged
//    across the gap, so no dark slash crosses the wake; a real jump (a reset elsewhere, > 40 m) stays broken;
//  - a short dip in strength (a hull lifting off one wave) is filled from both sides, for the same reason;
//  - the last metres of every trail fade out, so a trail whose oldest points were dropped (its point budget) still
//    ends softly instead of on a straight line;
//  - each trail keeps opening at the Kelvin angle (half width 0.354 x distance from the boat, up to 40 m) instead of
//    stopping at FoamTrails' 5.5 m cap, so a hull's V keeps diverging and the V's of a cat's or tri's hulls cross.
// FoamTrails itself is untouched (its output stays identical to the web build's, as the parity tests check).
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class WakeMaskView : System.IDisposable
    {
        public readonly bool Supported;
        public readonly int N;          // texels per side
        public readonly float Size;     // window side, m
        // Look (sent to the water every frame; WaterRealistic declares no Properties for them, so set them here)
        public float FoamScale = 1f;            // cell size multiplier (1: ~1.25 m cells, ~0.45 m fine cells)
        public float EdgeSoftness = 0.035f;     // filament edge width in cell units (crisp lace: small)
        public float Erosion = 1f;              // how fast the lace thins with age
        public float Spread = 0.05f;            // outward drift of the lace, m/s of age (capped at 1.5 m)
        public Color AirDeep = new Color32(0x0E, 0x5A, 0x68, 0xFF);     // aerated water, old / deep
        public Color AirShallow = new Color32(0x2A, 0x8F, 0x9D, 0xFF);  // aerated water, fresh
        public float AirStrength = 0.75f;

        readonly RenderTexture _rt;
        readonly Material _mat;
        readonly CommandBuffer _cmd = new CommandBuffer { name = "FoilLab Wake Mask" };
        readonly FoamTrails _trails;
        readonly Mesh _mesh;
        readonly float[] _p, _a, _b;  // copies of the trails' streams: widened positions, half widths (A.z), strengths (B.z)
        readonly int[] _idx;
        readonly float[] _rowA, _rowF, _rowD;
        readonly GameObject _ribbonGo;
        const int Across = FoamTrails.Across;
        const float BridgeMax = 40f;  // m: a gap up to this between two points of one trail is a hitch, not a jump
        const float DipFill = 15f;    // m: e-folding length over which a dip in strength is filled
        const float Kelvin = 0.354f;  // tan 19.47°: half width per metre behind the boat
        const float WidthMax = 40f;   // m: the V stops opening here (its foam has eroded long before)
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
                                      | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
        readonly float _texel;
        Vector4 _xf;
        bool _ribbonHidden;

        static readonly int IdXf = Shader.PropertyToID("uWakeMaskXf"), IdDrift = Shader.PropertyToID("uWakeMaskDrift"),
            IdMask = Shader.PropertyToID("uWakeMask"), IdLook = Shader.PropertyToID("uWakeLook"),
            IdAirDeep = Shader.PropertyToID("uWakeAirDeep"), IdAirShallow = Shader.PropertyToID("uWakeAirShallow");

        /// <summary>small: phone / ≤ 4 cores (512² over 200 m), else 1024² over 300 m (0.29 m texels; the lace itself is
        /// procedural, the mask only carries smooth coverage and age).</summary>
        public WakeMaskView(bool small, Shader maskShader, FoamSprayView fx)
        {
            N = small ? 512 : 1024;
            Size = small ? 200f : 300f;
            _texel = Size / N;
            _trails = fx != null ? fx.Trails : null;
            _ribbonGo = fx != null ? fx.TrailObject : null;
            Supported = maskShader != null && maskShader.isSupported && _trails != null
                        && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32);
            if (!Supported) return;
            int nv = _trails.NV, rows = nv / Across;
            _p = new float[nv * 3]; _a = new float[nv * 4]; _b = new float[nv * 4];
            _idx = new int[rows * (Across - 1) * 6];
            _rowA = new float[rows]; _rowF = new float[rows]; _rowD = new float[rows];
            _mesh = new Mesh { name = "FoilLab Wake Mask Trails", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(nv,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4, 1),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4, 2));
            _mesh.SetIndexBufferParams(_idx.Length, IndexFormat.UInt32);
            _mesh.subMeshCount = 1;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
            _mat = new Material(maskShader) { name = "FoilLab Wake Mask (runtime)", hideFlags = HideFlags.HideAndDontSave };
            _rt = new RenderTexture(N, N, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Wake Mask", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            _rt.Create();
        }

        /// <summary>After FoamSprayView.Push: redraw the mask around the boat and hand it to the water.
        /// realistic: the water's realistic pass is the one drawing (then the on-screen ribbon is hidden).</summary>
        /// <param name="drawMask">false: the wave-equation wake (WakeWaveSimulator) carries the wake, so the ribbons' mask is
        /// left off (the ribbon stays hidden and the look and bubble colours are still set).</param>
        public void Render(WaterUniformDriver d, Material water, bool realistic, bool drawMask = true)
        {
            bool on = Supported && realistic && water != null;
            if (_ribbonGo != null && _ribbonHidden != on) { _ribbonGo.SetActive(!on); _ribbonHidden = on; }
            if (!on) { if (water != null) water.SetVector(IdXf, Vector4.zero); return; }
            if (!drawMask)
            {
                water.SetVector(IdXf, Vector4.zero);
                Shader.SetGlobalVector(IdDrift, new Vector4((float)d.FoamDriftX, (float)d.FoamDriftZ, 0, 0));   // the lace drifts with the water
                SetLook(water);
                return;
            }

            // window: centred a quarter of its size behind the boat (the trail lies aft), snapped to whole texels so the
            // ribbons rasterise to the same texels from frame to frame
            float cx = (float)(d.BoatPosX - d.BoatFwdX * Size * 0.25), cz = (float)(d.BoatPosZ - d.BoatFwdZ * Size * 0.25);
            float ox = Mathf.Round((cx - Size * 0.5f) / _texel) * _texel, oz = Mathf.Round((cz - Size * 0.5f) / _texel) * _texel;
            _xf = new Vector4(ox, oz, 1f / Size, 1f);

            _cmd.Clear();
            _cmd.SetRenderTarget(_rt);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            _cmd.SetGlobalVector(IdXf, _xf);
            _cmd.SetGlobalVector(IdDrift, new Vector4((float)d.FoamDriftX, (float)d.FoamDriftZ, 0, 0));
            if (UploadTrails() > 0) _cmd.DrawMesh(_mesh, Matrix4x4.identity, _mat, 0, 0);
            Graphics.ExecuteCommandBuffer(_cmd);

            water.SetTexture(IdMask, _rt);
            water.SetVector(IdXf, _xf);
            SetLook(water);
        }

        void SetLook(Material water)
        {
            water.SetVector(IdLook, new Vector4(FoamScale, EdgeSoftness, Erosion, Spread));
            water.SetVector(IdAirDeep, new Vector4(AirDeep.linear.r, AirDeep.linear.g, AirDeep.linear.b, AirStrength));
            water.SetVector(IdAirShallow, new Vector4(AirShallow.linear.r, AirShallow.linear.g, AirShallow.linear.b, 0));
        }

        /// <summary>Fill the mask's mesh from this frame's trails (FoamTrails.Build already ran). Returns the index count.</summary>
        int UploadTrails()
        {
            var tr = _trails;
            int n = tr.Vertices, rows = n / Across;
            if (rows < 2) return 0;
            float[] P = tr.Pos, A = tr.A, B = tr.B;
            System.Array.Copy(P, _p, n * 3);
            System.Array.Copy(A, _a, n * 4);
            System.Array.Copy(B, _b, n * 4);
            const int mid = Across / 2;

            // runs: consecutive rows of one trail (same seed, age falling toward the boat). Per row: distance along the run
            int start = 0, ni = 0;
            for (int r = 1; r <= rows; r++)
            {
                bool end = r == rows;
                if (!end)
                {
                    int c = r * Across + mid, p = c - Across;
                    end = A[c * 4 + 3] != A[p * 4 + 3] || B[c * 4] > B[p * 4] + 1e-3f;
                }
                if (!end) continue;
                ni = Run(start, r, ni, P, B);
                start = r;
            }

            _mesh.SetVertexBufferData(_p, 0, 0, n * 3, 0, Quiet);
            _mesh.SetVertexBufferData(_a, 0, 0, n * 4, 1, Quiet);
            _mesh.SetVertexBufferData(_b, 0, 0, n * 4, 2, Quiet);
            _mesh.SetIndexBufferData(_idx, 0, 0, ni, Quiet);
            _mesh.SetSubMesh(0, new SubMeshDescriptor(0, ni, MeshTopology.Triangles), Quiet);
            return ni;
        }

        // one trail, rows [r0, r1): strengths (dip fill, tail fade) into _b, triangles into _idx from ni
        int Run(int r0, int r1, int ni, float[] P, float[] B)
        {
            const int mid = Across / 2;
            if (r1 - r0 < 2) { for (int q = 0; q < Across; q++) _b[(r0 * Across + q) * 4 + 2] = 0f; return ni; }
            // distance along the trail (bridged gaps count; a jump restarts nothing here, it is only left unjoined)
            _rowD[r0] = 0f;
            for (int r = r0; r < r1; r++)
            {
                int c = r * Across + mid;
                _rowA[r] = B[c * 4 + 2];
                if (r > r0)
                {
                    int p = c - Across;
                    float dx = P[c * 3] - P[p * 3], dz = P[c * 3 + 2] - P[p * 3 + 2];
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    _rowD[r] = _rowD[r - 1] + Mathf.Min(d, BridgeMax);
                }
            }
            // fill dips: a row keeps the smaller of the strongest strengths reaching it from either side (a closing), so
            // a gap between two strong stretches fills while a real start or end of the foam stays where it is
            float f = 0f;
            for (int r = r0; r < r1; r++)
            {
                if (r > r0) f *= Mathf.Exp(-(_rowD[r] - _rowD[r - 1]) / DipFill);
                f = Mathf.Max(f, _rowA[r]); _rowF[r] = f;
            }
            f = 0f;
            float len = _rowD[r1 - 1], tailLen = Mathf.Clamp(0.15f * len, 4f, 20f);
            for (int r = r1 - 1; r >= r0; r--)
            {
                if (r < r1 - 1) f *= Mathf.Exp(-(_rowD[r + 1] - _rowD[r]) / DipFill);
                f = Mathf.Max(f, _rowA[r]);
                float a = Mathf.Max(_rowA[r], Mathf.Min(_rowF[r], f));
                // the trail's last metres (its oldest end) fade to nothing
                float x = Mathf.Clamp01(_rowD[r] / tailLen);
                a *= x * x * (3f - 2f * x);
                for (int q = 0; q < Across; q++) _b[(r * Across + q) * 4 + 2] = a;
                // the V keeps opening: scale the row about its centre to the Kelvin half width for its distance behind
                // the boat (the newest row is at the boat); never narrower than FoamTrails made it
                int c = r * Across + mid;
                float hw0 = _a[c * 4 + 2];
                float hw = Mathf.Max(hw0, Mathf.Min(0.3f + Kelvin * (len - _rowD[r]), WidthMax));
                if (hw0 > 1e-4f && hw > hw0)
                {
                    float k = hw / hw0, cx = P[c * 3], cz = P[c * 3 + 2];
                    for (int q = 0; q < Across; q++)
                    {
                        int v = r * Across + q;
                        _p[v * 3] = cx + (P[v * 3] - cx) * k; _p[v * 3 + 2] = cz + (P[v * 3 + 2] - cz) * k;
                        _a[v * 4 + 2] = hw;
                    }
                }
            }
            // triangles between consecutive rows, across hitches too (only a jump stays open)
            for (int r = r0 + 1; r < r1; r++)
            {
                int c = r * Across + mid, p = c - Across;
                float dx = P[c * 3] - P[p * 3], dz = P[c * 3 + 2] - P[p * 3 + 2];
                if (dx * dx + dz * dz > BridgeMax * BridgeMax) continue;
                int b0 = (r - 1) * Across, b1 = r * Across;
                for (int q = 0; q < Across - 1; q++)
                {
                    _idx[ni++] = b0 + q; _idx[ni++] = b1 + q; _idx[ni++] = b0 + q + 1;
                    _idx[ni++] = b0 + q + 1; _idx[ni++] = b1 + q; _idx[ni++] = b1 + q + 1;
                }
            }
            return ni;
        }

        public void Dispose()
        {
            if (_ribbonGo != null && _ribbonHidden) _ribbonGo.SetActive(true);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_mat != null) Object.Destroy(_mat);
            if (_mesh != null) Object.Destroy(_mesh);
            _cmd.Release();
        }
    }
}
