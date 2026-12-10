using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Diagnostics.Benchmark;

/// <summary>Runs isolated combat workloads with performance guards and local system telemetry.</summary>
public partial class BenchmarkScreen : Node3D
{
    internal bool Running { get; private set; }
    internal IReadOnlyList<BenchmarkResult> Results => _results;
    internal string ReportPath { get; private set; } = "";

    private static readonly int[] StandardLoads = [6, 18, 36];
    private static readonly int[] StressLoads = [36, 72, 108];
    private const double WarmupSeconds = 5;
    private const double MeasurementSeconds = 10;
    private readonly List<BenchmarkResult> _results = [];
    private readonly Process _process = Process.GetCurrentProcess();
    private BenchmarkWorld _world;
    private BenchmarkSamples _samples = new();
    private FrameTimeGraph _graph;
    private Label _status;
    private Label _live;
    private Label _report;
    private RichTextLabel _summary;
    private ProgressBar _progress;
    private Button _start;
    private Button _stop;
    private Button _folder;
    private ulong _stageStarted;
    private ulong _previousFrame;
    private ulong _telemetryAt;
    private TimeSpan _previousCpu;
    private int _stage;
    private double _cpu;
    private double _memory;
    private double? _gpu;
    private double _drawCalls;
    private bool _collecting;
    private bool _settingsOverridden;
    private int _savedMaxFps;
    private DisplayServer.VSyncMode _savedVsync;
    private object _system;
    private int[] _loads = StandardLoads;
    private OptionButton _profile;
    private int _savedPhysicsSteps;
    private BenchmarkSafetyGuard _safety = new();
    private LogicalCpuSampler _logicalCpu;
    private readonly List<LogicalCpuSnapshot> _logicalCpuSnapshots = [];
    private ulong _logicalCpuAt;
    private ulong _runStarted;

    /// <inheritdoc />
    public override void _Ready()
    {
        _world = new BenchmarkWorld { Name = "Workload" };
        AddChild(_world);
        BuildInterface();
        _world.SetLoad(_loads[0]);
        _world.ProcessMode = ProcessModeEnum.Disabled;

        if (DisplayServer.GetName() == "headless")
        {
            _start.Disabled = true;
            L.SetText(_status, L.Text("A rendered window is required. Headless results are not a GPU benchmark."));
        }
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!Running)
        {
            return;
        }

        var now = Time.GetTicksUsec();
        var elapsed = (now - _stageStarted) / 1_000_000.0;
        var frameSeconds = (now - _previousFrame) / 1_000_000.0;
        _previousFrame = now;
        _graph.Push(frameSeconds * 1000);

        if (elapsed >= WarmupSeconds)
        {
            if (_collecting && frameSeconds > 0)
            {
                _samples.AddFrame(frameSeconds);
            }
            else if (!_collecting)
            {
                _telemetryAt = now;
                _previousCpu = _process.TotalProcessorTime;
            }

            _collecting = true;
        }

        var performanceLimitReached = _safety.Observe(frameSeconds);

        if (now - _logicalCpuAt >= 1_000_000)
        {
            ReadLogicalCpu(now, elapsed);
        }

        if (now - _telemetryAt >= 250_000)
        {
            ReadTelemetry(now);

            if (_collecting)
            {
                _samples.AddTelemetry(_cpu, _memory, _gpu, _drawCalls);
            }

            RefreshLive(elapsed, frameSeconds);
            _graph.QueueRedraw();
        }

        if (performanceLimitReached)
        {
            Finish(false, "Stopped: performance limit reached. Try the standard profile or lower graphics settings.");
            return;
        }

