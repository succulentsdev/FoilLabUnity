// BoatAudio.cs — layered looping audio driven by the sim: hull water rush, wind whistle, sail luff, foil hum.
// Assign loop clips (or leave empty) and optionally an AudioMixer group; volume/pitch follow boat speed and apparent wind.
// 3D spatial: put this on the boat (or a child) and set each source's spatial blend via 'spatial'.
using FoilLab.Sim;
using UnityEngine;
using UnityEngine.Audio;

namespace FoilLab
{
    [RequireComponent(typeof(AudioSource))]
    public sealed class BoatAudio : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] AudioMixerGroup mixerGroup;
        [SerializeField, Range(0, 1)] float spatial = 1f;
        [Header("Loops")]
        [SerializeField] AudioClip hullRush, windWhistle, sailLuff, foilHum;
        [Header("Response")]
        [SerializeField] AnimationCurve hullVolBySpeedKt = AnimationCurve.Linear(0, 0, 25, 1);
        [SerializeField] Vector2 hullPitch = new Vector2(0.7f, 1.4f);
        [SerializeField] AnimationCurve windVolByAwsKt = AnimationCurve.Linear(0, 0, 30, 1);
        [SerializeField] Vector2 windPitch = new Vector2(0.8f, 1.5f);
        [SerializeField] float foilHumMinKt = 8f, foilHumMaxKt = 35f;
        [SerializeField] float smoothing = 6f;
        [Tooltip("Per-layer mix: hull, wind, luff, foil")]
        [SerializeField] Vector4 gains = new Vector4(0.55f, 0.4f, 0.45f, 0.22f);

        AudioSource _hull, _wind, _luff, _foil;
        float _vHull, _vWind, _vLuff, _vFoil, _pHull = 1, _pWind = 1, _pFoil = 1;

        void Awake()
        {
            if (runner == null) runner = FindFirstObjectByType<SimRunner>();
            if (hullRush == null && windWhistle == null && sailLuff == null && foilHum == null)
            {   // no clips assigned: synthesise them (ProceduralAudio) and play them flat, as the listener rides the camera
                hullRush = ProceduralAudio.HullRush(); windWhistle = ProceduralAudio.Wind(); sailLuff = ProceduralAudio.SailLuff(); foilHum = ProceduralAudio.FoilHum();
                spatial = 0f;
            }
            _hull = MakeLoop(hullRush); _wind = MakeLoop(windWhistle); _luff = MakeLoop(sailLuff); _foil = MakeLoop(foilHum);
        }

        AudioSource MakeLoop(AudioClip clip)
        {
            if (clip == null) return null;
            var a = gameObject.AddComponent<AudioSource>();
            a.clip = clip; a.loop = true; a.playOnAwake = false; if (clip.samples > 0) a.timeSamples = Random.Range(0, clip.samples); a.volume = 0; a.spatialBlend = spatial; a.outputAudioMixerGroup = mixerGroup; a.Play();
            return a;
        }

        void Update()
        {
            if (runner == null || runner.Sim == null) return;
            var o = runner.Sim.Out;
            float kt = (float)o.SpeedKt, aws = (float)(o.Aws / SimMath.KT);
            float tHull = hullVolBySpeedKt.Evaluate(kt) * (o.Flight > 0.5 ? 0.35f : 1f);   // foiling: hull is out of the water
            float tWind = windVolByAwsKt.Evaluate(aws);
            float tLuff = Mathf.Clamp01((float)(o.MainLuff + o.JibLuff)) * Mathf.Clamp01(aws / 8f);
            float tFoil = (float)o.Flight > 0.5f ? Mathf.InverseLerp(foilHumMinKt, foilHumMaxKt, kt) : 0f;
            if (o.Capsized) tHull = tWind = tLuff = tFoil = 0;
            float k = 1 - Mathf.Exp(-smoothing * Time.deltaTime);
            _vHull += (tHull - _vHull) * k; _vWind += (tWind - _vWind) * k; _vLuff += (tLuff - _vLuff) * k; _vFoil += (tFoil - _vFoil) * k;
            _pHull = Mathf.Lerp(hullPitch.x, hullPitch.y, Mathf.InverseLerp(0, 25, kt));
            _pWind = Mathf.Lerp(windPitch.x, windPitch.y, Mathf.InverseLerp(0, 30, aws));
            _pFoil = Mathf.Lerp(0.8f, 1.8f, Mathf.InverseLerp(foilHumMinKt, foilHumMaxKt, kt));
            Set(_hull, _vHull * gains.x, _pHull); Set(_wind, _vWind * gains.y, _pWind); Set(_luff, _vLuff * gains.z, 1f); Set(_foil, _vFoil * gains.w, _pFoil);
        }

        static void Set(AudioSource a, float vol, float pitch) { if (a == null) return; a.volume = vol; a.pitch = pitch; }
    }
}
