// HullFoamBinder.cs - binds the tileable spray / whitewater detail texture (Resources/FoilLabSprayFoam; R bubble walls, G lace coverage,
// B fine specks, A foam height; one tile ~0.8 m, made by Tools/SprayFoam/make_spray_foam.py) and the per-frame hull-foam parameters that
// Shaders/Include/FoilLabHullFoam.hlsl reads. Without the texture _FLHullFoamP.x stays 0 and the water shader draws no hull foam.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    static class HullFoamBinder
    {
        static Texture2D _tex;
        static double _phase;
        static readonly int TexId = Shader.PropertyToID("_FoilLabSprayFoam"), ParamId = Shader.PropertyToID("_FLHullFoamP");
        public const float TileMetres = 0.8f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            Bind();
            SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded;
        }
        static void OnLoaded(Scene s, LoadSceneMode m) { Bind(); }
        static void Bind()
        {
            if (_tex == null) _tex = Resources.Load<Texture2D>("FoilLabSprayFoam");   // held statically: a shader global is not a reference
            if (_tex != null) Shader.SetGlobalTexture(TexId, _tex);
            else Shader.SetGlobalVector(ParamId, Vector4.zero);
        }

        /// <summary>Per frame from WaterUniformDriver: speed = fastest wet hull (m/s), dt = frame time (0 when paused).</summary>
        public static void Update(double speed, double dt)
        {
            if (_tex == null) { Bind(); if (_tex == null) return; }
            // the pattern streams aft past the hull at a fraction of the boat's speed (foam rides the water, slowed by drag)
            _phase = (_phase + speed * 0.8 * dt) % 4096.0;
            double gate = speed <= 0.5 ? 0 : System.Math.Min(1.0, (speed - 0.5) / 3.5);
            gate = gate * gate * (3 - 2 * gate);
            Shader.SetGlobalVector(ParamId, new Vector4(1f, (float)gate, (float)_phase, TileMetres));
        }
    }
}
