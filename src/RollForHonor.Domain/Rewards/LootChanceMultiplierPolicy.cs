using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Domain.Rewards;

/// <summary>Applies relative equipment and rarity chance multipliers, taking additional probability from the empty outcome.</summary>
public static class LootChanceMultiplierPolicy
{
    /// <summary>Rebuilds a single-die equipment table after Luck without treating chance increases as percentage points.</summary>
    /// <param name="basis">An equipment table containing only empty or rarity outcomes.</param>
    /// <param name="equipmentMultiplier">Nonnegative multiplier for every equipment outcome.</param>
    /// <param name="boostedRarity">Optional rarity receiving an additional independent multiplier.</param>
    /// <param name="rarityMultiplier">Nonnegative multiplier for the selected rarity.</param>
    /// <returns>A million-face table; equipment exceeding total probability is proportionally capped at 100%.</returns>
    /// <exception cref="ArgumentNullException">The table is null.</exception>
    /// <exception cref="ArgumentException">The table is not a one-die equipment table.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A multiplier is negative or rarity is undefined.</exception>
    /// <exception cref="OverflowException">Multiplier arithmetic overflows.</exception>
    public static LootGroupDefinition Apply(LootGroupDefinition basis, decimal equipmentMultiplier = 1,
        ItemRarity? boostedRarity = null, decimal rarityMultiplier = 1)
    {
        ArgumentNullException.ThrowIfNull(basis);
        if (basis.Dice.Count != 1 || basis.Bands.Any(band => band.MinimumRoll < 1 || band.MinimumRoll > basis.Dice.Sides
            || !band.Outcome.IsEmpty && band.Outcome.Rarity is null))
        {
            throw new ArgumentException("Expected a one-die equipment table.", nameof(basis));
        }

        if (equipmentMultiplier < 0 || rarityMultiplier < 0 || boostedRarity is { } rarity && !Enum.IsDefined(rarity))
        {
            throw new ArgumentOutOfRangeException(nameof(equipmentMultiplier));
        }

        var outcomes = basis.Bands
            .Select((band, index) => (band.Outcome, Probability: (decimal)((index + 1 < basis.Bands.Count
                ? basis.Bands[index + 1].MinimumRoll : (long)basis.Dice.Sides + 1) - band.MinimumRoll) / basis.Dice.Sides))
            .Where(entry => !entry.Outcome.IsEmpty)
            .Select(entry => (entry.Outcome, Probability: entry.Probability * equipmentMultiplier
                * (entry.Outcome.Rarity == boostedRarity ? rarityMultiplier : 1)))
            .ToArray();
        var sum = outcomes.Sum(entry => entry.Probability);
        var probabilities = new[] { (Outcome: LootOutcome.Nothing(), Probability: Math.Max(0, 1 - sum)) }
            .Concat(outcomes.Select(entry => (entry.Outcome, Probability: entry.Probability / Math.Max(1, sum))))
            .ToArray();
        const int precision = 1_000_000;
        var counts = probabilities
            .Select(entry => (int)decimal.Floor(entry.Probability * precision))
            .ToArray();
        var remaining = precision - counts.Sum();
        var remainderOrder = probabilities
            .Select((entry, index) => (Index: index, Fraction: entry.Probability * precision - counts[index]))
            .OrderByDescending(entry => entry.Fraction)
            .ThenBy(entry => entry.Index)
            .Take(remaining);
        foreach (var entry in remainderOrder)
        {
            counts[entry.Index]++;
        }

        var bands = new List<LootBand>();
        var threshold = 1;
        for (var index = 0; index < probabilities.Length; index++)
        {
            if (counts[index] > 0)
            {
                bands.Add(new(threshold, probabilities[index].Outcome));
                threshold += counts[index];
            }
        }

        return new(basis.Id, new(1, precision), bands);
    }
}
