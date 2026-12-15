// FoamSprayView.cs — draws wake.js's foam trails (FoamTrails -> FoamTrails.shader ribbon mesh) and fine foil spray
// (FoilSpray -> FineSpray.shader, four vertices per droplet). EnvironmentView owns it; the CPU halves are fed by
// WaterUniformDriver. Vertex data is web-frame world space (the shaders use it as is), so the meshes stay at the
// origin with huge bounds, as three's frustumCulled = false. Arrays are allocated once.
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class FoamSprayView : System.IDisposable
    {
        public readonly FoamTrails Trails;
        public readonly FoilSpray Spray;
        public readonly Material TrailMaterial, SprayMaterial;

        readonly Mesh _trailMesh, _sprayMesh;
        readonly GameObject _trailGo, _sprayGo;
        /// <summary>The foam trail ribbon's on-screen object: WakeMaskView hides it while the realistic water pass draws
        /// the wake from the trails.</summary>
        public GameObject TrailObject => _trailGo;
        readonly Renderer _sprayR;
        readonly Vector3[] _tPos; readonly Vector4[] _tA, _tB;
        [StructLayout(LayoutKind.Sequential)]
        struct SprayVertex
        {
            public Vector3 Origin;
            public Vector4 VelocityAndSurface, Parameters;
            public Vector2 Wind;
        }

        readonly SprayVertex[] _sprayVertices;
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        static readonly Bounds Huge = new Bounds(Vector3.zero, Vector3.one * 2e5f);

        public FoamSprayView(Transform parent, bool small, Shader trailShader, Shader sprayShader, int seed, bool? smallSpray = null)
        {
            // wake.js draws Math.random for trail seeds and droplets; any uniform source is the same distribution
            var rng = new Mulberry32((uint)seed);
            Trails = new FoamTrails(small, rng, EnvLookData.FoamKelvin, EnvLookData.FoamHullWMax, EnvLookData.FoamStrutWMax);
            Spray = new FoilSpray(smallSpray ?? small, rng, EnvLookData.SprayRate);
            TrailMaterial = new Material(trailShader) { name = "FoilLab Foam Trails (runtime)" };
            SprayMaterial = new Material(sprayShader) { name = "FoilLab Fine Spray (runtime)" };

            int nv = Trails.NV;
            _tPos = new Vector3[nv]; _tA = new Vector4[nv]; _tB = new Vector4[nv];
            _trailMesh = new Mesh { name = "FoilLab Foam Trails", indexFormat = nv >= 65536 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _trailMesh.MarkDynamic();
            _trailMesh.bounds = Huge;
            _trailGo = MakeObject(parent, "FoamTrails", _trailMesh, TrailMaterial, out _);

            int m = Spray.Max;
            _sprayVertices = new SprayVertex[m * 4];
            var idx = new int[m * 6];
            for (int i = 0; i < m; i++)
            {
                int b = i * 4;
                idx[i * 6] = b; idx[i * 6 + 1] = b + 1; idx[i * 6 + 2] = b + 2; idx[i * 6 + 3] = b; idx[i * 6 + 4] = b + 2; idx[i * 6 + 5] = b + 3;
            }
            _sprayMesh = new Mesh { name = "FoilLab Fine Spray", indexFormat = m * 4 >= 65536 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            _sprayMesh.MarkDynamic();
            _sprayMesh.SetVertexBufferParams(m * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 2));
            UploadSpray(0, m - 1);
            _sprayMesh.SetIndices(idx, MeshTopology.Triangles, 0, false);
            _sprayMesh.bounds = Huge;
            _sprayGo = MakeObject(parent, "FineSpray", _sprayMesh, SprayMaterial, out _sprayR);
        }

        static GameObject MakeObject(Transform parent, string name, Mesh mesh, Material mat, out Renderer r)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r = mr;
            return go;
        }

        void UploadSpray(int lo, int hi)
        {
            var s = Spray;
            for (int i = lo; i <= hi; i++)
            {
                var vertex = new SprayVertex
                {
                    Origin = new Vector3(s.Pos[i * 3], s.Pos[i * 3 + 1], s.Pos[i * 3 + 2]),
                    VelocityAndSurface = new Vector4(s.Vel[i * 3], s.Vel[i * 3 + 1], s.Vel[i * 3 + 2], s.LandingSurface[i]),
                    Parameters = new Vector4(s.Prm[i * 4], s.Prm[i * 4 + 1], s.Prm[i * 4 + 2], s.Prm[i * 4 + 3]),
                    Wind = new Vector2(s.BowWind[i * 2], s.BowWind[i * 2 + 1])
                };
                for (int c = i * 4; c < i * 4 + 4; c++) _sprayVertices[c] = vertex;
            }
            _sprayMesh.SetVertexBufferData(_sprayVertices, lo * 4, lo * 4, (hi - lo + 1) * 4, 0, Quiet);
        }

        /// <summary>After WaterUniformDriver.Update: upload this frame's ribbon and new droplets, set the clocks.</summary>
        public void Push(WaterUniformDriver d, Vector4[] waveA, Vector4[] waveB, Camera cam)
        {
            var tr = Trails;
            int n = tr.Vertices;
            for (int v = 0; v < n; v++)
            {
                _tPos[v] = new Vector3(tr.Pos[v * 3], tr.Pos[v * 3 + 1], tr.Pos[v * 3 + 2]);
                _tA[v] = new Vector4(tr.A[v * 4], tr.A[v * 4 + 1], tr.A[v * 4 + 2], tr.A[v * 4 + 3]);
                _tB[v] = new Vector4(tr.B[v * 4], tr.B[v * 4 + 1], tr.B[v * 4 + 2], tr.B[v * 4 + 3]);
            }
            _trailMesh.SetIndices(tr.Idx, 0, 0, MeshTopology.Triangles, 0, false);   // drop old indices before shrinking
            _trailMesh.SetVertices(_tPos, 0, n, Quiet);
            _trailMesh.SetUVs(0, _tA, 0, n, Quiet);
            _trailMesh.SetUVs(1, _tB, 0, n, Quiet);
            _trailMesh.SetIndices(tr.Idx, 0, tr.Indices, MeshTopology.Triangles, 0, false);
            _trailMesh.bounds = Huge;

            var t = TrailMaterial;
            t.SetFloat(FoamSprayViewIds.uTime, (float)d.Time);
            t.SetVectorArray(FoamSprayViewIds.uWaveA, waveA); t.SetVectorArray(FoamSprayViewIds.uWaveB, waveB);
            t.SetVector(FoamSprayViewIds.uDrift, new Vector4((float)d.FoamDriftX, (float)d.FoamDriftZ, 0, 0));

            var s = Spray;
            if (s.DirtyHi >= 0)
            {
                UploadSpray(s.DirtyLo, s.DirtyHi);
                s.DirtyLo = int.MaxValue; s.DirtyHi = -1;
            }
            _sprayR.enabled = s.Visible && s.Live > 0;
            SprayMaterial.SetFloat(FoamSprayViewIds.uTime, (float)d.Time);
            if (cam != null) SprayMaterial.SetFloat(FoamSprayViewIds.uScale, cam.pixelHeight * 0.5f);   // drawing-buffer height / 2
        }

        public void Dispose()
        {
            Object.Destroy(_trailGo); Object.Destroy(_sprayGo);
            Object.Destroy(_trailMesh); Object.Destroy(_sprayMesh);
            Object.Destroy(TrailMaterial); Object.Destroy(SprayMaterial);
        }
    }
    // cached shader property IDs: string-keyed Material.Set* hashes the name on every call
    internal static class FoamSprayViewIds
    {
        public static readonly int uDrift = Shader.PropertyToID("uDrift");
        public static readonly int uScale = Shader.PropertyToID("uScale");
        public static readonly int uTime = Shader.PropertyToID("uTime");
        public static readonly int uWaveA = Shader.PropertyToID("uWaveA");
        public static readonly int uWaveB = Shader.PropertyToID("uWaveB");
    }
}
