using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Content.Progression;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Projectiles;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks charged release, captured travel speed, immediate XP, complete affix tiers and actual cooldown presentation.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotChargedProgressionTest(Node testScene) : TestClass(testScene)
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren()
        .OfType<GameBootstrap>()
        .Single();

    /// <summary>Early release deals half base damage; release after the scaled ready time deals double while the visual gauge still has its 200 ms grace.</summary>
    /// <returns>Completes after native charge and release at both attack-speed values.</returns>
    [Test]
    public async Task ChargedReleaseUsesCapturedTimingAndTheFixedGraceWindow()
    {
        foreach (var sample in new[] { (Speed: 1m, Frames: 20, Damage: 0.5m), (Speed: 1m, Frames: 62, Damage: 2m), (Speed: 2m, Frames: 32, Damage: 2m) })
        {
            var arena = Create("intelligence");
            try
            {
                await Frames(3);
                SetBase(arena, StatType.AttackSpeed, sample.Speed);
                var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
                var launcher = arena.Player.GetRequiredComponent<ProjectileAttack>();
                var template = WeaponSkillCatalog.Get("wand");
                (template.PrimaryChargeDuration(sample.Speed) - template.PrimaryReadyDuration(sample.Speed)).ShouldBe(0.2, 0.000001);
                launcher.RequestAttack(arena.Player.AimPoint + Vector3.Forward * 20).Status.ShouldBe(AttackStartStatus.Charging);
                launcher.LastAttack.ShouldBeNull();
                await Frames(sample.Frames);
                skills.IsCharging.ShouldBeTrue();
                skills.ChargeProgress.ShouldBeLessThan(1);
                var hud = arena.GetNode<ArenaHud>("Presentation");
                hud._Process(0);
                await Capture($"charge-{sample.Speed}-{sample.Damage}");
                skills.ReleasePrimary();
                await Frames(18);
                launcher.LastAttack.ShouldNotBeNull();
                launcher.LastAttack.Attack.SkillBaseDamageMultiplier.ShouldBe(sample.Damage);
                skills.IsCharging.ShouldBeFalse();
                launcher.LastAttack.ExecutionRules.MaxLifetime.Value.TotalSeconds.ShouldBe(4);
            }
            finally
            {
                arena.Free();
            }
        }
    }

    /// <summary>Both early and automatic release follow the latest charge aim, and the projectile keeps that direction after launch.</summary>
    /// <returns>Completes after a rightward shot from each release mode, initially aimed forward.</returns>
    [Test]
    public async Task ChargedShotsUseTheLatestAimAtRelease()
    {
        foreach (var automatic in new[] { false, true })
        {
            var arena = Create("intelligence");
            try
            {
                await Frames(3);
                var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
                var launcher = arena.Player.GetRequiredComponent<ProjectileAttack>();
                launcher.RequestAttack(arena.Player.AimPoint + Vector3.Forward * 20).Status.ShouldBe(AttackStartStatus.Charging);
                await Frames(20);
                skills.UpdatePrimaryAim(arena.Player.GlobalPosition + Vector3.Up * ProjectileAttack.ShotHeight + Vector3.Right * 20).ShouldBeTrue();
                skills.UpdatePrimaryAim(new(float.NaN, 0, 0)).ShouldBeFalse();
                if (!automatic)
                {
                    skills.ReleasePrimary();
                }

                await Frames(automatic ? 70 : 18);
                var projectile = arena.GetChildren()
                    .OfType<AirborneProjectile>()
                    .Single();
                projectile.Direction.Dot(Vector3.Right).ShouldBeGreaterThan(0.99f);
                launcher.LastAttack.Attack.SkillBaseDamageMultiplier.ShouldBe(automatic ? 2m : 0.5m);
                var direction = projectile.Direction;
                skills.UpdatePrimaryAim(arena.Player.AimPoint + Vector3.Left * 20).ShouldBeFalse();
                projectile.Direction.ShouldBe(direction);
                await Capture(automatic ? "live-aim-automatic" : "live-aim-early");
            }
            finally
            {
                arena.Free();
            }
        }
    }

    /// <summary>Queued press/release in one frame and release during pause both preserve a half-power shot without losing the release command.</summary>
    /// <returns>Completes after both native command-order scenarios.</returns>
    [Test]
    public async Task QueuedReleaseSurvivesFastClicksAndPause()
    {
        foreach (var pause in new[] { false, true })
        {
            var arena = Create("intelligence");
            try
            {
                await Frames(3);
                var launcher = arena.Player.GetRequiredComponent<ProjectileAttack>();
                var screen = arena.CameraRig.Camera.UnprojectPosition(arena.Player.AimPoint + Vector3.Forward * 10);
                arena.Player.Controls.ShootAtCursor(screen);
                if (pause)
                {
                    await Frames(10);
                    TestScene.GetTree().Paused = true;
                }

                arena.Player.Controls.ReleasePrimaryCharge();
                if (pause)
                {
                    var progress = arena.Player.GetRequiredComponent<WeaponSkills>().ChargeProgress;
                    await Frames(10);
                    arena.Player.GetRequiredComponent<WeaponSkills>().ChargeProgress.ShouldBe(progress);
                    launcher.LastAttack.ShouldBeNull();
                    TestScene.GetTree().Paused = false;
                }

                await Frames(18);
                launcher.LastAttack.ShouldNotBeNull();
                launcher.LastAttack.Attack.SkillBaseDamageMultiplier.ShouldBe(0.5m);
            }
            finally
            {
                TestScene.GetTree().Paused = false;
                arena.Free();
            }
        }
    }

    /// <summary>Equipment changes during charge cannot replace its damage, timing or captured projectile-speed coefficient.</summary>
    /// <returns>Completes after one automatic full-power release.</returns>
    [Test]
    public async Task ChargeCapturesWeaponAndProjectileSpeedBeforeEquipmentChanges()
    {
        var arena = Create("intelligence");
        try
        {
            await Frames(3);
            SetBase(arena, StatType.ProjectileSpeed, 1.5m);
            var launcher = arena.Player.GetRequiredComponent<ProjectileAttack>();
            launcher.RequestAttack(arena.Player.AimPoint + Vector3.Forward * 20).Status.ShouldBe(AttackStartStatus.Charging);
            var bow = GameLootCatalog.CreateItem("dexterity-weapon-travel", "charge-switch", ItemRarity.Common, new RandomDiceRoller());
            Runtime.CombatState.RegisterOwnedItem(arena.Player.CombatantId, bow);
            new EquipmentService(Runtime.CombatState).EquipItem(arena.Player.CombatantId, bow.Id, RollForHonor.Domain.Items.Equipment.Models.EquipmentSlot.Weapon);
            SetBase(arena, StatType.AttackSpeed, 2);
            SetBase(arena, StatType.ProjectileSpeed, 4);
            await Frames(35);
            launcher.LastAttack.ShouldBeNull();
            await Frames(55);
            launcher.LastAttack.Attack.SkillBaseDamageMultiplier.ShouldBe(2);
            var projectile = arena.GetChildren()
                .OfType<AirborneProjectile>()
                .Single();
            projectile.Speed.ShouldBe(24);
            arena.Player.GetRequiredComponent<WeaponSkills>().Branch.ShouldBe("bow");
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>A defeated actor cannot finish a pending charge or obtain an accepted attack.</summary>
    /// <returns>Completes after the cancelled charge's full duration has elapsed.</returns>
    [Test]
    public async Task DefeatCancelsAnUnreleasedCharge()
    {
        var arena = Create("intelligence");
        try
        {
            await Frames(3);
            var launcher = arena.Player.GetRequiredComponent<ProjectileAttack>();
            launcher.RequestAttack(arena.Player.AimPoint + Vector3.Forward * 20);
            Defeat(arena.Player.CombatantId);
            await Frames(80);
            launcher.LastAttack.ShouldBeNull();
            arena.Player.GetRequiredComponent<WeaponSkills>().IsCharging.ShouldBeFalse();
            arena.GetChildren().OfType<AirborneProjectile>().ShouldBeEmpty();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Fast bow arrows scale travel speed without changing cadence.</summary>
    /// <returns>Completes after a real launch with a resolved speed bonus.</returns>
    [Test]
    public async Task BowArrowsUseTheNewBaseSpeedAndIndependentTravelModifier()
    {
        var arena = Create("dexterity");
        try
        {
            await Frames(3);
            SetBase(arena, StatType.ProjectileSpeed, 1.5m);
            var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
            skills.CreateDefinition(false).Cooldown.TotalSeconds.ShouldBe(0.25);
            arena.Player.GetRequiredComponent<ProjectileAttack>().RequestAttack(arena.Player.AimPoint + Vector3.Forward * 20).Status.ShouldBe(AttackStartStatus.Started);
            arena.GetChildren()
                .OfType<AirborneProjectile>()
                .Single().Speed.ShouldBe(48);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Actual monster defeats grant XP without pickup, refresh the HUD, retain journal entries and cross level thresholds once.</summary>
    /// <returns>Completes after a full rewarded round and localized HUD captures.</returns>
    [Test]
    public async Task SentinelExperienceIsImmediateAndRecordedWithoutPickup()
    {
        var arena = Create("dexterity", true);
        var previousLocale = TranslationServer.GetLocale();
        try
        {
            await Frames(3);
            SetBase(arena, StatType.ExperienceGain, 1.5m);
            Defeat(arena.Enemies[0].CombatantId);
            await Frames(4);
            var owner = arena.Player.CombatantId;
            Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(15);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            hud.GetNode<ProgressBar>("Root/Design/Experience").Value.ShouldBe(15);
            var history = hud.GetNode<ActionJournalPanel>("Root/Design/History");
            history.CreateActionHistoryTopic().Links.Any(link => link.Text.Contains("15")).ShouldBeTrue();
            foreach (var locale in new[] { "en", "uk" })
            {
                TranslationServer.SetLocale(locale);
                hud._Process(0);
                await Capture($"experience-{locale}");
            }

            await Frames(4);
            Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(15);
            for (var wave = 0; wave < 6 && !arena.RoundComplete; wave++)
            {
                foreach (var enemy in arena.Enemies)
                {
                    enemy.Controls.ThinkingEnabled = false;
                    Defeat(enemy.CombatantId);
                }

                await Frames(5);
            }

            arena.RoundComplete.ShouldBeTrue();
            Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Total.ShouldBe(150);
            Runtime.CombatState.ReadExperience(owner, ExperienceContent.Curve).Level.ShouldBe(2);
            Runtime.CombatState.ReadAttributeAdvancement(owner).Budget.AvailablePoints.ShouldBe(2);
            Runtime.CombatState.ReadSkillAdvancement(owner).Budget.AvailablePoints.ShouldBe(1);
        }
        finally
        {
            TranslationServer.SetLocale(previousLocale);
            arena.Free();
        }
    }

    /// <summary>All authored families retain T7 through T1, including retired compatibility entries; enabled speed and XP modifiers remain Increased.</summary>
    [Test]
    public void AffixCatalogHasCompleteTiersAndBothNewModifierFamilies()
    {
        GameLootCatalog.Affixes.Count.ShouldBe(60);
        foreach (var family in GameLootCatalog.Affixes)
        {
            var tiers = family.GetProperty("tiers").EnumerateObject()
                .Select(tier => tier.Value.GetProperty("tier_id").GetString())
                .ToArray();
            tiers.Order().ShouldBe(Enumerable.Range(1, 7).Select(rank => $"T{rank}"));
        }

        foreach (var sample in new[] { (Id: "projectile-speed", Type: StatType.ProjectileSpeed), (Id: "experience-gain", Type: StatType.ExperienceGain) })
        {
            var family = GameLootCatalog.Affixes.Single(value => value.GetProperty("id").GetString() == sample.Id);
            family.GetProperty("enabled").GetBoolean().ShouldBeTrue();
            var ranges = GameLootCatalog.ReadFamily(family).Tiers
                .SelectMany(tier => tier.Modifiers)
                .ToArray();
            ranges.Length.ShouldBe(7);
            ranges.All(range => range.Key.Type == sample.Type && range.Operation == StatOperation.Increased && range.Minimum > 0).ShouldBeTrue();
        }
    }

    /// <summary>Cooldowns use actual admission intervals, keep time below the skill and freeze while paused.</summary>
    /// <returns>Completes after a quarter-turn cooldown sweep and native captures.</returns>
    [Test]
    public async Task CooldownMaskSweepsClockwiseAndKeepsItsAcceptedDuration()
    {
        var arena = Create("dexterity");
        try
        {
            await Frames(3);
            arena.Player.GetRequiredComponent<WeaponSkills>().RequestSecondary(arena.Player.AimPoint + Vector3.Forward * 20).Status.ShouldBe(AttackStartStatus.Started);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            var button = hud.GetNode<Button>("Root/Design/ActionBar/SecondaryAttack");
            var mask = button.GetNode<SkillCooldownOverlay>("Cooldown");
            mask.RemainingFraction.ShouldBe(1, 0.02);
            mask.GetNode<Label>("Time").GetGlobalRect().Position.Y.ShouldBeGreaterThan(button.GetGlobalRect().End.Y);
            await Capture("cooldown-full");
            await Frames(60);
            hud._Process(0);
            mask.RemainingFraction.ShouldBe(0.75, 0.04);
            await Capture("cooldown-quarter");
            var pausedFraction = mask.RemainingFraction;
            TestScene.GetTree().Paused = true;
            await Frames(10);
            hud._Process(0);
            mask.RemainingFraction.ShouldBe(pausedFraction, 0.02);
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    private GreyboxArena Create(string branch, bool rounds = false)
    {
        var arena = GD.Load<PackedScene>("res://Arena/RoundArena.tscn").Instantiate<GreyboxArena>();
        arena.AutoGoldPickupEnabled = false;
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon($"{branch}-weapon-travel").ShouldBeTrue();
        arena.RoundsEnabled = rounds;
        arena.Player.Controls.HardwareInput = false;
        foreach (var enemy in arena.Enemies)
        {
            enemy.Controls.ThinkingEnabled = false;
        }

        return arena;
    }

    private void SetBase(GreyboxArena arena, StatType type, decimal value)
    {
        var owner = arena.Player.CombatantId;
        var profile = Runtime.CombatState.ReadEquipment(owner).NonEquipmentProfile;
        Runtime.CombatState.UpdateNonEquipmentStats(owner, new(profile.BaseValues.With(new(type), value), profile.Modifiers));
    }

    private void Defeat(CombatantId id)
    {
        var actor = Runtime.CombatState.Read(id, id).Source;
        Runtime.CombatState.UpdateCombatant(new(id, 0, actor.MaxHealth, actor.Armor, actor.Evasion, actor.Resistances, actor.Effects, actor.Offense));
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
        var directory = OS.GetEnvironment("RFH_CHARGED_CAPTURE_DIRECTORY");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name + ".png")).ShouldBe(Error.Ok);
        }
    }
}
