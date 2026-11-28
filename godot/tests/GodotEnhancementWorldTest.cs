using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Application.Items.Upgrades;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Items.Affixes.Services;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Arena;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Content.Items;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks world enhancement feedback and quality-dependent live status chances from actual captured equipment.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotEnhancementWorldTest(Node testScene) : TestClass(testScene)
{
    private GameBootstrap Runtime => TestScene.GetTree().Root.GetChildren().OfType<GameBootstrap>().Single();

    /// <summary>Every weapon reacts to enhancement thresholds in place, removes glow after evolution/reset and follows replacement equipment.</summary>
    /// <returns>Completes after native world rendering of unenhanced and enhanced weapons.</returns>
    [Test]
    public async Task EquippedWeaponGlowTracksLiveEnhancementAndReplacement()
    {
        foreach (var branch in new[] { "dexterity", "strength", "intelligence" })
        {
            var arena = Create(branch);
            try
            {
                await Frames(3);
                var owner = arena.Player.CombatantId;
                var state = Runtime.CombatState;
                var skills = arena.Player.GetRequiredComponent<WeaponSkills>();
                var original = state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.Weapon);
                var current = original;
                var factory = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default);
                foreach (var level in new[] { 0, 2, 3, 5, 7, 10, 0 })
                {
                    var next = factory.Create(original.Id, original.Base, original.Rarity, original.Affixes, original.GenerationLevel,
                        new(level, original.Progression.RarityMultiplier, original.Progression.Step));
                    state.TryEditOwnedItem(owner, current, next).ShouldBeTrue();
                    current = next;
                    skills._Process(0);
                    var visual = arena.Player.GetNode<Node3D>("Visual/EquippedWeapon");
                    var glow = visual.GetNodeOrNull<Node3D>("EnhancementGlow");
                    if (level < 3)
                    {
                        glow.ShouldBeNull();
                    }
                    else
                    {
                        glow.ShouldNotBeNull();
                        glow.GetNode<OmniLight3D>("Light").LightColor.ShouldBe(ItemPresentation.EnhancementGlow(level));
                        glow.GetChildren().OfType<MeshInstance3D>().Count().ShouldBe(3);
                        ((StandardMaterial3D)glow.GetChildren().OfType<MeshInstance3D>().First().MaterialOverride).NoDepthTest.ShouldBeFalse();
                    }

                    if (level is 3 or 10)
                    {
                        await Frames(2);
                        await Capture($"{branch}-plus{level}");
                    }
                }

                new EquipmentService(state).UnequipItem(owner, EquipmentSlot.Weapon);
                skills._Process(0);
                arena.Player.GetNode<Node3D>("Visual/EquippedWeapon").GetNodeOrNull<Node3D>("EnhancementGlow").ShouldBeNull();
            }
            finally
            {
                arena.Free();
            }
        }
    }

    /// <summary>Quality changes all status chances within the same rank and reaches the actual cadence-normalized combat inputs.</summary>
    [Test]
    public void StatusQualityChangesDisplayedAndEquippedApplicationChances()
    {
        var arena = Create("dexterity");
        try
        {
            var state = Runtime.CombatState;
            var owner = arena.Player.CombatantId;
            var weapon = state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.Weapon);
            var current = weapon;
            var factory = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default);
            foreach (var kind in Enum.GetValues<StatusEffectKind>())
            {
                var family = GameLootCatalog.Affixes.Single(value => value.GetProperty("effect").GetString() == kind.ToString().ToLowerInvariant());
                var definition = GameLootCatalog.ReadFamily(family);
                var rule = StatusEffectContent.Rules.Single(value => value.Kind == kind);
                foreach (var tier in definition.Tiers)
                {
                    var low = new AffixRoller().Roll("quality", definition, tier.Id, new RandomDiceRoller(new EndpointRandom(false)));
                    var high = new AffixRoller().Roll("quality", definition, tier.Id, new RandomDiceRoller(new EndpointRandom(true)));
                    high.Modifiers[0].Amount.ShouldBeGreaterThan(low.Modifiers[0].Amount);
                    low.Modifiers[0].Amount.ShouldBe(tier.Modifiers[0].Minimum);
                    high.Modifiers[0].Amount.ShouldBe(tier.Modifiers[0].Maximum);
                    high.Modifiers[1].ShouldBe(low.Modifiers[1]);
                    ItemInspectionTopics.FormatModifier(low, low.Modifiers[0], 0, true)
                        .ShouldNotBe(ItemInspectionTopics.FormatModifier(high, high.Modifiers[0], 0, true));
                    if (tier.Id != "T7")
                    {
                        continue;
                    }

                    foreach (var affix in new[] { low, high })
                    {
                        var next = factory.Create(weapon.Id, weapon.Base, ItemRarity.Uncommon, [affix], weapon.GenerationLevel);
                        state.TryEditOwnedItem(owner, current, next).ShouldBeTrue();
                        current = next;
                        state.GetStats(owner).Get(new(rule.Stats.Chance)).ShouldBe(affix.Modifiers[0].Amount);
                        var offense = state.Read(owner, owner).Source.Offense;
                        rule.Chance(offense, 1).ShouldBe(affix.Modifiers[0].Amount);
                        rule.Chance(offense, 4).ShouldBe(affix.Modifiers[0].Amount / 4);
                    }
                }
            }
        }
        finally
        {
            arena.Free();
        }
    }

    /// <summary>Live drops, paid evolution, displayed ilvl and crafting gates all consume the approved current item level.</summary>
    /// <returns>Completes after localized item-level cards and paid evolution are rendered.</returns>
    [Test]
    public async Task ItemLevelIsVisibleAndUnlocksHigherAffixRanks()
    {
        var arena = Create("dexterity");
        try
        {
            var state = Runtime.CombatState;
            var owner = arena.Player.CombatantId;
            var factory = new ItemFactory(ItemRuleContent.LoadRarityRules(), ItemStatRules.Default);
            var service = new ItemUpgradeService(state, ItemUpgradeContent.Rules, factory, new ItemUpgradeContent(),
                () => new RandomDiceRoller(new EndpointRandom(true)));
            state.SetInfiniteGold(owner, true);
            var original = state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.Weapon);
            var ready = factory.Create(original.Id, original.Base, ItemRarity.Common, progression: new(3));
            state.TryEditOwnedItem(owner, original, ready).ShouldBeTrue();
            ready.ItemLevel.ShouldBe(13);
            var evolve = service.Quote(owner, ready, ItemUpgradeOperation.Evolve);
            evolve.Result.ItemLevel.ShouldBe(20);
            service.Execute(evolve).ShouldBe(ItemUpgradeStatus.Applied);
            var add = service.Quote(owner, evolve.Result, ItemUpgradeOperation.AddAffix);
            service.Execute(add).ShouldBe(ItemUpgradeStatus.Applied);
            var rolled = add.Result;
            var chosen = rolled.Affixes.Single();
            var pool = new ItemUpgradeContent().GetAffixes(rolled).Single(value => value.FamilyId == chosen.FamilyId);
            pool.Tiers.Single(value => value.Id == chosen.TierId).RequiredItemLevel.ShouldBeLessThanOrEqualTo(20);
            pool.Tiers.Single(value => value.Id == chosen.TierId).RequiredItemLevel.ShouldBeGreaterThan(1);
            var hud = arena.GetNode<ArenaHud>("Presentation");
            hud.ToggleUpgrades();
            var window = hud.GetNode<ItemUpgradeWindow>("Root/Design/ItemUpgrades");
            window.SelectItem(rolled.Id);
            TranslationServer.SetLocale("uk");
            var card = new ItemDetailsPanel();
            hud.GetNode<Control>("Root/Design").AddChild(card);
            card.ShowItem(rolled, EquipmentSlot.Weapon, true, () => { });
            card.GetNode<RichTextLabel>("Card/Properties").GetParsedText().ShouldContain("Рівень предмета (ilvl): 20");
            await Frames(2);
            await Capture("item-level-uk");
            card.Free();
            foreach (var rarity in Enum.GetValues<ItemRarity>())
            {
                var item = GameLootCatalog.CreateItem("dexterity-weapon-travel", Guid.NewGuid().ToString(), rarity,
                    new RandomDiceRoller(new EndpointRandom(true)), occupancyPercent: 100);
                item.ItemLevel.ShouldBe(10 + 10 * (int)rarity);
                foreach (var affix in item.Affixes)
                {
                    var family = GameLootCatalog.Affixes.Single(value => value.GetProperty("id").GetString() == affix.DefinitionId);
                    var tier = family.GetProperty("tiers").EnumerateObject().Single(value => value.Value.GetProperty("tier_id").GetString() == affix.TierId).Value;
                    tier.GetProperty("min_ilvl").GetInt32().ShouldBeLessThanOrEqualTo(item.ItemLevel);
                }
            }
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
        foreach (var enemy in arena.Enemies)
        {
            enemy.Controls.ThinkingEnabled = false;
        }

        return arena;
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
        var directory = OS.GetEnvironment("RFH_WORLD_ENHANCEMENT_CAPTURE_DIRECTORY");
        if (!string.IsNullOrEmpty(directory))
        {
            await TestScene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            TestScene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory, name + ".png")).ShouldBe(Error.Ok);
        }
    }

    private sealed class EndpointRandom(bool maximum) : Random
    {
        /// <inheritdoc />
        public override long NextInt64(long minValue, long maxValue) => maximum ? maxValue - 1 : minValue;
    }
}
