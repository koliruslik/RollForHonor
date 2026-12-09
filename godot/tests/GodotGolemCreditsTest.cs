using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Persistence;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Menu;
using RollForHonor.Godot.UI.Settings;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Verifies credits navigation, unavailable saves and real imported golem presentation.</summary>
public sealed class GodotGolemCreditsTest : TestClass
{
    /// <summary>Connects the engine test host.</summary>
    /// <param name="testScene">The native test scene.</param>
    public GodotGolemCreditsTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Missing and corrupt saves disable Continue; credits links and benchmark settings remain accessible.</summary>
    /// <returns>Completes after native UI rendering and optional screenshots.</returns>
    [Test]
    public async Task MenuCreditsAndUnavailableContinue()
    {
        var directory = ProjectSettings.GlobalizePath($"res://.godot/golem-menu-{Guid.NewGuid():N}");
        var oldLocale = TranslationServer.GetLocale();
        var menu = new MainMenuScreen { SavesDirectory = directory };
        TestScene.AddChild(menu);
        try
        {
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                var view = menu.GetNode<MainMenuView>("Menu");
                view.GetNode<Button>("Design/Continue").Disabled.ShouldBeTrue();
                view.HasNode("Design/Benchmark").ShouldBeFalse();
                view.HasNode("Design/Reference").ShouldBeFalse();
                await Capture("menu-" + locale + ".png");
                view.GetNode<Button>("Design/Credits").EmitSignal(BaseButton.SignalName.Pressed);
                var credits = menu.GetNode<CreditsPanel>("Credits");
                credits.Visible.ShouldBeTrue();
                var text = credits.GetNode<RichTextLabel>("Design/Panel/Authors").Text;
                text.ShouldContain("Quaternius");
                text.ShouldContain("Shyr");
                text.ShouldContain("mailto:r.kolisnychenko@gmail.com");
                await Capture("credits-" + locale + ".png");
                menu._Input(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Escape });
                credits.Visible.ShouldBeFalse();
            }
            System.IO.Directory.CreateDirectory(directory);
            var corrupt = RunSaveFiles.PathFor(RunSaveSlot.Auto, directory);
            System.IO.File.WriteAllText(corrupt, "invalid");
            RunSaveFiles.FindLatest(directory).ShouldBeNull();
            menu.GetNode<MainMenuView>("Menu").SetLatestSave(RunSaveFiles.FindLatest(directory));
            menu.GetNode<Button>("Menu/Design/Continue").Disabled.ShouldBeTrue();
            System.IO.File.Delete(corrupt);
            System.IO.Directory.Delete(directory);
            var settings = menu.GetNode<SettingsPanel>("Settings");
            settings.Open();
            settings.GetNode<TabContainer>("Design/Settings/Tabs").CurrentTab = 1;
            ((Button)settings.FindChild("Benchmark", true, false)).IsVisibleInTree().ShouldBeTrue();
            await Capture("benchmark-settings.png");
        }
        finally
        {
            menu.Free();
            TranslationServer.SetLocale(oldLocale);
        }
    }

    /// <summary>The real boss uses Stan, responds to attack poses and exposes HP without target selection.</summary>
    /// <returns>Completes after scene simulation and optional rendered boss capture.</returns>
    [Test]
    public async Task StoneGolemAndIndependentHealthBar()
    {
        var old = PresentationState.Current;
        PresentationState.Apply(old with { CheatMode = true, ExperimentalModels = true });
        var runtime = TestScene.GetTree().Root.GetChildren()
            .OfType<GameBootstrap>()
            .Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        try
        {
            arena.SelectStarterWeapon("dexterity-weapon-travel");
            arena.QueueAdminEnemy("boss").ShouldBeTrue();
            arena._PhysicsProcess(0);
            var boss = arena.AdminEnemies.Single();
            boss.GetRequiredComponent<BossController>().Configure(null, runtime.CombatState, RunRules.Load().Boss);
            boss.Position = arena.Player.Position + new Vector3(0, 0, -5);
            var pose = boss.GetNode<BossAttackVisual>("Visual/BossAttackVisual");
            var model = pose.GetNode<Node3D>("StoneGolem");
            var player = model.FindChildren("*", "AnimationPlayer", true, false)
                .OfType<AnimationPlayer>()
                .Single();
            player.HasAnimation("Armature|Earthquake").ShouldBeTrue();
            player.HasAnimation("Armature|RockDrops").ShouldBeTrue();
            pose.Windup(1, 0.5f);
            player.CurrentAnimation.ToString().ShouldBe("Armature|RockDrops");
            player.SpeedScale.ShouldBe(0);
            pose.Strike(1);
            player.SpeedScale.ShouldBeGreaterThan(0);
            arena.Player.GetRequiredComponent<RollForHonor.Godot.Gameplay.Targeting.CombatAwareness>().Selection.Select(boss.CombatantId);
            await Capture("golem.png");
            arena.GetNode<Panel>("Presentation/Root/Design/Enemy").Visible.ShouldBeFalse();
            boss.GetNode<MeshInstance3D>("Visual/Body").Visible.ShouldBeFalse();
            boss.GetNodeOrNull("Visual/ExperimentalModel").ShouldBeNull();
            var bar = arena.GetNode<Panel>("Presentation/Root/Design/Boss");
            bar.Visible.ShouldBeTrue();
            var health = runtime.CombatState.Read(arena.Player.CombatantId, boss.CombatantId).Target;
            bar.GetNode<ProgressBar>("Health").Value.ShouldBe((double)health.Health);
            bar.GetNode<ProgressBar>("Health").MaxValue.ShouldBe((double)health.MaxHealth);
            boss.QueueFree();
            await Capture("golem-removed.png");
            bar.Visible.ShouldBeFalse();
        }
        finally
        {
            arena.Free();
            PresentationState.Apply(old);
        }
    }

    private async Task Capture(string name)
    {
        for (var index = 0; index < 12; index++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        var folder = OS.GetEnvironment("RFH_GOLEM_CAPTURES");
        if (folder.Length > 0 && DisplayServer.GetName() != "headless")
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(folder.PathJoin(name));
        }
    }
}
