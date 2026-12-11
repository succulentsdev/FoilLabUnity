// SiteHud.cs - foil-lab's in-game UI (ui.js / style.css) in uGUI. WORK IN PROGRESS: only the shared colours so far; the
// dock (Menu, GFX, camera buttons with the C key, telemetry), the right-hand control panel, the foil switcher, the
// HUD card and the toast are still to be built on SiteHudParts and wired in SailingSimUIHost.BuildGame.
using UnityEngine;

namespace SailingSim.UI
{
    public sealed partial class SiteHud : MonoBehaviour
    {
        public static readonly Color Track = new Color(237 / 255f, 232 / 255f, 220 / 255f, 0.16f), Wet = UIKit.Hex("#7FB2DE"), Solid = new Color(10 / 255f, 14 / 255f, 20 / 255f, 0.92f);
    }
}
