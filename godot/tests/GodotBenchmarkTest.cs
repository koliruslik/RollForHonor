using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Diagnostics.Benchmark;
using RollForHonor.Godot.UI.Menu;
using RollForHonor.Godot.UI.Admin;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Movement;
using Shouldly;
using RollForHonor.Godot.Experimental.DriveModels;
using RollForHonor.Godot.UI.Settings;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks benchmark statistics, navigation, reproducible workloads and rendered run cleanup.</summary>
public sealed class GodotBenchmarkTest : TestClass
{
    /// <summary>Creates benchmark checks in the native engine host.</summary>
    /// <param name="testScene">The current test scene.</param>
    public GodotBenchmarkTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Average FPS uses total elapsed time and percentiles retain long stalls.</summary>
    [Test]
    public void FrameStatisticsUseElapsedTimeAndNearestRankPercentiles()
    {
        var samples = new BenchmarkSamples();

        for (var index = 0; index < 99; index++)
        {
            samples.AddFrame(0.01);
        }

        samples.AddFrame(0.5);
        samples.AddTelemetry(10, 100, null, 20);
        samples.AddTelemetry(30, 160, 2, 40);
        var result = samples.Summarize(64, true);

        result.Frames.ShouldBe(100);
        result.Seconds.ShouldBe(1.49, 0.000001);
        result.AverageFps.ShouldBe(100 / 1.49, 0.000001);
        result.P95FrameMs.ShouldBe(10);
        result.P99FrameMs.ShouldBe(10);
        result.MaxFrameMs.ShouldBe(500);
        result.AverageCpuPercent.ShouldBe(20);
        result.PeakMemoryMiB.ShouldBe(160);
        result.AverageGpuMs.ShouldBe(2);
        result.AverageDrawCalls.ShouldBe(30);
        samples.Summarize(64, false).Completed.ShouldBeFalse();
    }

