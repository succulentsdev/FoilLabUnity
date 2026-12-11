// HdrpWaterGraphSpike.cs — the HDRP Water Master Stack test (Docs/HDRP_WATER_GRAPH_SPIKE.md). Sits on the GameObject with the
// HDRP WaterSurface whose material is the FoilLab copy of Water.shadergraph. While enabled it publishes the sea uniforms as
// shader globals (EnvironmentView.PublishSeaGlobals) so that material draws the waves the physics rides. F9 flips between the
// two for A/B comparison: while the HDRP surface shows, WaterRealistic's own water mesh is hidden so they don't overlap.
// Play starts on FoilLab's water: with the graph's Custom Function nodes not yet wired, or HDRP water support off, the HDRP
// surface is a flat grey plane, and starting on it hid the real water with no sign why. A warning and an on-screen label say
// the test is in the scene. Disabling or removing it puts everything back. Test-only: nothing in the shipping scene adds it.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FoilLab
{
    [DisallowMultipleComponent]
    public sealed class HdrpWaterGraphSpike : MonoBehaviour
    {
        [Tooltip("Hide WaterRealistic's water mesh while the HDRP surface draws.")] public bool hideCustomWater = true;

        EnvironmentView _env;
        Behaviour _surface;               // the WaterSurface (looked up by type name, so this file compiles without the water module)
        readonly List<Renderer> _hidden = new List<Renderer>();
        [Tooltip("Start Play on the HDRP surface instead of FoilLab's water.")] public bool startOnHdrp;
        bool _showHdrp;

        void OnEnable()
        {
            EnvironmentView.PublishSeaGlobals = true;
            _showHdrp = startOnHdrp;
            Debug.LogWarning("[FoilLab] HDRP water test object '" + name + "' is in the scene. F9 flips between FoilLab's water and the HDRP WaterSurface. " +
                             "Take it out with FoilLab > HDRP > Water Graph Spike > Remove.");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void OnGUI()
        {
            GUI.Label(new Rect(12f, 12f, 520f, 22f), _showHdrp ? "HDRP water test: HDRP WaterSurface (F9 = FoilLab water)" : "HDRP water test in scene: FoilLab water (F9 = HDRP WaterSurface)");
        }
#endif

        void OnDisable()
        {
            EnvironmentView.PublishSeaGlobals = false;
            Restore();
            if (_surface != null) _surface.enabled = true;
        }

        void LateUpdate()
        {
            if (_env == null) _env = FindFirstObjectByType<EnvironmentView>();
            if (_surface == null) _surface = GetComponent("WaterSurface") as Behaviour;
            var kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame) _showHdrp = !_showHdrp;
            if (_surface != null) _surface.enabled = _showHdrp;
            if (_showHdrp && hideCustomWater) Hide(); else Restore();
        }

        void Hide()
        {
            if (_env == null || _env.WaterMaterial == null || _hidden.Count > 0) return;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.sharedMaterial == _env.WaterMaterial) { r.enabled = false; _hidden.Add(r); }
        }

        void Restore()
        {
            foreach (var r in _hidden) if (r != null) r.enabled = true;
            _hidden.Clear();
        }
    }
}
