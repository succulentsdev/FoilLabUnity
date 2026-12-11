// OceanCascade.cs — one band of the spectral ocean: a periodic N×N patch of side L carrying the wave vectors with
// KLo ≤ |k| < KHi (so the cascades never count a wave twice), its fixed random field, the spectrum built for the sea state,
// and the per-time-step synthesis of its grids by inverse FFT. Pure C#, no allocation after construction.
//
// Conventions (web frame, x east, z south). A mode k carries the complex amplitude c_k and travels toward +k:
//   η_k(x, t) = Re[c_k e^{i(k·x − ωt)}],  Gerstner horizontal displacement D_k = −λ·k̂·Im-part = Re[i λ k̂ c_k e^{i(k·x − ωt)}].
// With P_k = c_k e^{−iωt}, the grid coefficient of the height is H(k) = ½(P_k + conj(P_{−k})) (Hermitian), and of the
// "time-odd" part G(k) = ½(P_k − conj(P_{−k})). Then (C, S = the finite-depth velocity profiles at depth y):
//   η = IFFT H,  D = IFFT(iλk̂H),  ∂η/∂x = IFFT(i kx H),  ∂Dx/∂x = IFFT(−λ kx²/k H) …,
//   u (horizontal velocity) = IFFT(ω C k̂ G),  w (vertical) = IFFT(−i ω S G).
// Two real fields go through one complex transform (IFFT(A + iB) = a + ib).
using System;

namespace FoilLab.Sim
{
    public sealed class OceanCascade
    {
        // grid fields (indices into a slot's per-cascade field arrays)
        public const int FDx = 0, FDy = 1, FDz = 2, FSx = 3, FSz = 4, FJxx = 5, FJzz = 6, FJxz = 7,
            FU0 = 8, FV0 = 9, FW0 = 10, FU1 = 11, FV1 = 12, FW1 = 13, FieldCount = 14;
        /// <summary>The second depth (m, below the mean surface) at which the wind-sea cascade's orbital velocity is resolved.</summary>
        public const double VelDepth = 1.2;

        public readonly int Index, N;
        /// <summary>0: displaced and ridden, velocity at the surface only (decay by KMean below). 1: displaced and ridden,
        /// velocity at the surface and VelDepth. 2: normals only (never displaces, never ridden).</summary>
        public readonly int Kind;
        public double L { get; private set; }
        public double KLo { get; private set; }
        public double KHi { get; private set; }
        public bool Ridden => Kind != 2;

        // geometry (depends on L only)
        internal readonly float[] Kx, Kz, K;
        internal readonly int[] Neg;
        // the fixed random field: two standard normals per mode
        internal readonly float[] Xi0, Xi1;

        public OceanCascade(int index, int n, int kind)
        {
            Index = index; N = n; Kind = kind;
            int m = n * n;
            Kx = new float[m]; Kz = new float[m]; K = new float[m]; Neg = new int[m];
            Xi0 = new float[m]; Xi1 = new float[m];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    Neg[j * n + i] = ((n - j) % n) * n + (n - i) % n;
        }

        /// <summary>Set the patch side and band, and draw the random field for this seed.</summary>
        public void Layout(double l, double kLo, double kHi, uint seed)
        {
            L = l; KLo = kLo; KHi = kHi;
            int n = N;
            double dk = 2 * Math.PI / l;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int m = j * n + i, mi = i < n / 2 ? i : i - n, mj = j < n / 2 ? j : j - n;
                    double kx = mi * dk, kz = mj * dk;
                    Kx[m] = (float)kx; Kz[m] = (float)kz; K[m] = (float)Math.Sqrt(kx * kx + kz * kz);
                }
            uint s = seed;
            for (int m = 0; m < n * n; m++)
            {   // Box-Muller
                double u1 = Rnd(ref s), u2 = Rnd(ref s), r = Math.Sqrt(-2 * Math.Log(u1)), a = 2 * Math.PI * u2;
                Xi0[m] = (float)(r * Math.Cos(a)); Xi1[m] = (float)(r * Math.Sin(a));
            }
        }

        static double Rnd(ref uint s) { unchecked { s = s * 1664525u + 1013904223u; } return (s + 0.5) / 4294967296.0; }

        // ---------------------------------------------------------------------------------------------- synthesis
        /// <summary>Per-thread scratch for Synthesize (one per computing thread).</summary>
        public sealed class Scratch
        {
            internal readonly Fft2D Fft;
            internal readonly float[] Hr, Hi, Gr, Gi, Zr, Zi;
            public Scratch(int n)
            {
                Fft = new Fft2D(n);
                int m = n * n;
                Hr = new float[m]; Hi = new float[m]; Gr = new float[m]; Gi = new float[m]; Zr = new float[m]; Zi = new float[m];
            }
        }

