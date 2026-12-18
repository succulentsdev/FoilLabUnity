// SprayFoamBinder.cs - binds the baked tiling whitewater map (Resources/FoilLabSprayFoam, made by
// Tools/SprayFoam/make_spray_foam.py) to a spray material and sets _FoamDetailOn, which BowSheet and ChineSpray read
// through Include/FoilLabSprayFoam.hlsl. Without the texture the shaders stay neutral.
using UnityEngine;

namespace FoilLab
{
    public static class SprayFoamBinder
    {
        static readonly int _FoamDetail = Shader.PropertyToID("_FoamDetail");
        static readonly int _FoamDetailOn = Shader.PropertyToID("_FoamDetailOn");
        static Texture2D _tex;
        static bool _warned;

        public static void Bind(Material m)
        {
            if (m == null || !m.HasProperty(_FoamDetail)) return;
            if (_tex == null) _tex = Resources.Load<Texture2D>("FoilLabSprayFoam");
            if (_tex == null)
            {
                if (!_warned) Debug.LogWarning("FoilLab: Resources/FoilLabSprayFoam is missing; run Tools/SprayFoam/make_spray_foam.py. Spray foam has no bubble detail.");
                _warned = true;
                m.SetFloat(_FoamDetailOn, 0f);
                return;
            }
            m.SetTexture(_FoamDetail, _tex);
            m.SetFloat(_FoamDetailOn, 1f);
        }
    }
}
