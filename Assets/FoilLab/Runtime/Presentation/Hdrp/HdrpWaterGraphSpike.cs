// HdrpWaterGraphSpike.cs — the HDRP Water Master Stack test (Docs/HDRP_WATER_GRAPH_SPIKE.md). Sits on the GameObject with the
// HDRP WaterSurface whose material is the FoilLab copy of Water.shadergraph. While enabled it publishes the sea uniforms as
// shader globals (EnvironmentView.PublishSeaGlobals) so that material draws the waves the physics rides, and hides
// WaterRealistic's own water mesh so the two surfaces don't overlap. F9 flips between the two for A/B comparison.
// Disabling or removing it puts everything back. Test-only: nothing in the shipping scene adds it.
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
        bool _showHdrp = true;

        void OnEnable() { EnvironmentView.PublishSeaGlobals = true; }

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
