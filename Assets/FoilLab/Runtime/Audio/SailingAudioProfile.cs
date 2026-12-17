// SailingAudioProfile.cs — all tuning for the sailing audio system, editable in the Inspector.
// Create via  Assets > Create > FoilLab > Sailing Audio Profile.
//
// CURVE CONVENTIONS (every loop layer):
//   X axis  = the layer's normalised input, 0..1 (see the "Normalisation" ranges; e.g. speed01 = speed / maxBoatSpeed)
//   volume  = Y 0..1, multiplied by Max Volume
//   pitch   = Y is a pitch MULTIPLIER (1 = unchanged, 0.8 = down ~4 semitones, 1.3 = up ~4.5 semitones)
//   lowpass = Y 0..1, mapped LOGARITHMICALLY between Min/Max Cutoff Hz (0 = dull, 1 = open)
using System;
using UnityEngine;

namespace FoilLab.SailingAudio
{
    [Serializable]
    public sealed class LoopLayer
    {
        public string name = "Layer";
        public AudioClip clip;
        [Range(0f, 1f)] public float maxVolume = 1f;
        public AnimationCurve volume = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        public AnimationCurve pitch = AnimationCurve.Constant(0f, 1f, 1f);
        public AnimationCurve lowpass = AnimationCurve.Constant(0f, 1f, 1f);
        public float minCutoffHz = 400f;
        public float maxCutoffHz = 22000f;
        [Tooltip("0 = 2D (required for wind panning), 1 = fully 3D from the boat.")]
        [Range(0f, 1f)] public float spatialBlend = 0f;
        [Tooltip("SmoothDamp times in seconds. Larger = slower, safer against popping.")]
        public float volumeSmooth = 0.35f, pitchSmooth = 0.5f, cutoffSmooth = 0.5f;

        public float EvalVolume(float t) => Mathf.Clamp01(volume.Evaluate(t)) * maxVolume;
        public float EvalPitch(float t) => Mathf.Clamp(pitch.Evaluate(t), 0.25f, 3f);
        public float EvalLowpass01(float t) => Mathf.Clamp01(lowpass.Evaluate(t));
        public float CutoffFrom01(float v01) =>
            Mathf.Exp(Mathf.Lerp(Mathf.Log(Mathf.Max(minCutoffHz, 10f)), Mathf.Log(Mathf.Max(maxCutoffHz, minCutoffHz + 1f)), v01));
    }

    /// <summary>Level of each part of the mix for one camera view (1 = unchanged).</summary>
    [Serializable]
    public sealed class CameraMix
    {
        [Range(0f, 1.5f)] public float hull = 1f, wind = 1f, sails = 1f, ambience = 1f, sfx = 1f;
    }

    [Serializable]
    public sealed class OneShotSet
    {
        [Tooltip("Variations; one is picked at random, never the same twice in a row.")]
        public AudioClip[] clips;
        [Tooltip("Volume range; the controller scales between min and max by event intensity.")]
        public Vector2 volume = new Vector2(0.5f, 1f);
        public Vector2 pitch = new Vector2(0.95f, 1.05f);
        [Range(0f, 1f)] public float spatialBlend = 1f;
        public float minDistance = 2f, maxDistance = 60f;

        [NonSerialized] int _last = -1;
        public bool HasClips => clips != null && clips.Length > 0;
        public AudioClip Pick() => AudioOneShotPool.PickNoRepeat(clips, ref _last);
    }

