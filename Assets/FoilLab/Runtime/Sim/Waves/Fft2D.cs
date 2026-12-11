// Fft2D.cs — in-place 2D complex inverse FFT (radix-2 Cooley-Tukey, row-column), float, for the spectral ocean.
// x[j·N + i] = Σ_m Σ_n X[n·N + m] · e^{+2πi (m·i + n·j) / N}   (no 1/N² scaling: the spectrum holds the amplitudes directly).
// Twiddles and bit reversal are built once; Inverse allocates nothing. Not thread-safe per instance (one per thread).
using System;

namespace FoilLab.Sim
{
    public sealed class Fft2D
    {
        public readonly int N;
        readonly float[] _cos, _sin, _lr, _li;
        readonly int[] _rev;

        public Fft2D(int n)
        {
            if (n < 2 || (n & (n - 1)) != 0) throw new ArgumentException("FFT size must be a power of two", nameof(n));
            N = n;
            int lg = 0; while ((1 << lg) < n) lg++;
            _cos = new float[n / 2]; _sin = new float[n / 2];
            for (int i = 0; i < n / 2; i++) { double a = 2 * Math.PI * i / n; _cos[i] = (float)Math.Cos(a); _sin[i] = (float)Math.Sin(a); }
            _rev = new int[n];
            for (int i = 0; i < n; i++) { int r = 0; for (int b = 0; b < lg; b++) if (((i >> b) & 1) != 0) r |= 1 << (lg - 1 - b); _rev[i] = r; }
            _lr = new float[n]; _li = new float[n];
        }

        /// <summary>Inverse transform of re + i·im (length N·N, row-major: index j·N + i), in place.</summary>
        public void Inverse(float[] re, float[] im)
        {
            int n = N;
            for (int r = 0; r < n; r++) Line(re, im, r * n, 1);
            for (int c = 0; c < n; c++) Line(re, im, c, n);
        }

        void Line(float[] re, float[] im, int off, int stride)
        {
            int n = N;
            float[] tr = _lr, ti = _li, cw = _cos, sw = _sin;
            int[] rev = _rev;
            for (int i = 0; i < n; i++) { int j = off + rev[i] * stride; tr[i] = re[j]; ti[i] = im[j]; }
            for (int size = 2; size <= n; size <<= 1)
            {
                int h = size >> 1, step = n / size;
                for (int s = 0; s < n; s += size)
                    for (int k = 0; k < h; k++)
                    {
                        float c = cw[k * step], sn = sw[k * step];
                        int a = s + k, b = a + h;
                        float xr = tr[b] * c - ti[b] * sn, xi = tr[b] * sn + ti[b] * c;
                        tr[b] = tr[a] - xr; ti[b] = ti[a] - xi;
                        tr[a] += xr; ti[a] += xi;
                    }
            }
            for (int i = 0; i < n; i++) { int j = off + i * stride; re[j] = tr[i]; im[j] = ti[i]; }
        }
    }
}
