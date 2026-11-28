namespace RollForHonor.Domain.Stats;

/// <summary>Tracks earned and spent attribute points independently of skill advancement.</summary>
public sealed record AttributeAdvancement
{
    /// <summary>Gets the highest character level whose points have already been awarded.</summary>
    public int AwardedLevel { get; private init; } = 1;

    /// <summary>Gets the number of permanently allocated attribute points.</summary>
    public int SpentPoints { get; private init; }

    /// <summary>Gets unspent points: two per level beyond the first, up to eighteen.</summary>
    public int AvailablePoints => 2 * (AwardedLevel - 1) - SpentPoints;

    /// <summary>Recognizes newly reached levels without awarding earlier levels twice.</summary>
    /// <param name="level">The character level, within one through ten.</param>
    /// <returns>An immutable budget retaining spent points and the highest awarded level.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside one through ten.</exception>
    public AttributeAdvancement ReachLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 10);

        return this with { AwardedLevel = Math.Max(AwardedLevel, level) };
    }

    /// <summary>Recognizes the four attributes eligible for player allocation.</summary>
    /// <param name="attribute">The requested stat type.</param>
    /// <returns>True for Strength, Dexterity, Intelligence or Luck.</returns>
    public static bool CanAllocate(StatType attribute) => attribute is StatType.Strength or StatType.Dexterity or StatType.Intelligence or StatType.Luck;

    /// <summary>Spends one earned point without changing this budget.</summary>
    /// <returns>A new budget with one additional spent point.</returns>
    /// <exception cref="InvalidOperationException">No earned points remain.</exception>
    public AttributeAdvancement SpendPoint()
    {
        if (AvailablePoints == 0)
        {
            throw new InvalidOperationException("No attribute points remain.");
        }

        return this with { SpentPoints = SpentPoints + 1 };
    }
}
