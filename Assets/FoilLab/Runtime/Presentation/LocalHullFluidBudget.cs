using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FoilLab
{
    // Samples one rendered frame of solver substeps at a time.
    internal sealed class LocalHullFluidBudget : IDisposable
    {
        internal readonly struct Sample
        {
            public readonly double SimulationTime;
            public readonly float IntegratedSeconds;
            public readonly float FieldVolumeM3;
            public readonly float InjectedVolumeM3;
            public readonly float RemovedVolumeM3;
            public readonly float WaveEnergyJoules;
            public float NetSourceVolumeM3 => InjectedVolumeM3 - RemovedVolumeM3;

            public Sample(double simulationTime, float integratedSeconds, Vector4 totals)
            {
                SimulationTime = simulationTime;
                IntegratedSeconds = integratedSeconds;
                FieldVolumeM3 = totals.x;
                InjectedVolumeM3 = totals.y;
                RemovedVolumeM3 = totals.z;
                WaveEnergyJoules = totals.w;
            }
        }

        const int TileWidth = 8;
        const double SampleIntervalSeconds = 0.25;
        ComputeShader _program;
        ComputeBuffer _source, _tiles, _result;
        int _clear, _measure, _sum, _tilesPerSide, _generation;
        bool _failed, _disposed, _pending;
        double _sampleTime;
        double _nextSampleTime = double.NegativeInfinity;

        public Sample? Latest { get; private set; }

        public bool BeginFrame(ComputeShader solver, int budgetKernel, int size, double simulationTime)
        {
            if (_disposed || _failed || _pending || !SystemInfo.supportsAsyncGPUReadback ||
                simulationTime < _nextSampleTime)
                return false;

            try
            {
                if (!_program) Allocate(size);
                _program.Dispatch(_clear, DivideRoundUp(_tilesPerSide), DivideRoundUp(_tilesPerSide), 1);
                solver.SetBuffer(budgetKernel, "_BudgetSource", _source);
                _sampleTime = simulationTime;
                _nextSampleTime = simulationTime + SampleIntervalSeconds;
                return true;
            }
            catch (Exception error)
            {
                Fail(error);
                return false;
            }
        }

        public void CompleteFrame(RenderTexture state, float dx, float depth, float integratedSeconds)
        {
            try
            {
                _program.SetFloat("_CellArea", dx * dx);
                _program.SetFloat("_Depth", depth);
                _program.SetTexture(_measure, "_State", state);
                _program.Dispatch(_measure, _tilesPerSide, _tilesPerSide, 1);
                _program.Dispatch(_sum, 1, 1, 1);

                int generation = _generation;
                double time = _sampleTime;
                _pending = true;
                AsyncGPUReadback.Request(_result, request =>
                {
                    _pending = false;
                    if (_disposed)
                    {
                        ReleaseResult();
                        return;
                    }
                    if (generation != _generation || request.hasError)
                        return;
                    Vector4 totals = request.GetData<Vector4>()[0];
                    Latest = new Sample(time, integratedSeconds, totals);
                });
            }
            catch (Exception error)
            {
                _pending = false;
                Fail(error);
            }
        }

        public void Invalidate()
        {
            ++_generation;
            Latest = null;
            _nextSampleTime = double.NegativeInfinity;
        }

        void Allocate(int size)
        {
            if (size <= 0 || size % TileWidth != 0)
                throw new ArgumentException("Local fluid size must be a positive multiple of eight.", nameof(size));
            var asset = Resources.Load<ComputeShader>("FoilLabLocalFluidBudget");
            if (!asset)
                throw new InvalidOperationException("Local fluid budget shader could not be loaded.");

            _program = Object.Instantiate(asset);
            _clear = _program.FindKernel("ClearSource");
            _measure = _program.FindKernel("MeasureTiles");
            _sum = _program.FindKernel("SumTiles");
            _tilesPerSide = size / TileWidth;
            int count = _tilesPerSide * _tilesPerSide;
            _source = new ComputeBuffer(count, sizeof(float) * 2);
            _tiles = new ComputeBuffer(count, sizeof(float) * 4);
            _result = new ComputeBuffer(1, sizeof(float) * 4);
            _program.SetInt("_TilesPerSide", _tilesPerSide);
            _program.SetBuffer(_clear, "_BudgetSource", _source);
            _program.SetBuffer(_measure, "_BudgetSource", _source);
            _program.SetBuffer(_measure, "_Tiles", _tiles);
            _program.SetBuffer(_sum, "_Tiles", _tiles);
            _program.SetBuffer(_sum, "_Result", _result);
        }

        static int DivideRoundUp(int count) => (count + TileWidth - 1) / TileWidth;

        void Fail(Exception error)
        {
            _failed = true;
            Dispose();
            Debug.LogWarning("[FoilLab] Local fluid diagnostics disabled. " + error.Message);
        }

        void ReleaseResult()
        {
            _result?.Release();
            _result = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Invalidate();
            _source?.Release();
            _tiles?.Release();
            _source = _tiles = null;
            if (_program) Object.Destroy(_program);
            _program = null;
            if (!_pending) ReleaseResult();
        }
    }
}
