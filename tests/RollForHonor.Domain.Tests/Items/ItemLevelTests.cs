using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;

namespace RollForHonor.Domain.Tests.Items;

/// <summary>Checks the approved generation, rarity and enhancement item-level formula independently of equip requirements and source level.</summary>
public sealed class ItemLevelTests
{
    /// <summary>Each base generation and rarity step adds ten, and each enhancement adds one.</summary>
    /// <param name="generation">The base generation.</param>
    /// <param name="rarity">The capacity/rarity category.</param>
    /// <param name="enhancement">The captured enhancement.</param>
    /// <param name="expected">The expected current item level.</param>
    [Theory]
    [InlineData(1, ItemRarity.Common, 0, 10)]
    [InlineData(1, ItemRarity.Uncommon, 0, 20)]
    [InlineData(1, ItemRarity.Rare, 7, 37)]
    [InlineData(1, ItemRarity.Epic, 0, 40)]
    [InlineData(1, ItemRarity.Legendary, 10, 60)]
    [InlineData(2, ItemRarity.Epic, 0, 50)]
    [InlineData(5, ItemRarity.Legendary, 10, 100)]
    public void ItemLevelUsesBaseGenerationRarityAndEnhancement(int generation, ItemRarity rarity, int enhancement, int expected)
    {
        var basis = new ItemDefinition("base", "Base", generation: generation);
        var factory = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default);
        var item = factory.Create("item", basis, rarity, generationLevel: 70, progression: new(enhancement));
        Assert.Equal(expected, item.ItemLevel);
        Assert.Equal(70, item.GenerationLevel);
        Assert.Equal(0, item.Base.Requirements.Level);
    }
}