    /// <summary>Empty stages are safe, unsupported GPU data stays absent and invalid intervals are rejected.</summary>
    [Test]
    public void EmptySamplesAndInvalidClockIntervalsAreHandled()
    {
        var samples = new BenchmarkSamples();
        var empty = samples.Summarize(64, false);
        empty.AverageFps.ShouldBe(0);
        empty.P99FrameMs.ShouldBe(0);
        empty.AverageGpuMs.ShouldBeNull();
        Should.Throw<ArgumentOutOfRangeException>(() => samples.AddFrame(0));
        Should.Throw<ArgumentOutOfRangeException>(() => samples.AddFrame(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => samples.AddFrame(double.NaN));
        Should.Throw<ArgumentOutOfRangeException>(() => samples.AddFrame(double.PositiveInfinity));
    }

    /// <summary>Sandbox access requires cheat mode or the exact explicit launch argument.</summary>
    [Test]
    public void AdminToolsRequireExplicitReleaseOptIn()
    {
        AdminAccess.IsAllowed(false, []).ShouldBeFalse();
        AdminAccess.IsAllowed(false, ["--administrator", "--admin=false"]).ShouldBeFalse();
        AdminAccess.IsAllowed(false, ["--admin"]).ShouldBeTrue();
        AdminAccess.IsAllowed(true, []).ShouldBeTrue();
    }

    /// <summary>A sustained sub-ten-FPS window or a one-second stall terminates load; recovery clears the accumulated deficit.</summary>
    [Test]
    public void SafetyGuardStopsSustainedSlowFramesAndRecoversFromShortDips()
    {
        var guard = new BenchmarkSafetyGuard();

        for (var frame = 0; frame < 23; frame++)
        {
            guard.Observe(0.125).ShouldBeFalse();
        }

        guard.Observe(0.125).ShouldBeTrue();
        new BenchmarkSafetyGuard().Observe(1).ShouldBeTrue();
        guard = new BenchmarkSafetyGuard();

        for (var frame = 0; frame < 8; frame++)
        {
            guard.Observe(0.125).ShouldBeFalse();
        }

        for (var frame = 0; frame < 66; frame++)
        {
            guard.Observe(1.0 / 60).ShouldBeFalse();
        }

        for (var frame = 0; frame < 8; frame++)
        {
            guard.Observe(0.125).ShouldBeFalse();
        }
    }

    /// <summary>Per-processor peaks retain the busiest sample independently of process CPU percentages.</summary>
    [Test]
    public void LogicalProcessorPeaksRemainIndependentOfProcessAverage()
    {
        var samples = new BenchmarkSamples();
        samples.AddLogicalCpu(new System.Collections.Generic.Dictionary<string, double> { ["0,0"] = 95, ["0,1"] = 20 });
        samples.AddLogicalCpu(new System.Collections.Generic.Dictionary<string, double> { ["0,0"] = 30, ["0,1"] = 80 });
        samples.AddTelemetry(5, 100, null, 10);
        var result = samples.Summarize(6, true);
        result.LogicalCpuPeaks["0,0"].ShouldBe(95);
        result.LogicalCpuPeaks["0,1"].ShouldBe(80);
        result.PeakCpuPercent.ShouldBe(5);
    }

    /// <summary>Windows counters return bounded per-processor data or an explicit availability reason.</summary>
    /// <returns>Completes after the first valid sampling interval.</returns>
    [Test]
    public async Task NativeLogicalProcessorCountersHaveExplicitAvailability()
    {
        using var sampler = new LogicalCpuSampler();
        await TestScene.ToSignal(TestScene.GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
        var values = sampler.Sample();
        sampler.Status.ShouldNotBeNullOrWhiteSpace();

        if (values.Count > 0)
        {
            values.Values.All(value => double.IsFinite(value) && value >= 0 && value <= 100).ShouldBeTrue();
            sampler.Peaks.Count.ShouldBe(values.Count);
        }
        else
        {
            sampler.Status.ShouldContain("Unavailable");
        }
    }

    /// <summary>Short-lived attack geometry releases its native resources on expiry and when its scene is removed.</summary>
    /// <returns>Completes after a native fade and queued deletion have run.</returns>
    [Test]
    public async Task TransientAttackResourcesAreReleasedWithoutWaitingForGarbageCollection()
    {
        var parent = new Node3D();
        TestScene.AddChild(parent);

        try
        {
            AttackVisuals.Ribbon(parent, [Vector3.Zero, Vector3.Right], Colors.White, 0.05f, 0.02);
            var ribbon = parent.GetChildren().OfType<TransientAttackMesh>().Single();
            var mesh = ribbon.Mesh;
            var material = ribbon.MaterialOverride;
            for (var frame = 0; frame < 60 && GodotObject.IsInstanceValid(ribbon); frame++)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            GodotObject.IsInstanceValid(ribbon).ShouldBeFalse();
            GodotObject.IsInstanceValid(mesh).ShouldBeFalse();
            GodotObject.IsInstanceValid(material).ShouldBeFalse();

            AttackVisuals.Ribbon(parent, [Vector3.Zero, Vector3.Right], Colors.White, 0.05f, 10);
            ribbon = parent.GetChildren().OfType<TransientAttackMesh>().Single();
            mesh = ribbon.Mesh;
            material = ribbon.MaterialOverride;
            parent.Free();
            GodotObject.IsInstanceValid(mesh).ShouldBeFalse();
            GodotObject.IsInstanceValid(material).ShouldBeFalse();
        }
        finally
        {
            if (GodotObject.IsInstanceValid(parent))
            {
                parent.Free();
            }
        }
    }

    /// <summary>Title settings expose benchmark intent in English and Ukrainian without starting a combat session.</summary>
    [Test]
    public void BenchmarkNavigationIsLocalizedAndEmitsOnce()
    {
        var previous = TranslationServer.GetLocale();

        try
        {
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                var menu = new RollForHonor.Godot.UI.Settings.SettingsPanel { BenchmarkAvailable = true };
                TestScene.AddChild(menu);

                try
                {
                    var requests = 0;
                    menu.BenchmarkRequested += () => requests++;
                    var button = (Button)menu.FindChild("Benchmark", true, false);
                    button.Text.ShouldBe(locale == "uk" ? "Тест швидкодії" : "Benchmark");
                    button.EmitSignal(BaseButton.SignalName.Pressed);
                    requests.ShouldBe(1);
                    button.Visible.ShouldBeTrue();
                }
                finally
                {
                    menu.Free();
                }
            }
        }
        finally
        {
            TranslationServer.SetLocale(previous);
        }
    }

    /// <summary>Changing workload replaces old collision bodies and resetting restores identical initial placement.</summary>
    [Test]
    public void WorkloadResetIsDeterministicAndDoesNotRetainPreviousBodies()
    {
        var world = new BenchmarkWorld();
        TestScene.AddChild(world);

        try
        {
            world.SetLoad(6);
            var position = world.Actors[2].Position;
            var identity = world.Actors[2].CombatantId;
            world.SetLoad(18);
            world.BodyCount.ShouldBe(18);
            world.GetChildren().OfType<GameBootstrap>().Count().ShouldBe(1);
            world.SetLoad(6);
            world.Actors.Count.ShouldBe(6);
            world.Actors[2].Position.ShouldBe(position);
            world.Actors[2].CombatantId.ShouldBe(identity);
            world.Actors.Select(actor => actor.GetRequiredComponent<WeaponSkills>().Branch).Distinct().Count().ShouldBe(3);
            world.Summary.ShadowedLights.ShouldBe(PresentationState.Current.Shadows ? 1 : 0);
        }
        finally
        {
            world.Free();
        }
    }

    /// <summary>Every stress participant uses an animated current model and spawns clear of the shared playable map's obstacles.</summary>
    /// <returns>Completes after model initialization and native collision registration.</returns>
    [Test]
    public async Task CurrentMapAndModelsRemainActiveWithoutChangingPlayerPreferences()
    {
        var previous = PresentationState.Current;
        PresentationState.Apply(previous with { ExperimentalModels = false });
        var world = new BenchmarkWorld();
        TestScene.AddChild(world);
        world.SetPhysicsProcess(false);
        try
        {
            world.SetLoad(108);
            foreach (var actor in world.Actors)
            {
                actor.Controls.ThinkingEnabled = false;
            }

            for (var frame = 0; frame < 3; frame++)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            world.GetNode<Node3D>("RunMap/Architecture").IsVisibleInTree().ShouldBeTrue();
            world.GetNode<Node3D>("Atmosphere").IsInsideTree().ShouldBeTrue();
            world.Summary.MapTheme.ShouldBe("courtyard");
            world.Summary.AnimatedActors.ShouldBe(108);
            PresentationState.Current.ExperimentalModels.ShouldBeFalse();
            foreach (var actor in world.Actors)
            {
                var model = actor.GetNode<ExperimentalActorModel>("Visual/ExperimentalModel");
                model.AnimationLayers.Skeleton.ShouldNotBeNull();
                actor.GetNode<Node3D>("Visual/Body").Visible.ShouldBeFalse();
                var collider = actor.GetNode<CollisionShape3D>("Collider");
                using var query = new PhysicsShapeQueryParameters3D
                {
                    Shape = collider.Shape,
                    Transform = collider.GlobalTransform,
                    CollisionMask = 16
                };
                world.GetWorld3D().DirectSpaceState.IntersectShape(query).Count.ShouldBe(0);
            }

            AssertCombatantsOnPlatform(world);
            world.SetLoad(6);
            world.BodyCount.ShouldBe(6);
        }
        finally
        {
            world.Free();
            PresentationState.Apply(previous);
        }
    }

    /// <summary>Actual bow retreat skills collide with every perimeter side instead of leaving the platform.</summary>
    /// <returns>Completes after native physics has resolved four outward retreats.</returns>
    [Test]
    [Timeout(15_000)]
    public async Task ArcherRetreatCannotLeaveAnyArenaEdge()
    {
        var world = new BenchmarkWorld();
        TestScene.AddChild(world);
        world.SetPhysicsProcess(false);
        var edges = new[]
        {
            (Position: new Vector3(30.5f, 0.05f, 0), Outward: Vector3.Right),
            (Position: new Vector3(-30.5f, 0.05f, 0), Outward: Vector3.Left),
            (Position: new Vector3(0, 0.05f, 28.5f), Outward: Vector3.Back),
            (Position: new Vector3(0, 0.05f, -28.5f), Outward: Vector3.Forward)
        };

        try
        {
            foreach (var edge in edges)
            {
                world.SetLoad(6);

                foreach (var participant in world.Actors)
                {
                    participant.Controls.ThinkingEnabled = false;
                }

                var archer = world.Actors[2];
                archer.Position = edge.Position;
                archer.GetRequiredComponent<MovementMotor>().StopHorizontalMotion();
                archer.GetRequiredComponent<WeaponSkills>().RequestSecondary(archer.AimPoint - edge.Outward * 5).Attack.ShouldNotBeNull();

                for (var frame = 0; frame < 36; frame++)
                {
                    await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
                    AssertCombatantsOnPlatform(world);
                }

                archer.GlobalPosition.DistanceTo(edge.Position).ShouldBeLessThan(2);
            }
        }
        finally
        {
            world.Free();
        }
    }

    /// <summary>A headless process cannot create a misleading rendered benchmark report.</summary>
    [Test]
    public void HeadlessStartDoesNotChangeSettingsOrWriteReport()
    {
        if (DisplayServer.GetName() != "headless")
        {
            return;
        }

        var screen = new BenchmarkScreen();
        TestScene.AddChild(screen);
        var original = Engine.MaxFps;

        try
        {
            screen.StartRun();
            screen.Running.ShouldBeFalse();
            screen.ReportPath.ShouldBeEmpty();
            Engine.MaxFps.ShouldBe(original);
        }
        finally
        {
            screen.Free();
        }
    }

    /// <summary>Loss of focus produces an incomplete report and both interruption and scene disposal restore display settings.</summary>
    [Test]
    public void RenderedInterruptionAndDisposalRestoreFrameLimits()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        var originalCap = Engine.MaxFps;
        var originalVsync = DisplayServer.WindowGetVsyncMode();
        var originalSteps = Engine.MaxPhysicsStepsPerFrame;
        Engine.MaxFps = 91;
        var screen = new BenchmarkScreen();
        TestScene.AddChild(screen);

        try
        {
            screen.StartRun();
            screen.Running.ShouldBeTrue();
            Engine.MaxFps.ShouldBe(240);
            screen._Notification((int)Node.NotificationApplicationFocusOut);
            screen.Running.ShouldBeFalse();
            Engine.MaxFps.ShouldBe(91);
            Engine.MaxPhysicsStepsPerFrame.ShouldBe(originalSteps);
            DisplayServer.WindowGetVsyncMode().ShouldBe(originalVsync);
            using (var report = JsonDocument.Parse(File.ReadAllText(screen.ReportPath)))
            {
                report.RootElement.GetProperty("Completed").GetBoolean().ShouldBeFalse();
                report.RootElement.GetProperty("System").GetProperty("Version").GetString().ShouldNotBeNullOrWhiteSpace();
            }

            File.Delete(screen.ReportPath);
            var profile = (OptionButton)screen.FindChild("Profile", true, false);
            profile.Select(1);
            profile.EmitSignal(OptionButton.SignalName.ItemSelected, 1);
            screen.GetNode<BenchmarkWorld>("Workload").BodyCount.ShouldBe(36);
            screen.StartRun();
            profile.Disabled.ShouldBeTrue();
            screen.Results.ShouldBeEmpty();
            screen.Free();
            Engine.MaxFps.ShouldBe(91);
            Engine.MaxPhysicsStepsPerFrame.ShouldBe(originalSteps);
            DisplayServer.WindowGetVsyncMode().ShouldBe(originalVsync);
        }
        finally
        {
            if (GodotObject.IsInstanceValid(screen))
            {
                screen.Free();
            }

            Engine.MaxFps = originalCap;
            DisplayServer.WindowSetVsyncMode(originalVsync);
        }
    }

