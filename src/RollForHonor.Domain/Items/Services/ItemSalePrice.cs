using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Domain.Items.Services;

/// <summary>Prices a captured item from rarity, base generation and enhancement without randomness.</summary>
public static class ItemSalePrice
{
    /// <summary>Calculates the initial sale value: rarity base × generation × (1 + enhancement / 10), rounded upward.</summary>
    /// <param name="item">The immutable item being valued.</param>
    /// <returns>A positive gold amount; rarity bases are 5, 10, 20, 40 and 80.</returns>
    /// <exception cref="ArgumentNullException">The item is null.</exception>
    public static long Calculate(ItemInstance item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var basis = 5L << (int)item.Rarity;
        return (basis * item.Base.Generation * (10 + item.Progression.Enhancement) + 9) / 10;
    }
}
