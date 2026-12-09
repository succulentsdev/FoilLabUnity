// ProceduralAudio.cs — seamless looping clips synthesised at load, so the boat has sound without shipped audio files:
// hull rush (low, brown-ish noise with a slow surge), wind (band-passed noise with gusting), sail luff (noise flutter),
// foil hum (a detuned tone stack). Each loop is 4 s, the tail cross-faded into the head so it repeats without a click.
using UnityEngine;

namespace FoilLab
{
    public static class ProceduralAudio
    {
        const int Rate = 44100;
        const float Seconds = 4f;

        public static AudioClip HullRush() => Make("hull-rush", (t, n, s) =>
        {
            s.lp1 += (n - s.lp1) * 0.035f; s.lp2 += (s.lp1 - s.lp2) * 0.08f;            // two one-pole low-passes: deep wash
            s.hp += (n - s.hp) * 0.25f;                                                   // a little hiss on top
            float surge = 0.75f + 0.25f * Mathf.Sin(2 * Mathf.PI * t * 0.5f) * Mathf.Sin(2 * Mathf.PI * t * 0.75f);
            return (s.lp2 * 4.2f + (n - s.hp) * 0.08f) * surge;
        });

        public static AudioClip Wind() => Make("wind", (t, n, s) =>
        {
            float gust = 0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * t * 0.25f + 1.3f * Mathf.Sin(2 * Mathf.PI * t * 0.5f));
            float k = 0.05f + 0.06f * gust;                                              // the band moves with the gust: a whistle
            s.lp1 += (n - s.lp1) * k; s.lp2 += (s.lp1 - s.lp2) * k;
            float band = s.lp1 - s.lp2;
            return band * 6f * gust;
        });

        public static AudioClip SailLuff() => Make("sail-luff", (t, n, s) =>
        {
            s.lp1 += (n - s.lp1) * 0.12f;
            float flap = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * t * 7f + 0.8f * Mathf.Sin(2 * Mathf.PI * t * 1.5f)), 3f);
            return s.lp1 * 2.5f * flap;
        });

        public static AudioClip FoilHum() => Make("foil-hum", (t, n, s) =>
        {
            float w = 2 * Mathf.PI * t;
            float tone = Mathf.Sin(w * 110f) * 0.5f + Mathf.Sin(w * 110.5f) * 0.35f + Mathf.Sin(w * 220.25f) * 0.18f + Mathf.Sin(w * 330f) * 0.07f;
            s.lp1 += (n - s.lp1) * 0.2f;
            return tone * 0.35f * (0.85f + 0.15f * Mathf.Sin(w * 0.5f)) + s.lp1 * 0.05f;
        });

        sealed class State { public float lp1, lp2, hp; public uint rng = 0x9E3779B9u; }

        static AudioClip Make(string name, System.Func<float, float, State, float> gen)
        {
            int n = (int)(Rate * Seconds), fade = Rate / 2;
            var raw = new float[n + fade];
            var st = new State();
            for (int i = 0; i < raw.Length; i++)
            {
                st.rng ^= st.rng << 13; st.rng ^= st.rng >> 17; st.rng ^= st.rng << 5;   // xorshift white noise in [-1, 1]
                float white = (st.rng / (float)uint.MaxValue) * 2f - 1f;
                raw[i] = gen((float)i / Rate, white, st);
            }
            var data = new float[n];
            float peak = 1e-4f;
            for (int i = 0; i < n; i++)
            {
                float v = raw[i];
                if (i < fade) { float a = (float)i / fade; v = raw[i] * a + raw[n + i] * (1 - a); }   // loop seam: the overrun blends into the head
                data[i] = v; peak = Mathf.Max(peak, Mathf.Abs(v));
            }
            float g = 0.8f / peak;
            for (int i = 0; i < n; i++) data[i] *= g;
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
