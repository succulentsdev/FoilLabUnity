// BowWaveView.cs — the Unity half of bow wave Layers 2 to 4 (Layer 1, the curl itself, is BowSheetView). EnvironmentView owns
// it and calls Step once a frame after WaterUniformDriver.Update: it turns the driver's wet hulls into BowWaveCore hulls,
// steps the core (which spawns crest foam, droplets and mist and keeps the soak state), then:
//   - uploads only the particle slots spawned this frame (the GPU flies them: BowCrestFoam.shader, BowSpray.shader),
//   - sorts the live crest foam sheets back to front (they are large and overlap; spray is faint and left unsorted),
//   - fills a small water height grid around the boat (the particles die where they fall back in and crest foam lands on
//     the surface; the hull soak measures from it),
//   - sets the hull soak globals BoatLit reads (FoilLabBowSoak.hlsl).
// The foam the bow wave leaves on the water behind the boat is the trailing wake's (its own task), not drawn here.
// Everything is in absolute Unity world space at the origin with huge bounds; arrays are allocated once; nothing allocates per
// frame. The core is web frame (SimToUnity mirrors z).
using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using FoilLab.Sim;

namespace FoilLab
{
    public sealed class BowWaveView : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct PVert { public Vector3 Pos; public Vector4 A, B, C, D; }      // TEXCOORD0 … 3

        public readonly BowWaveCore Core;
        public readonly Material FoamMaterial, SprayMaterial;
        /// <summary>Hull soak look: base colour multiplier, smoothness, metallic boost (BoatLit, Layer 4).</summary>
        public float SoakDarken = 0.62f, SoakSmoothness = 0.95f, SoakMetal = 0.12f;
        /// <summary>Water height grid: texels per side and the side length (m), centred this far aft of the boat (m).</summary>
        public const int GridN = 16;
        public float GridExtent = 30f, GridAft = 6f;

