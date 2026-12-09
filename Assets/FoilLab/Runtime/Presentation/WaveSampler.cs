// WaveSampler.cs — batch wave-height sampling in a Burst-compiled parallel job (hulls, foils, AI boats, wake/spray probes).
// Same Gerstner sum + 3-step displacement inversion as WaveModel.HeightAt (unfiltered view, phys = false), in double precision.
// Persistent NativeArrays: after the first Reserve() a Schedule/Complete cycle allocates nothing on the managed heap.
// Not used by FoilSim itself, so golden parity is untouched; the sim stays single-threaded and deterministic.
using FoilLab.Sim;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace FoilLab
{
    [BurstCompile(FloatPrecision.Standard, FloatMode.Strict)]
    public struct WaveHeightJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<double> Waves;   // WaveModel.ExportStride doubles per wave
        [ReadOnly] public NativeArray<double> Fade;    // per point
        [ReadOnly] public NativeArray<double2> Points; // world (x, z)
        [WriteOnly] public NativeArray<float> Heights;
        public int WaveCount;
        public double Time;

        void Disp(double px, double pz, out double ox, out double oy, out double oz)
        {
            double dx = 0, dy = 0, dz = 0;
            for (int i = 0; i < WaveCount; i++)
            {
                int o = i * WaveModel.ExportStride;
                double k = Waves[o], om = Waves[o + 1], wx = Waves[o + 2], wz = Waves[o + 3], ph = Waves[o + 4], a = Waves[o + 5], ha = Waves[o + 6];
                double th = k * (wx * px + wz * pz) - om * Time + ph;
                double s = math.sin(th), c = math.cos(th);
                dx -= ha * wx * s; dz -= ha * wz * s; dy += a * c;
            }
            ox = dx; oy = dy; oz = dz;
        }

        public void Execute(int index)
        {
            double f = Fade[index];
            if (WaveCount == 0 || f <= 0) { Heights[index] = 0; return; }
            double2 p = Points[index]; double px = p.x, pz = p.y, ox, oy, oz;
            for (int i = 0; i < 3; i++) { Disp(px, pz, out ox, out oy, out oz); px = p.x - ox * f; pz = p.y - oz * f; }
            Disp(px, pz, out ox, out oy, out oz);
            Heights[index] = (float)(oy * f);
        }
    }

    /// <summary>Owns the native buffers. Typical use: Reserve(n); set Points[i]; Schedule(waves, t); ...other work...; Complete(); read Heights.</summary>
    public sealed class WaveSampler : System.IDisposable
    {
        NativeArray<double> _waves, _fade;
        public NativeArray<double2> Points;
        public NativeArray<float> Heights;
        double[] _stage = System.Array.Empty<double>();
        JobHandle _handle;
        int _count, _waveCount;

        public int Count => _count;

        public void Reserve(int points)
        {
            if (!Points.IsCreated || Points.Length < points)
            {
                Dispose();
                Points = new NativeArray<double2>(points, Allocator.Persistent);
                Heights = new NativeArray<float>(points, Allocator.Persistent);
                _fade = new NativeArray<double>(points, Allocator.Persistent);
                _waves = new NativeArray<double>(WaveModel.NW * WaveModel.ExportStride, Allocator.Persistent);
                _stage = new double[_waves.Length];
            }
            _count = points;
        }

        /// <summary>Start the job for the first Count Points at sim time t. Fade is evaluated on the main thread (managed delegate).</summary>
        public void Schedule(WaveModel waves, double t, int batch = 32)
        {
            Complete();
            _waveCount = waves.ExportActive(_stage);
            _waves.CopyFrom(_stage);
            for (int i = 0; i < _count; i++) { var p = Points[i]; _fade[i] = waves.Fade(p.x, p.y); }
            _handle = new WaveHeightJob { Waves = _waves, Fade = _fade, Points = Points, Heights = Heights, WaveCount = _waveCount, Time = t }
                .Schedule(_count, batch);
        }

        public void Complete() { _handle.Complete(); _handle = default; }

        public void Dispose()
        {
            Complete();
            if (Points.IsCreated) Points.Dispose();
            if (Heights.IsCreated) Heights.Dispose();
            if (_fade.IsCreated) _fade.Dispose();
            if (_waves.IsCreated) _waves.Dispose();
        }
    }
}
