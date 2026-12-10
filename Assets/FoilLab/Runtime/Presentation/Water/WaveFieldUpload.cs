// WaveFieldUpload.cs — puts the physics' ShelterGrid.Atten on the GPU (uWaveAtten, RFloat, point-loaded by
// FoilLabGerstner.hlsl) whenever its Version changes, plus uWaveAttenXf / uWaveAttenOn, as shader globals so the water,
// the spray / foam passes and the parity compute shader all read the same field. Without a grid it turns the term off.
using FoilLab.Sim;
using UnityEngine;

namespace FoilLab
{
    public sealed class WaveFieldUpload : System.IDisposable
    {
        static readonly int AttenId = Shader.PropertyToID("uWaveAtten"), XfId = Shader.PropertyToID("uWaveAttenXf"), OnId = Shader.PropertyToID("uWaveAttenOn");
        Texture2D _tex;
        ShelterGrid _grid;
        int _version = -1;

        public void Push(ShelterGrid g)
        {
            if (g == null) { Shader.SetGlobalFloat(OnId, 0); _grid = null; return; }
            if (!ReferenceEquals(g, _grid) || _tex == null || _tex.width != g.N)
            {
                if (_tex != null) Object.Destroy(_tex);
                _tex = new Texture2D(g.N, g.N, TextureFormat.RFloat, false, true) { name = "FoilLab Wave Attenuation", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _grid = g; _version = -1;
            }
            if (g.Version != _version)
            {
                _tex.SetPixelData(g.Atten, 0);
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
