// VenueProfileSO.cs - one asset per venue / map. Drop it into MainMenuController.venues.
using System.Collections.Generic;
using UnityEngine;

namespace SailingSim.UI
{
    public enum VenueDifficulty { Easy, Medium, Hard }
    public enum WindProfile { Light, Moderate, Fresh, Gusty, Shifty }

    [CreateAssetMenu(menuName = "SailingSim/Venue Profile", fileName = "Venue_New")]
    public sealed class VenueProfileSO : ScriptableObject
    {
        [Header("Identity")]
        public string id = "venue";
        public string displayName = "New Venue";
        [Tooltip("Place line under the name, e.g. \"San Francisco Bay, CA\".")]
        public string location = "";
        public Sprite thumbnail;
        [Tooltip("Where it is, for the world map (degrees; hasGeo false = not on the map).")]
        public bool hasGeo;
        public float latitude, longitude;
        [Tooltip("The map card's subtitle (empty = location).")]
        public string mapSub = "";
        [Tooltip("Scene to load on SAIL. Must be in Build Settings. Empty = MainMenuController.fallbackGameScene.")]
        public string sceneName = "";

        [Tooltip("Fantasy map (listed under FANTASY MAPS, separate from lakes & harbors). id is the map id.")]
        public bool isFantasy = false;

        [Tooltip("False shows COMING SOON and disables SAIL for this venue.")]
        public bool available = true;

        [Header("Tags")]
        public VenueDifficulty difficulty = VenueDifficulty.Medium;
        public WindProfile windProfile = WindProfile.Moderate;
        [Tooltip("Extra free-text tags (e.g. \"Tidal\", \"Open water\").")]
        public List<string> extraTags = new List<string>();

        [Header("Default conditions when this venue is picked")]
        [Range(0, 40)] public float windKnots = 12f;
        [Range(0, 360)] public float windDirectionDeg = 270f;
        [Range(0, 3)] public float waveHeightM = 0.4f;
        [Range(0, 24)] public float timeOfDay = 14f;

        [Header("Showroom preview tint")]
        public Color waterColor = new Color(0.05f, 0.28f, 0.38f, 1f);
        public Color skyColor = new Color(0.45f, 0.65f, 0.85f, 1f);

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;

        public SailingConditions DefaultConditions => new SailingConditions
        {
            windKnots = windKnots, windDirectionDeg = windDirectionDeg, waveHeightM = waveHeightM, timeOfDay = timeOfDay
        };

        public void CollectTags(List<string> into)
        {
            if (!available) into.Add("COMING SOON");
            into.Add(difficulty.ToString().ToUpperInvariant());
            into.Add(windProfile.ToString().ToUpperInvariant() + " WIND");
            foreach (var t in extraTags) if (!string.IsNullOrWhiteSpace(t)) into.Add(t.ToUpperInvariant());
        }
    }
}