        /// <summary>The grids of this cascade at time t from spectrum sp (its slice for this cascade), into fields[f].</summary>
        internal void Synthesize(OceanSpectrum.Band sp, double chop, double t, Scratch w, float[][] fields)
        {
            int n = N, mm = n * n;
            float[] hr = w.Hr, hi = w.Hi, gr = w.Gr, gi = w.Gi, zr = w.Zr, zi = w.Zi;
            // P = c·e^{−iωt} into (gr, gi) first, then H and G
            for (int m = 0; m < mm; m++)
            {
                float cr = sp.Cr[m], ci = sp.Ci[m];
                if (cr == 0 && ci == 0) { gr[m] = gi[m] = 0; continue; }
                double ph = sp.Om[m] * t;
                ph -= 2 * Math.PI * Math.Floor(ph / (2 * Math.PI));
                float c = (float)Math.Cos(ph), s = (float)Math.Sin(ph);
                gr[m] = cr * c + ci * s; gi[m] = ci * c - cr * s;   // c·(cos − i sin)
            }
            for (int m = 0; m < mm; m++)
            {
                int q = Neg[m];
                float pr = gr[m], pi = gi[m], qr = gr[q], qi = -gi[q];   // conj(P_{−k})
                hr[m] = 0.5f * (pr + qr); hi[m] = 0.5f * (pi + qi);
                zr[m] = 0.5f * (pr - qr); zi[m] = 0.5f * (pi - qi);
            }
            Array.Copy(zr, gr, mm); Array.Copy(zi, gi, mm);
            float lam = (float)chop;

            if (Kind == 2)
            {   // normals only: Sx + i Sz = (i kx − kz) H
                for (int m = 0; m < mm; m++)
                {
                    float kx = Kx[m], kz = Kz[m];
                    zr[m] = -kx * hi[m] - kz * hr[m];
                    zi[m] = kx * hr[m] - kz * hi[m];
                }
                w.Fft.Inverse(zr, zi);
                Array.Copy(zr, fields[FSx], mm); Array.Copy(zi, fields[FSz], mm);
                return;
            }

            // 1. Dy + i Dx = (1 − λ k̂x) H
            for (int m = 0; m < mm; m++)
            {
                float k = K[m], f = k > 0 ? 1 - lam * Kx[m] / k : 1;
                zr[m] = f * hr[m]; zi[m] = f * hi[m];
            }
            Out(w, fields[FDy], fields[FDx]);
            // 2. Dz + i Sx = (i λ k̂z − kx) H
            for (int m = 0; m < mm; m++)
            {
                float k = K[m], a = k > 0 ? lam * Kz[m] / k : 0, b = -Kx[m];   // (b + i a)·H
                zr[m] = b * hr[m] - a * hi[m]; zi[m] = b * hi[m] + a * hr[m];
            }
            Out(w, fields[FDz], fields[FSx]);
            // 3. Sz + i Jxx = i (kz − λ kx²/k) H
            for (int m = 0; m < mm; m++)
            {
                float k = K[m], a = Kz[m] - (k > 0 ? lam * Kx[m] * Kx[m] / k : 0);
                zr[m] = -a * hi[m]; zi[m] = a * hr[m];
            }
            Out(w, fields[FSz], fields[FJxx]);
            // 4. Jzz + i Jxz = −(λ/k)(kz² + i kx kz) H
            for (int m = 0; m < mm; m++)
            {
                float k = K[m];
                if (k <= 0) { zr[m] = zi[m] = 0; continue; }
                float a = -lam * Kz[m] * Kz[m] / k, b = -lam * Kx[m] * Kz[m] / k;   // (a + i b)·H
                zr[m] = a * hr[m] - b * hi[m]; zi[m] = a * hi[m] + b * hr[m];
            }
            Out(w, fields[FJzz], fields[FJxz]);
            // 5. u0 + i v0 = ω C0 (k̂x + i k̂z) G
            for (int m = 0; m < mm; m++)
            {
                float k = K[m];
                if (k <= 0) { zr[m] = zi[m] = 0; continue; }
                float e = (float)sp.Om[m] * sp.C0[m] / k, a = e * Kx[m], b = e * Kz[m];
                zr[m] = a * gr[m] - b * gi[m]; zi[m] = a * gi[m] + b * gr[m];
            }
            Out(w, fields[FU0], fields[FV0]);
            if (Kind == 0)
            {   // 6. w0 = −i ω G (one real field)
                for (int m = 0; m < mm; m++) { float om = (float)sp.Om[m]; zr[m] = om * gi[m]; zi[m] = -om * gr[m]; }
                w.Fft.Inverse(zr, zi);
                Array.Copy(zr, fields[FW0], mm);
                return;
            }
            // 6. w0 + i w1 = ω (S1 − i) G
            for (int m = 0; m < mm; m++)
            {
                float om = (float)sp.Om[m], a = om * sp.S1[m], b = -om;
                zr[m] = a * gr[m] - b * gi[m]; zi[m] = a * gi[m] + b * gr[m];
            }
            Out(w, fields[FW0], fields[FW1]);
            // 7. u1 + i v1 = ω C1 (k̂x + i k̂z) G
            for (int m = 0; m < mm; m++)
            {
                float k = K[m];
                if (k <= 0) { zr[m] = zi[m] = 0; continue; }
                float e = (float)sp.Om[m] * sp.C1[m] / k, a = e * Kx[m], b = e * Kz[m];
                zr[m] = a * gr[m] - b * gi[m]; zi[m] = a * gi[m] + b * gr[m];
            }
            Out(w, fields[FU1], fields[FV1]);
        }

        static void Out(Scratch w, float[] a, float[] b)
        {
            w.Fft.Inverse(w.Zr, w.Zi);
            Array.Copy(w.Zr, a, a.Length); Array.Copy(w.Zi, b, b.Length);
        }

        /// <summary>The fields a grid slot allocates for this cascade (null = not produced).</summary>
        public bool Produces(int f) => Kind == 2 ? f == FSx || f == FSz : Kind == 0 ? f <= FW0 : true;
    }
}
