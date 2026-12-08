using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Experimental.DriveModels;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.UI.Menu;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks actual latest-save navigation, weather surfaces, draw distance and optional model presentation.</summary>
public sealed class GodotGraphicsAndContinueTest : TestClass
{
    /// <summary>Connects the engine test host.</summary>
    /// <param name="testScene">The active native host.</param>
    public GodotGraphicsAndContinueTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Newest valid save drives the title backdrop and Continue restores that exact slot.</summary>
    /// <returns>Completes after native scene replacement and captures of each map backdrop.</returns>
    [Test]
    [Timeout(40_000)]
    public async Task LatestSaveBackgroundAndContinueLoad()
    {
        var directory = ProjectSettings.GlobalizePath($"res://.godot/continue-test-{Guid.NewGuid():N}");
        var tree = TestScene.GetTree();
        var original = tree.CurrentScene;
        var runtime = new GameBootstrap { StartupScenePath = "", SkipTestDiscovery = true };
        TestScene.AddChild(runtime);
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SaveDirectory = directory;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        var menu = new MainMenuScreen { SavesDirectory = directory };
        TestScene.AddChild(menu);
        GameBootstrap restored = null;
        Node previous = null;
        try
        {
            var view = menu.GetNode<MainMenuView>("Menu");
            var button = view.GetNode<Button>("Design/Continue");
            button.Disabled.ShouldBeTrue();
            RunSaveFiles.FindLatest(directory).ShouldBeNull();
            arena.GetNode<CanvasLayer>("Presentation").Hide();
            var saved = arena.CaptureRun();
            var now = DateTimeOffset.UtcNow;
            RunSaveFiles.Write(RunSaveSlot.Manual, saved with { SavedAt = now.AddMinutes(-2) }, directory);
            RunSaveFiles.Write(RunSaveSlot.Auto, saved with { SavedAt = now.AddMinutes(-1) }, directory);
            System.IO.File.WriteAllText(RunSaveFiles.PathFor(RunSaveSlot.Quick, directory), "damaged");
            RunSaveFiles.FindLatest(directory).Slot.ShouldBe(RunSaveSlot.Auto);
            var nodes = saved.Journey.Nodes.ToArray();
            nodes[0] = nodes[0] with { Map = nodes[0].Map with { Name = "Ashen crossing", Theme = "crossing" } };
            var latest = saved with { SavedAt = now, Journey = saved.Journey with { Nodes = nodes } };
            RunSaveFiles.Write(RunSaveSlot.Quick, latest, directory);
            var latestInfo = RunSaveFiles.FindLatest(directory);
            latestInfo.Slot.ShouldBe(RunSaveSlot.Quick);
            latestInfo.Theme.ShouldBe("crossing");
            view.SetLatestSave(latestInfo);
            button.Disabled.ShouldBeFalse();
            view.BackgroundTheme.ShouldBe("crossing");
            var footer = view.GetNode<Label>("Design/LastJourney");
            footer.Text.ShouldContain("Ashen crossing");
            footer.Text.ShouldContain($"Map {latestInfo.Depth}/6");
            footer.Text.ShouldContain($"Wave {latestInfo.Wave}/{latestInfo.WaveCount}");
            footer.Position.X.ShouldBe(128);
            footer.Position.Y.ShouldBeGreaterThan(view.GetNode<Button>("Design/Exit").Position.Y);
            foreach (var theme in new[] { "courtyard", "crossing", "barricades", "boss" })
            {
                view.SetLatestSave(latestInfo with
                {
                    Theme = theme,
                    MapName = theme switch { "crossing" => "Ashen crossing", "barricades" => "Iron barricades", "boss" => "Warden of the Gate", _ => "Ruined courtyard" },
                    Depth = theme == "boss" ? 6 : 1,
                    WaveCount = theme == "boss" ? 1 : 10
                });
                await Capture($"menu-{theme}.png");
            }

            view.SetLatestSave(latestInfo);
            previous = new Node();
            tree.Root.AddChild(previous);
            tree.CurrentScene = previous;
            button.EmitSignal(BaseButton.SignalName.Pressed);
            restored = tree.CurrentScene.ShouldBeOfType<GameBootstrap>();
            restored.RunLoadSucceeded.ShouldBeTrue();
            restored.GetChildren().OfType<GreyboxArena>().Single().Journey.Map.Theme.ShouldBe("crossing");
            restored.CombatState.CaptureSnapshot().GetRawText().ShouldBe(latest.Combat.GetRawText());
        }
        finally
        {
            tree.CurrentScene = original;
            menu.Free();
            restored?.QueueFree();
            runtime.Free();
            if (GodotObject.IsInstanceValid(previous) && !previous.IsQueuedForDeletion())
            {
                previous.QueueFree();
            }

            tree.Paused = false;
            if (Directory.Exists(directory))
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    System.IO.File.Delete(file);
                }

                Directory.Delete(directory);
            }

