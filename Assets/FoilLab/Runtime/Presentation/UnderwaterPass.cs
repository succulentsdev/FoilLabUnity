// UnderwaterPass.cs — when the camera is under (or within a lens-height of) the surface: a quad parented to the camera, just
// beyond its near plane, drawn with FoilLab/Underwater (two materials: transmittance multiply, in-scatter add). The water
// optics are copied from the live water material every frame, so each map's absorption, clarity, turbidity and tints apply
// under water exactly as through the surface. The surface at the lens is a plane from three WaveModel.HeightAt samples, so
// a crest rolling over the camera splits the view along the real waterline. Off (renderer disabled) when the camera is
// clear of the water.
using System;
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace FoilLab
{
    public sealed class UnderwaterPass : IDisposable
    {
        static readonly int uUW = Shader.PropertyToID("uUW"), uUWCam = Shader.PropertyToID("uUWCam"), uUWFwd = Shader.PropertyToID("uUWFwd");
        static readonly int Shallow = Shader.PropertyToID("_ShallowColor"), Deep = Shader.PropertyToID("_DeepColor"),
            Absorb = Shader.PropertyToID("_AbsorbRGB"), Clarity = Shader.PropertyToID("_Clarity"), Turbidity = Shader.PropertyToID("_Turbidity");

        /// <summary>Metres above the surface at which the pass switches on (the near-plane quad's half height plus a margin).</summary>
        public const double OnAbove = 0.6;
        /// <summary>Fog distance cap (m): the far plane / sky counts as this much water.</summary>
        public const float MaxFog = 300f;

        readonly GameObject _go;
        readonly MeshRenderer _r;
        readonly Mesh _mesh;
        readonly Material _mul, _add;
        public bool Active { get; private set; }
        public static bool AnyActive { get; private set; }

        public UnderwaterPass(Camera cam, Shader shader, int layer)
        {
            _mesh = new Mesh { name = "FoilLab Underwater Quad" };
            _mesh.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            _mesh.subMeshCount = 2;
            var idx = new[] { 0, 2, 1, 0, 3, 2 };
            _mesh.SetIndices(idx, MeshTopology.Triangles, 0);
            _mesh.SetIndices(idx, MeshTopology.Triangles, 1);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e4f);   // follows the camera: never cull

            _mul = new Material(shader) { name = "FoilLab Underwater (transmittance)" };
            _mul.SetFloat("_Mode", 0); _mul.SetFloat("_SrcBlend", (float)BlendMode.DstColor); _mul.SetFloat("_DstBlend", (float)BlendMode.Zero);
            _add = new Material(shader) { name = "FoilLab Underwater (in-scatter)" };
            _add.SetFloat("_Mode", 1); _add.SetFloat("_SrcBlend", (float)BlendMode.One); _add.SetFloat("_DstBlend", (float)BlendMode.One);
            _add.renderQueue = _mul.renderQueue + 1;

            _go = new GameObject("Underwater") { layer = layer };
            _go.transform.SetParent(cam.transform, false);
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _r = _go.AddComponent<MeshRenderer>();
            _r.sharedMaterials = new[] { _mul, _add };
            _r.shadowCastingMode = ShadowCastingMode.Off;
            _r.receiveShadows = false;
            _r.lightProbeUsage = LightProbeUsage.Off;
            _r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _r.enabled = false;
        }

        /// <summary>After the water material is updated: place the quad on the near plane, sample the surface plane at the
        /// camera, copy the water optics, and switch on only when the lens is near or under the water.</summary>
        public void Update(Camera cam, Material water, WaveModel waves, double t)
        {
            if (cam == null || waves == null) { _r.enabled = Active = AnyActive = false; return; }
            var cw = SimToUnity.ToSim(cam.transform.position);   // web frame
            double h0 = waves.HeightAt(cw.x, cw.z, t);
            double hx = waves.HeightAt(cw.x + 1, cw.z, t), hz = waves.HeightAt(cw.x, cw.z + 1, t);
            bool on = cw.y - h0 < OnAbove;
            _r.enabled = Active = AnyActive = on;
            if (!on) return;

            // near-plane quad: 1.5 × near ahead, sized to cover the frustum there with a margin
            float d = cam.nearClipPlane * 1.5f;
            float hh = d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.2f;
            _go.transform.localPosition = new Vector3(0, 0, d);
            _go.transform.localRotation = Quaternion.identity;
            _go.transform.localScale = new Vector3(hh * Mathf.Max(cam.aspect, 0.1f), hh, 1);

            // slopes: web z is Unity −z
            float sx = (float)(hx - h0), sz = -(float)(hz - h0);
            var p = cam.transform.position;
            var uw = new Vector4((float)h0, sx, sz, 1);
            var uc = new Vector4(p.x, p.y, p.z, MaxFog);
            var f = cam.transform.forward;
            var uf = new Vector4(f.x, f.y, f.z, 0);
            Set(_mul, water, uw, uc, uf);
            Set(_add, water, uw, uc, uf);
        }

        static void Set(Material m, Material water, Vector4 uw, Vector4 uc, Vector4 uf)
        {
            m.SetVector(uUW, uw); m.SetVector(uUWCam, uc); m.SetVector(uUWFwd, uf);
            if (water == null) return;
            if (water.HasProperty(Shallow)) m.SetColor(Shallow, water.GetColor(Shallow));
            if (water.HasProperty(Deep)) m.SetColor(Deep, water.GetColor(Deep));
            if (water.HasProperty(Absorb)) m.SetVector(Absorb, water.GetVector(Absorb));
            if (water.HasProperty(Clarity)) m.SetFloat(Clarity, water.GetFloat(Clarity));
            if (water.HasProperty(Turbidity)) m.SetFloat(Turbidity, water.GetFloat(Turbidity));
        }

        public void Dispose()
        {
            AnyActive = false;
            if (_go != null) UnityEngine.Object.Destroy(_go);
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_mul != null) UnityEngine.Object.Destroy(_mul);
            if (_add != null) UnityEngine.Object.Destroy(_add);
        }
    }
}
