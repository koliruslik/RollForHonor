namespace RollForHonor.Domain.Items.Models;

/// <summary>Captures enhancement and rarity-base scaling independently of rolled affixes.</summary>
public sealed record ItemProgression
{
    /// <summary>Gets the enhancement level within 0–10.</summary>
    public int Enhancement { get; }

    /// <summary>Gets the captured rarity multiplier relative to the original base.</summary>
    public decimal RarityMultiplier { get; }

    /// <summary>Gets the captured linear increase per enhancement level.</summary>
    public decimal Step { get; }

    /// <summary>Gets the total multiplier applied only to scalable base properties.</summary>
    public decimal Multiplier => RarityMultiplier * (1 + Step * Enhancement);

    /// <summary>Calculates current item level from the base generation, rarity step and captured enhancement.</summary>
    /// <param name="generation">The base generation, one through five.</param>
    /// <param name="rarity">The item's explicit capacity/rarity category.</param>
    /// <returns>The affix-gating level, from ten through one hundred.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The generation or rarity is invalid.</exception>
    public int ItemLevel(int generation, ItemRarity rarity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(generation, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(generation, 5);
        if (!Enum.IsDefined(rarity))
        {
            throw new ArgumentOutOfRangeException(nameof(rarity));
        }

        return 10 * generation + 10 * (int)rarity + Enhancement;
    }

    /// <summary>Captures progression without modifying the original base snapshot.</summary>
    /// <param name="enhancement">A level within 0–10.</param>
    /// <param name="rarityMultiplier">A positive rarity-base multiplier.</param>
    /// <param name="step">A nonnegative fractional enhancement step.</param>
    /// <exception cref="ArgumentOutOfRangeException">A progression value is invalid.</exception>
    public ItemProgression(int enhancement = 0, decimal rarityMultiplier = 1, decimal step = 0.05m)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(enhancement);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(enhancement, 10);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rarityMultiplier);
        ArgumentOutOfRangeException.ThrowIfNegative(step);
        Enhancement = enhancement;
        RarityMultiplier = rarityMultiplier;
        Step = step;
    }
}
