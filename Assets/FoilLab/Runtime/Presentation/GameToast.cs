// GameToast.cs - one route for gameplay messages (race starts, OCS, splits, "new best", finishes). The live HUD (SiteHud) sets Sink;
// without it, the message falls back to the old FoilLabPanel toast, which the release UI hides.
using System;

namespace FoilLab
{
    public static class GameToast
    {
        /// <summary>Set by the live HUD host; cleared when it goes away.</summary>
        public static Action<string> Sink;

        public static void Show(FoilLabPanel fallback, string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            if (Sink != null) Sink(msg);
            else if (fallback != null) fallback.Toast(msg);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Sink = null;
    }
}
