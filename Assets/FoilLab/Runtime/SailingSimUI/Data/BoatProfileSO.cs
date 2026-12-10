// BoatProfileSO.cs - one asset per boat. Drop it into MainMenuController.boats and the carousel card, spec card
// and stat bars appear; nothing in the UI code is boat-specific.
using UnityEngine;

namespace SailingSim.UI
{
    [CreateAssetMenu(menuName = "SailingSim/Boat Profile", fileName = "Boat_New")]
    public sealed class BoatProfileSO : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Stable id handed to your sim / spawner (e.g. a FoilLab boat class id such as \"ac40\").")]
        public string id = "boat";
        public string displayName = "New Boat";
        [Tooltip("Class / tagline shown under the name.")]
        public string className = "One-design dinghy";
        [TextArea(2, 5)] public string description = "";
        [Tooltip("Square-ish card image, ideally 400x260. Empty = generated placeholder.")]
        public Sprite thumbnail;

        [Header("Prefabs")]
        [Tooltip("Visual-only model shown on the showroom stage. Empty = a placeholder hull is generated.")]
        public GameObject showroomPrefab;
        [Tooltip("Optional: the playable boat. The UI never touches it; read SailingSession.Boat in your game scene.")]
        public GameObject gameplayPrefab;

        [Header("Stats (0-10, drives the bars)")]
        [Range(0, 10)] public float topSpeed = 6;
        [Range(0, 10)] public float agility = 6;
        [Range(0, 10)] public float stability = 6;
        [Tooltip("Skill needed. 0 = forgiving, 10 = expert only.")]
        [Range(0, 10)] public float difficulty = 5;

        [Header("Facts (shown as small chips)")]
        public float topSpeedKnots = 20;
        public float lengthMeters = 5;
        public int crew = 2;
        public bool hasFoils = true;

        [Header("Showroom framing")]
        public float modelScale = 1f;
        public Vector3 modelOffset = Vector3.zero;
        public Vector3 modelEuler = Vector3.zero;
        [Tooltip("Orbit camera distance (m).")] public float cameraDistance = 9f;
        [Tooltip("Height of the orbit pivot above the water (m).")] public float cameraTargetHeight = 1.2f;
        [Tooltip("Metres the boat rises and falls on the swell.")] public float bobAmplitude = 0.12f;
        public float bobSpeed = 1.1f;
        public float rollAmplitudeDeg = 2.5f;
        public float pitchAmplitudeDeg = 1.5f;
        [Tooltip("Optional per-boat accent. Alpha 0 = use the theme accent.")]
        public Color accentOverride = new Color(0, 0, 0, 0);

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public bool HasAccent => accentOverride.a > 0.01f;
    }
}
