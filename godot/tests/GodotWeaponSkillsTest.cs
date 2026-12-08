using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Application.Equipment.Models;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.CombatDemo;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Input;
using RollForHonor.Godot.Gameplay.Movement;
using RollForHonor.Godot.Gameplay.Projectiles;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Verifies weapon-compatible attacks, real displacement, visibility, costs and native input bindings.</summary>
/// <param name="testScene">The running engine's test host.</param>
public sealed class GodotWeaponSkillsTest(Node testScene) : TestClass(testScene)
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>Primaries remain free while secondary mana costs and base-damage scaling increase from bow through sword to wand.</summary>
    /// <returns>Completes after each weapon has contacted a real target.</returns>
    [Test]
    public async Task PrimaryAttacksAreFreeAndUseTheirWeaponDelivery()
    {
        var secondaries = new List<AttackDefinition>();
        foreach (var branch in new[] { "dexterity", "strength", "intelligence" })
        {
            var arena = Create(branch);
            try
            {
                var target = Target(arena, new(-10, 0, branch == "strength" ? 22 : 16));
                await Frames(3);
                Runtime.CombatState.UpdateNonEquipmentStats(arena.Player.CombatantId, new RollForHonor.Godot.Gameplay.Stats.ActorStatDefinition { MaxHealth = 100, MaxMana = 0 }.CreateProfile());
                var contacts = 0;
                arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, _, _) =>
                {
                    if (contact.Impact?.IsCommitted == true)
                    {
                        contacts++;
                    }
                };
                var definition = arena.Player.GetRequiredComponent<WeaponSkills>().CreateDefinition(false);
                secondaries.Add(arena.Player.GetRequiredComponent<WeaponSkills>().CreateDefinition(true));
                var sides = branch == "strength" ? 8 : branch == "intelligence" ? 10 : 6;
                definition.Attack.Damage.Single().Dice.Sides.ShouldBe(sides);
                secondaries[^1].Attack.Damage.Single().Dice.Sides.ShouldBe(sides);
                definition.BaseCosts.ShouldBeEmpty();
                definition.Attack.Tags.HasFlag(branch == "strength" ? AttackTags.Melee : AttackTags.Projectile).ShouldBeTrue();
                var start = arena.Player.GetRequiredComponent<ProjectileAttack>().RequestAttack(target.AimPoint);
                start.Status.ShouldBe(branch == "intelligence" ? AttackStartStatus.Charging : AttackStartStatus.Started);
                arena.GetChildren().OfType<AirborneProjectile>().Count().ShouldBe(branch == "dexterity" ? 1 : 0);
                await Frames(3);
                await Capture(arena, $"primary-{branch}");
                await Frames(branch == "intelligence" ? 140 : 45);
                contacts.ShouldBe(1);
                Mana(arena).ShouldBe(0);
                arena.Player.GetRequiredComponent<ProjectileAttack>().LastAttack.IsActive.ShouldBeFalse();
                arena.Player.GetRequiredComponent<ProjectileAttack>().LastAttack.Attack.Damage.Single().Dice.Sides.ShouldBe(sides);
                arena.Player.GetRequiredComponent<ProjectileAttack>().LastAttack.AttacksPerSecond.Value.ShouldBe(branch == "dexterity" ? 4m : branch == "strength" ? 3m : 1m, 0.000001m);
            }
            finally
            {
                arena.Free();
            }
        }

        for (var index = 1; index < secondaries.Count; index++)
        {
            secondaries[index].BaseCosts.Single().Amount.ShouldBeGreaterThan(secondaries[index - 1].BaseCosts.Single().Amount);
            secondaries[index].Attack.SkillBaseDamageMultiplier.ShouldBeGreaterThan(secondaries[index - 1].Attack.SkillBaseDamageMultiplier);
        }
    }

    /// <summary>The bow secondary fires once and retreats without charging or displacing again on cooldown rejection.</summary>
    /// <returns>Completes after the native retreat ends.</returns>
    [Test]
    public async Task BowRetreatFiresOnceAndRespectsCooldown()
    {
        var arena = Create("dexterity");
        try
        {
            await Frames(3);
            var origin = arena.Player.GlobalPosition;
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            var start = skills.RequestSecondary(origin + Vector3.Forward * 10 + Vector3.Up);
            start.Status.ShouldBe(AttackStartStatus.Started);
            skills.RequestSecondary(origin + Vector3.Forward * 10 + Vector3.Up).Status.ShouldBe(AttackStartStatus.OnCooldown);
            Mana(arena).ShouldBe(160);
            arena.GetChildren().OfType<AirborneProjectile>().Count().ShouldBe(1);
            await Frames(8);
            await Capture(arena, "secondary-bow");
            await Frames(25);
            (arena.Player.GlobalPosition.Z - origin.Z).ShouldBeInRange(3.1f, 3.3f);
            arena.Player.GetRequiredComponent<MovementMotor>().IsBursting.ShouldBeFalse();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>The sword travels forward and contacts each front recipient once while ignoring recipients behind it.</summary>
    /// <returns>Completes after the lunge and its final melee contact window.</returns>
    [Test]
    public async Task SwordLungeUsesSweptMotionAndOneContactPerTarget()
    {
        var arena = Create("strength");
        try
        {
            var ahead = Target(arena, new(-10, 0, 19));
            var behind = Target(arena, new(-10, 0, 26));
            var hits = new List<CombatantId>();
            arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, input, _) =>
            {
                contact.Impact.IsCommitted.ShouldBeTrue();
                hits.Add(input.Target.Id);
            };
            await Frames(3);
            var origin = arena.Player.GlobalPosition;
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(ahead.AimPoint).Status.ShouldBe(AttackStartStatus.Started);
            await Frames(8);
            await Capture(arena, "secondary-sword");
            await Frames(30);
            hits.Count(id => id == ahead.CombatantId).ShouldBe(1);
            hits.ShouldNotContain(behind.CombatantId);
            (origin.Z - arena.Player.GlobalPosition.Z).ShouldBeInRange(3.8f, 4.2f);
            Mana(arena).ShouldBe(140);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Retreat and lunge stop at solid obstacles and sword contacts cannot cross the blocking wall.</summary>
    /// <returns>Completes after both native movement attempts.</returns>
    [Test]
    public async Task SkillMovementAndMeleeRespectWalls()
    {
        foreach (var branch in new[] { "strength", "dexterity" })
        {
            var arena = Create(branch);
            try
            {
                var target = Target(arena, new(-10, 0, 19));
                var wallZ = branch == "strength" ? 22.5f : 25.5f;
                Wall(arena, new(-10, 1.2f, wallZ));
                var hits = 0;
                arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, _, _) => hits += contact.Impact is not null ? 1 : 0;
                await Frames(3);
                var start = arena.Player.GlobalPosition;
                arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(target.AimPoint).Status.ShouldBe(AttackStartStatus.Started);
                await Frames(35);
                arena.Player.GlobalPosition.DistanceTo(start).ShouldBeLessThan(1.2f);
                if (branch == "strength")
                {
                    hits.ShouldBe(0);
                }
            }
            finally
            {
                arena.Free();
            }
        }
    }

    /// <summary>Lightning chains to four distinct visible recipients and pays only one launch cost.</summary>
    /// <returns>Completes after the chain has reached its configured recipient limit.</returns>
    [Test]
    public async Task LightningChainsOncePerRecipientAndCapturesDeliveryAcrossWeaponChange()
    {
        var arena = Create("intelligence");
        try
        {
            var targets = new[] { 20f, 16.5f, 13f, 9.5f, 6f }
                .Select(z => Target(arena, new(-10, 0, z)))
                .ToArray();
            var hits = new List<CombatantId>();
            arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, input, _) =>
            {
                contact.Impact.IsCommitted.ShouldBeTrue();
                hits.Add(input.Target.Id);
            };
            await Frames(3);
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(targets[0].AimPoint).Status.ShouldBe(AttackStartStatus.Started);
            await Frames(8);
            await Capture(arena, "secondary-chain");
            Equip(arena, "strength");
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(targets[0].AimPoint).Status.ShouldBe(AttackStartStatus.OnCooldown);
            await Frames(40);
            hits.Count.ShouldBe(4);
            hits.Distinct().Count().ShouldBe(4);
            hits.ShouldBe(targets.Take(4).Select(target => target.CombatantId).ToArray());
            Mana(arena).ShouldBe(100);
            arena.GetChildren().OfType<WeaponSkillDelivery>().ShouldBeEmpty();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Lightning cannot jump through a wall, and rejected resource/defeat requests create no delivery.</summary>
    /// <returns>Completes after the bounded chain and failed launches are observed.</returns>
    [Test]
    public async Task LightningVisibilityAndLaunchRefusalsPreserveState()
    {
        var arena = Create("intelligence");
        try
        {
            var first = Target(arena, new(-10, 0, 21));
            var blocked = Target(arena, new(-10, 0, 17));
            Wall(arena, new(-10, 1.2f, 19));
            var hits = new List<CombatantId>();
            arena.Player.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (contact, input, _) => hits.Add(input.Target.Id);
            await Frames(3);
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            skills.RequestSecondary(first.AimPoint).Status.ShouldBe(AttackStartStatus.Started);
            await Frames(30);
            hits.ShouldBe(new[] { first.CombatantId });
            hits.ShouldNotContain(blocked.CombatantId);
            Runtime._Process(6);
            Runtime.CombatState.UpdateNonEquipmentStats(arena.Player.CombatantId, new RollForHonor.Godot.Gameplay.Stats.ActorStatDefinition { MaxMana = 0 }.CreateProfile());
            skills.RequestSecondary(first.AimPoint).Status.ShouldBe(AttackStartStatus.InsufficientResources);
            arena.GetChildren().OfType<WeaponSkillDelivery>().ShouldBeEmpty();
            var current = Runtime.CombatState.Read(arena.Player.CombatantId, arena.Player.CombatantId).Source;
            Runtime.CombatState.UpdateCombatant(new(current.Id, 0, current.MaxHealth, current.Armor, current.Evasion,
                current.Resistances, current.Effects, current.Offense, current.EvasionRating));
            skills.RequestSecondary(first.AimPoint).Status.ShouldBe(AttackStartStatus.SourceDefeated);
            arena.Player.GetRequiredComponent<MovementMotor>().IsBursting.ShouldBeFalse();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Mouse bindings match LMB primary, RMB secondary and MMB targeting; HUD skills show current costs and locale.</summary>
    /// <returns>Completes after actual input commands and live HUD refresh.</returns>
    [Test]
    public async Task MouseBindingsAndLocalizedActionBarFollowWeapon()
    {
        var arena = Create("dexterity");
        try
        {
            var target = Target(arena, new(-10, 0, 20));
            await Frames(3);
            GameInputBindings.Name("rfh_primary").ShouldBe("LMB");
            GameInputBindings.Name("rfh_skill2").ShouldBe("RMB");
            GameInputBindings.Name("rfh_target").ShouldBe("MMB");
            arena.Player.Controls.HardwareInput = true;
            var screen = arena.CameraRig.Camera.UnprojectPosition(target.AimPoint);
            arena.Player._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = screen });
            await Frames(1);
            Mana(arena).ShouldBe(200);
            arena.Player._UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = screen });
            await Frames(1);
            Mana(arena).ShouldBe(160);
            arena.Player.Controls.HardwareInput = false;
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            var secondary = hud.GetNode<Button>("Root/Design/ActionBar/SecondaryAttack");
            secondary.TooltipText.ShouldContain("Retreating shot");
            secondary.Disabled.ShouldBeTrue();
            TranslationServer.SetLocale("uk");
            hud._Process(0);
            secondary.TooltipText.ShouldContain("Відскок із пострілом");
            secondary.GetNode<Label>("Binding").Text.ShouldBe("ПКМ");
            await Capture(arena, "skills-uk");
        }
        finally
        {
            TranslationServer.SetLocale("en");
            arena.Free();
        }
    }

    private GreyboxArena Create(string branch)
    {
        var arena = GD.Load<PackedScene>("res://Arena/RoundArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon($"{branch}-weapon-travel").ShouldBeTrue();
        arena.RoundsEnabled = false;
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;
        arena.Opponent.Position = new(-25, 0, 30);
        foreach (var target in arena.GetNode<Node3D>("Targets").GetChildren().OfType<Node3D>())
        {
            target.Position += Vector3.Right * 100;
        }

        return arena;
    }

    private DemoCombatant Target(GreyboxArena arena, Vector3 position)
    {
        var body = GD.Load<PackedScene>("res://Arena/TrainingTarget.tscn").Instantiate<DemoCombatant>();
        body.Position = position;
        arena.AddChild(body);
        Runtime.CombatState.AddCombatant(new(body.CombatantId, 1000, 1000, 0, 0, [], []));
        return body;
    }

    private static void Wall(GreyboxArena arena, Vector3 position)
    {
        var wall = new StaticBody3D { CollisionLayer = 4, CollisionMask = 0, Position = position };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(6, 3, 0.3f) } });
        arena.AddChild(wall);
    }

    private void Equip(GreyboxArena arena, string branch)
    {
        var item = GameLootCatalog.CreateItem($"{branch}-weapon-travel", Guid.NewGuid().ToString(), ItemRarity.Common, new RandomDiceRoller());
        Runtime.CombatState.RegisterOwnedItem(arena.Player.CombatantId, item);
        new EquipmentService(Runtime.CombatState).EquipItem(arena.Player.CombatantId, item.Id, EquipmentSlot.Weapon)
            .ShouldBe(EquipmentChangeStatus.Applied);
    }

    private decimal Mana(GreyboxArena arena) => Runtime.CombatState.ReadForStart(arena.Player.CombatantId, "arena-shot", Guid.NewGuid()).Resources.Single().Amount;

    private async Task Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private async Task Capture(GreyboxArena arena, string name)
    {
        var directory = OS.GetEnvironment("RFH_SKILL_CAPTURE_DIRECTORY");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        arena.CameraRig.GlobalPosition = arena.Player.GlobalPosition;
        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, $"{name}.png")).ShouldBe(Error.Ok);
    }
}
