using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Rewards;

namespace RollForHonor.Domain.Tests.Rewards;

/// <summary>Checks absolute rarity probabilities, saturation and independence from empty-outcome weights.</summary>
public sealed class LootChanceMultiplierTests
{
    /// <summary>A hundred-percent relative bonus doubles 0.1% to 0.2%, retaining other equipment chances.</summary>
    [Fact]
    public void RelativeBonusDoublesTheActualLegendaryChance()
    {
        var basis = new LootGroupDefinition("equipment", new(1, 1000),
            [new(1, LootOutcome.Nothing()), new(551, LootOutcome.EquipmentEntry("pool", ItemRarity.Common)),
                new(1000, LootOutcome.EquipmentEntry("pool", ItemRarity.Legendary))]);
        var result = LootChanceMultiplierPolicy.Apply(basis, boostedRarity: ItemRarity.Legendary, rarityMultiplier: 2);

        Assert.Equal(0.002m, Chance(result, ItemRarity.Legendary));
        Assert.Equal(0.449m, Chance(result, ItemRarity.Common));
        Assert.Equal(0.549m, Chance(result, null));
    }

    /// <summary>Zero and very large bonuses produce complete, gap-free distributions without negative chances.</summary>
    /// <param name="multiplier">The equipment occurrence multiplier.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(100)]
    public void SaturationAndRoundingPreserveTotalProbability(int multiplier)
    {
        var basis = new LootGroupDefinition("equipment", new(1, 1000),
            [new(1, LootOutcome.Nothing()), new(551, LootOutcome.EquipmentEntry("pool", ItemRarity.Common)),
                new(1000, LootOutcome.EquipmentEntry("pool", ItemRarity.Legendary))]);
        var result = LootChanceMultiplierPolicy.Apply(basis, multiplier);

        Assert.Equal(1m, Chance(result, null) + Chance(result, ItemRarity.Common) + Chance(result, ItemRarity.Legendary));
        Assert.Equal(1, result.Bands[0].MinimumRoll);
        Assert.NotNull(result.Select(1_000_000));
        Assert.True(Chance(result, null) >= 0);
    }

    private static decimal Chance(LootGroupDefinition group, ItemRarity? rarity) => group.Bands
        .Select((band, index) => (band.Outcome.Rarity, Size: (index + 1 < group.Bands.Count
            ? group.Bands[index + 1].MinimumRoll : group.Dice.Sides + 1) - band.MinimumRoll))
        .Where(entry => entry.Rarity == rarity)
        .Sum(entry => (decimal)entry.Size / group.Dice.Sides);
}
