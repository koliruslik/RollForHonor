using System.Collections.Immutable;

namespace RollForHonor.Domain.Stats;

/// <summary>Retains once-only skill-point awards and character-owned secondary ranks independently of attribute allocation.</summary>
public sealed record SkillAdvancement
{
    /// <summary>Gets the highest character level whose skill point has already been awarded.</summary>
    public int AwardedLevel { get; private init; } = 1;

    /// <summary>Gets the agreed maximum rank for each secondary skill, including its free starting rank.</summary>
    public const int MaximumRank = 5;

    /// <summary>Gets points spent on upgrades; each additional rank costs one point.</summary>
    public int SpentPoints { get; private init; }

    /// <summary>Gets unspent skill points: one per level after the first minus paid ranks.</summary>
    public int AvailablePoints => AwardedLevel - 1 - SpentPoints;

    private ImmutableDictionary<string, int> Ranks { get; init; } = ImmutableDictionary<string, int>.Empty;

    /// <summary>Recognizes newly reached levels without repeating awards after administrative level changes.</summary>
    /// <param name="level">The character level, within one through ten.</param>
    /// <returns>An immutable budget retaining the highest awarded level.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside one through ten.</exception>
    public SkillAdvancement ReachLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 10);

        return this with { AwardedLevel = Math.Max(AwardedLevel, level) };
    }

    /// <summary>Recognizes the three supported secondary-skill identities.</summary>
    /// <param name="branch">The stable bow, sword or wand branch.</param>
    /// <returns>True when a rank is supported for this branch.</returns>
    public static bool Supports(string branch) => branch is "bow" or "sword" or "wand";

    /// <summary>Reads a skill's rank independently of currently equipped items.</summary>
    /// <param name="branch">The stable bow, sword or wand branch.</param>
    /// <returns>The earned rank, or the free starting rank one.</returns>
    /// <exception cref="ArgumentException">The branch is unsupported.</exception>
    public int GetRank(string branch) => Supports(branch) ? Ranks.GetValueOrDefault(branch, 1)
        : throw new ArgumentException("Unknown secondary skill.", nameof(branch));

    /// <summary>Spends one point on the next rank without changing this budget.</summary>
    /// <param name="branch">The stable bow, sword or wand branch.</param>
    /// <returns>A new budget with one additional rank and one fewer available point.</returns>
    /// <exception cref="ArgumentException">The branch is unsupported.</exception>
    /// <exception cref="InvalidOperationException">No point remains or the skill is already at maximum rank.</exception>
    public SkillAdvancement Upgrade(string branch)
    {
        var rank = GetRank(branch);
        if (AvailablePoints == 0 || rank >= MaximumRank)
        {
            throw new InvalidOperationException("No skill point or available rank remains.");
        }

        return this with { Ranks = Ranks.SetItem(branch, rank + 1), SpentPoints = SpentPoints + 1 };
    }

    /// <summary>Returns one paid rank and its point without changing level awards.</summary>
    /// <param name="branch">The stable bow, sword or wand skill identity.</param>
    /// <returns>A new budget with one fewer rank and one more available point.</returns>
    /// <exception cref="ArgumentException">The branch is unsupported.</exception>
    /// <exception cref="InvalidOperationException">The skill is already at its free starting rank.</exception>
    public SkillAdvancement Refund(string branch)
    {
        var rank = GetRank(branch);
        if (rank <= 1)
        {
            throw new InvalidOperationException("The starting rank cannot be refunded.");
        }

        return this with { Ranks = Ranks.SetItem(branch, rank - 1), SpentPoints = SpentPoints - 1 };
    }
}
