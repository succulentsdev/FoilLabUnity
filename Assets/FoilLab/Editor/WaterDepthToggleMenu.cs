// A/B switch for the water's depth + motion-vector prepass (FoilLabWaterDepth), usable in play mode.
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    static class WaterDepthToggleMenu
    {
        const string Path = "FoilLab/Water Depth Prepass";

        [MenuItem(Path)]
        static void Toggle()
        {
            FoilLabWaterDepth.Enabled = !FoilLabWaterDepth.Enabled;
            Debug.Log("[FoilLab] Water depth prepass " + (FoilLabWaterDepth.Enabled ? "ON" : "OFF (old water)"));
        }

        [MenuItem(Path, true)]
        static bool Validate() { Menu.SetChecked(Path, FoilLabWaterDepth.Enabled); return true; }
    }
}