        static readonly VertexAttributeDescriptor[] PLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
        };
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);
        static readonly Vector2[] Corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };

        readonly Mesh _foamMesh, _sprayMesh;
        readonly GameObject _foamGo, _sprayGo;
        readonly MeshRenderer _foamR, _sprayR;
        readonly PVert[] _foamV, _sprayV;
        readonly ushort[] _foamIdx;
        readonly float[] _sortKey;
        readonly int[] _sortItem;
        readonly BowHull[] _hulls = new BowHull[BowWaveCore.MaxHulls];
        readonly Texture2D _grid;
        readonly float[] _gridH = new float[GridN * GridN];
        readonly Vector4[] _soakA = new Vector4[3], _soakB = new Vector4[3], _soakC = new Vector4[3];

        public BowWaveView(Transform parent, Shader foamShader, Shader sprayShader, int seed)
        {
            Core = new BowWaveCore(new Mulberry32((uint)seed));
            FoamMaterial = new Material(foamShader) { name = "FoilLab Bow Crest Foam (runtime)", hideFlags = HideFlags.HideAndDontSave };
            SprayMaterial = new Material(sprayShader) { name = "FoilLab Bow Spray (runtime)", hideFlags = HideFlags.HideAndDontSave };

            // crest foam: one quad per sheet, indices rewritten each frame (live sheets only, back to front)
            int nf = Core.Foam.Max;
            _foamV = new PVert[nf * 4];
            _foamIdx = new ushort[nf * 6];
            _sortKey = new float[nf]; _sortItem = new int[nf];
            for (int i = 0; i < nf; i++) InitCorners(_foamV, i);
            CopyRing(Core.Foam, _foamV, 0, 0, nf - 1, false);
            _foamMesh = NewMesh("FoilLab Bow Crest Foam", PLayout, _foamV.Length);
            _foamMesh.SetVertexBufferData(_foamV, 0, 0, _foamV.Length, 0, Quiet);
            _foamMesh.SetIndexBufferParams(_foamIdx.Length, IndexFormat.UInt16);
            _foamMesh.SetIndexBufferData(_foamIdx, 0, 0, _foamIdx.Length, Quiet);
            _foamMesh.subMeshCount = 1;
            _foamMesh.SetSubMesh(0, new SubMeshDescriptor(0, 0), Quiet);
            _foamMesh.bounds = Huge;

            // spray: droplets then mist in one mesh, static quads (dead ones collapse in the shader)
            int nd = Core.Drops.Max, nm = Core.Mist.Max, ns = nd + nm;
            _sprayV = new PVert[ns * 4];
            for (int i = 0; i < ns; i++) InitCorners(_sprayV, i);
            CopyRing(Core.Drops, _sprayV, 0, 0, nd - 1, true);
            CopyRing(Core.Mist, _sprayV, nd, 0, nm - 1, true);
            var sidx = new ushort[ns * 6];
            for (int i = 0; i < ns; i++) Quad(sidx, i, i);
            _sprayMesh = NewMesh("FoilLab Bow Spray", PLayout, _sprayV.Length);
            _sprayMesh.SetVertexBufferData(_sprayV, 0, 0, _sprayV.Length, 0, Quiet);
            _sprayMesh.SetIndexBufferParams(sidx.Length, IndexFormat.UInt16);
            _sprayMesh.SetIndexBufferData(sidx, 0, 0, sidx.Length, Quiet);
            _sprayMesh.subMeshCount = 1;
            _sprayMesh.SetSubMesh(0, new SubMeshDescriptor(0, sidx.Length), Quiet);
            _sprayMesh.bounds = Huge;

            _foamGo = MakeObject(parent, "BowCrestFoam", _foamMesh, FoamMaterial, out _foamR);
            _sprayGo = MakeObject(parent, "BowSpray", _sprayMesh, SprayMaterial, out _sprayR);

            _grid = new Texture2D(GridN, GridN, TextureFormat.RFloat, false, true)
            { name = "FoilLab Bow Water Height", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            Shader.SetGlobalTexture(BowWaveIds._FlBowWaterH, _grid);
            Shader.SetGlobalVector(BowWaveIds._FlBowWaterGrid, Vector4.zero);
            Shader.SetGlobalFloat(BowWaveIds._FlBowWaterRest, 0f);
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakA, _soakA);
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakB, _soakB);
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakC, _soakC);
            Shader.SetGlobalVector(BowWaveIds._FlBowSoakParams, Vector4.zero);
        }

        static Mesh NewMesh(string name, VertexAttributeDescriptor[] layout, int verts)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.MarkDynamic();
            m.SetVertexBufferParams(verts, layout);
            return m;
        }

        static GameObject MakeObject(Transform parent, string name, Mesh mesh, Material mat, out MeshRenderer r)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }

        static void InitCorners(PVert[] v, int i)
        {
            for (int c = 0; c < 4; c++) v[i * 4 + c].D = new Vector4(0, 0, Corners[c].x, Corners[c].y);
        }

        static void Quad(ushort[] idx, int slot, int quad)
        {
            int b = quad * 4, o = slot * 6;
            idx[o] = (ushort)b; idx[o + 1] = (ushort)(b + 1); idx[o + 2] = (ushort)(b + 2);
            idx[o + 3] = (ushort)b; idx[o + 4] = (ushort)(b + 2); idx[o + 5] = (ushort)(b + 3);
        }

        /// <summary>Ring slots lo … hi into quads starting at quad base, mirrored into Unity's frame.</summary>
        static void CopyRing(BowParticleRing r, PVert[] v, int quadBase, int lo, int hi, bool spray)
        {
            for (int i = lo; i <= hi; i++)
            {
                var pos = new Vector3(r.Pos[i * 3], r.Pos[i * 3 + 1], -r.Pos[i * 3 + 2]);
                var a = new Vector4(r.Vel[i * 3], r.Vel[i * 3 + 1], -r.Vel[i * 3 + 2], r.P[i * 4]);
                Vector4 b, c;
                if (spray)
                {   // life, size, seed, kind
                    b = new Vector4(r.P[i * 4 + 1], r.P[i * 4 + 2], r.P[i * 4 + 3], r.Q[i * 4]);
                    c = Vector4.zero;
                }
                else
                {   // life, size, seed, spin; crest tangent
                    b = new Vector4(r.P[i * 4 + 1], r.P[i * 4 + 2], r.P[i * 4 + 3], r.Q[i * 4 + 3]);
                    c = new Vector4(r.Q[i * 4], r.Q[i * 4 + 1], -r.Q[i * 4 + 2], 0);
                }
                int q = (quadBase + i) * 4;
                for (int k = 0; k < 4; k++) { v[q + k].Pos = pos; v[q + k].A = a; v[q + k].B = b; v[q + k].C = c; }
            }
        }

        /// <summary>One frame, after WaterUniformDriver.Update. o: this frame's sim output (boat velocity and apparent air);
        /// waves: the sea (water heights); water: the water material (brightness and exposure are shared with it).</summary>
        public void Step(WaterUniformDriver d, SimOutput o, WaveModel waves, Camera cam, Material water)
        {
            if (d.Reset) Clear();
            int n = Math.Min(d.HullFxCount, BowWaveCore.MaxHulls);
            for (int h = 0; h < n; h++)
            {
                var e = d.Hulls[h];
                _hulls[h] = new BowHull
                {
                    Bow = e.Bow, Fwd = e.Fwd, Right = e.Right, Immersion = e.Immersion, Speed = e.Speed, HullSpeed = e.HullSpeed,
                    HalfBeam = e.HalfBeam, Sharpness = e.Sharpness, Length = e.Length, Live = true, Wet = e.Wet,
                };
            }
            Core.Step(d.Dt, d.Time, _hulls, n, d.CamUnder);
            float t = (float)d.Time;

            // the air over the ground (web frame): the boat's velocity plus the apparent wind's air flow past it
            Vector3 airU = Vector3.zero;
            if (o != null)
            {
                double ch = Math.Cos(o.Heading), sh = Math.Sin(o.Heading);
                double vx = ch * o.U + sh * o.W, vz = -sh * o.U + ch * o.W;
                double fx = d.BoatFwdX, fz = d.BoatFwdZ;
                double ax = fx * o.AirFlowX - fz * o.AirFlowZ, az = fz * o.AirFlowX + fx * o.AirFlowZ;
                if (!double.IsNaN(ax + az + vx + vz)) airU = new Vector3((float)(vx + ax), 0f, (float)-(vz + az));
            }
            Shader.SetGlobalVector(BowWaveIds._FlBowAir, new Vector4(airU.x, airU.y, airU.z, 0));

            FillGrid(d, waves);
            PushParticles(cam, t, airU);
            PushSoak();

            float br = 1f, ex = 1f;
            if (water != null)
            {
                if (water.HasProperty(BowWaveIds._Brightness)) br = water.GetFloat(BowWaveIds._Brightness);
                if (water.HasProperty(BowWaveIds.uAtmExposure)) ex = water.GetFloat(BowWaveIds.uAtmExposure);
            }
            SetCommon(FoamMaterial, t, br, ex);
            SetCommon(SprayMaterial, t, br, ex);
        }

        static void SetCommon(Material m, float t, float br, float ex)
        {
            m.SetFloat(BowWaveIds.uTime, t);
            m.SetFloat(BowWaveIds._Brightness, br);
            m.SetFloat(BowWaveIds.uAtmExposure, ex);
        }

        void FillGrid(WaterUniformDriver d, WaveModel waves)
        {
            if (waves == null || d.HullFxCount == 0) { Shader.SetGlobalVector(BowWaveIds._FlBowWaterGrid, Vector4.zero); return; }
            // centred a little aft of the boat, axis-aligned in Unity's frame
            float cx = (float)(d.BoatPosX - d.BoatFwdX * GridAft), cz = (float)-(d.BoatPosZ - d.BoatFwdZ * GridAft);
            float ext = GridExtent, ox = cx - 0.5f * ext, oz = cz - 0.5f * ext, step = ext / GridN;
            double st = d.SeaTime;
            for (int j = 0; j < GridN; j++)
                for (int i = 0; i < GridN; i++)
                {
                    double x = ox + (i + 0.5) * step, zU = oz + (j + 0.5) * step;
                    double y = waves.HeightAt(x, -zU, st);
                    _gridH[j * GridN + i] = double.IsNaN(y) ? 0f : (float)y;
                }
            _grid.SetPixelData(_gridH, 0);
            _grid.Apply(false, false);
            Shader.SetGlobalVector(BowWaveIds._FlBowWaterGrid, new Vector4(ox, oz, 1f / ext, 1f));
        }

        void PushParticles(Camera cam, float t, Vector3 airU)
        {
            var fr = Core.Foam;
            if (fr.DirtyHi >= 0)
            {
                CopyRing(fr, _foamV, 0, fr.DirtyLo, fr.DirtyHi, false);
                _foamMesh.SetVertexBufferData(_foamV, fr.DirtyLo * 4, fr.DirtyLo * 4, (fr.DirtyHi - fr.DirtyLo + 1) * 4, 0, Quiet);
                fr.DirtyLo = int.MaxValue; fr.DirtyHi = -1;
            }
            // live crest foam sheets, farthest first (an estimate of where each one is now; the shader flies the exact path)
            int live = 0;
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
            float k = Mathf.Max(FoamMaterial.GetFloat(BowWaveIds._Drag), 1e-3f);
            for (int i = 0; i < fr.Max; i++)
            {
                float age = t - fr.P[i * 4];
                if (age < 0f || age > fr.P[i * 4 + 1]) continue;
                float ek = (1f - Mathf.Exp(-k * age)) / k;
                float px = fr.Pos[i * 3] + airU.x * age + (fr.Vel[i * 3] - airU.x) * ek;
                float py = fr.Pos[i * 3 + 1] + fr.Vel[i * 3 + 1] * ek - 4.9f * age * age;
                float pz = -fr.Pos[i * 3 + 2] + airU.z * age + (-fr.Vel[i * 3 + 2] - airU.z) * ek;
                float dx = px - cp.x, dy = py - cp.y, dz = pz - cp.z;
                _sortKey[live] = -(dx * dx + dy * dy + dz * dz);
                _sortItem[live] = i;
                live++;
            }
            if (live > 1) Array.Sort(_sortKey, _sortItem, 0, live);
            _foamR.enabled = live > 0 && Core.Visible;
            if (live > 0)
            {
                for (int s = 0; s < live; s++) Quad(_foamIdx, s, _sortItem[s]);
                _foamMesh.SetIndexBufferData(_foamIdx, 0, 0, live * 6, Quiet);
                _foamMesh.SetSubMesh(0, new SubMeshDescriptor(0, live * 6), Quiet);
                _foamMesh.bounds = Huge;
            }

            int nd = Core.Drops.Max;
            UploadSpray(Core.Drops, 0);
            UploadSpray(Core.Mist, nd);
            _sprayMesh.bounds = Huge;
            _sprayR.enabled = Core.Visible;
        }

        void UploadSpray(BowParticleRing r, int quadBase)
        {
            if (r.DirtyHi < 0) return;
            CopyRing(r, _sprayV, quadBase, r.DirtyLo, r.DirtyHi, true);
            int start = (quadBase + r.DirtyLo) * 4;
            _sprayMesh.SetVertexBufferData(_sprayV, start, start, (r.DirtyHi - r.DirtyLo + 1) * 4, 0, Quiet);
            r.DirtyLo = int.MaxValue; r.DirtyHi = -1;
        }

        void PushSoak()
        {
            int count = 0;
            for (int h = 0; h < BowWaveCore.MaxHulls; h++)
            {
                var e = Core.Hulls[h];
                bool on = h < Core.HullCount && Core.Soak[h] > 0.002;
                if (!on) { _soakA[h] = Vector4.zero; continue; }
                var bow = SimToUnity.Point(e.Bow);
                var f = SimToUnity.Direction(e.Fwd);
                var fh = new Vector2(f.x, f.z);
                fh = fh.sqrMagnitude > 1e-8f ? fh.normalized : Vector2.right;
                _soakA[h] = new Vector4(bow.x, bow.y, bow.z, (float)Core.Soak[h]);
                _soakB[h] = new Vector4(fh.x, fh.y, (float)e.HalfBeam, (float)Core.SoakLength[h]);
                _soakC[h] = new Vector4((float)Core.SoakHeight[h], h * 0.37f + 0.11f, 0, 0);
                count = h + 1;
            }
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakA, _soakA);
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakB, _soakB);
            Shader.SetGlobalVectorArray(BowWaveIds._FlBowSoakC, _soakC);
            Shader.SetGlobalVector(BowWaveIds._FlBowSoakParams, new Vector4(SoakDarken, SoakSmoothness, SoakMetal, count));
        }

        public void Clear()
        {
            Core.Clear();
            // the rings marked every slot dirty: the next Step uploads them all as dead
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(BowWaveIds._FlBowSoakParams, Vector4.zero);
            Shader.SetGlobalVector(BowWaveIds._FlBowWaterGrid, Vector4.zero);
            if (_foamGo != null) UnityEngine.Object.Destroy(_foamGo);
            if (_sprayGo != null) UnityEngine.Object.Destroy(_sprayGo);
            if (_foamMesh != null) UnityEngine.Object.Destroy(_foamMesh);
            if (_sprayMesh != null) UnityEngine.Object.Destroy(_sprayMesh);
            if (FoamMaterial != null) UnityEngine.Object.Destroy(FoamMaterial);
            if (SprayMaterial != null) UnityEngine.Object.Destroy(SprayMaterial);
            if (_grid != null) UnityEngine.Object.Destroy(_grid);
        }
    }

    internal static class BowWaveIds
    {
        public static readonly int uTime = Shader.PropertyToID("uTime");
        public static readonly int uAtmExposure = Shader.PropertyToID("uAtmExposure");
        public static readonly int _Brightness = Shader.PropertyToID("_Brightness");
        public static readonly int _Drag = Shader.PropertyToID("_Drag");
        public static readonly int _FlBowAir = Shader.PropertyToID("_FlBowAir");
        public static readonly int _FlBowWaterH = Shader.PropertyToID("_FlBowWaterH");
        public static readonly int _FlBowWaterGrid = Shader.PropertyToID("_FlBowWaterGrid");
        public static readonly int _FlBowWaterRest = Shader.PropertyToID("_FlBowWaterRest");
        public static readonly int _FlBowSoakA = Shader.PropertyToID("_FlBowSoakA");
        public static readonly int _FlBowSoakB = Shader.PropertyToID("_FlBowSoakB");
        public static readonly int _FlBowSoakC = Shader.PropertyToID("_FlBowSoakC");
        public static readonly int _FlBowSoakParams = Shader.PropertyToID("_FlBowSoakParams");
    }
}
