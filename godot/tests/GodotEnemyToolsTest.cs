using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.AI;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Admin;
using RollForHonor.Godot.UI.Hud;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks captured sandbox enemy settings and boss animation/impact timing in the native engine.</summary>
public sealed class GodotEnemyToolsTest : TestClass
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

    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren()
        .OfType<GameBootstrap>()
        .Single();

    /// <summary>Creates enemy presentation and sandbox checks.</summary>
    /// <param name="testScene">The native test host.</param>
    public GodotEnemyToolsTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>All four roles spawn; queued level and real equipment survive changes to the paused editor.</summary>
    /// <returns>Completes after native UI admission and physics-safe spawning.</returns>
    [Test]
    public async Task CapturesLevelAndEquipmentAndSpawnsEveryRole()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        try
        {
            Runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            arena._UnhandledKeyInput(new InputEventKey { PhysicalKeycode = Key.F2, Pressed = true });
            arena.IsInsideTree().ShouldBeTrue();
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Input(new InputEventKey { PhysicalKeycode = Key.F3, Pressed = true });
            var admin = hud.GetNode<AdminPanel>("Root/Design/Admin");
            var roles = admin.GetNode<OptionButton>("Panel/Tabs/World/Monster");
            roles.ItemCount.ShouldBe(4);
            roles.Select(0);
            roles.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            admin.GetNode<SpinBox>("Panel/Tabs/World/EnemyLevel").Value = 4;
            var rarity = admin.GetNode<OptionButton>("Panel/Tabs/World/EnemyRarity");
            rarity.Select(rarity.GetItemIndex((int)ItemRarity.Legendary));
            var weapon = admin.GetNode<OptionButton>("Panel/Tabs/World/EnemyWeapon");
            var helmet = admin.GetNode<OptionButton>("Panel/Tabs/World/EnemyHelmet");
            weapon.ItemCount.ShouldBeGreaterThan(1);
            helmet.ItemCount.ShouldBeGreaterThan(2);
            weapon.Select(1);
            helmet.Select(2);
            var baseId = weapon.GetItemMetadata(1).AsString();
            await Capture("enemy-spawn-uk.png");
            admin.GetNode<Button>("Panel/Tabs/World/Spawn").EmitSignal(Button.SignalName.Pressed);
            roles.Select(3);
            roles.EmitSignal(OptionButton.SignalName.ItemSelected, 3);
            weapon.Disabled.ShouldBeTrue();
            helmet.Disabled.ShouldBeTrue();
            await Frames(2);
            arena.AdminEnemies.Count.ShouldBe(0);
            hud._Input(new InputEventKey { PhysicalKeycode = Key.F3, Pressed = true });
            await Until(() => arena.AdminEnemies.Count == 1);
            var raider = arena.AdminEnemies[0];
            raider.Controls.ThinkingEnabled = false;
            raider.EncounterLevel.ShouldBe(4);
            var worn = Runtime.CombatState.ReadEquipment(raider.CombatantId).Loadout;
            worn.GetItem(EquipmentSlot.Weapon).Base.Id.ShouldBe(baseId);
            worn.GetItem(EquipmentSlot.Weapon).Rarity.ShouldBe(ItemRarity.Legendary);
            worn.GetItem(EquipmentSlot.Helmet).Rarity.ShouldBe(ItemRarity.Legendary);
            arena.QueueAdminEnemy("wand", 2).ShouldBeTrue();
            arena.QueueAdminEnemy("bow", 3, ItemRarity.Epic, helmetId: "none").ShouldBeTrue();
            arena.QueueAdminEnemy("boss", 5).ShouldBeTrue();
            arena.QueueAdminEnemy("invalid", 1).ShouldBeFalse();
            arena.QueueAdminEnemy("bow", 0).ShouldBeFalse();
            arena.QueueAdminEnemy("bow", 1, weaponId: baseId).ShouldBeFalse();
            await Until(() => arena.AdminEnemies.Count == 4);
            var boss = arena.AdminEnemies.Single(enemy => enemy.IsBoss);
            boss.EncounterLevel.ShouldBe(5);
            boss.GetNode<Node3D>("Visual/BossAttackVisual").ShouldNotBeNull();
            Runtime.CombatState.ReadEquipment(boss.CombatantId).Loadout.GetItem(EquipmentSlot.Weapon).ShouldBeNull();
            arena.DefeatedCount.ShouldBe(0);
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    /// <summary>The boss walks toward the player, holds position during windup and preserves that lock through a snapshot.</summary>
    /// <returns>Completes after native pursuit and attack preparation.</returns>
    [Test]
    public async Task BossPursuesAndStopsForTelegraphedAttacks()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        try
        {
            arena.QueueAdminEnemy("boss", 1).ShouldBeTrue();
            await Until(() => arena.AdminEnemies.Count == 1);
            var boss = arena.AdminEnemies[0];
            var controller = boss.GetRequiredComponent<BossController>();
            boss.Position = new(-15, 0.05f, 32);
            arena.Player.Position = boss.Position + new Vector3(0, 0, -12);
            controller.RestoreState(controller.CaptureState());
            var initialDistance = boss.GlobalPosition.DistanceTo(arena.Player.GlobalPosition);
            await Frames(15);
            boss.GlobalPosition.DistanceTo(arena.Player.GlobalPosition).ShouldBeLessThan(initialDistance - 0.2f);
            await Capture("boss-walking.png");
            await Until(() => arena.GetChildren().OfType<BossAreaDelivery>().Any());
            var motor = boss.GetRequiredComponent<RollForHonor.Godot.Gameplay.Movement.MovementMotor>();
            motor.IsBursting.ShouldBeFalse();
            var snapshot = controller.CaptureState();
            controller.RestoreState(snapshot);
            var windupPosition = boss.GlobalPosition;
            await Frames(5);
            new Vector2(boss.GlobalPosition.X - windupPosition.X, boss.GlobalPosition.Z - windupPosition.Z).Length().ShouldBeLessThan(0.01f);
            RunRules.Load().Boss.Health.ShouldBe(3000);
            await Capture("boss-autonomous-windup.png");
            var contacts = 0;
            boss.GetRequiredComponent<ProjectileAttack>().ContactCompleted += (_, _, _) => contacts++;
            await Until(() => motor.IsBursting);
            await Until(() => contacts > 0);
            contacts.ShouldBe(1);
            await Capture("boss-charge-contact.png");
            await Frames(15);
            contacts.ShouldBe(1);
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Rectangles fill outward and circles fill radially until a single contact at the captured impact time.</summary>
    /// <returns>Completes after checking both real delivery shapes and their visual windups.</returns>
    [Test]
    public async Task BossFillAndAnimationsTrackActualImpact()
    {
        var arena = GD.Load<PackedScene>("res://Arena/RoundArena.tscn").Instantiate<GreyboxArena>();
        Runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        await Until(() => arena.Enemies.Count > 0);
        foreach (var enemy in arena.Enemies)
        {
            enemy.Controls.ThinkingEnabled = false;
            enemy.CollisionLayer = enemy.CollisionMask = 0;
        }

        arena.QueueAdminEnemy("boss", 1).ShouldBeTrue();
        await Until(() => arena.AdminEnemies.Count == 1);
        var source = arena.AdminEnemies[0];
        source.GetRequiredComponent<BossController>().Configure(null, Runtime.CombatState, RunRules.Load().Boss);
        var launcher = source.GetRequiredComponent<ProjectileAttack>();
        var contacts = 0;
        launcher.ContactCompleted += (_, _, _) => contacts++;
        try
        {
            source.Position = new(-15, 0.05f, 32);
            foreach (var kind in new[] { 0, 1, 2 })
            {
                arena.Player.Position = source.Position + new Vector3(0, 0, -4);
                var definition = new AttackDefinition($"visual-boss-{kind}",
                    new(new(1, 20), 6, RollForHonor.Domain.Combat.Attacks.Models.NaturalOutcomeShiftRules.Standard,
                        [new(new(1, 4), 1, RollForHonor.Domain.Combat.Damage.Models.DamageType.Fire)], [],
                        RollForHonor.Domain.Combat.Attacks.Models.AttackTags.Area), TimeSpan.Zero, [],
                    new(AttackRepeatPolicy.OncePerTarget, AttackStopCondition.None, TimeSpan.FromSeconds(4)));
                BossAreaDelivery area = null;
                launcher.RequestAttack(arena.Player.AimPoint, definition, (attack, _) =>
                {
                    area = new BossAreaDelivery();
                    area.Configure(source, arena.Player, launcher, Runtime.CombatState, attack, kind, 1);
                    arena.AddChild(area);
                });
                area.SetPhysicsProcess(false);
                var before = contacts;
                area._PhysicsProcess(0.3);
                area.WindupProgress.ShouldBe(0.3f, 0.001f);
                var fill = area.GetNode<MeshInstance3D>("DangerBoundary/WindupFill");
                fill.Scale.Z.ShouldBe(0.3f, 0.001f);
                fill.Scale.X.ShouldBe(kind == 1 ? 0.3f : 1, 0.001f);
                contacts.ShouldBe(before);
                await Capture($"boss-{kind}-windup-early.png");
                area._PhysicsProcess(0.4);
                if (kind == 1)
                {
                    var bomb = area.GetNode<MeshInstance3D>("FallingRock");
                    bomb.Position.Y.ShouldBeGreaterThan(arena.Player.Position.Y + 1);
                }

                await Capture($"boss-{kind}-windup-late.png");
                area._PhysicsProcess(0.31);
                if (kind != 2)
                {
                    contacts.ShouldBe(before + 1);
                }
                else
                {
                    var start = source.GlobalPosition;
                    await Frames(10);
                    source.GlobalPosition.DistanceTo(start).ShouldBeGreaterThan(1);
                    area._PhysicsProcess(0.17);
                    contacts.ShouldBe(before + 1);
                }

                await Capture($"boss-{kind}-impact.png");
                if (GodotObject.IsInstanceValid(area) && !area.IsQueuedForDeletion())
                {
                    area.QueueFree();
                }

                await Frames(18);
            }
        }
        finally
        {
            arena.Free();
        }
    }

    private async Task Until(Func<bool> condition)
    {
        for (var index = 0; index < 120 && !condition(); index++)
        {
            await Frames(1);
        }

        condition().ShouldBeTrue();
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
        if (string.IsNullOrEmpty(directory) || DisplayServer.GetName() == "headless")
        {
            return;
        }

        await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, name)).ShouldBe(Error.Ok);
    }
}
