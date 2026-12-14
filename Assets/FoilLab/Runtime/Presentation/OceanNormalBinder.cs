// OceanNormalBinder.cs - binds the baked tileable ocean slope map (Resources/FoilLabOceanNormal, made by FoilLab > Bake Ocean Normal Map)
// as the global uOceanNormal that WaterRealistic's ripple layers sample. A global, so every water material picks it up with no assignment.
// The texture is held in a static field: a shader global is not a reference, so a scene load's UnloadUnusedAssets would otherwise destroy
// it and leave the ripples flat (a glassy mirror) after every Normal <-> Test Mode reload.
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FoilLab
{
    static class OceanNormalBinder
    {
        static Texture2D _tex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            Bind();
            SceneManager.sceneLoaded -= OnLoaded; SceneManager.sceneLoaded += OnLoaded;
        }
        static void OnLoaded(Scene s, LoadSceneMode m) { Bind(); }
        static void Bind()
        {
            if (_tex == null) _tex = Resources.Load<Texture2D>("FoilLabOceanNormal");
            if (_tex != null) Shader.SetGlobalTexture("uOceanNormal", _tex);
            else Debug.LogWarning("FoilLab: Resources/FoilLabOceanNormal is missing; run FoilLab > Bake Ocean Normal Map. The water ripples will be flat.");
        }
    }
}
