// WaveFieldUpload.cs — puts the physics' ShelterGrid on the GPU (uWaveAtten, RGBAFloat, point-loaded by FoilLabGerstner.hlsl)
// whenever its Version changes, plus uWaveAttenXf / uWaveAttenOn, as shader globals so the water, the spray / foam passes and
// the parity compute shader all read the same fields: r = wind-sea attenuation (the legacy single channel), g = swell
// attenuation, b = depth (m). The float values are copied bit for bit, so the shader's bilinear blend sees exactly what
// ShelterGrid.Fields blends on the CPU. Without a grid it turns the term off.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class WaveFieldUpload : System.IDisposable
    {
        static readonly int AttenId = Shader.PropertyToID("uWaveAtten"), XfId = Shader.PropertyToID("uWaveAttenXf"), OnId = Shader.PropertyToID("uWaveAttenOn");
        Texture2D _tex;
        ShelterGrid _grid;
        float[] _rgba;
        int _version = -1;

        /// <summary>Interleave the grid's three fields into RGBA (a = 0). `dst` must hold 4·N² floats. Allocates nothing.</summary>
        public static void Pack(ShelterGrid g, float[] dst)
        {
            int n = g.N * g.N;
            for (int i = 0, o = 0; i < n; i++, o += 4)
            {
                dst[o] = g.Atten[i]; dst[o + 1] = g.SwellAtten[i]; dst[o + 2] = g.Depth[i]; dst[o + 3] = 0f;
            }
        }

        public void Push(ShelterGrid g)
        {
            if (g == null) { Shader.SetGlobalFloat(OnId, 0); _grid = null; return; }
            if (!ReferenceEquals(g, _grid) || _tex == null || _tex.width != g.N)
            {
                if (_tex != null) Object.Destroy(_tex);
                _tex = new Texture2D(g.N, g.N, TextureFormat.RGBAFloat, false, true) { name = "FoilLab Wave Fields", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _rgba = new float[g.N * g.N * 4];
                _grid = g; _version = -1;
            }
            if (g.Version != _version)
            {
                Pack(g, _rgba);
                _tex.SetPixelData(_rgba, 0);
                _tex.Apply(false, false);
                _version = g.Version;
            }
            Shader.SetGlobalTexture(AttenId, _tex);
            Shader.SetGlobalVector(XfId, new Vector4((float)g.X0, (float)g.Z0, (float)g.Cell, g.N));
            Shader.SetGlobalFloat(OnId, 1);
        }

        public void Dispose() { if (_tex != null) Object.Destroy(_tex); Shader.SetGlobalFloat(OnId, 0); }
    }
}