            await TestScene.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }
    }

    /// <summary>Graphics persist and drive native bounds, fog distance, ground weather and model fallbacks.</summary>
    /// <returns>Completes after render captures of wet, snowy and clear surfaces.</returns>
    [Test]
    [Timeout(40_000)]
    public async Task GraphicsDistanceGroundAndModels()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var previous = PresentationState.Current;
        var path = $"res://.godot/graphics-test-{Guid.NewGuid():N}.cfg";
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        try
        {
            var options = previous with { EffectsDistance = 120, WeatherDistance = 50, Weather = 5, WeatherStrength = 1, GroundWeather = true };
            var store = new PreferencesStore(path);
            var requested = PlayerPreferences.Default with { Presentation = options };
            store.Save(requested).ShouldBe(Error.Ok);
            store.Load().ShouldBe(requested);
            PresentationState.Apply(options);
            var rig = arena.GetNode<AtmosphereRig>("Atmosphere");
            var environment = arena.GetNode<WorldEnvironment>("WorldEnvironment").Environment;
            environment.VolumetricFogLength.ShouldBe(120);
            rig.GetNode<FogVolume>("DriftingGroundMist").Size.X.ShouldBe(240);
            var weather = rig.GetNode<GpuParticles3D>("Weather");
            ((ParticleProcessMaterial)weather.ProcessMaterial).EmissionBoxExtents.X.ShouldBe(50);
            weather.VisibilityAabb.Size.X.ShouldBeGreaterThanOrEqualTo(100);
            var surface = (ShaderMaterial)arena.GetNode<MeshInstance3D>("Map/RunMap/Base/Mesh").MaterialOverride;
            surface.GetShaderParameter("weather").AsInt32().ShouldBe(5);
            var world = arena.GetNode<WorldPresentation>("WorldPresentation");
            world._Process(0.2);
            await Capture("snow-ground.png");
            arena.Player.GetNode<ExperimentalActorModel>("Visual/ExperimentalModel").GetChildCount().ShouldBe(1);
            arena.Player.GetNode<MeshInstance3D>("Visual/Body").Visible.ShouldBeFalse();
            PresentationState.Apply(options with { Weather = 2, EffectsDistance = 35, ExperimentalModels = false });
            AttackVisuals.Ring(arena, arena.Player.GlobalPosition, Colors.Cyan, 2);
            world._Process(0.2);
            TestScene.GetTree().GetNodesInGroup(EffectDrawDistance.Group).OfType<GeometryInstance3D>().All(visual => visual.VisibilityRangeEnd == 35).ShouldBeTrue();
            surface.GetShaderParameter("weather").AsInt32().ShouldBe(2);
            await Capture("rain-ground.png");
            arena.Player.GetNode<MeshInstance3D>("Visual/Body").Visible.ShouldBeTrue();
            PresentationState.Apply(options with { Weather = 1 });
            surface.GetShaderParameter("weather").AsInt32().ShouldBe(1);
            await Capture("clear-ground.png");
            PresentationState.Apply(options with { GroundWeather = false });
            surface.GetShaderParameter("weather").AsInt32().ShouldBe(0);
            foreach (var branch in new[] { "bow", "sword", "wand" })
            {
                var model = ExperimentalActorModel.Create(branch);
                model.ShouldNotBeNull();
                model.FindChildren("*", "AnimationPlayer", true, false).Count.ShouldBe(1);
                model.Free();
            }
        }
        finally
        {
            arena.Free();
            PresentationState.Apply(previous);
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
        }
    }

    private async Task Capture(string name)
    {
        for (var frame = 0; frame < 12; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var folder = OS.GetEnvironment("RFH_GRAPHICS_CAPTURES");
        if (!string.IsNullOrEmpty(folder) && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(folder.PathJoin(name));
        }
    }
}
