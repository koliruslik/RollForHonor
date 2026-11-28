using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;

namespace RollForHonor.Domain.Tests.Items;

/// <summary>Checks actual integer weapon formulas, monotonic progression and retained captured-multiplier compatibility.</summary>
public sealed class DiceWeaponProgressionTests
{
    /// <summary>Legendary weapons roll the advertised integer dice and flat bonus without a hidden base multiplier.</summary>
    /// <param name="sides">The weapon's die size.</param>
    /// <param name="enhancement">The captured enhancement.</param>
    /// <param name="count">Expected actual dice count.</param>
    /// <param name="flat">Expected actual flat bonus.</param>
    [Theory]
    [InlineData(6, 0, 4, 5)]
    [InlineData(8, 0, 4, 4)]
    [InlineData(10, 0, 3, 8)]
    [InlineData(6, 10, 7, 4)]
    [InlineData(8, 10, 6, 6)]
    [InlineData(10, 10, 6, 4)]
    public void LegendaryFormulaUsesActualDice(int sides, int enhancement, int count, int flat)
    {
        var damage = ItemBaseScaling.WeaponDamage(Item(sides, 1, ItemRarity.Legendary, enhancement)).Single();
        Assert.Equal(count, damage.Dice.Count);
        Assert.Equal(sides, damage.Dice.Sides);
        Assert.Equal(flat, damage.FlatDamage);
        Assert.Equal(1, damage.Multiplier);
    }

    /// <summary>Dice count and mean never decrease, and evolution at its gate preserves the same complete formula.</summary>
    [Fact]
    public void ProgressionIsMonotonicAndEvolutionPreservesFormula()
    {
        foreach (var sides in new[] { 6, 8, 10 })
        {
            foreach (var generation in Enumerable.Range(1, 5))
            {
                foreach (var rarity in Enum.GetValues<ItemRarity>())
                {
                    DamageComponent? previous = null;
                    var cap = ItemUpgradeRules.Default.EnhancementLimit(rarity);
                    for (var plus = 0; plus <= cap; plus++)
                    {
                        var current = ItemBaseScaling.WeaponDamage(Item(sides, generation, rarity, plus)).Single();
                        Assert.Equal(1, current.Multiplier);
                        if (previous is not null)
                        {
                            Assert.True(current.Dice.Count >= previous.Dice.Count);
                            Assert.True(Mean(current) >= Mean(previous));
                        }

                        previous = current;
                    }

                    if (rarity != ItemRarity.Legendary)
                    {
                        var evolved = ItemBaseScaling.WeaponDamage(Item(sides, generation, rarity + 1, 0)).Single();
                        Assert.Equal(previous, evolved);
                    }
                }
            }
        }
    }

    /// <summary>Omitted opt-in keeps authored multiplier behavior and unsupported integer-progression inputs fail explicitly.</summary>
    [Fact]
    public void ExplicitOptInPreservesLegacyAndValidatesPositiveBudgets()
    {
        var part = new DamageComponent(new(1, 6), 3, DamageType.Piercing);
        var factory = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default);
        var basis = new ItemDefinition("legacy", "Legacy", weapon: new(4, 0, [part]));
        var legacy = factory.Create("item", basis, ItemRarity.Common, progression: new(3));
        var damage = ItemBaseScaling.WeaponDamage(legacy).Single();
        Assert.Equal(part.Dice, damage.Dice);
        Assert.Equal(part.FlatDamage, damage.FlatDamage);
        Assert.Equal(1.15m, damage.Multiplier);
        Assert.Throws<ArgumentException>(() => new WeaponProperties(4, 0, [new(new(1, 6), -1, DamageType.Piercing)], true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WeaponProperties(4, 0, [new(new(1, 6), 3, DamageType.Piercing, 0)], true));
    }

    private static ItemInstance Item(int sides, int generation, ItemRarity rarity, int enhancement)
    {
        var dieMean = (sides + 1) / 2m;
        var normalization = (decimal)Math.Pow(1.5, generation - 1) * (dieMean + 3) / (generation * dieMean + 3);
        var basis = new ItemDefinition("base", "Base", weapon: new(4, 0,
            [new(new(generation, sides), 3, DamageType.Piercing, normalization)], true), generation: generation);
        return new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default).Create("item", basis, rarity,
            progression: new(enhancement, ItemUpgradeRules.Default.RarityMultiplier(rarity)));
    }

    private static decimal Mean(DamageComponent damage) => damage.Dice.Count * (damage.Dice.Sides + 1) / 2m + damage.FlatDamage;
}
