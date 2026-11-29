using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Commands;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Hud;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks arrival breathing room, extended navigation, distant waves and safe enemy spell admission.</summary>
public sealed class GodotMapArrivalTest : TestClass
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren()
        .OfType<GameBootstrap>()
        .Single();

    /// <summary>Creates native arrival and damage-regression checks.</summary>
    /// <param name="testScene">The engine host.</param>
    public GodotMapArrivalTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>The preparation interval is visible and pause-safe; waves use the player's current position and expanded walkable room.</summary>
    /// <returns>Completes after preparation, first spawn and a later spawn beside an outer-room position.</returns>
    [Test]
    public async Task PreparationAndDistantSpawnsUseCurrentPlayerPosition()
    {
        var arena = Create();
        try
        {
            var health = Health(arena);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            var countdown = hud.GetNode<Panel>("Root/Design/WaveCountdown");
            countdown.Visible.ShouldBeTrue();
            arena.NextWaveDelay.TotalSeconds.ShouldBeInRange(4.9, 5);
            arena.Enemies.Count.ShouldBe(0);
            await Capture("arrival-start-uk.png");
            Runtime._Process(4.2);
            await Frames(2);
            arena.WaveNumber.ShouldBe(0);
            Health(arena).ShouldBe(health);
            var wait = arena.NextWaveDelay;
            TestScene.GetTree().Paused = true;
            Runtime._Process(10);
            arena.NextWaveDelay.ShouldBe(wait);
            await Capture("arrival-countdown-uk.png");
            TestScene.GetTree().Paused = false;
            Runtime._Process(wait.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            CheckDistances(arena);
            Health(arena).ShouldBe(health);
            await Capture("arrival-distant-wave-uk.png");
            arena.Player.Position = new(-40, 0.05f, 46);
            using var paths = new ObstaclePathfinder(arena.GetWorld3D(), RunMapBuilder.NavigationRegion);
            paths.NextPoint(arena.Player.Position, new(-15, 0.05f, 37)).ShouldNotBe(arena.Player.Position);
            foreach (var enemy in arena.Enemies)
            {
                var state = Runtime.CombatState.Read(enemy.CombatantId, enemy.CombatantId).Source;
                Runtime.CombatState.UpdateCombatant(new(enemy.CombatantId, 0, state.MaxHealth, state.Armor,
                    state.Evasion, state.Resistances, state.Effects, state.Offense));
            }

            await Until(() => arena.NextWaveDelay > TimeSpan.Zero);
            Runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.WaveNumber == 2);
            CheckDistances(arena);
            Health(arena).ShouldBe(health);
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    /// <summary>Enemy lightning is weaker and warned, can miss a moved player, and old deliveries/sandbox actors cannot cross map travel.</summary>
    /// <returns>Completes after native skill admission, dodge, explicit attack cancellation and map transition.</returns>
    [Test]
    public async Task CasterWarningAndTravelCancelPreventOpeningBursts()
    {
        var arena = Create();
        try
        {
            Runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            CheckDistances(arena);
            var caster = arena.Enemies.Single(enemy => enemy.MonsterName == "Invoker");
            caster.Position = arena.Player.Position + Vector3.Forward * 8;
            await Frames(2);
            var skills = caster.GetRequiredComponent<WeaponSkills>();
            skills.CreateDefinition(true).Attack.SkillBaseDamageMultiplier.ShouldBe(1.75m);
            WeaponSkillCatalog.Get("wand").CreateAttack(null, 1, true).Attack.SkillBaseDamageMultiplier.ShouldBe(3.5m);
            var launcher = caster.GetRequiredComponent<ProjectileAttack>();
            var contacts = 0;
            launcher.ContactCompleted += (_, _, _) => contacts++;
            caster.Controls.Configure(arena.Player, Runtime.CombatState, () => false, () => true);
            caster.Controls.ThinkingEnabled = true;
            caster.Controls.PhysicsStep(2);
            launcher.LastAttack.ShouldBeNull();
            caster.Controls.PhysicsStep(1.1);
            caster.Controls.IsPreparingSecondary.ShouldBeTrue();
            launcher.LastAttack.ShouldBeNull();
            await Capture("caster-warning-uk.png");
            caster.Controls.PhysicsStep(0.4);
            launcher.LastAttack.ShouldBeNull();
            caster.Controls.PhysicsStep(0.5);
            caster.GetRequiredComponent<CommandProcessor>().PhysicsStep(0);
            launcher.LastAttack.ShouldNotBeNull();
            caster.Controls.ThinkingEnabled = false;
            arena.Player.Position += Vector3.Right * 5;
            await Frames(3);
            contacts.ShouldBe(0);
            Health(arena).ShouldBe(100);
            arena.QueueAdminEnemy("boss").ShouldBeTrue();
            arena._PhysicsProcess(0);
            var boss = arena.AdminEnemies.Single();
            boss.GetRequiredComponent<BossController>().Configure(null, Runtime.CombatState, RunRules.Load().Boss);
            boss.Position = arena.Player.Position + Vector3.Left * 3;
            var bossLauncher = boss.GetRequiredComponent<ProjectileAttack>();
            bossLauncher.ContactCompleted += (_, _, _) => contacts++;
            BossAreaDelivery pending = null;
            var definition = new AttackDefinition("cancel-travel-area",
                new(new(1, 20), 6, NaturalOutcomeShiftRules.Standard,
                    [new(new(1, 8), 1, DamageType.Fire)], [], AttackTags.Area), TimeSpan.Zero, [],
                new(AttackRepeatPolicy.OncePerTarget, AttackStopCondition.None, TimeSpan.FromSeconds(3)));
            var started = bossLauncher.RequestAttack(arena.Player.AimPoint, definition, (attack, _) =>
            {
                pending = new BossAreaDelivery();
                pending.Configure(boss, arena.Player, bossLauncher, Runtime.CombatState, attack, 1, 0.1);
                arena.AddChild(pending);
            });
            started.Attack.ShouldNotBeNull();
            arena.QueueAdminMapSkip().ShouldBeTrue();
            arena._PhysicsProcess(0);
            started.Attack.UpdateLifetime().ShouldBeFalse();
            arena.AdminEnemies.Count.ShouldBe(0);
            pending._PhysicsProcess(1);
            contacts.ShouldBe(0);
            Health(arena).ShouldBe(100);
            arena.ChooseNextMap(0).ShouldBeTrue();
            arena._PhysicsProcess(0);
            arena.MapDepth.ShouldBe(2);
            arena.AdminEnemies.Count.ShouldBe(0);
            arena.Enemies.Count.ShouldBe(0);
            arena.NextWaveDelay.TotalSeconds.ShouldBeInRange(4.9, 5);
            Health(arena).ShouldBe(100);
        }
        finally
        {
            arena.Free();
        }
    }

    private GreyboxArena Create()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 602;
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        return arena;
    }

    private void CheckDistances(GreyboxArena arena)
    {
        foreach (var enemy in arena.Enemies)
        {
            enemy.Controls.ThinkingEnabled = false;
            var distance = enemy.Position.DistanceTo(arena.Player.Position);
            distance.ShouldBeGreaterThanOrEqualTo(19.8f);
            distance.ShouldBeLessThanOrEqualTo(40.2f);
            RunMapBuilder.SpawnBounds.HasPoint(new(enemy.Position.X, enemy.Position.Z)).ShouldBeTrue();
        }
    }

    private int Health(GreyboxArena arena) => Runtime.CombatState.Read(arena.Player.CombatantId, arena.Player.CombatantId).Source.Health;

    private async Task Until(Func<bool> condition)
    {
        for (var frame = 0; frame < 120 && !condition(); frame++)
        {
            await Frames(1);
        }

        condition().ShouldBeTrue();
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(string name)
    {
        var directory = OS.GetEnvironment("RFH_RUN_CAPTURE_DIRECTORY");
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
