using System;
using System.Linq;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Godot.Content.Combat;
using System.Text.Json;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Presentation;
using RollForHonor.Godot.Gameplay.Runs;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks map darkness ownership, local attack lighting and persisted modifier data.</summary>
public sealed class GodotWorldPresentationTest : TestClass
{
    /// <summary>Connects the native test host.</summary>
    /// <param name="testScene">The running test scene.</param>
    public GodotWorldPresentationTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Darkness can be removed, does not duplicate shared environment resources, and survives map serialization.</summary>
    /// <returns>Completes after the temporary arena is released.</returns>
    [Test]
    public async Task DarknessAndLuminousAttackLifecycle()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        try
        {
            var world = arena.GetNode<WorldPresentation>("WorldPresentation");
            var environment = arena.GetNode<WorldEnvironment>("WorldEnvironment").Environment;
            world.SetDarkness(true);
            world._Process(0.2);
            environment.AmbientLightEnergy.ShouldBe(0.025f);
            world.IsRevealed(arena.Player.GlobalPosition).ShouldBeTrue();
            world.IsRevealed(arena.Player.GlobalPosition + Vector3.Right * 40).ShouldBeFalse();
            AttackVisuals.Lightning(arena, arena.Player.GlobalPosition, arena.Player.GlobalPosition + Vector3.Right * 12);
            world._Process(0.2);
            world.IsRevealed(arena.Player.GlobalPosition + Vector3.Right * 12).ShouldBeTrue();
            world.SetDarkness(false);
            environment.AmbientLightEnergy.ShouldBe(0.22f);
            world.IsRevealed(Vector3.One * 500).ShouldBeTrue();
            var map = RunRules.Load().Maps.Single(value => value.Name == "Royal ruins");
            JsonSerializer.Deserialize<RunMap>(JsonSerializer.Serialize(map)).Darkness.ShouldBeTrue();
            var id = arena.Player.CombatantId;
            var current = runtime.CombatState.Read(id, id).Source;
            var effects = StatusEffectContent.Rules
                .Select(rule => new CombatEffectSnapshot(new(Guid.NewGuid()),
                    new PeriodicDamageEffectDefinition(rule.Id, [new(new(1, 2), 0, rule.DamageType)],
                        tickInterval: TimeSpan.FromSeconds(1), tickCount: 5), current))
                .ToArray();
            runtime.CombatState.UpdateCombatant(new(id, current.Health, current.MaxHealth, current.Armor, current.Evasion,
                current.Resistances, effects, current.Offense, current.EvasionRating));
            world._Process(0.2);
            var aura = arena.Player.GetNode<MeshInstance3D>("StatusAura");
            aura.Visible.ShouldBeTrue();
            ((ShaderMaterial)aura.MaterialOverride).GetShaderParameter("status_weights").AsVector3().ShouldBe(Vector3.One);
            aura.GetNode<OmniLight3D>("FireLight").Visible.ShouldBeTrue();
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
            runtime.CombatState.UpdateCombatant(current);
            world._Process(0.2);
            aura.Visible.ShouldBeFalse();
            var exposed = new CombatEffectSnapshot(new(Guid.NewGuid()), new DamageTakenEffectDefinition(
                DamageTakenEffectDefinition.ExposedId, 0.2m, TimeSpan.FromSeconds(5)), current);
            runtime.CombatState.UpdateCombatant(new(id, current.Health, current.MaxHealth, current.Armor, current.Evasion,
                current.Resistances, [exposed], current.Offense, current.EvasionRating));
            world._Process(0.2);
            arena.Player.GetNode<MeshInstance3D>("ExposedMark").Visible.ShouldBeTrue();
            runtime.CombatState.UpdateCombatant(current);
            world._Process(0.2);
            arena.Player.GetNode<MeshInstance3D>("ExposedMark").Visible.ShouldBeFalse();
            arena.Player.GetNode<OmniLight3D>("PlayerLantern").ShadowEnabled.ShouldBeFalse();
        }
        finally
        {
            arena.QueueFree();
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }
}
