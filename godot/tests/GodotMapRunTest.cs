using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Gameplay.Actors;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Hud;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Exercises full wave-map progression, retained player ownership and boss composition in native physics.</summary>
public sealed class GodotMapRunTest : TestClass
{
    /// <summary>Creates run checks in the native test host.</summary>
    /// <param name="testScene">The active native test scene.</param>
    public GodotMapRunTest(Node testScene) : base(testScene)
    {
    }

    /// <summary>Five maps each require ten waves; defeating the unequipped boss admits another map without resetting the player.</summary>
    /// <returns>Completes after every wave and each queued map transition has run in native physics.</returns>
    [Test]
    [Timeout(120_000)]
    public async Task FullRouteRetainsPlayerAndContinuesAfterBoss()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 946;
        arena.AutoGoldPickupEnabled = false;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel").ShouldBeTrue();
        arena.Player.Controls.HardwareInput = false;
        var player = arena.Player.CombatantId;
        var starter = runtime.CombatState.ReadEquipment(player).Loadout.GetItem(RollForHonor.Domain.Items.Equipment.Models.EquipmentSlot.Weapon);
        runtime.CombatState.AddAdminGold(player, 123);

        try
        {
            runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
            await Until(() => arena.Enemies.Count > 0);
            for (var depth = 1; depth <= 5; depth++)
            {
                arena.MapDepth.ShouldBe(depth);
                for (var wave = 1; wave <= 10; wave++)
                {
                    arena.WaveNumber.ShouldBe(wave, $"Map {depth}, enemies {arena.Enemies.Count}, defeated {arena.DefeatedCount}, clock {runtime.GameTime}");
                    arena.Enemies.Count.ShouldBeOneOf(5, 10);
                    if (depth == 1 && wave == 1)
                    {
                        foreach (var enemy in arena.Enemies)
                        {
                            enemy.Controls.ThinkingEnabled = false;
                            runtime.CombatState.ReadEquipment(enemy.CombatantId).Loadout.Slots.Count.ShouldBe(8);
                            var stats = runtime.CombatState.GetStats(enemy.CombatantId);
                            if (enemy.Controls.WeaponBranch == "bow")
                            {
                                stats.Get(new(StatType.Evasion)).ShouldBeGreaterThan(30);
                            }
                            else
                            {
                                stats.Get(new(StatType.Armor)).ShouldBeGreaterThan(0);
                            }
                        }

                        await Capture("first-wave.png");
                    }

                    foreach (var enemy in arena.Enemies)
                    {
                        enemy.Controls.ThinkingEnabled = false;
                        var current = runtime.CombatState.Read(enemy.CombatantId, enemy.CombatantId).Source;
                        runtime.CombatState.UpdateCombatant(new(enemy.CombatantId, 0, current.MaxHealth, current.Armor,
                            current.Evasion, current.Resistances, current.Effects, current.Offense));
                    }

                    await Frames(2);
                    if (wave < 10)
                    {
                        arena.RoundComplete.ShouldBeFalse();
                        for (var frame = 0; frame < 6 && arena.NextWaveDelay <= TimeSpan.Zero; frame++)
                        {
                            await Frames(1);
                        }

                        arena.GetTree().Paused.ShouldBeFalse();
                        arena.NextWaveDelay.TotalSeconds.ShouldBeInRange(0.001, 8.01);
                        runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.2);
                        await Frames(2);
                        for (var frame = 0; frame < 12 && arena.WaveNumber == wave; frame++)
                        {
                            await Frames(1);
                        }
                    }
                }

                arena.RoundComplete.ShouldBeTrue();
                arena.MapChoiceCount.ShouldBe(depth == 5 ? 1 : 2);
                arena.GetNode<ArenaHud>("Presentation")._Process(0);
                var route = arena.GetNode<RunRouteWindow>("Presentation/Root/Design/RunRoute");
                route.Visible.ShouldBeFalse();
                arena.GetNode<Button>("Presentation/Root/Design/FinishMap").EmitSignal(Button.SignalName.Pressed);
                route.Visible.ShouldBeTrue();
                arena.GetTree().Paused.ShouldBeTrue();
                var next = arena.Journey.Nodes.First(node => node.Depth == depth + 1);
                route.GetNode<Button>($"RouteGraph/Node{next.Id}").EmitSignal(Button.SignalName.Pressed);
                arena.MapDepth.ShouldBe(depth);
                await Capture($"map-{depth}-choices.png");
                var capturedGold = arena.GoldDrops.First().Reward;
                route.GetNode<Button>("MapDetails/EnterMap").EmitSignal(Button.SignalName.Pressed);
                route.Visible.ShouldBeFalse();
                arena.GetTree().Paused.ShouldBeFalse();
                arena.ChooseNextMap(0).ShouldBeFalse();
                await Until(() => arena.MapDepth == depth + 1);
                arena.WaveNumber.ShouldBe(0);
                arena.NextWaveDelay.TotalSeconds.ShouldBeInRange(4, 5);
                runtime._Process(arena.NextWaveDelay.TotalSeconds + 0.1);
                await Until(() => arena.WaveNumber == 1 && arena.Enemies.Count > 0);
                arena.Player.CombatantId.ShouldBe(player);
                runtime.CombatState.ReadEquipment(player).Loadout.GetItem(RollForHonor.Domain.Items.Equipment.Models.EquipmentSlot.Weapon).ShouldBeSameAs(starter);
                runtime.CombatState.ReadGoldWallet(player).Balance.ShouldBe(123);
                arena.GoldDrops.Any(drop => ReferenceEquals(drop.Reward, capturedGold)).ShouldBeTrue();
                arena.GoldDrops.All(drop => !drop.Visible).ShouldBeTrue();
            }

