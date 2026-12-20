// SailingSession.cs - the hand-off between the menu scene and the game scene. The menu writes it on SAIL;
// your game scene reads SailingSession.Boat / Venue / Conditions. Static, so it survives LoadScene.
using System;
using UnityEngine;

namespace SailingSim.UI
{
    [Serializable]
    public struct SailingConditions
    {
        [Range(0, 40)] public float windKnots;
        [Tooltip("Direction the wind blows FROM, degrees true (0 = N, 90 = E).")]
        [Range(0, 360)] public float windDirectionDeg;
        [Range(0, 3)] public float waveHeightM;
        [Tooltip("Hours, 0-24.")] [Range(0, 24)] public float timeOfDay;

        public static SailingConditions Default => new SailingConditions { windKnots = 12, windDirectionDeg = 270, waveHeightM = 0.4f, timeOfDay = 14 };
    }

    public static class SailingSession
    {
        public static BoatProfileSO Boat;
        public static VenueProfileSO Venue;
        public static SailingConditions Conditions = SailingConditions.Default;
        /// <summary>Set by the menu's "Race vs AI": the game opens the race setup as soon as it is on the water. The host clears it.</summary>
        public static bool RaceOnLaunch;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Boat = null; Venue = null; Conditions = SailingConditions.Default; RaceOnLaunch = false; }
    }
}
