// KelvinWakeView.cs — the slow boat's wake (a beach cat from a drift to about 4 kt), which is fine ripples, not foam.
// At these speeds the wake's wavelengths (2 pi U^2 / g: 4 cm at 0.5 kt, 2.7 m at 4 kt) are far under the wave-equation wake's
// 23 cm texels, so that field shows nothing. Here every wet hull keeps the path its bow has sailed, and each frame that path is
// drawn top-down as a ribbon into a float target holding smooth track coordinates per hull (one tile each):
//   R  metres sailed since the bow passed (arc length back along the track)
//   G  signed metres to the side of the track
//   BA the track's direction of travel (web frame), its length the source strength there (0 where the hull was dry)
// The water (Include/FoilLabKelvin.hlsl) turns the coordinates into the analytic Kelvin pattern per pixel: diverging wavelets
// inside the 19.5 degree lines from bow and stern, the smoothed lane behind each stern and a few foam flecks. The pattern is
// evaluated, never stored, so it stays sharp at any zoom, bends with the track through a turn, and the two hulls' fans cross.
// Plain history only: nothing here feeds the sim. No allocation per frame.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class KelvinWakeView : System.IDisposable
    {
        public const int MaxHulls = 3, MaxPoints = 128;
        public readonly bool Supported;
        public readonly int N;          // texels per side of one hull's tile
        public readonly float Size;     // window side, m

        // ---- look (sent every frame) ----
        /// <summary>Peak slope of the diverging wavelets near the hull (rise over run). A slender hull's wake slope is about the
        /// same at any slow speed; only the wavelength grows with speed.</summary>
        public float WaveletSlope = 0.32f;
        /// <summary>0..1: how much the lane behind each stern calms the ambient ripples.</summary>
        public float Lane = 1f;
        /// <summary>Foam fleck density (1: the 4 kt drone reference).</summary>
        public float Flecks = 1f;
        /// <summary>Seconds over which the wavelets die away behind the boat.</summary>
        public float LifeSeconds = 6f;
        /// <summary>Transverse (across the track) waves as a share of the diverging ones at Froude 0.4.</summary>
        public float Transverse = 0.15f;
        /// <summary>The shortest wavelength the hull makes, m (shorter ones are cut off smoothly).</summary>
        public float MinWavelength = 0.12f;
        /// <summary>How much a wavelet's face lightens or darkens the water colour seen from above.</summary>
        public float BodyContrast = 0.40f;
        /// <summary>The churned water right behind the transom and rudder.</summary>
        public float SternChurn = 1f;
        /// <summary>0..1: how much of the wave-equation wake's foam and bubbles (white water) a hull below about Froude 0.34 keeps.
        /// 0: none, as on the water; it returns by Froude 0.5 whatever this is.</summary>
        public float SlowWhiteWater = 0f;

        const float Spacing = 0.6f;     // m between stored points
        const float MaxArc = 72f;       // m of track kept
        const float MaxAge = 45f;       // s of track kept
        const float Jump = 6f;          // m: a bow move over this in one frame is a teleport
        const float Kelvin = 0.42f;     // ribbon half width per metre of arc: tan 19.47 deg (0.354) plus the soft edge outside it
        const int Across = 3;
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
                                      | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        sealed class Track
        {
            public readonly float[] X = new float[MaxPoints], Z = new float[MaxPoints], S = new float[MaxPoints], T = new float[MaxPoints];
            public int Head, Count;
            public float Cx, Cz, Cs, Fx = 1, Fz, Speed, Length, Beam;
            public bool Live, Has;
            public void Clear() { Head = Count = 0; Has = false; Live = false; Speed = 0; }
        }

        readonly Track[] _tracks = new Track[MaxHulls];
        readonly Mesh[] _meshes = new Mesh[MaxHulls];
        readonly int[] _indexCount = new int[MaxHulls];
        readonly float[] _pos = new float[(MaxPoints + 1) * Across * 3], _uv = new float[(MaxPoints + 1) * Across * 4];
        readonly int[] _idx = new int[MaxPoints * (Across - 1) * 6];
        readonly float[] _px = new float[MaxPoints + 1], _pz = new float[MaxPoints + 1], _ps = new float[MaxPoints + 1], _pa = new float[MaxPoints + 1];
        readonly Vector4[] _hull = new Vector4[MaxHulls];
        readonly Vector4[] _rudder = new Vector4[MaxHulls];
        readonly RenderTexture _rt;
        readonly Material _mat;
        readonly CommandBuffer _cmd = new CommandBuffer { name = "FoilLab Kelvin Tracks" };
        double _lastT = double.NaN;

        static readonly int IdTex = Shader.PropertyToID("_FLKelvinTex"), IdXf = Shader.PropertyToID("_FLKelvinXf"),
            IdHull = Shader.PropertyToID("_FLKelvinHull"), IdLook = Shader.PropertyToID("_FLKelvinLook"),
            IdLook2 = Shader.PropertyToID("_FLKelvinLook2"), IdRasterXf = Shader.PropertyToID("_FLKelvinRasterXf"), IdLook3 = Shader.PropertyToID("_FLKelvinLook3"),
            IdRudder = Shader.PropertyToID("_FLKelvinRudder");

        public KelvinWakeView(bool small, Shader trackShader)
        {
            N = small ? 256 : 512;
            Size = 96f;
            var fmt = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat) ? RenderTextureFormat.ARGBFloat : RenderTextureFormat.ARGBHalf;
            Supported = trackShader != null && trackShader.isSupported && SystemInfo.SupportsRenderTextureFormat(fmt);
            Shader.SetGlobalVector(IdXf, Vector4.zero);
            if (!Supported) return;
            for (int h = 0; h < MaxHulls; h++)
            {
                _tracks[h] = new Track();
                var m = new Mesh { name = "FoilLab Kelvin Track " + h, hideFlags = HideFlags.HideAndDontSave };
                m.MarkDynamic();
                m.SetVertexBufferParams((MaxPoints + 1) * Across,
                    new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3, 0),
                    new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4, 1));
                m.SetIndexBufferParams(_idx.Length, IndexFormat.UInt32);
                m.subMeshCount = 1;
                m.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
                _meshes[h] = m;
            }
            _mat = new Material(trackShader) { name = "FoilLab Kelvin Track (runtime)", hideFlags = HideFlags.HideAndDontSave };
            _rt = new RenderTexture(N * MaxHulls, N, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = "FoilLab Kelvin Tracks", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, hideFlags = HideFlags.HideAndDontSave,
            };
            _rt.Create();
        }

        static float Smooth(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        /// <summary>Once a frame, after the driver has this frame's hulls. on: the realistic water is drawing.</summary>
        public void Render(WaterUniformDriver d, bool on)
        {
            if (!Supported) return;
            if (!on || d == null) { Shader.SetGlobalVector(IdXf, Vector4.zero); return; }
            double t = d.SeaTime;
            // sim time stepping back or leaping (a reset, a capture seeking its start) leaves no believable history
            if (double.IsNaN(_lastT) || t < _lastT - 1e-3 || t - _lastT > 2.0) for (int h = 0; h < MaxHulls; h++) _tracks[h].Clear();
            float dt = double.IsNaN(_lastT) ? 0f : Mathf.Clamp((float)(t - _lastT), 0f, 0.1f);
            _lastT = t;

            int count = Mathf.Min(d.HullFxCount, MaxHulls);
            for (int h = 0; h < MaxHulls; h++)
            {
                var tr = _tracks[h];
                tr.Live = false;
                if (h < count) Feed(tr, d.Hulls[h], (float)t, dt, (float)d.CurrentX, (float)d.CurrentZ);
                else if (dt > 0f) Drift(tr, dt, (float)d.CurrentX, (float)d.CurrentZ);
                while (tr.Count > 0 && (float)t - tr.T[(tr.Head - tr.Count + MaxPoints) % MaxPoints] > MaxAge) tr.Count--;
            }

            float cx = (float)(d.BoatPosX - d.BoatFwdX * Size * 0.3), cz = (float)(d.BoatPosZ - d.BoatFwdZ * Size * 0.3);
            var xf = new Vector4(cx - Size * 0.5f, cz - Size * 0.5f, 1f / Size, MaxHulls);

            _cmd.Clear();
            _cmd.SetRenderTarget(_rt);
            // uncovered: far to the side of any track (so the pattern's own edge has closed long before) and no strength
            _cmd.ClearRenderTarget(false, true, new Color(0f, 1e4f, 0f, 0f));
            _cmd.SetGlobalVector(IdRasterXf, xf);
            for (int h = 0; h < MaxHulls; h++)
            {
                var tr = _tracks[h];
                int ni = Build(tr, (float)t, h);
                _hull[h] = ni > 0 ? new Vector4(tr.Speed, tr.Length, tr.Beam, 1f) : Vector4.zero;
                _rudder[h] = ni > 0 && h < count ? RudderFor(d, d.Hulls[h], tr.Beam) : Vector4.zero;
                if (ni <= 0) continue;
                _cmd.SetViewport(new Rect(h * N, 0, N, N));
                _cmd.DrawMesh(_meshes[h], Matrix4x4.identity, _mat, 0, 0);
            }
            Graphics.ExecuteCommandBuffer(_cmd);

            Shader.SetGlobalTexture(IdTex, _rt);
            Shader.SetGlobalVector(IdXf, xf);
            Shader.SetGlobalVectorArray(IdHull, _hull);
            Shader.SetGlobalVectorArray(IdRudder, _rudder);
            Shader.SetGlobalVector(IdLook, new Vector4(WaveletSlope, Lane, Flecks, Mathf.Max(LifeSeconds, 0.5f)));
            Shader.SetGlobalVector(IdLook3, new Vector4(Mathf.Clamp01(SlowWhiteWater), 0f, 0f, 0f));
            Shader.SetGlobalVector(IdLook2, new Vector4(Transverse, 6.2831853f / Mathf.Max(MinWavelength, 0.02f), BodyContrast, SternChurn));
        }

        /// <summary>x: m the rudder blade sits behind the stern, y: its 0..1 strength, w: 1 when a blade of this hull is in the water.</summary>
        static Vector4 RudderFor(WaterUniformDriver d, in WaterUniformDriver.HullFx hull, float beam)
        {
            float sx = (float)hull.Stern.x, sz = (float)hull.Stern.z;
            float fx = (float)(hull.Bow.x - hull.Stern.x), fz = (float)(hull.Bow.z - hull.Stern.z);
            float len = Mathf.Sqrt(fx * fx + fz * fz);
            if (len < 0.2f) return Vector4.zero;
            fx /= len; fz /= len;
            float maxLat = Mathf.Max(0.5f, beam);
            int n = d.RudderPierceCount;
            for (int i = 0; i < n; i++)
            {
                if (!d.RudderPierce(i, out var p, out double s)) break;
                float dx = (float)p.x - sx, dz = (float)p.z - sz;
                float along = dx * fx + dz * fz, lateral = Mathf.Abs(dx * fz - dz * fx);
                if (lateral < maxLat && along >= -1.0f && along <= 0.5f) return new Vector4(-along, (float)s, 0f, 1f);
            }
            return Vector4.zero;
        }

        void Drift(Track tr, float dt, float cx, float cz)
        {
            if (cx == 0f && cz == 0f) return;
            for (int j = 0; j < tr.Count; j++) { int i = (tr.Head - 1 - j + 2 * MaxPoints) % MaxPoints; tr.X[i] += cx * dt; tr.Z[i] += cz * dt; }
        }

        void Feed(Track tr, in WaterUniformDriver.HullFx h, float t, float dt, float curX, float curZ)
        {
            float bx = (float)h.Bow.x, bz = (float)h.Bow.z;
            float lx = (float)(h.Bow.x - h.Stern.x), lz = (float)(h.Bow.z - h.Stern.z);
            float len = Mathf.Sqrt(lx * lx + lz * lz);
            bool wet = h.Wet && h.Immersion > 0.003 && len > 0.05f;
            if (tr.Has && (bx - tr.Cx) * (bx - tr.Cx) + (bz - tr.Cz) * (bz - tr.Cz) > Jump * Jump) tr.Clear();
            Drift(tr, dt, curX, curZ);   // the wake stays with the water it was made in
            float speed = (float)h.Speed;
            if (wet)
            {
                tr.Speed = tr.Has && dt > 0f ? tr.Speed + (speed - tr.Speed) * (1f - Mathf.Exp(-dt / 1.2f)) : speed;
                tr.Length = len;
                tr.Beam = Mathf.Max(0.04f, (float)System.Math.Max(h.MidBeam, h.ShoulderBeam));
                tr.Fx = lx / len; tr.Fz = lz / len;
            }
            tr.Cx = bx; tr.Cz = bz; tr.Cs = wet ? Smooth(0f, 0.05f, (float)h.Immersion) : 0f;
            tr.Live = true; tr.Has = true;
            bool drop = tr.Count == 0;
            if (!drop)
            {
                int last = (tr.Head - 1 + MaxPoints) % MaxPoints;
                float ddx = bx - tr.X[last], ddz = bz - tr.Z[last];
                drop = ddx * ddx + ddz * ddz >= Spacing * Spacing;
            }
            if (!drop) return;
            int i = tr.Head;
            tr.X[i] = bx; tr.Z[i] = bz; tr.S[i] = tr.Cs; tr.T[i] = t;
            tr.Head = (i + 1) % MaxPoints;
            tr.Count = Mathf.Min(MaxPoints, tr.Count + 1);
        }

        /// <summary>The track as a ribbon, oldest row first so the newest water wins where a turn folds it. Returns the index count.</summary>
        int Build(Track tr, float t, int h)
        {
            int n = 0;
            if (tr.Live) { _px[n] = tr.Cx; _pz[n] = tr.Cz; _ps[n] = tr.Cs; _pa[n] = 0f; n++; }
            float arc = 0f;
            for (int j = 0; j < tr.Count && n <= MaxPoints; j++)
            {
                int i = (tr.Head - 1 - j + 2 * MaxPoints) % MaxPoints;
                float x = tr.X[i], z = tr.Z[i];
                if (n > 0)
                {
                    float ddx = x - _px[n - 1], ddz = z - _pz[n - 1], dl = Mathf.Sqrt(ddx * ddx + ddz * ddz);
                    if (n == 1 && tr.Live && dl < 0.05f) continue;   // the live bow sits on its newest stored point
                    arc += dl;
                }
                if (arc > MaxArc) break;
                float age = t - tr.T[i];
                _px[n] = x; _pz[n] = z; _pa[n] = arc;
                _ps[n] = tr.S[i] * (1f - Smooth(0.8f * MaxAge, MaxAge, age));
                n++;
            }
            _indexCount[h] = 0;
            if (n < 2) return 0;
            float end = _pa[n - 1];
            for (int j = 0; j < n; j++)
            {
                int a = Mathf.Max(j - 1, 0), b = Mathf.Min(j + 1, n - 1);
                float tx = _px[a] - _px[b], tz = _pz[a] - _pz[b], tl = Mathf.Sqrt(tx * tx + tz * tz);   // toward the newer point: the way the boat went
                if (tl > 1e-4f) { tx /= tl; tz /= tl; } else { tx = tr.Fx; tz = tr.Fz; }
                float lx = -tz, lz = tx;
                float s = Mathf.Max(_ps[j] * Smooth(0f, 8f, end - _pa[j] + (end >= MaxArc - Spacing ? 0f : 8f)), 0f);
                float hw = 2.5f + Kelvin * _pa[j];
                for (int q = 0; q < Across; q++)
                {
                    float y = (q - 1) * hw;
                    int v = j * Across + q;
                    _pos[v * 3] = _px[j] + lx * y; _pos[v * 3 + 1] = 0f; _pos[v * 3 + 2] = _pz[j] + lz * y;
                    _uv[v * 4] = _pa[j]; _uv[v * 4 + 1] = y; _uv[v * 4 + 2] = tx * s; _uv[v * 4 + 3] = tz * s;
                }
            }
            int ni = 0;
            for (int j = n - 1; j >= 1; j--)
            {
                int b0 = (j - 1) * Across, b1 = j * Across;
                for (int q = 0; q < Across - 1; q++)
                {
                    _idx[ni++] = b0 + q; _idx[ni++] = b1 + q; _idx[ni++] = b0 + q + 1;
                    _idx[ni++] = b0 + q + 1; _idx[ni++] = b1 + q; _idx[ni++] = b1 + q + 1;
                }
            }
            var m = _meshes[h];
            m.SetVertexBufferData(_pos, 0, 0, n * Across * 3, 0, Quiet);
            m.SetVertexBufferData(_uv, 0, 0, n * Across * 4, 1, Quiet);
            m.SetIndexBufferData(_idx, 0, 0, ni, Quiet);
            m.SetSubMesh(0, new SubMeshDescriptor(0, ni, MeshTopology.Triangles), Quiet);
            _indexCount[h] = ni;
            return ni;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(IdXf, Vector4.zero);
            if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
            if (_mat != null) Object.Destroy(_mat);
            for (int h = 0; h < MaxHulls; h++) if (_meshes[h] != null) Object.Destroy(_meshes[h]);
            _cmd.Release();
        }
    }
}