    [CreateAssetMenu(menuName = "FoilLab/Sailing Audio Profile", fileName = "SailingAudioProfile")]
    public sealed class SailingAudioProfile : ScriptableObject
    {
        // ───────────────────────── Normalisation ─────────────────────────
        [Header("Normalisation (curve X axes are value / max, clamped 0..1)")]
        [Tooltip("Boat speed that maps to 1.0 on the hull curves, m/s (15 m/s ≈ 29 kt).")]
        public float maxBoatSpeed = 15f;
        [Tooltip("Apparent wind speed that maps to 1.0, m/s.")]
        public float maxWindSpeed = 20f;
        public float maxHeelDeg = 35f;
        public float maxWaveHeight = 2.5f;
        [Tooltip("How much leeway counts as extra water noise: effective speed = sqrt(fwd² + (lateral*w)²).")]
        public float lateralSpeedWeight = 1.5f;
        [Range(0f, 1f)] public float masterVolume = 1f;
        [Tooltip("Wake and offshore ambience fade in above this boat speed (knots).")]
        public float quietBelowKt = 1f;
        [Tooltip("Knots over which those layers fade in once past Quiet Below Kt.")]
        public float quietFadeKt = 1.5f;
        [Tooltip("Layers with no clip (hull cruise/planing wake, wind low/mid/high) play synthesised noise instead of silence.")]
        public bool synthesizeMissing = true;

