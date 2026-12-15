// BoatLookDriver.cs — the per-frame inputs of boat.js's material patches (phase 6c): setDaylight's bounce / caustic / rim / nav-light colours,
// setSunDir's rim sun, the caustic clock and update()'s nav-light positions, as the globals FoilLabBoatPatch.hlsl reads (BoatLit, BoatSail).
// Put it on the boat's object. Day / night comes from EnvironmentView.Day (app.js calls boat.setDaylight(day ? 1 : 0)); the rim and sail
// back-light sun is the scene's directional light (the sun by day, the moon at night, as app.js passes them).
using UnityEngine;

namespace FoilLab
{
    public sealed class BoatLookDriver : MonoBehaviour
    {
        [SerializeField] SimRunner runner;
        [SerializeField] EnvironmentView environment;
        [SerializeField] Light sun;   // optional: RenderSettings.sun when empty

        // look.js LOOK.boat / LOOK.night
        static readonly Color RimColor = Hex(0xffb070), NavRed = Hex(0xff2a1c), NavGreen = Hex(0x22ff6a);
        const float RimStrength = 0.55f, RimPower = 3f, NavRange = 4.5f, NavIntensity = 1.6f;
        // HULL.halfLength × 0.9, HULL.sheerBow + 0.06, HULL.centreZ (Hobie): boat.js's red (port) and green (starboard) bow lights
        static readonly Vector3 NavPortLocal = new Vector3(2.135f * 0.9f, 0.82f, 0.92f), NavStbdLocal = new Vector3(2.135f * 0.9f, 0.82f, -0.92f);   // Unity z = -web z

        static Color Hex(int rgb) => ((Color)new Color32((byte)(rgb >> 16 & 255), (byte)(rgb >> 8 & 255), (byte)(rgb & 255), 255)).linear;
        static float Smooth01(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
        static Vector4 V(Color c) => new Vector4(c.r, c.g, c.b, 0);

        static readonly int BncCol = Shader.PropertyToID("_FlBncCol"), CausCol = Shader.PropertyToID("_FlCausCol"),
            RimCol = Shader.PropertyToID("_FlRimCol"), DayRim = Shader.PropertyToID("_FlDayRim"), RimPow = Shader.PropertyToID("_FlRimPow"),
            RimSun = Shader.PropertyToID("_FlRimSun"), SailSun = Shader.PropertyToID("_FlSailSun"), SailDay = Shader.PropertyToID("_FlSailDay"),
            NavC0 = Shader.PropertyToID("_FlNavC0"), NavC1 = Shader.PropertyToID("_FlNavC1"), NavR = Shader.PropertyToID("_FlNavR"),
            BncTime = Shader.PropertyToID("_FlBncTime"), SailTime = Shader.PropertyToID("_FlSailTime"),
            NavP0 = Shader.PropertyToID("_FlNavP0"), NavP1 = Shader.PropertyToID("_FlNavP1");

        float _pushedK = float.NaN;   // the day factor the colour globals were last pushed for (NaN: never)

        /// <summary>Day (1) or night (0), as boat.js's setDaylight gets it.</summary>
        public float Daylight => environment != null && !environment.Day ? 0f : 1f;

        void OnEnable() => _pushedK = float.NaN;   // another driver may have been the last writer

        // the colours depend only on the day factor; the rim power and nav range are constants
        void PushDayColours(float k)
        {
            var bnc = Color.Lerp(new Color(0.012f + 0.088f * k, 0.02f + 0.15f * k, 0.03f + 0.12f * k), new Color(0.3f * k + 0.012f, 0.18f * k + 0.02f, 0.07f * k + 0.03f), 0.28f * k);
            Shader.SetGlobalVector(BncCol, V(bnc));
            Shader.SetGlobalVector(CausCol, V(new Color(0.015f + 0.095f * k, 0.02f + 0.08f * k, 0.03f + 0.04f * k)));
            float nk = 1 - Smooth01(k * 3);   // the moon rim only once it is dark
            Shader.SetGlobalVector(RimCol, V(new Color(0.131f * nk, 0.158f * nk, 0.21f * nk)));
            Shader.SetGlobalVector(DayRim, V(RimColor * (RimStrength * k)));
            Shader.SetGlobalFloat(RimPow, RimPower);
            Shader.SetGlobalFloat(SailDay, k);
            float nav = k < 0.3f ? NavIntensity : 0f;   // nav lights at night only
            Shader.SetGlobalVector(NavC0, V(NavRed * nav)); Shader.SetGlobalVector(NavC1, V(NavGreen * nav));
            Shader.SetGlobalFloat(NavR, NavRange);
            _pushedK = k;
        }

        void LateUpdate()
        {
            float k = Daylight;
            if (k != _pushedK) PushDayColours(k);
            var l = sun != null ? sun : RenderSettings.sun;
            var toSun = l != null ? -l.transform.forward : Vector3.up;
            Shader.SetGlobalVector(RimSun, toSun);
            Shader.SetGlobalVector(SailSun, toSun);
            if (runner != null && runner.Sim != null)
            {
                float t = (float)runner.RenderTime;   // interpolated pose/water instant: sail flutter and caustics move with the drawn boat, reflection included
                Shader.SetGlobalFloat(BncTime, t); Shader.SetGlobalFloat(SailTime, t);
                runner.GetInterpolatedPose(out var pos, out var rot);
                Shader.SetGlobalVector(NavP0, pos + rot * NavPortLocal); Shader.SetGlobalVector(NavP1, pos + rot * NavStbdLocal);
            }
            else { Shader.SetGlobalFloat(BncTime, Time.time); Shader.SetGlobalFloat(SailTime, Time.time); }
        }
    }
}
