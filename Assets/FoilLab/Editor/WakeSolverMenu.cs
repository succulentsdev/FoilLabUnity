// WakeSolverMenu.cs — FoilLab/Wake/Physical wake: switches the wide wake between the legacy wave-equation field and the
// physical spectral field (Docs/WAKE_OVERHAUL_PLAN.md 6.A). The tick is kept in EditorPrefs and read by WakeWaveSimulator.Init
// (as is the environment variable FOILLAB_PHYSICAL_WAKE=1); toggling also switches any live simulator, which clears both fields.
using UnityEditor;
using UnityEngine;

namespace FoilLab
{
    [InitializeOnLoad]
    public static class WakeSolverMenu
    {
        public const string PrefKey = "FoilLab.Wake.PhysicalWake";
        const string MenuPath = "FoilLab/Wake/Physical wake";

        static WakeSolverMenu() => WakeWaveSimulator.EditorPhysicalWake = () => EditorPrefs.GetBool(PrefKey, false);

        [MenuItem(MenuPath)]
        static void Toggle()
        {
            bool on = !EditorPrefs.GetBool(PrefKey, false);
            EditorPrefs.SetBool(PrefKey, on);
            foreach (var sim in Object.FindObjectsByType<WakeWaveSimulator>(FindObjectsSortMode.None))
                sim.solver = on ? WakeSolver.Spectral : WakeSolver.Legacy;
            Menu.SetChecked(MenuPath, on);
            Debug.Log("[FoilLab] Physical wake " + (on ? "on" : "off") + " (wide wake solver: " + (on ? "Spectral" : "Legacy") + ")");
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(PrefKey, false));
            return true;
        }
    }
}