        // ───────────────────────── Hull & water ─────────────────────────
        [Header("Hull & water loops — input: speed01. Crossfade by shaping the volume curves.")]
        public LoopLayer hullIdle = new LoopLayer { name = "Water lapping", volume = new AnimationCurve(new Keyframe(0, 1), new Keyframe(0.25f, 0.5f), new Keyframe(0.5f, 0)) };
        [Tooltip("The water lapping loop plays at full from 0 up to this speed (kt), then fades out over Water Fade Kt.")]
        public float waterSlapMaxKt = 5f;
        [Tooltip("Knots over which the water lapping fades out after Water Slap Max Kt (5 -> 7 kt).")]
        public float waterFadeKt = 2f;
        public LoopLayer hullCruise = new LoopLayer { name = "Bow wake", maxVolume = 0f, volume = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.3f, 1), new Keyframe(0.7f, 0.6f), new Keyframe(1, 0.2f)) };
        public LoopLayer hullPlaning = new LoopLayer { name = "Planing foam", maxVolume = 0f, volume = new AnimationCurve(new Keyframe(0.35f, 0), new Keyframe(0.7f, 0.8f), new Keyframe(1, 1)) };
        [Tooltip("Pitch multiplier on all hull loops by heel01 (x = |heel| / maxHeelDeg).")]
        public AnimationCurve heelPitch = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 1.08f));
        [Tooltip("Cutoff scale on all hull loops by heel01 (1 = unchanged, <1 duller).")]
        public AnimationCurve heelLowpass = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, 0.8f));
        [Tooltip("Bow wake and planing foam play as two copies, one per side of the boat, each following that side's hull. 0 = both centred, 1 = hard left / right. A catamaran flying a hull goes quiet on that side.")]
        [Range(0f, 1f)] public float hullStereoWidth = 0.6f;
        [Tooltip("Spray thrown by the bow. Input: Spray 0..1. Empty = silent.")]
        public LoopLayer spray = new LoopLayer { name = "Spray", volumeSmooth = 0.12f };
        [Tooltip("How far the hull and ocean loops dip under a slam or touchdown (0 = off), and how long they take to come back.")]
        [Range(0f, 0.9f)] public float slamDuck = 0.35f;
        public float slamDuckRelease = 0.5f;

        [Tooltip("Pitch of the bow wake / planing loops at rest (x) and at top speed (y). Keep it narrow: pitching water noise barely reads as speed.")]
        public Vector2 hullSpeedPitch = new Vector2(0.95f, 1.08f);
        [Tooltip("How open the low-pass on those loops is at rest (x) and at top speed (y), 0..1. This is what makes fast water sound fast: dull and heavy when slow, bright and hissy when quick.")]
        public Vector2 hullSpeedLowpass = new Vector2(0.4f, 1f);

        [Header("Helm distance from the nearest wetted hull (metres on the X axis)")]
        [Tooltip("Gain on the hull loops and hull impacts by distance (m). ~1 m = a dinghy/cat helm beside the hull; larger boats sit further away, so quieter.")]
        public AnimationCurve hullDistanceGain = new AnimationCurve(new Keyframe(0.3f, 1.4f), new Keyframe(1f, 1f), new Keyframe(2f, 0.6f), new Keyframe(4f, 0.3f), new Keyframe(8f, 0.12f), new Keyframe(16f, 0.05f));
        [Tooltip("Cutoff scale on the hull loops by distance (m): further away = duller (1 = unchanged).")]
        public AnimationCurve hullDistanceLowpass = new AnimationCurve(new Keyframe(0.5f, 1f), new Keyframe(2f, 0.85f), new Keyframe(4f, 0.65f), new Keyframe(8f, 0.45f), new Keyframe(16f, 0.3f));
        [Tooltip("Seconds to smooth the measured distance (the nearest hull changes as the boat heels).")]
        public float hullDistanceSmooth = 0.4f;
        [Tooltip("Fraction of hull loop volume kept when fully airborne / foiling (foil and rudder wash still audible).")]
        [Range(0f, 1f)] public float airborneHullKeep = 0f;

        [Header("Hull impacts (slam / splash one-shots)")]
        public bool waveImpacts = true;
        public OneShotSet hullSlap = new OneShotSet();
        public OneShotSet bowSplash = new OneShotSet();
        [Tooltip("Hulls coming back down after flying (foilers, cats dropping a hull). Empty = silent.")]
        public OneShotSet touchdown = new OneShotSet();
        [Tooltip("Downward speed (m/s) at which a touchdown plays at full volume.")]
        public float touchdownFullSpeed = 1.5f;
        [Tooltip("Water shedding off the hulls as they lift clear. Empty = silent.")]
        public OneShotSet takeoff = new OneShotSet();
        [Tooltip("The boat going over. Empty = silent.")]
        public OneShotSet capsizeSplash = new OneShotSet();
        [Tooltip("Min upward change in vertical velocity (m/s) to count as an impact.")]
        public float impactDeltaVMin = 1.2f;
        [Tooltip("Change in vertical velocity (m/s) that counts as a full-force impact.")]
        public float impactDeltaVMax = 6f;
        [Tooltip("Boat must have been falling at least this fast (m/s) before the rise.")]
        public float impactMinDownSpeed = 0.8f;
        [Tooltip("How fast (m/s²) the remembered downward peak decays, so slow falls don't register as slams.")]
        public float impactMemoryRelax = 12f;
        public float impactCooldown = 0.15f;
        [Tooltip("Force01 above this uses the bow splash set instead of the hull slap.")]
        [Range(0f, 1f)] public float bowSplashForce = 0.5f;
        [Tooltip("Force01 → volume scale (x 0..1).")]
        public AnimationCurve impactVolume = AnimationCurve.EaseInOut(0, 0.25f, 1, 1);
        [Tooltip("Boat-local point where impacts are emitted (bow).")]
        public Vector3 bowOffset = new Vector3(0f, 0f, 2.5f);

        // ───────────────────────── Ocean ─────────────────────────
        [Header("Ocean bed loop — input: sea01 = max(SeaState, waveHeight / maxWaveHeight)")]
        public LoopLayer oceanBed = new LoopLayer { name = "Ocean bed", spatialBlend = 0f };

        [Header("Surrounding wave-crest emitters (3D one-shots around the boat)")]
        public OneShotSet waveCrest = new OneShotSet { volume = new Vector2(0.3f, 0.9f), minDistance = 4f, maxDistance = 90f };
        [Tooltip("Seconds between crests by sea01 (x). Lower Y = busier.")]
        public AnimationCurve crestInterval = new AnimationCurve(new Keyframe(0, 12f), new Keyframe(1, 1.5f));
        public Vector2 crestRadius = new Vector2(8f, 40f);
        [Tooltip("Chance a crest spawns on the windward side (seas build from the wind).")]
        [Range(0f, 1f)] public float crestWindwardBias = 0.6f;

        // ───────────────────────── Wind ─────────────────────────
        [Header("Wind loops — input: aws01 (apparent wind speed). Use mono clips for panning.")]
        public LoopLayer windLow = new LoopLayer { name = "Wind rumble", maxVolume = 0f };
        public LoopLayer windMid = new LoopLayer { name = "Wind rush", maxVolume = 0f, volume = new AnimationCurve(new Keyframe(0.1f, 0), new Keyframe(0.5f, 0.8f), new Keyframe(1, 1)) };
        public LoopLayer windHigh = new LoopLayer { name = "Rigging whistle", maxVolume = 0f, volume = new AnimationCurve(new Keyframe(0.3f, 0), new Keyframe(0.6f, 0.5f), new Keyframe(1, 1)), pitch = new AnimationCurve(new Keyframe(0, 0.85f), new Keyframe(1, 1.25f)) };
        [Tooltip("Whistle volume multiplier by |AWA|/180 (x). Wind from astern whistles less.")]
        public AnimationCurve windAngleWhistle = new AnimationCurve(new Keyframe(0, 0.6f), new Keyframe(0.35f, 1f), new Keyframe(0.75f, 0.7f), new Keyframe(1, 0.25f));
        [Tooltip("Cutoff scale on every wind layer by |AWA|/180 (x). Wind from astern sounds duller.")]
        public AnimationCurve windAngleLowpass = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.5f, 0.9f), new Keyframe(1, 0.6f));
        [Tooltip("Stereo pan strength from the wind direction relative to the camera (0 = off).")]
        [Range(0f, 1f)] public float windPanAmount = 0.6f;
        public float windPanSmooth = 0.4f;

        // ───────────────────────── Weather & shore ─────────────────────────
        [Header("Shoreline loop — input: ShoreProximity (0 open water, 1 at the beach)")]
        public LoopLayer shoreline = new LoopLayer { name = "Shoreline", spatialBlend = 0f };
        [Header("Rain loops — input: Rain 0..1. Light fades out as heavy fades in; heavy is low-passed to read as spray.")]
        public LoopLayer rainLight = new LoopLayer { name = "Rain light", volume = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.3f, 1), new Keyframe(0.8f, 0.5f), new Keyframe(1, 0.2f)), lowpass = AnimationCurve.Constant(0, 1, 0.5f), minCutoffHz = 1500f, maxCutoffHz = 9000f };
        public LoopLayer rainHeavy = new LoopLayer { name = "Rain heavy", volume = new AnimationCurve(new Keyframe(0.4f, 0), new Keyframe(1, 1)), lowpass = AnimationCurve.Constant(0, 1, 0.5f), minCutoffHz = 1500f, maxCutoffHz = 9000f };

        // ───────────────────────── Sails ─────────────────────────
        [Header("Sail luff loop — input: luff01")]
        public LoopLayer sailLuff = new LoopLayer { name = "Sail flogging", volume = new AnimationCurve(new Keyframe(0.15f, 0), new Keyframe(0.5f, 0.6f), new Keyframe(1, 1)), spatialBlend = 0.4f };
        [Tooltip("Luff loop gate by aws01 (x). No wind = no flogging.")]
        public AnimationCurve luffWindGate = new AnimationCurve(new Keyframe(0, 0), new Keyframe(0.15f, 0.7f), new Keyframe(0.4f, 1));

        [Header("Sail snap / billow on tack or jibe")]
        public OneShotSet sailBillow = new OneShotSet();
        public OneShotSet sailSnap = new OneShotSet();
        [Tooltip("Luff must fall below this after a tack/jibe to count as 'caught the wind'.")]
        [Range(0f, 1f)] public float snapRefillLuff = 0.25f;
        public float snapWindowSeconds = 6f;
        [Range(0f, 1f)] public float snapMinWind01 = 0.1f;
        [Tooltip("On a tack, also play the snap above this aws01.")]
        [Range(0f, 1f)] public float snapStrongWind01 = 0.6f;
        public Vector3 sailOffset = new Vector3(0f, 3f, 0f);
        [Tooltip("How the sail-fill sound scales: weight of apparent wind vs boat speed (0 = all boat speed, 1 = all wind).")]
        [Range(0f, 1f)] public float fillWindWeight = 0.6f;
        [Tooltip("Extra gain on the sail-fill sound (billow / snap) on top of the clip volume range.")]
        public float sailFillGain = 1.5f;

        // ───────────────────────── Foiling ─────────────────────────
        [Header("Foil flight loops (Hobie 14 Turbo, Nacra 17) — input: speed01, gated by Airborne")]
        [Tooltip("Recorded ~15-20 ft off the boat: used by chase / free / bow cameras.")]
        public LoopLayer foilDistant = new LoopLayer { name = "Foil (chase)", maxVolume = 0.85f, volume = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.4f, 0.8f), new Keyframe(1f, 1f)), pitch = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(1f, 1.2f)), volumeSmooth = 0.06f, pitchSmooth = 0.4f };
        [Tooltip("Close, clear high-pitched recording: used by the helm (POV) camera.")]
        public LoopLayer foilPov = new LoopLayer { name = "Foil (POV)", maxVolume = 0.85f, volume = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.4f, 0.8f), new Keyframe(1f, 1f)), pitch = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(1f, 1.2f)), volumeSmooth = 0.06f, pitchSmooth = 0.4f };
        [Tooltip("Seconds to crossfade between the chase and POV foil loops when the camera changes.")]
        public float foilCameraFade = 0.5f;
        [Tooltip("Foil sound starts as foil lift passes Lift Start and is full by Lift Full (share of boat weight). Starts it before the hulls clear.")]
        public float foilLiftStart = 0.88f, foilLiftFull = 1.0f;
        [Tooltip("Foil sound fade-in / fade-out time constants, seconds. Fade-out is slow so a ventilating foil trails off, not cuts.")]
        public float foilAttackSeconds = 0.08f, foilReleaseSeconds = 0.55f;

        // ───────────────────────── Camera distance ─────────────────────────
        [Tooltip("Foil ventilating / breaking the surface. Input: FoilBreach 0..1, only while foiling. Empty = silent.")]
        public LoopLayer foilVentilation = new LoopLayer { name = "Foil ventilation", volumeSmooth = 0.08f };

        [Header("Mix per camera view (on top of the distance curves below). Starting values are untuned guesses: set them by ear.")]
        public CameraMix helmMix = new CameraMix();
        public CameraMix chaseMix = new CameraMix { sails = 0.85f, sfx = 0.9f };
        public CameraMix freeMix = new CameraMix { hull = 0.85f, sails = 0.6f, sfx = 0.7f };
        [Tooltip("Seconds to move from one view's mix to the next when the camera changes.")]
        public float cameraMixFade = 0.6f;

        [Header("Camera distance (metres from camera to boat on X): POV ≈ 1-2 m, chase/orbit further")]
        [Tooltip("Gain on the small-cat cruise loop by camera distance: mostly heard from the helm.")]
        public AnimationCurve cameraDistanceGain = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(3f, 1f), new Keyframe(8f, 0.35f), new Keyframe(16f, 0.15f), new Keyframe(40f, 0.05f));
        [Tooltip("Cutoff scale on the cruise loop by camera distance (further = duller).")]
        public AnimationCurve cameraDistanceLowpass = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(3f, 1f), new Keyframe(10f, 0.6f), new Keyframe(30f, 0.4f));
        [Tooltip("Bow slap / splash keeps at least this fraction of its volume from far cameras (they are only softened, not removed).")]
        [Range(0f, 1f)] public float impactCameraFloor = 0.5f;

        [Header("Small catamaran cruise loop (hulls in the water, ~1-4 kt)")]
        public LoopLayer smallCatCruise = new LoopLayer { name = "Small cat cruise", maxVolume = 0f, volume = AnimationCurve.Constant(0f, 1f, 1f), volumeSmooth = 0.6f, pitchSmooth = 0.6f };
        [Tooltip("Knots: fades in 0.3 → Full Kt, full until Fade Out Start, gone by Fade Out End (plays ~1-5 kt).")]
        public float catCruiseFullKt = 1.5f, catCruiseFadeOutStartKt = 12f, catCruiseFadeOutEndKt = 14f;
        [Tooltip("Speed (kt) at which the cruise loop reaches full volume and top pitch; it rises from 1 kt up to here.")]
        public float catCruiseTopKt = 10f;
        [Tooltip("Pitch multiplier from 1 kt to the fade-out start (the clip was recorded around 2-3 kt).")]
        public Vector2 catCruisePitch = new Vector2(0.9f, 1.5f);
        [Tooltip("Catamaran water slap: full to this speed (kt), gone Fade kt later (0-3 kt). Other boats use Water Slap Max Kt.")]
        public float catSlapMaxKt = 2.5f, catSlapFadeKt = 0.5f;
        [Tooltip("Water slap keeps at least this fraction of its volume from far cameras (1 = no distance scaling).")]
        [Range(0f, 1f)] public float slapCameraFloor = 0.12f;

        [Header("Seagulls (isolated calls; random 3D one-shots every 35-75 s)")]
        public OneShotSet seagull = new OneShotSet { spatialBlend = 0.8f, volume = new Vector2(0.25f, 0.55f), pitch = new Vector2(0.94f, 1.06f), minDistance = 15f, maxDistance = 220f };
        public Vector2 seagullInterval = new Vector2(35f, 75f);
        public Vector2 seagullRadius = new Vector2(30f, 110f);
        public Vector2 seagullHeight = new Vector2(12f, 45f);
        [Tooltip("No gulls when rain exceeds this, or apparent wind (aws01) exceeds Max Wind01.")]
        public float seagullMaxRain = 0.5f, seagullMaxWind01 = 0.7f;

        [Header("Spinnaker (small boats, under ~50 ft)")]
        public OneShotSet spinnakerUnfurl = new OneShotSet { spatialBlend = 0.4f, volume = new Vector2(0.6f, 0.9f), pitch = new Vector2(0.97f, 1.03f) };

        // ───────────────────────── Rigging & hull stress ─────────────────────────
        [Header("Creaks")]
        public OneShotSet creak = new OneShotSet();
        [Tooltip("Creaks start above this heel01.")]
        [Range(0f, 1f)] public float creakHeelStart = 0.55f;
        [Tooltip("Rudder rate (input units / s) × speed01 that counts as a sharp turn.")]
        public float creakTurnRate = 1.2f;
        [Tooltip("Apparent-wind rise above its 1.5 s average (m/s) that counts as a gust.")]
        public float creakGustDelta = 2f;
        [Tooltip("Change in sail load (0..1) against its 1.5 s average that counts as a strong creak trigger. Only used when the creak set has clips.")]
        public float creakLoadDelta = 0.15f;
        public Vector2 creakInterval = new Vector2(1.2f, 7f);   // x = at max stress, y = at min stress

        // ───────────────────────── Controls ─────────────────────────
        [Header("Controls")]
        public OneShotSet winchRatchet = new OneShotSet();
        public OneShotSet sheetEase = new OneShotSet();
        [Tooltip("Rope/ratchet loop that plays seamlessly while the player hauls the mainsheet in (small cats). Fades in/out with the haul.")]
        public LoopLayer sheetPulleyLoop = new LoopLayer { name = "Sheet pulley", maxVolume = 0f, volume = AnimationCurve.Linear(0f, 0f, 1f, 1f), volumeSmooth = 0.02f, pitchSmooth = 0.1f };
        public OneShotSet sheetTighten = new OneShotSet();
        public OneShotSet tillerMove = new OneShotSet();
        public float controlDeadzone = 0.05f;
        public Vector2 winchInterval = new Vector2(0.07f, 0.35f);  // x = fast trim, y = slow trim
        public float easeInterval = 0.3f;
        [Tooltip("Rudder rate (input units / s) that triggers a tiller sound.")]
        public float tillerRate = 0.6f;
        public float tillerCooldown = 0.35f;
        public Vector3 cockpitOffset = new Vector3(0f, 0.6f, -0.5f);
    }
}