        if (elapsed >= WarmupSeconds + MeasurementSeconds)
        {
            _results.Add(StageResult(true));
            _stage++;

            if (_stage == _loads.Length)
            {
                Finish(true, "Benchmark complete");
            }
            else
            {
                BeginStage();
            }
        }
    }

    /// <inheritdoc />
    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && Running)
        {
            Finish(false, "Interrupted: the game lost focus. Run again in the foreground.");
        }
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Escape })
        {
            if (Running)
            {
                Finish(false, "Benchmark stopped");
            }
            else
            {
                ReturnToMenu();
            }

            GetViewport().SetInputAsHandled();
        }
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        RestoreSettings();
        _logicalCpu?.Dispose();
        _process.Dispose();
    }

    internal void StartRun()
    {
        if (Running || DisplayServer.GetName() == "headless")
        {
            return;
        }

        _savedMaxFps = Engine.MaxFps;
        _savedVsync = DisplayServer.WindowGetVsyncMode();
        _savedPhysicsSteps = Engine.MaxPhysicsStepsPerFrame;
        _settingsOverridden = true;
        Engine.MaxFps = 240;
        Engine.MaxPhysicsStepsPerFrame = Math.Min(_savedPhysicsSteps, 2);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
        var ram = OS.GetMemoryInfo();
        var size = DisplayServer.WindowGetSize();
        var configuredVersion = ProjectSettings.GetSetting("application/config/version", "").AsString();
        _system = new
        {
            Application = "Roll For Honor",
            Version = string.IsNullOrWhiteSpace(configuredVersion) ? "unversioned" : configuredVersion,
            BenchmarkVersion = 4,
            MapTheme = BenchmarkWorld.MapTheme,
            CameraSize = BenchmarkWorld.CameraSize,
            CameraPath = "15-second ellipse, radii 6 and 4 world units, gameplay camera angle",
            ActorModels = new[] { "Warrior", "Ranger", "Wizard" },
            Presentation = UI.Settings.PresentationState.Current with { ExperimentalModels = true },
            Profile = _profile.Selected == 1 ? "stress" : "standard",
            Engine = Engine.GetVersionInfo()["string"].AsString(),
            DebugBuild = OS.IsDebugBuild(),
            Os = OS.GetName(),
            OsVersion = OS.GetVersion(),
            Cpu = OS.GetProcessorName(),
            LogicalProcessors = System.Environment.ProcessorCount,
            RamBytes = ram.TryGetValue("physical", out var physical) ? physical.AsInt64() : 0,
            Gpu = RenderingServer.GetVideoAdapterName(),
            GraphicsApi = RenderingServer.GetVideoAdapterApiVersion(),
            Renderer = RenderingServer.GetCurrentRenderingMethod(),
            Driver = RenderingServer.GetCurrentRenderingDriverName(),
            WindowWidth = size.X,
            WindowHeight = size.Y,
            ViewportWidth = GetViewport().GetVisibleRect().Size.X,
            ViewportHeight = GetViewport().GetVisibleRect().Size.Y,
            VsyncDuringTest = DisplayServer.WindowGetVsyncMode().ToString(),
            FpsLimitDuringTest = Engine.MaxFps,
            MaxPhysicsStepsPerFrame = Engine.MaxPhysicsStepsPerFrame,
            PhysicsTicksPerSecond = Engine.PhysicsTicksPerSecond
        };
        _logicalCpu?.Dispose();
        _logicalCpu = new LogicalCpuSampler();
        _logicalCpuSnapshots.Clear();
        _logicalCpuAt = _runStarted = Time.GetTicksUsec();
        _loads = _profile.Selected == 1 ? StressLoads : StandardLoads;
        _profile.Disabled = true;
        _results.Clear();
        ReportPath = "";
        _summary.Text = "";
        _report.Text = "";
        _folder.Disabled = true;
        _start.Disabled = true;
        _stop.Disabled = false;
        _stage = 0;
        Running = true;
        _world.ProcessMode = ProcessModeEnum.Inherit;
        BeginStage();
    }

    internal void Finish(bool completed, string reason)
    {
        if (!Running)
        {
            return;
        }

        Running = false;

        if (!completed)
        {
            _results.Add(StageResult(false));
        }

        RestoreSettings();
        _logicalCpu?.Dispose();
        _world.ProcessMode = ProcessModeEnum.Disabled;
        _start.Disabled = false;
        _stop.Disabled = true;
        _profile.Disabled = false;
        L.SetText(_status, L.Text(reason));
        _progress.Value = completed ? 100 : _progress.Value;
        ShowResults();
        SaveReport(completed, reason);
    }

    private void BeginStage()
    {
        _world.SetLoad(_loads[_stage]);
        _samples = new BenchmarkSamples();
        _safety = new BenchmarkSafetyGuard();
        _collecting = false;
        _graph.Clear();
        _stageStarted = _previousFrame = _telemetryAt = Time.GetTicksUsec();
        _previousCpu = _process.TotalProcessorTime;
        RefreshLive(0, 0);
    }

    private BenchmarkResult StageResult(bool completed) => _samples.Summarize(_loads[_stage], completed) with
    {
        Workload = _world.Summary
    };

    private void ReadLogicalCpu(ulong now, double stageElapsed)
    {
        _logicalCpuAt = now;
        var values = _logicalCpu.Sample();

        if (values.Count == 0)
        {
            return;
        }

        _logicalCpuSnapshots.Add(new((now - _runStarted) / 1_000_000.0, _stage + 1, stageElapsed < WarmupSeconds, values));

        if (_collecting)
        {
            _samples.AddLogicalCpu(values);
        }
    }

    private void ReadTelemetry(ulong now)
    {
        var cpu = _process.TotalProcessorTime;
        var seconds = (now - _telemetryAt) / 1_000_000.0;
        _cpu = Math.Clamp((cpu - _previousCpu).TotalSeconds / seconds / System.Environment.ProcessorCount * 100, 0, 100);
        _previousCpu = cpu;
        _telemetryAt = now;
        _process.Refresh();
        _memory = _process.WorkingSet64 / 1048576.0;
        var gpu = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        _gpu = gpu > 0 && double.IsFinite(gpu) ? gpu : null;
        _drawCalls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
    }

    private void RefreshLive(double elapsed, double frameSeconds)
    {
        var warmup = elapsed < WarmupSeconds;
        var remaining = Math.Max(0, (warmup ? WarmupSeconds : WarmupSeconds + MeasurementSeconds) - elapsed);
        L.SetText(_status, L.Format($"Stage {_stage + 1}/3 · {_loads[_stage]} combatants · {L.Text(warmup ? "Warm-up" : "Measuring")} · {remaining:0}s"));
        _progress.Value = (_stage * (WarmupSeconds + MeasurementSeconds) + elapsed) / (_loads.Length * (WarmupSeconds + MeasurementSeconds)) * 100;
        var gpu = _gpu.HasValue ? L.Format($"{_gpu.Value:0.00} ms") : L.Text("Unavailable");
        L.SetText(_live, L.Format($"FPS {Engine.GetFramesPerSecond():0} · Frame {frameSeconds * 1000:0.00} ms\nCPU (game) {_cpu:0.0}% · RAM {_memory:0} MiB\nGPU render {gpu} · Draw calls {_drawCalls:0}"));
    }

    private void RestoreSettings()
    {
        if (!_settingsOverridden)
        {
            return;
        }

        Engine.MaxFps = _savedMaxFps;
        Engine.MaxPhysicsStepsPerFrame = _savedPhysicsSteps;
        DisplayServer.WindowSetVsyncMode(_savedVsync);
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), false);
        _settingsOverridden = false;
    }

    private void ShowResults()
    {
        _summary.Text = string.Join("\n\n", _results.Select(result =>
            L.Format($"{result.Bodies} combatants · {L.Text(result.Completed ? "Complete" : "Partial")}\nAverage {result.AverageFps:0.0} FPS · P95 {result.P95FrameMs:0.00} ms · P99 {result.P99FrameMs:0.00} ms\nCPU {result.AverageCpuPercent:0.0}% · Peak RAM {result.PeakMemoryMiB:0} MiB")));
    }

    private void SaveReport(bool completed, string reason)
    {
        try
        {
            var directory = ProjectSettings.GlobalizePath("user://benchmarks");
            Directory.CreateDirectory(directory);
            ReportPath = Path.Combine(directory, $"benchmark-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            var report = new
            {
                SchemaVersion = 2,
                CreatedUtc = DateTime.UtcNow,
                Completed = completed,
                Reason = reason,
                System = _system,
                WarmupSeconds,
                MeasurementSeconds,
                Results = _results,
                LogicalCpu = new
                {
                    Status = _logicalCpu.Status,
                    Scope = "System-wide busy time including other processes; not per-process CPU attribution",
                    Source = "Windows PDH Processor Information % Processor Time",
                    ProcessorIdFormat = "processor-group,logical-processor",
                    SamplingIntervalSeconds = 1,
                    PeakPercentByProcessor = _logicalCpu.Peaks,
                    Samples = _logicalCpuSnapshots
                }
            };
            File.WriteAllText(ReportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            L.SetText(_report, L.Text("Report saved locally. Open the folder to share the JSON file."));
            _folder.Disabled = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ReportPath = "";
            L.SetText(_report, L.Text("Could not save the report. The results remain on screen."));
            GD.PushWarning("Benchmark report could not be saved: " + error.Message);
        }
    }

    private void ReturnToMenu()
    {
        if (Running)
        {
            Finish(false, "Benchmark stopped");
        }

        GetTree().ChangeSceneToFile("res://UI/Menu/MainMenu.tscn");
    }

    private sealed record LogicalCpuSnapshot(double ElapsedSeconds, int Stage, bool Warmup, Dictionary<string, double> PercentByProcessor);
}
