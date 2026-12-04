using System;
using System.Collections.Generic;
using System.Linq;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

internal sealed record BenchmarkResult(int Bodies, bool Completed, int Frames, double Seconds,
    double AverageFps, double P95FrameMs, double P99FrameMs, double MaxFrameMs,
    double AverageCpuPercent, double PeakMemoryMiB, double? AverageGpuMs, double AverageDrawCalls)
{
    /// <summary>Gets the largest sampled process CPU percentage across all logical processors.</summary>
    public double PeakCpuPercent { get; init; }

    /// <summary>Gets peak system-wide utilization per Windows processor-group and logical-processor ID during measurement.</summary>
    public Dictionary<string, double> LogicalCpuPeaks { get; init; } = [];

    /// <summary>Gets accepted real weapon attacks and contacts across warm-up and measurement.</summary>
    public BenchmarkCombatSummary Workload { get; init; }
}

internal sealed class BenchmarkSamples
{
    internal int FrameCount => _frameMs.Count;

    private readonly List<double> _frameMs = [];
    private readonly List<(double Cpu, double Memory, double? Gpu, double DrawCalls)> _telemetry = [];
    private readonly Dictionary<string, double> _logicalCpuPeaks = [];

    internal void AddFrame(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        _frameMs.Add(seconds * 1000);
    }

    internal void AddTelemetry(double cpu, double memory, double? gpu, double drawCalls) =>
        _telemetry.Add((cpu, memory, gpu, drawCalls));

    internal void AddLogicalCpu(IReadOnlyDictionary<string, double> values)
    {
        foreach (var (id, value) in values)
        {
            _logicalCpuPeaks[id] = Math.Max(_logicalCpuPeaks.GetValueOrDefault(id), value);
        }
    }

    internal BenchmarkResult Summarize(int bodies, bool completed)
    {
        var ordered = _frameMs.Order().ToArray();
        var seconds = _frameMs.Sum() / 1000;
        var gpuSamples = _telemetry
            .Where(value => value.Gpu.HasValue)
            .Select(value => value.Gpu.Value)
            .ToArray();

        return new(bodies, completed, ordered.Length, seconds,
            seconds > 0 ? ordered.Length / seconds : 0,
            Percentile(ordered, 0.95), Percentile(ordered, 0.99), ordered.LastOrDefault(),
            _telemetry.Count > 0 ? _telemetry.Average(value => value.Cpu) : 0,
            _telemetry.Count > 0 ? _telemetry.Max(value => value.Memory) : 0,
            gpuSamples.Length > 0 ? gpuSamples.Average() : null,
            _telemetry.Count > 0 ? _telemetry.Average(value => value.DrawCalls) : 0)
        {
            PeakCpuPercent = _telemetry.Count > 0 ? _telemetry.Max(value => value.Cpu) : 0,
            LogicalCpuPeaks = new(_logicalCpuPeaks)
        };
    }

    private static double Percentile(double[] ordered, double percentile) => ordered.Length == 0
        ? 0 : ordered[(int)Math.Ceiling(ordered.Length * percentile) - 1];
}
