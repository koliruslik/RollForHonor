using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

internal sealed class LogicalCpuSampler : IDisposable
{
    internal string Status { get; private set; } = "Not initialized";
    internal Dictionary<string, double> Peaks { get; } = [];

    private readonly Dictionary<string, IntPtr> _counters = [];
    private IntPtr _query;
    private int _expectedCount;

    internal LogicalCpuSampler()
    {
        if (!OperatingSystem.IsWindows())
        {
            Status = "Unavailable: Windows PDH counters are required";
            return;
        }

        try
        {
            if (PdhOpenQuery(null, UIntPtr.Zero, out _query) != 0)
            {
                Status = "Unavailable: PDH query could not be opened";
                return;
            }

            var groups = GetActiveProcessorGroupCount();

            for (ushort group = 0; group < groups; group++)
            {
                var count = GetActiveProcessorCount(group);
                _expectedCount += (int)count;

                for (var processor = 0; processor < count; processor++)
                {
                    var id = $"{group},{processor}";

                    if (PdhAddEnglishCounter(_query, $"\\Processor Information({id})\\% Processor Time", UIntPtr.Zero, out var counter) == 0)
                    {
                        _counters.Add(id, counter);
                    }
                }
            }

            Status = _counters.Count == _expectedCount && _expectedCount > 0 ? "Waiting for first sample"
                : _counters.Count > 0 ? "Partial: not all logical processor counters are available"
                : "Unavailable: no logical processor counters are available";
            PdhCollectQueryData(_query);
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            Status = "Unavailable: Windows performance-counter API could not be loaded";
            Dispose();
        }
    }

    internal Dictionary<string, double> Sample()
    {
        var values = new Dictionary<string, double>();

        if (_query == IntPtr.Zero || _counters.Count == 0)
        {
            return values;
        }

        if (PdhCollectQueryData(_query) != 0)
        {
            Status = "Unavailable: PDH collection failed";
            return values;
        }

        foreach (var (id, counter) in _counters)
        {
            if (PdhGetFormattedCounterValue(counter, 0x200, out _, out var value) == 0
                && value.Status is 0 or 1 && double.IsFinite(value.Value))
            {
                var percent = Math.Clamp(value.Value, 0, 100);
                values[id] = percent;
                Peaks[id] = Math.Max(Peaks.GetValueOrDefault(id), percent);
            }
        }

        Status = values.Count == _expectedCount && values.Count > 0 ? "Available"
            : values.Count > 0 ? "Partial: some samples are unavailable"
            : "Unavailable: no valid logical processor samples";

        return values;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        internal uint Status;
        internal double Value;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string source, UIntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, UIntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    [DllImport("kernel32.dll")]
    private static extern ushort GetActiveProcessorGroupCount();

    [DllImport("kernel32.dll")]
    private static extern uint GetActiveProcessorCount(ushort group);
}