    /// <summary>A real main-thread stall stops the run incomplete while retaining its last interval and restoring physics settings.</summary>
    /// <returns>Completes after entering measurement and injecting a bounded one-second stall in a rendered test.</returns>
    [Test]
    [Timeout(15_000)]
    public async Task RenderedSafetyStopRetainsPartialMetricsAndRestoresSettings()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        var cap = Engine.MaxFps;
        var steps = Engine.MaxPhysicsStepsPerFrame;
        var vsync = DisplayServer.WindowGetVsyncMode();
        var screen = new BenchmarkRenderTestScreen();
        TestScene.AddChild(screen);

        try
        {
            screen.StartRun();
            await TestScene.ToSignal(TestScene.GetTree().CreateTimer(5.3), SceneTreeTimer.SignalName.Timeout);
            screen.Running.ShouldBeTrue();
            System.Threading.Thread.Sleep(1050);
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
            screen.Running.ShouldBeFalse();
            screen.Results.Count.ShouldBe(1);
            screen.Results[0].Completed.ShouldBeFalse();
            screen.Results[0].MaxFrameMs.ShouldBeGreaterThanOrEqualTo(1000);
            Engine.MaxFps.ShouldBe(cap);
            Engine.MaxPhysicsStepsPerFrame.ShouldBe(steps);
            DisplayServer.WindowGetVsyncMode().ShouldBe(vsync);
            using var report = JsonDocument.Parse(File.ReadAllText(screen.ReportPath));
            report.RootElement.GetProperty("Reason").GetString().ShouldContain("performance limit");
            File.Delete(screen.ReportPath);
        }
        finally
        {
            screen.Free();
        }
    }

    /// <summary>A real foreground run completes all stages, writes measured summaries and restores settings.</summary>
    /// <returns>Completes after the approximately 45-second rendered benchmark when explicitly requested.</returns>
    [Test]
    [Timeout(90_000)]
    public async Task RenderedFullRunProducesThreeMeasuredResults()
    {
        var directory = OS.GetEnvironment("RFH_BENCHMARK_CAPTURE_DIRECTORY");

        if (DisplayServer.GetName() == "headless" || string.IsNullOrEmpty(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var originalCap = Engine.MaxFps;
        var originalVsync = DisplayServer.WindowGetVsyncMode();
        ResourceLoader.Exists("res://Diagnostics/Benchmark/Benchmark.tscn").ShouldBeTrue();
        var screen = new BenchmarkRenderTestScreen();
        TestScene.AddChild(screen);

        try
        {
            await Capture(directory, "benchmark-ready.png");
            await TestScene.ToSignal(TestScene.GetTree().CreateTimer(1), SceneTreeTimer.SignalName.Timeout);
            screen.StartRun();
            var started = Time.GetTicksUsec();
            var captured = false;
            var checkedBoundsAt = started;

            while (screen.Running && Time.GetTicksUsec() - started < 80_000_000)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);

                if (Time.GetTicksUsec() - checkedBoundsAt >= 250_000)
                {
                    AssertCombatantsOnPlatform(screen.GetNode<BenchmarkWorld>("Workload"));
                    checkedBoundsAt = Time.GetTicksUsec();
                }

                if (!captured && Time.GetTicksUsec() - started > 10_000_000)
                {
                    await Capture(directory, "benchmark-running.png");
                    captured = true;
                }
            }

            screen.Running.ShouldBeFalse();
            screen.Results.Count.ShouldBe(3);
            screen.Results.Select(value => value.Bodies).ShouldBe(new[] { 6, 18, 36 });
            screen.Results.All(value => value.Completed && value.Frames > 0 && value.Seconds is >= 9 and <= 11 && value.AverageFps > 0 && value.PeakMemoryMiB > 0).ShouldBeTrue();
            AssertCombatantsOnPlatform(screen.GetNode<BenchmarkWorld>("Workload"));
            Engine.MaxFps.ShouldBe(originalCap);
            DisplayServer.WindowGetVsyncMode().ShouldBe(originalVsync);
            using var report = JsonDocument.Parse(File.ReadAllText(screen.ReportPath));
            report.RootElement.GetProperty("Completed").GetBoolean().ShouldBeTrue();
            report.RootElement.GetProperty("System").GetProperty("BenchmarkVersion").GetInt32().ShouldBe(4);
            report.RootElement.GetProperty("System").GetProperty("MapTheme").GetString().ShouldBe("courtyard");
            report.RootElement.GetProperty("System").GetProperty("Presentation").GetProperty("ExperimentalModels").GetBoolean().ShouldBeTrue();
            screen.Results.All(result => result.Workload.AnimatedActors == result.Bodies).ShouldBeTrue();
            report.RootElement.GetProperty("MeasurementSeconds").GetDouble().ShouldBe(10);
            report.RootElement.GetProperty("Results").GetArrayLength().ShouldBe(3);
            screen.Results.All(result => result.Workload.Contacts > 0 && result.Workload.AcceptedAttacks.Count == 6).ShouldBeTrue();
            report.RootElement.GetProperty("LogicalCpu").GetProperty("Scope").GetString().ShouldContain("System-wide");
            File.Copy(screen.ReportPath, Path.Combine(directory, "report.json"), true);
            File.Delete(screen.ReportPath);
            await Capture(directory, "benchmark-results.png");
        }
        finally
        {
            screen.Free();
        }
    }

    private static void AssertCombatantsOnPlatform(BenchmarkWorld world)
    {
        foreach (var actor in world.Actors)
        {
            actor.GlobalPosition.Y.ShouldBeGreaterThan(-0.1f);
            BenchmarkWorld.PlayBounds.HasPoint(new(actor.GlobalPosition.X, actor.GlobalPosition.Z)).ShouldBeTrue();
        }
    }

    private async Task Capture(string directory, string name)
    {
        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = TestScene.GetViewport().GetTexture().GetImage();
        image.SavePng(Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
