using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Hud;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks a captured full route, truthful drop previews and explicit completion/inspection/travel interaction.</summary>
public sealed class GodotRouteGraphTest : TestClass
{
    /// <summary>Creates route checks in the native host.</summary>
    /// <param name="testScene">The active native test host.</param>
    public GodotRouteGraphTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>The graph is fixed by seed and every intermediate column offers two distinct maps before converging at the boss.</summary>
    [Test]
    public void CapturedGraphSurvivesInspectionAndAdvancement()
    {
        var first = new RunJourney(new Random(41));
        var second = new RunJourney(new Random(41));
        first.Nodes.Count.ShouldBe(10);
        first.Nodes
            .GroupBy(node => node.Depth)
            .Select(column => column.Count())
            .ShouldBe(new[] { 1, 2, 2, 2, 2, 1 });
        first.Nodes.Select(node => node.Map.Name).ShouldBe(second.Nodes.Select(node => node.Map.Name));
        var names = first.Nodes
            .Select(node => node.Map.Name)
            .ToArray();
        foreach (var node in first.Nodes)
        {
            var range = first.PreviewLevels(node.Id);
            range.Minimum.ShouldBeGreaterThanOrEqualTo(1);
            range.Maximum.ShouldBeGreaterThanOrEqualTo(range.Minimum);
        }

        first.OfferChoices();
        first.Choose(1);
        first.Nodes.Select(node => node.Map.Name).ShouldBe(names);
        first.Visited.ShouldBe(new[] { 0, 2 });
        first.PreviewLevels(first.CurrentNodeId).Minimum.ShouldBe(first.EnemyLevel);
    }

    /// <summary>Rarity percentages are absolute probabilities from the same modified table used by live drops.</summary>
    [Test]
    public void PreviewShowsRelativeLegendaryBonusAndConservesChance()
    {
        var rules = RunRules.Load();
        var map = rules.Maps[0] with { EquipmentRarity = "Legendary", Loot = 1 };
        var ordinary = RunMapPreview.Chances(RunEncounterValues.Create(rules, rules.Maps[0], 1), 0);
        var boosted = RunMapPreview.Chances(RunEncounterValues.Create(rules, map, 1), 0);
        ordinary[ItemRarity.Legendary.ToString()].ShouldBe(0.001m);
        boosted[ItemRarity.Legendary.ToString()].ShouldBe(0.002m);
        boosted.Values.Sum().ShouldBe(1m);
        ordinary[ItemRarity.Common.ToString()].ShouldBe(boosted[ItemRarity.Common.ToString()]);
    }

    /// <summary>Completion does not open or travel automatically; inspection is read-only and Escape restores play.</summary>
    /// <returns>Completes after inspecting the actual full-screen graph and admitting a next map.</returns>
    [Test]
    public async Task FinishThenInspectThenConfirmTravel()
    {
        var runtime = TestScene.GetTree().Root.GetChildren()
            .OfType<GameBootstrap>()
            .Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 401;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        try
        {
            runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            var hud = arena.GetNode<ArenaHud>("Presentation");
            var finish = hud.GetNode<Button>("Root/Design/FinishMap");
            var route = hud.GetNode<RunRouteWindow>("Root/Design/RunRoute");
            hud._Process(0);
            finish.Visible.ShouldBeFalse();
            finish.EmitSignal(Button.SignalName.Pressed);
            route.Visible.ShouldBeFalse();
            arena.QueueAdminMapSkip().ShouldBeTrue();
            await Until(() => arena.RoundComplete);
            hud._Process(0);
            route.Visible.ShouldBeFalse();
            finish.Visible.ShouldBeTrue();
            finish.EmitSignal(Button.SignalName.Pressed);
            route.Visible.ShouldBeTrue();
            runtime.GetTree().Paused.ShouldBeTrue();
            var version = runtime.CombatState.ReadEquipment(arena.Player.CombatantId).Version;
            var clock = runtime.GameTime;
            var travel = route.GetNode<Button>("MapDetails/EnterMap");
            travel.Disabled.ShouldBeTrue();
            var nodes = route.GetNode<RunRouteCanvas>("RouteGraph");
            nodes.GetNode<Button>("Node9").EmitSignal(Button.SignalName.Pressed);
            travel.Disabled.ShouldBeTrue();
            arena.MapDepth.ShouldBe(1);
            var closed = nodes.GetNode<Button>("Node9");
            closed.Disabled.ShouldBeTrue();
            closed.GetNode<Label>("MapName").Text.ShouldBe("Locked");
            closed.GetNode<Label>("Level").Text.ShouldBeEmpty();
            route.GetNode<RichTextLabel>("MapDetails/Scroll/Details").Text.ShouldNotContain(arena.Journey.Rules.Boss.Health.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var start = nodes.GetNode<Button>("Node0");
            var boss = nodes.GetNode<Button>("Node9");
            start.Position.X.ShouldBeLessThan(boss.Position.X);
            foreach (var node in arena.Journey.Nodes)
            {
                nodes.GetNode<Button>($"Node{node.Id}").EmitSignal(Button.SignalName.Pressed);
            }

            runtime.CombatState.ReadEquipment(arena.Player.CombatantId).Version.ShouldBe(version);
            runtime._Process(10);
            runtime.GameTime.ShouldBe(clock);
            nodes.GetNode<Button>("Node1").EmitSignal(Button.SignalName.Pressed);
            travel.Disabled.ShouldBeFalse();
            await Capture("route-graph-uk.png");
            route.GetNode<ScrollContainer>("MapDetails/Scroll").ScrollVertical = 630;
            await Capture("route-loot-uk.png");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.Escape, Pressed = true });
            route.Visible.ShouldBeFalse();
            runtime.GetTree().Paused.ShouldBeFalse();
            arena.MapDepth.ShouldBe(1);
            finish.EmitSignal(Button.SignalName.Pressed);
            nodes.GetNode<Button>("Node1").EmitSignal(Button.SignalName.Pressed);
            travel.EmitSignal(Button.SignalName.Pressed);
            route.Visible.ShouldBeFalse();
            await Until(() => arena.MapDepth == 2);
        }
        finally
        {
            arena.Free();
            TestScene.GetTree().Paused = false;
        }
    }

    private async Task Until(Func<bool> condition)
    {
        for (var frame = 0; frame < 180 && !condition(); frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        condition().ShouldBeTrue();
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
