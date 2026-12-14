// SailingNoiseClips.cs — synthesises seamless mono noise loops for layers that have no recorded clip:
// hull wake (cruise + planing) and clean outdoor wind (rumble, rush, rigging whistle).
// Built once at startup as AudioClips, so every curve, low-pass, pan and mixer group still works on them.
// (Noise loops are indistinguishable from OnAudioFilterRead noise but cost nothing per audio buffer.)
using UnityEngine;

namespace FoilLab.SailingAudio
{
    public static class SailingNoiseClips
    {
        const int SR = 32000;

        public static AudioClip Wake() => Band("syn_wake", 8f, 11, 250f, 2600f, 0.55f, 3, 0.35f);        // steady "shhh" along the hull
        public static AudioClip Planing() => Band("syn_planing", 8f, 12, 750f, 4900f, 0.6f, 2, 0.25f);  // brighter foamy hiss
        public static AudioClip WindLow() => Band("syn_wind_low", 10f, 21, 40f, 260f, 0.7f, 2, 0.5f);    // body / rumble
        public static AudioClip WindMid() => Band("syn_wind_mid", 13f, 22, 250f, 2400f, 0.6f, 3, 0.55f); // broadband rush with slow gusting
        public static AudioClip WindHigh() => Whistle("syn_wind_high", 10f, 23, new[] { 1900f, 2900f, 4100f }, 14f, 0.5f);

        // Band-limited noise: one-pole high-pass + low-pass, run twice around the loop so the join is seamless.
        // Slow amplitude swell uses whole cycles per loop, so it is seamless too.
        static AudioClip Band(string name, float secs, int seed, float hp, float lp, float peak, int swellCycles, float swellDepth)
        {
            int n = (int)(secs * SR);
            var rng = new System.Random(seed);
            var raw = new float[n]; for (int i = 0; i < n; i++) raw[i] = (float)(rng.NextDouble() * 2 - 1);
            float aLp = 1f - Mathf.Exp(-2f * Mathf.PI * lp / SR), aHp = Mathf.Exp(-2f * Mathf.PI * hp / SR);
            var x = new float[n]; float yl = 0, yh = 0, xp = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    yl += aLp * (raw[i] - yl);                 // low-pass
                    yh = aHp * (yh + yl - xp); xp = yl;         // high-pass on the low-passed signal
                    if (pass == 1) x[i] = yh;
                }
            return Finish(name, x, peak, swellCycles, swellDepth);
        }

        // Rigging whistle: noise through a few narrow resonators (biquad band-pass), amplitude drifting slowly.
        static AudioClip Whistle(string name, float secs, int seed, float[] freqs, float q, float peak)
        {
            int n = (int)(secs * SR);
            var rng = new System.Random(seed);
            var raw = new float[n]; for (int i = 0; i < n; i++) raw[i] = (float)(rng.NextDouble() * 2 - 1);
            var x = new float[n];
            foreach (float f in freqs)
            {
                float w = 2f * Mathf.PI * f / SR, al = Mathf.Sin(w) / (2f * q), a0 = 1f + al;
                float b0 = al / a0, b2 = -al / a0, a1 = -2f * Mathf.Cos(w) / a0, a2 = (1f - al) / a0;
                float x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                for (int pass = 0; pass < 2; pass++)
                    for (int i = 0; i < n; i++)
                    {
                        float y = b0 * raw[i] + b2 * x2 - a1 * y1 - a2 * y2;
                        x2 = x1; x1 = raw[i]; y2 = y1; y1 = y;
                        if (pass == 1) x[i] += y * (1f + 0.3f * Mathf.Sin(2f * Mathf.PI * (2 + (int)(f / 1500f)) * i / n));
                    }
            }
            return Finish(name, x, peak, 4, 0.5f);
        }

        // Short damped resonances with a filtered noise attack. Built once, never on the audio thread.
        public enum Strike { Bow, Boom, Rig }
        public static AudioClip Transient(Strike kind)
        {
            bool rig = kind == Strike.Rig, bow = kind == Strike.Bow;
            var samples = new float[(int)(SR * (rig ? .62f : bow ? .48f : .32f))];
            var random = new System.Random(81 + (int)kind);
            float phase = 0, noise = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / SR;
                noise += (bow ? .09f : .24f) * ((float)random.NextDouble() * 2 - 1 - noise);
                float hz = rig ? 245 + 85*t + 18*Mathf.Sin(41*t) + 30*noise
                    : bow ? 66 + 64*Mathf.Exp(-32*t) : 155 + 55*Mathf.Exp(-70*t);
                phase += 2 * Mathf.PI * hz / SR;
                float ring = Mathf.Sin(phase) + .38f * Mathf.Sin(phase * 2.38f);
                float envelope = Mathf.Min(Mathf.Min(1, t * 360), (samples.Length - 1 - i) / 640f);
                samples[i] = envelope * (rig
                    ? (.14f * ring + .22f * noise) * Mathf.Sin(t * 5) * (.6f + .4f * Mathf.Sin(111*t + 54*t*t))
                    : .31f * ring * Mathf.Exp(-(bow ? 22 : 32)*t) + noise * Mathf.Exp(-(bow ? 9 : 24)*t));
            }
            var clip = AudioClip.Create(kind.ToString(), samples.Length, 1, SR, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip Finish(string name, float[] x, float peak, int swellCycles, float depth)
        {
            int n = x.Length; float max = 1e-6f;
            for (int i = 0; i < n; i++) max = Mathf.Max(max, Mathf.Abs(x[i]));
            for (int i = 0; i < n; i++)
            {
                float env = 1f - depth * 0.5f * (1f - Mathf.Cos(2f * Mathf.PI * swellCycles * i / n));
                x[i] = x[i] / max * peak * env;
            }
            var clip = AudioClip.Create(name, n, 1, SR, false);
            clip.SetData(x, 0);
            return clip;
        }
    }
}
