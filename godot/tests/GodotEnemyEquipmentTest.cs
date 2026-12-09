using System;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Items;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks complete branch loadouts, released generation balance and level-aware live rewards.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotEnemyEquipmentTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Every level boundary selects the best legal generation for every slot, with independent ring identities and live affixes.</summary>
    [Test]
    public void CompleteLoadoutsFollowLevelAndBranchRequirements()
    {
        var dice = new RandomDiceRoller(new Random(51205));
        var affixes = 0;
        foreach (var branch in new[] { "sword", "bow", "wand" })
        {
            foreach (var level in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 50 })
            {
                foreach (var rarity in Enum.GetValues<ItemRarity>())
                {
                    var items = EnemyEquipmentCatalog.Create(branch, level, new CombatantId(Guid.NewGuid()), rarity, dice);
                    items.Count.ShouldBe(8);
                    items.Select(value => value.Slot).Distinct().Count().ShouldBe(8);
                    items.Select(value => value.Item.Id).Distinct().Count().ShouldBe(8);
                    var generation = Math.Clamp((level + 1) / 2, 1, 5);
                    foreach (var (_, item) in items)
                    {
                        item.Base.Generation.ShouldBe(generation);
                        item.Base.Requirements.Level.ShouldBeLessThanOrEqualTo(level);
                        item.Base.Requirements.Value.ShouldBe((generation - 1) * 3);
                        item.Rarity.ShouldBe(rarity);
                        affixes += item.Affixes.Count;
                    }

                    var offhand = items.Single(value => value.Slot == EquipmentSlot.OffHand).Item;
                    offhand.Base.Tags.ShouldContain(branch == "bow" ? "quiver" : branch == "sword" ? "shield" : "focus");
                }
            }
        }

        affixes.ShouldBeGreaterThan(0);
        ItemPresentation.CompactModifier(new(new(StatType.HealthRecovery), StatOperation.Flat, 1))
            .ShouldContain(L.Text("Health recovery"));
        ItemPresentation.CompactModifier(new(new(StatType.ManaRecovery), StatOperation.Flat, 1))
            .ShouldContain(L.Text("Mana recovery"));
    }

    /// <summary>Defence grows across generations, preserves branch identity and stays below one thousand per strongest implicit defence item.</summary>
    [Test]
    public void ReleasedDefenceAndRewardsRemainBoundedAndLevelGated()
    {
        var dice = new RandomDiceRoller(new Random(51206));
        foreach (var branch in new[] { "strength", "dexterity", "intelligence" })
        {
            decimal previous = 0;
            foreach (var family in new[] { "travel", "field", "watch", "garrison", "fortress" })
            {
                var item = GameLootCatalog.CreateItem($"{branch}-body-{family}", "defence", ItemRarity.Legendary, dice, occupancyPercent: 0);
                var total = ItemBaseScaling.Modifiers(item).Sum(value => value.Amount);
                total.ShouldBeGreaterThan(previous);
                previous = total;
                var enhanced = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default).Create(item.Id,
                    item.Base, item.Rarity, progression: new(10, ItemUpgradeContent.Rules.RarityMultiplier(item.Rarity)));
                foreach (var modifier in ItemBaseScaling.Modifiers(enhanced))
                {
                    modifier.Amount.ShouldBeLessThan(1000);
                }
            }
        }

        var upper = 0;
        for (var index = 0; index < 150; index++)
        {
            var low = GameLootCatalog.Roll("sentinel", new CombatantId(Guid.NewGuid()), dice, 0, lootMultiplier: 3, equipmentLevel: 2);
            low.Item.Base.Generation.ShouldBe(1);
            var high = GameLootCatalog.Roll("sentinel", new CombatantId(Guid.NewGuid()), dice, 0, lootMultiplier: 3, equipmentLevel: 9);
            high.Item.Base.Requirements.Level.ShouldBeLessThanOrEqualTo(9);
            upper += high.Item.Base.Generation == 5 ? 1 : 0;
        }

        upper.ShouldBeGreaterThan(0);
    }

    /// <summary>Real administrative enemies equip their entire high-level set through canonical services and start at full health.</summary>
    /// <returns>Completes after native physics admits the configured enemies.</returns>
    [Test]
    public async Task SpawnedEnemiesUseCanonicalHigherGenerationEquipment()
    {
        var runtime = TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();
        var arena = GD.Load<PackedScene>("res://Arena/RunArena.tscn").Instantiate<GreyboxArena>();
        arena.SpawnSeed = 51207;
        runtime.AddChild(arena);
        arena.SelectStarterWeapon("dexterity-weapon-travel");
        arena.Player.Controls.HardwareInput = false;
        try
        {
            foreach (var enemy in arena.Enemies)
            {
                enemy.Controls.ThinkingEnabled = false;
            }

            foreach (var branch in new[] { "sword", "bow", "wand" })
            {
                arena.QueueAdminEnemy(branch, 9, ItemRarity.Legendary).ShouldBeTrue();
            }

            for (var frame = 0; frame < 8; frame++)
            {
                await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            arena.AdminEnemies.Count.ShouldBe(3);
            foreach (var enemy in arena.AdminEnemies)
            {
                enemy.Controls.ThinkingEnabled = false;
                var read = runtime.CombatState.ReadEquipment(enemy.CombatantId);
                read.Loadout.Slots.Count.ShouldBe(8);
                read.Loadout.Slots.Values.All(item => item.Base.Generation == 5).ShouldBeTrue();
                var actor = runtime.CombatState.Read(enemy.CombatantId, enemy.CombatantId).Source;
                actor.Health.ShouldBe(actor.MaxHealth);
                runtime.CombatState.GetStats(enemy.CombatantId).Get(new(StatType.CharacterLevel)).ShouldBe(9);
            }

            var directory = OS.GetEnvironment("RFH_ENEMY_EQUIPMENT_CAPTURE_DIRECTORY");
            if (!string.IsNullOrEmpty(directory) && DisplayServer.GetName() != "headless")
            {
                var layer = new CanvasLayer { Layer = 100 };
                TestScene.AddChild(layer);
                var host = new Control { Theme = HonorTheme.Create() };
                layer.AddChild(host);
                try
                {
                    var design = UiLayout.Design(host);
                    UiLayout.Place(design, new ColorRect { Color = new("101b23"), MouseFilter = Control.MouseFilterEnum.Ignore }, new Rect2(0, 0, 1920, 1080));
                    for (var index = 0; index < arena.AdminEnemies.Count; index++)
                    {
                        var enemy = arena.AdminEnemies[index];
                        var item = runtime.CombatState.ReadEquipment(enemy.CombatantId).Loadout.GetItem(EquipmentSlot.BodyArmor);
                        UiLayout.Place(design, UiLayout.Text(L.Text(enemy.MonsterName), 26, HonorTheme.Brass, true), new Rect2(180 + index * 570, 25, 400, 42));
                        var card = UiLayout.Place(design, new ItemDetailsPanel(), new Rect2(180 + index * 570, 90, 400, 700));
                        card.ShowComparison(item, EquipmentSlot.BodyArmor);
                        card.SetDetailed(true);
                    }

                    await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                    await TestScene.ToSignal(TestScene.GetTree(), SceneTree.SignalName.ProcessFrame);
                    await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    TestScene.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(directory, "generation-five-enemy-armor.png")).ShouldBe(Error.Ok);
                }
                finally
                {
                    layer.Free();
                }
            }

            arena.QueueAdminEnemy("bow", 1, weaponId: "dexterity-weapon-fortress").ShouldBeFalse();
            arena.QueueAdminEnemy("bow", 9, helmetId: "strength-helmet-fortress").ShouldBeFalse();
        }
        finally
        {
            arena.Free();
        }
    }
}
