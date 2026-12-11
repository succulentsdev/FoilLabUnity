// WaterStyleDriver.cs — runs WaterStyleControls' per-frame water setup (picks the shader pass for the style, applies the tuning,
// the wake and chop settings) at its execution order, whether or not WaterStyleControls itself is enabled. The in-game UI
// disables WaterStyleControls to hide its IMGUI style bar; the water must keep being set up regardless. WaterStyleControls adds
// this component in its Awake.
using UnityEngine;

namespace FoilLab
{
    [DefaultExecutionOrder(200)]   // after EnvironmentView (100), before MapEnvironmentController (300): as WaterStyleControls was
    [DisallowMultipleComponent]
    public sealed class WaterStyleDriver : MonoBehaviour
    {
        WaterStyleControls _controls;

        void LateUpdate()
        {
            if (_controls == null) _controls = GetComponent<WaterStyleControls>();
            if (_controls != null) _controls.Tick();
        }
    }
}
