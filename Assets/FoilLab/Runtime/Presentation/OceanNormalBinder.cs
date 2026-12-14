// OceanNormalBinder.cs - binds the baked tileable ocean slope map (Resources/FoilLabOceanNormal, made by FoilLab > Bake Ocean Normal Map)
// as the global uOceanNormal that WaterRealistic's ripple layers sample. A global, so every water material picks it up with no assignment.
using UnityEngine;

namespace FoilLab
{
    static class OceanNormalBinder
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            Bind();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnLoaded; UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnLoaded;   // a scene reload (Normal <-> Test Mode) re-binds
        }
        static void OnLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { if (Shader.GetGlobalTexture("uOceanNormal") == null) Bind(); }
        static void Bind()
        {
            var t = Resources.Load<Texture2D>("FoilLabOceanNormal");
            if (t != null) Shader.SetGlobalTexture("uOceanNormal", t);
            else Debug.LogWarning("FoilLab: Resources/FoilLabOceanNormal is missing; run FoilLab > Bake Ocean Normal Map. The water ripples will be flat.");
        }
    }
}
