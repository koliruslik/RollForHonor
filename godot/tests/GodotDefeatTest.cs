using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Progression;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.UI.Admin;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Localization;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks defeat recovery controls, real inter-wave countdowns and pause-safe administrative map skips.</summary>
public sealed class GodotDefeatTest : TestClass
{
    private UI.Settings.PresentationOptions _previousPresentation;

    /// <summary>Enables explicitly requested sandbox access for this suite.</summary>
    [SetupAll]
    public void EnableSandboxTools()
    {
        _previousPresentation = UI.Settings.PresentationState.Current;
        UI.Settings.PresentationState.Apply(_previousPresentation with { CheatMode = true });
    }

    /// <summary>Restores the prior sandbox permission after the suite.</summary>
    [CleanupAll]
    public void RestoreSandboxAccess() => UI.Settings.PresentationState.Apply(_previousPresentation);

    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>Creates native run-interface checks.</summary>
    /// <param name="testScene">The native test host.</param>
    public GodotDefeatTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>The eight-second countdown decreases with game time, freezes on pause and gives way to the death screen.</summary>
    /// <returns>Completes after real wave completion and a lethal player-state update.</returns>
    [Test]
    public async Task CountdownAndDefeatUseActualRunState()
    {
        var arena = Create();
        try
        {
            await Until(() => arena.Enemies.Count > 0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
                Runtime.CombatState.GetStats(enemy.CombatantId).Get(new(StatType.DamageMultiplier, DamageType.Piercing)).ShouldBe(0.5m);
                Defeat(enemy);
            }

            await Until(() => arena.NextWaveDelay > TimeSpan.Zero);
            arena.NextWaveDelay.TotalSeconds.ShouldBeInRange(7, 8);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            var countdown = hud.GetNode<Panel>("Root/Design/WaveCountdown");
            countdown.Visible.ShouldBeTrue();
            countdown.GetNode<Label>("Seconds").Text.ShouldBe(Math.Ceiling(arena.NextWaveDelay.TotalSeconds).ToString());
            Runtime.CombatState.AddAdminExperience(arena.Player.CombatantId, 50, ExperienceContent.Curve);
            hud._Process(0);
            var notice = hud.GetNode<LevelUpNotice>("Root/Design/LevelUpNotice");
            notice.Visible.ShouldBeTrue();
            notice.Position.Y.ShouldBeGreaterThan(countdown.Position.Y + countdown.Size.Y);
            await Capture("wave-countdown.png");
            Runtime._Process(2);
            hud._Process(0);
            countdown.GetNode<Label>("Seconds").Text.ShouldBe("6");
            TestScene.GetTree().Paused = true;
            var paused = arena.NextWaveDelay;
            Runtime._Process(10);
            arena.NextWaveDelay.ShouldBe(paused);
            TestScene.GetTree().Paused = false;
            Defeat(arena.Player);
            hud._Process(0);
            countdown.Visible.ShouldBeFalse();
            var overlay = hud.GetNode<ColorRect>("Root/Design/DefeatOverlay");
            overlay.Visible.ShouldBeTrue();
            var button = overlay.GetNode<Button>("DefeatPanel/RestartRun");
            button.Disabled.ShouldBeFalse();
            button.HasFocus().ShouldBeTrue();
            overlay.GetNode<Label>("DefeatPanel/Title").Text.ShouldBe(L.Text("You died"));
            await Capture("death-screen.png");
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    /// <summary>The restart action is emitted once and the destination scene constructs an isolated runtime.</summary>
    [Test]
    public void RestartButtonRequestsOneFreshSession()
    {
        var design = new Control { Size = new Vector2(1920, 1080) };
        TestScene.AddChild(design);
        var requested = 0;
        var blocked = false;
        var presenter = new ArenaDefeatPresenter(design, () => blocked, () => requested++);
        var session = GD.Load<PackedScene>("res://ArenaBootstrap.tscn").Instantiate<GameBootstrap>();
        try
        {
            presenter.Refresh(true);
            design.GetNode<ColorRect>("DefeatOverlay").Visible.ShouldBeFalse();
            presenter.Refresh(false);
            var restart = design.GetNode<Button>("DefeatOverlay/DefeatPanel/RestartRun");
            blocked = true;
            presenter.Refresh(false);
            design.GetNode<ColorRect>("DefeatOverlay").Visible.ShouldBeFalse();
            blocked = false;
            presenter.Refresh(false);
            restart.EmitSignal(Button.SignalName.Pressed);
            restart.EmitSignal(Button.SignalName.Pressed);
            requested.ShouldBe(1);
            restart.Disabled.ShouldBeTrue();
            session.StartupScenePath.ShouldBe("res://Arena/RunArena.tscn");
            session.CombatState.ShouldNotBeSameAs(Runtime.CombatState);
            session.GameTime.ShouldBe(TimeSpan.Zero);
        }
        finally
        {
            session.Free();
            design.Free();
        }
    }

    /// <summary>Admin visibility owns pause and map skipping removes enemies without granting their rewards.</summary>
    /// <returns>Completes after an actual administrative skip and next-map admission.</returns>
    [Test]
    public async Task AdminPausesAndSkipsMapsWithoutRewards()
    {
        var arena = Create();
        try
        {
            await Until(() => arena.Enemies.Count > 0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            var hud = arena.GetNode<ArenaHud>("Presentation");
            var admin = hud.GetNode<AdminPanel>("Root/Design/Admin");
            var owner = arena.Player.CombatantId;
            var gold = Runtime.CombatState.ReadGoldWallet(owner).Balance;
            var xp = Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Total;
            admin.Open();
            TestScene.GetTree().Paused.ShouldBeTrue();
            var clock = Runtime.GameTime;
            var position = arena.Enemies[0].Position;
            Runtime._Process(20);
            await Frames(3);
            Runtime.GameTime.ShouldBe(clock);
            arena.Enemies[0].Position.ShouldBe(position);
            await Capture("admin-paused.png");
            admin.GetNode<Button>("Panel/Tabs/World/Spawn").EmitSignal(Button.SignalName.Pressed);
            arena.AdminEnemies.Count.ShouldBe(0);
            admin.Hide();
            await Until(() => arena.AdminEnemies.Count == 1);
            arena.AdminEnemies[0].Controls.ThinkingEnabled = false;
            Runtime.CombatState.GetStats(arena.AdminEnemies[0].CombatantId)
                .Get(new(StatType.DamageMultiplier, DamageType.Piercing)).ShouldBe(0.5m);
            admin.Open();
            admin.GetNode<Button>("Panel/Tabs/World/SkipMap").EmitSignal(Button.SignalName.Pressed);
            admin.Visible.ShouldBeFalse();
            TestScene.GetTree().Paused.ShouldBeFalse();
            await Until(() => arena.RoundComplete);
            arena.Enemies.Count.ShouldBe(0);
            arena.MapChoiceCount.ShouldBe(2);
            Runtime.CombatState.ReadGoldWallet(owner).Balance.ShouldBe(gold);
            Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(xp);
            arena.GoldDrops.Count.ShouldBe(0);
            arena.Drops.Count.ShouldBe(0);
            arena.ChooseNextMap(0).ShouldBeTrue();
            await Until(() => arena.MapDepth == 2);
            arena.Enemies.Count.ShouldBe(0);
            Runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            TestScene.GetTree().Paused = true;
            admin.Open();
            admin.Hide();
            TestScene.GetTree().Paused.ShouldBeTrue();
        }
        finally
        {
            arena.Free();
            TestScene.GetTree().Paused = false;
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 2048;
        arena.AutoGoldPickupEnabled = false;
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        Runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
        return arena;
    }

    private void Defeat(DynamicEntity actor)
    {
        var state = Runtime.CombatState.Read(actor.CombatantId, actor.CombatantId).Source;
        Runtime.CombatState.UpdateCombatant(new(actor.CombatantId, 0, state.MaxHealth, state.Armor,
            state.Evasion, state.Resistances, state.Effects, state.Offense));
    }

    private async Task Until(Func<bool> condition)
    {
        for (var frame = 0; frame < 180 && !condition(); frame++)
        {
            await Frames(1);
        }

        condition().ShouldBeTrue("Expected native run state was not reached.");
    }

    private async Task Frames(int count)
    {
        for (var index = 0; index < count; index++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_RUN_CAPTURE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
