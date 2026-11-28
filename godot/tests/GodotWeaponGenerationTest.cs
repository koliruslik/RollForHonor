using System;
using System.Linq;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Content.Items;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Infrastructure.Dice;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks prepared weapon dice, legendary/epic mean parity and unreleased generation gates.</summary>
/// <param name="testScene">The native engine test host.</param>
public sealed class GodotWeaponGenerationTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Each generation adds a die while mean normalization preserves adjacent Legendary/Epic equality without enabling drops.</summary>
    [Test]
    public void PreparedGenerationsPreserveRarityOverlapAndStayUnavailable()
    {
        var factory = new ItemFactory(ItemRuleContent.LoadRarityRules(), ItemStatRules.Default);
        foreach (var branch in new[] { (Id: "dexterity", Skill: "bow", Sides: 6), (Id: "strength", Skill: "sword", Sides: 8), (Id: "intelligence", Skill: "wand", Sides: 10) })
        {
            var entries = GameLootCatalog.Bases
                .Where(value => value.TryGetProperty("generation", out _) && value.GetProperty("id").GetString().StartsWith(branch.Id + "-weapon-", StringComparison.Ordinal))
                .OrderBy(value => value.GetProperty("generation").GetInt32())
                .ToArray();
            entries.Length.ShouldBe(5);
            for (var index = 0; index < entries.Length; index++)
            {
                var basis = GameLootCatalog.ReadBase(entries[index]);
                var damage = basis.Weapon.Damage.Single();
                damage.Dice.Count.ShouldBe(index + 1);
                damage.Dice.Sides.ShouldBe(branch.Sides);
                if (index == 0)
                {
                    damage.Multiplier.ShouldBe(1);
                }
                else
                {
                    entries[index].GetProperty("released").GetBoolean().ShouldBeFalse();
                    entries[index].GetProperty("loot_enabled").GetBoolean().ShouldBeFalse();
                    Should.Throw<InvalidOperationException>(() => GameLootCatalog.CreateItem(basis.Id, "blocked", ItemRarity.Epic, new RandomDiceRoller()));
                }

                if (index == 0)
                {
                    continue;
                }

                foreach (var enhancement in Enumerable.Range(0, 11))
                {
                    var previous = factory.Create("previous", GameLootCatalog.ReadBase(entries[index - 1]), ItemRarity.Legendary,
                        progression: new(enhancement, ItemUpgradeContent.Rules.RarityMultiplier(ItemRarity.Legendary)));
                    var next = factory.Create("next", basis, ItemRarity.Epic,
                        progression: new(enhancement, ItemUpgradeContent.Rules.RarityMultiplier(ItemRarity.Epic)));
                    previous.Affixes.ShouldBeEmpty();
                    next.Affixes.ShouldBeEmpty();
                    previous.ItemLevel.ShouldBe(next.ItemLevel);
                    Math.Abs(Mean(previous) - Mean(next)).ShouldBeLessThan(0.000001m);
                    ItemBaseScaling.WeaponDamage(previous).Single().ShouldBe(ItemBaseScaling.WeaponDamage(next).Single());
                    var attack = WeaponSkillCatalog.Get(branch.Skill).CreateAttack(next, 1, false);
                    attack.Attack.Damage.Single().Dice.ShouldBe(ItemBaseScaling.WeaponDamage(next).Single().Dice);
                    attack.Attack.Damage.Single().Multiplier.ShouldBe(1);
                    attack.Attack.Damage.Single().Multiplier.ShouldBe(ItemBaseScaling.WeaponDamage(next).Single().Multiplier);
                }
            }
        }
    }

    /// <summary>Matched gear retains bow/sword/wand hit-power and speed ordering across all prepared generations and rarity caps.</summary>
    [Test]
    public void WeaponRolesKeepTheirDamageAndSpeedOrder()
    {
        var factory = new ItemFactory(ItemRuleContent.LoadRarityRules(), ItemStatRules.Default);
        foreach (var generation in Enumerable.Range(1, 5))
        {
            foreach (var rarity in Enum.GetValues<ItemRarity>())
            {
                foreach (var plus in Enumerable.Range(0, ItemUpgradeContent.Rules.EnhancementLimit(rarity) + 1))
                {
                    var items = new[] { "dexterity", "strength", "intelligence" }
                        .Select(branch => GameLootCatalog.Bases.Single(value => value.TryGetProperty("generation", out var current)
                            && current.GetInt32() == generation && value.GetProperty("id").GetString().StartsWith(branch + "-weapon-", StringComparison.Ordinal)))
                        .Select(entry => factory.Create(Guid.NewGuid().ToString(), GameLootCatalog.ReadBase(entry), rarity,
                            progression: new(plus, ItemUpgradeContent.Rules.RarityMultiplier(rarity))))
                        .ToArray();
                    Mean(items[0]).ShouldBeLessThan(Mean(items[1]));
                    Mean(items[1]).ShouldBeLessThan(Mean(items[2]));
                    items.Select(item => item.Base.Weapon.AttacksPerSecond).ShouldBe(new decimal[] { 4, 3, 1 });
                    items.SelectMany(ItemBaseScaling.WeaponDamage).All(part => part.Multiplier == 1).ShouldBeTrue();
                }
            }
        }
    }

    private static decimal Mean(ItemInstance item) => ItemBaseScaling.WeaponDamage(item)
        .Sum(part => (part.Dice.Count * (part.Dice.Sides + 1) / 2m + part.FlatDamage) * part.Multiplier);
}
