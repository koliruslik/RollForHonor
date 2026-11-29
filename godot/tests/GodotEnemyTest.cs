using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Domain.Combat.Damage.Configuration;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Dice.Services;
using RollForHonor.Domain.Resources.Services;
using RollForHonor.Godot.Arena;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Movement;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises an enemy controller against actual arena physics and the shared combat session.</summary>
public sealed class GodotEnemyTest : TestClass
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren()
        .OfType<GameBootstrap>()
        .Single();

    /// <summary>Creates real-engine enemy integration checks.</summary>
    /// <param name="testScene">The host used to await physics frames.</param>
    public GodotEnemyTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Archers admit shots at visible targets beyond both configured detection and attack ranges.</summary>
    /// <returns>Completes after native visibility, command dispatch and Application admission.</returns>
    [Test]
    public async Task ArcherFiresAtDistantVisibleTargets()
    {
        var arena = Create(new(-10, 0.05f, 32), new(-40, 0.05f, 32));
        try
        {
            await Frames(10);
            arena.Opponent.Controls.HasVisibleTarget.ShouldBeTrue();
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
            arena.Opponent.GetRequiredComponent<ProjectileAttack>().LastAttack.ShouldNotBeNull();
            arena.Opponent.Position = new(-24, 0.05f, 32);
            await Frames(10);
            arena.Opponent.Controls.HasVisibleTarget.ShouldBeTrue();
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>In-range shots stop movement, respect the Application cooldown and damage the player through physical contacts.</summary>
    /// <returns>Completes after two bounded attack opportunities.</returns>
    [Test]
    public async Task FiresThroughCommandsAndApplicationWithIndependentCooldown()
    {
        var arena = Create(new(-10, 0.05f, 32), new(-16, 0.05f, 32));
        var launches = new List<TimeSpan>();
        var committed = 0;
        var damageTaken = 0;
        var combat = arena.Opponent.GetRequiredComponent<ProjectileAttack>();
        combat.LaunchCompleted += result =>
        {
            result.Status.ShouldBe(AttackStartStatus.Started);
            launches.Add(Runtime.GameTime);
        };
        combat.ContactCompleted += (contact, _, _) =>
        {
            if (contact.Impact?.IsCommitted == true)
            {
                committed++;
                var result = ((RollForHonor.Domain.Combat.Resolution.Models.ResolvedCombat)contact.Impact.Outcome).Resolution.Result;
                result.SourceId.ShouldBe(arena.Opponent.CombatantId);
                result.Target.TargetId.ShouldBe(arena.Player.CombatantId);
                damageTaken += result.Target.DamageResolution.AfterDefenses.Damage.Components.Sum(component => component.Amount);
            }
        };
        RemoveDefenses(arena.Player);
        var profile = Runtime.CombatState.GetStatProfile(arena.Player.CombatantId);
        Runtime.CombatState.UpdateStats(arena.Player.CombatantId,
            new(profile.BaseValues.With(new(StatType.HealthRecovery), 0), profile.Modifiers));

        try
        {
            await Frames(110);
            var player = Runtime.CombatState.Read(arena.Player.CombatantId, arena.Player.CombatantId).Source;

            launches.Count.ShouldBeInRange(2, 3);
            (launches[1] - launches[0]).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(1.5));
            committed.ShouldBeGreaterThan(0);
            player.Health.ShouldBe(100 - damageTaken);
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
            Runtime.CombatState.ReadForStart(arena.Player.CombatantId, "arena-shot", Guid.NewGuid()).Resources.Single().Amount.ShouldBe(200m);
            arena.GetNode<RichTextLabel>("HUD/Journal/Rows/Text").Text.ShouldContain("Sentinel");
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>A physical wall blocks perception and firing; no hidden attack reaches the occluded player.</summary>
    /// <returns>Completes after several decisions behind the real courtyard wall.</returns>
    [Test]
    public async Task WallBlocksDetectionAndAttacks()
    {
        var arena = Create(new(6, 0.05f, 18), new(-5, 0.05f, 18));

        try
        {
            await Frames(45);

            arena.Opponent.Controls.HasVisibleTarget.ShouldBeFalse();
            arena.Opponent.GetRequiredComponent<ProjectileAttack>().LastAttack.ShouldBeNull();
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
            Runtime.CombatState.Read(arena.Player.CombatantId, arena.Player.CombatantId).Source.Health.ShouldBe(100);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>A player projectile can defeat the dynamic enemy, preventing subsequent AI movement and launches.</summary>
    /// <returns>Completes after a deterministic positive-damage hit and a disabled enemy decision window.</returns>
    [Test]
    public async Task PlayerCanDefeatEnemyThroughTheSameCombatPipeline()
    {
        var arena = Create(new(-10, 0.05f, 32), new(-16, 0.05f, 32));
        arena.Opponent.Controls.ThinkingEnabled = false;
        RemoveDefenses(arena.Opponent);
        Runtime.CombatState.UpdateCombatant(new(arena.Opponent.CombatantId, 1, 40, 0, 0, [], []));
        var impacts = new CombatImpactService(Runtime.CombatState, new CombatSnapshotBuilder(),
            new BasicAttackPipelineFactory(new DamageMultipliers(0, 0.5m, 1, 2), ratingRules: true),
            () => new MaximumDice());
        var attacks = new AttackInitiationService(Runtime.CombatState,
            new ResourceCostResolver(new AdditiveResourceCostPolicy()), new NoResourceCostModifiers(),
            impacts, () => Runtime.GameTime);
        var projectile = arena.Player.GetRequiredComponent<ProjectileAttack>();
        projectile.Configure(attacks, Runtime.CombatState, projectile.AttackProvider(),
            GD.Load<PackedScene>("res://Gameplay/Projectiles/AirborneProjectile.tscn"));

        try
        {
            await Frames(3);
            arena.Player.GetRequiredComponent<ProjectileAttack>().RequestAttack(arena.Opponent.AimPoint).Status.ShouldBe(AttackStartStatus.Started);

            for (var frame = 0; frame < 80 && !Runtime.CombatState.Read(arena.Player.CombatantId, arena.Opponent.CombatantId).Target.IsDefeated; frame++)
            {
                await Frames(1);
            }

            Runtime.CombatState.Read(arena.Player.CombatantId, arena.Opponent.CombatantId).Target.IsDefeated.ShouldBeTrue();
            arena.Opponent.Controls.ThinkingEnabled = true;
            await Frames(10);

            arena.Opponent.GetRequiredComponent<ActorState>().IsDefeated.ShouldBeTrue();
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
            arena.Opponent.GetRequiredComponent<ProjectileAttack>().LastAttack.ShouldBeNull();
            arena.GetNode<Label3D>("Sentinel/Status").Text.ShouldContain("Defeated");
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>A defeated player is no longer pursued or attacked.</summary>
    /// <returns>Completes after the controller observes target defeat.</returns>
    [Test]
    public async Task StopsWhenThePlayerIsDefeated()
    {
        var arena = Create(new(-10, 0.05f, 32), new(-24, 0.05f, 32));

        try
        {
            await Frames(25);
            var combat = arena.Opponent.GetRequiredComponent<ProjectileAttack>();
            var accepted = combat.LastAttack;
            accepted.ShouldNotBeNull();
            var laterLaunches = 0;
            combat.LaunchCompleted += _ => laterLaunches++;
            Runtime.CombatState.UpdateCombatant(new(arena.Player.CombatantId, 0, 100, 0, 0, [], []));
            await Frames(75);

            arena.Opponent.Controls.HasVisibleTarget.ShouldBeFalse();
            arena.Opponent.GetRequiredComponent<MovementMotor>().HorizontalSpeed.ShouldBeLessThan(0.01f);
            combat.LastAttack.ShouldBeSameAs(accepted);
            laterLaunches.ShouldBe(0);
        }
        finally
        {
            arena.Free();
        }
    }

    private GreyboxArena Create(Vector3 playerPosition, Vector3 enemyPosition)
    {
        var arena = GD.Load<PackedScene>("res://Arena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.Player.Position = playerPosition;
        arena.Opponent.Position = enemyPosition;

        return arena;
    }

    private void RemoveDefenses(DynamicEntity actor)
    {
        var profile = Runtime.CombatState.GetStatProfile(actor.CombatantId);
        var bases = profile.BaseValues
            .With(new(StatType.Armor), 0)
            .With(new(StatType.Evasion), 0);
        Runtime.CombatState.UpdateStats(actor.CombatantId, new StatProfile(bases, profile.Modifiers));
    }

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private sealed class MaximumDice : IDiceRoller
    {
        /// <inheritdoc />
        public DiceTrace Trace => new(_rolls);

        private readonly List<DiceRoll> _rolls = [];

        /// <inheritdoc />
        public DiceRoll Roll(DiceFormula formula)
        {
            var results = Enumerable.Repeat(formula.Sides, formula.Count).ToArray();
            var roll = new DiceRoll(formula, results, results.Sum());
            _rolls.Add(roll);
            return roll;
        }
    }

}
