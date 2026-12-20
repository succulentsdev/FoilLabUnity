// GameHotkeys.cs - P (pad X) autopilot on / off and 1 / 2 / 3 assist level for the release UI. These used to live only in the old
// FoilLabHud, which SailingSimUIHost disables outside dev builds, so the keys did nothing. The host calls Poll each frame in game.
using UnityEngine.InputSystem;

namespace FoilLab
{
    public static class GameHotkeys
    {
        public static void Poll(ManualHelm helm)
        {
            if (helm == null) return;
            if (FoilLabInput.Pressed(FoilLabInput.K.P))
            {
                helm.Manual = !helm.Manual;
                GameToast.Show(null, helm.Manual ? "You have the helm." : "Autopilot on (P to take the helm).");
            }
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) Set(helm, ManualHelm.Assist.Full, "Full assists: the crew trims, hikes and dumps the main in a gust.");
            else if (kb.digit2Key.wasPressedThisFrame) Set(helm, ManualHelm.Assist.Sport, "Sport: you trim the sheets. The crew still hikes and dumps in a gust.");
            else if (kb.digit3Key.wasPressedThisFrame) Set(helm, ManualHelm.Assist.Sim, "Sim: you trim, move the crew and set the rake.");
        }

        static void Set(ManualHelm helm, ManualHelm.Assist a, string msg) { helm.Level = a; GameToast.Show(null, msg); }
    }
}