            arena.MapDepth.ShouldBe(6);
            arena.Enemies.Count.ShouldBe(1);
            var boss = arena.Enemies.Single();
            boss.IsBoss.ShouldBeTrue();
            runtime.CombatState.ReadEquipment(boss.CombatantId).OwnedItems.Count.ShouldBe(0);
            await Capture("final-boss.png");
            boss.SetPhysicsProcess(false);
            var cachedItem = arena.Drops.First();
            var cachedGold = arena.GoldDrops.First();
            arena.Player.Position = RunMapBuilder.LootCachePosition;
            arena.PickUpItem(cachedItem.Item.Id).ShouldBeTrue();
            runtime.CombatState.ReadEquipment(player).OwnedItems[cachedItem.Item.Id].ShouldBeSameAs(cachedItem.Item);
            arena.PickUpGold(cachedGold.LootId).ShouldBeTrue();
            runtime.CombatState.ReadGoldWallet(player).Balance.ShouldBe(123 + cachedGold.Reward.Amount);
            var dropsBeforeBoss = arena.Drops.Count;
            var goldBeforeBoss = arena.GoldDrops.Count;
            var bossState = runtime.CombatState.Read(boss.CombatantId, boss.CombatantId).Source;
            bossState.MaxHealth.ShouldBe(arena.Journey.Rules.Boss.Health);
            runtime.CombatState.UpdateCombatant(new(boss.CombatantId, 0, bossState.MaxHealth, bossState.Armor,
                bossState.Evasion, bossState.Resistances, bossState.Effects, bossState.Offense));
            await Frames(2);
            arena.RunComplete.ShouldBeTrue();
            arena.Drops.Count.ShouldBe(dropsBeforeBoss + arena.Journey.Rules.Boss.EquipmentRolls);
            arena.GoldDrops.Count.ShouldBe(goldBeforeBoss + 1);
            arena.Drops.Select(drop => drop.Item.Id).Distinct().Count().ShouldBe(arena.Drops.Count);
            var bossGold = arena.GoldDrops.Single(drop => drop.Reward.SourceId == boss.CombatantId);
            bossGold.Reward.Amount.ShouldBe((long)decimal.Ceiling(arena.Journey.Rules.Boss.Gold * boss.GoldFactor));
            arena.MapChoiceCount.ShouldBe(2);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud._Process(0);
            hud.GetNode<Button>("Root/Design/FinishMap").EmitSignal(BaseButton.SignalName.Pressed);
            var bossRoute = hud.GetNode<RunRouteWindow>("Root/Design/RunRoute");
            bossRoute.Visible.ShouldBeTrue();
            var nextMap = arena.Journey.Nodes.Last(node => node.Depth == 7);
            bossRoute.GetNode<RunRouteCanvas>("RouteGraph").GetNode<Button>($"Node{nextMap.Id}").EmitSignal(BaseButton.SignalName.Pressed);
            bossRoute.GetNode<Button>("MapDetails/EnterMap").Disabled.ShouldBeFalse();
            await Capture("after-boss-route.png");
            bossRoute.GetNode<Button>("MapDetails/EnterMap").EmitSignal(BaseButton.SignalName.Pressed);
            await Until(() => arena.MapDepth == 7);
            arena.RunComplete.ShouldBeFalse();
            arena.Journey.IsBoss.ShouldBeFalse();
            arena.Player.CombatantId.ShouldBe(player);
            var continuedSave = RollForHonor.Infrastructure.Persistence.SnapshotJson.Restore<RollForHonor.Godot.Gameplay.Persistence.RunSave>(
                RollForHonor.Infrastructure.Persistence.SnapshotJson.Capture(arena.CaptureRun()));
            RollForHonor.Godot.Gameplay.Persistence.RunSaveFiles.Validate(continuedSave);
            continuedSave.Journey.Nodes.Any(node => node.Depth == 12 && node.Map.Theme == "boss").ShouldBeTrue();
        }
        finally
        {
            TestScene.GetTree().Paused = false;
            arena.Free();
        }
    }

    /// <summary>Offsets apply to the preceding enemy level and accept values beyond one in either direction.</summary>
    [Test]
    public void EnemyLevelOffsetsUseCurrentEnemyLevel()
    {
        var journey = new RunJourney();
        var before = journey.EnemyLevel;
        journey.OfferChoices();
        var offset = journey.Choices[0].LevelOffset;
        journey.Choose(0);
        journey.EnemyLevel.ShouldBe(Math.Max(1, before + offset));
        journey.Choices.Length.ShouldBe(0);
        journey.Depth.ShouldBe(2);
    }

    /// <summary>An archer remembers a seen position, pursues behind cover and spends a real secondary for movement.</summary>
    /// <returns>Completes after native perception, pursuit movement and memory expiry.</returns>
    [Test]
    public async Task ArcherPursuesBehindCoverAndUsesMovementSkill()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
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
                enemy.Position += Vector3.Right * 20;
            }

            var archer = arena.Enemies.First(enemy => enemy.Controls.WeaponBranch == "bow");
            archer.Position = new(-26, 0.05f, 19);
            arena.Player.Position = new(-26, 0.05f, 25);
            archer.Controls.ThinkingEnabled = true;
            await Frames(200);
            archer.Controls.HasVisibleTarget.ShouldBeTrue();
            arena.Player.Position = new(-18, 0.05f, 18);
            await Frames(4);
            archer.Controls.HasVisibleTarget.ShouldBeFalse();
            archer.Controls.IsPursuingMemory.ShouldBeTrue();
            var from = archer.Position;
            await Frames(35);
            archer.Position.DistanceTo(from).ShouldBeGreaterThan(0.5f);
            archer.GetRequiredComponent<ProjectileAttack>().LatestAttack(WeaponSkills.SecondaryKey).ShouldNotBeNull();
            arena.Player.Position = new(80, 0.05f, 80);
            await Frames(270);
            archer.Controls.IsPursuingMemory.ShouldBeFalse();
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Boss circles wait for their telegraph and resolve through normal contacts at most once.</summary>
    /// <returns>Completes after a real telegraph and impact window.</returns>
    [Test]
    public async Task BossCircleHasARealWindupAndCapturedTargetArea()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena.tscn").Instantiate<GreyboxArena>();
        runtime.AddChild(arena);
        arena.Player.Controls.HardwareInput = false;
        arena.Opponent.Controls.ThinkingEnabled = false;
        var contacts = 0;
        var launcher = arena.Opponent.GetRequiredComponent<ProjectileAttack>();
        launcher.ContactCompleted += (_, _, _) => contacts++;
        var definition = new RollForHonor.Application.Combat.Models.AttackDefinition("boss-test",
            new(new(1, 20), 6, RollForHonor.Domain.Combat.Attacks.Models.NaturalOutcomeShiftRules.Standard,
                [new(new(1, 8), 1, RollForHonor.Domain.Combat.Damage.Models.DamageType.Fire)], [], RollForHonor.Domain.Combat.Attacks.Models.AttackTags.Area),
            TimeSpan.Zero, [], new(RollForHonor.Application.Combat.Models.AttackRepeatPolicy.OncePerTarget,
                RollForHonor.Application.Combat.Models.AttackStopCondition.None, TimeSpan.FromSeconds(3)));
        try
        {
            launcher.RequestAttack(arena.Player.AimPoint, definition, (attack, _) =>
            {
                var area = new BossAreaDelivery();
                area.Configure(arena.Opponent, arena.Player, launcher, runtime.CombatState, attack, 1, 0.5);
                arena.AddChild(area);
            });
            await Frames(10);
            contacts.ShouldBe(0);
            await Capture("boss-circle.png");
            arena.Player.Position += Vector3.Right * 8;
            await Frames(30);
            contacts.ShouldBe(0);
            arena.GetChildren().OfType<BossAreaDelivery>().Any().ShouldBeFalse();
            arena.Player.Position = arena.Opponent.Position + Vector3.Forward * 3;
            launcher.RequestAttack(arena.Player.AimPoint, definition, (attack, _) =>
            {
                var area = new BossAreaDelivery();
                area.Configure(arena.Opponent, arena.Player, launcher, runtime.CombatState, attack, 1, 0.2);
                arena.AddChild(area);
            });
            await Frames(25);
            contacts.ShouldBe(1);
            await Frames(10);
            contacts.ShouldBe(1);
        }
        finally
        {
            arena.Free();
        }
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

    private async Task Until(Func<bool> condition)
    {
        for (var frame = 0; frame < 180 && !condition(); frame++)
        {
            await Frames(1);
        }

        condition().ShouldBeTrue("The expected native run transition did not complete.");
    }
}
