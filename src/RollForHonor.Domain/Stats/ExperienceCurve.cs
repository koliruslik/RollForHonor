namespace RollForHonor.Domain.Stats;

/// <summary>Maps cumulative experience to ten character levels using immutable configured thresholds.</summary>
public sealed class ExperienceCurve
{
    private readonly long[] _thresholds;

    /// <summary>Copies the total experience required to enter each level.</summary>
    /// <param name="thresholds">Ten strictly increasing nonnegative totals, beginning with zero for level one.</param>
    /// <exception cref="ArgumentNullException">The thresholds are null.</exception>
    /// <exception cref="ArgumentException">The table is not ten increasing totals beginning with zero.</exception>
    public ExperienceCurve(IEnumerable<long> thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        _thresholds = thresholds.ToArray();

        if (_thresholds.Length != 10 || _thresholds[0] != 0
            || _thresholds
                .Skip(1)
                .Where((value, index) => value <= _thresholds[index])
                .Any())
        {
            throw new ArgumentException("Provide ten increasing cumulative thresholds beginning at zero.", nameof(thresholds));
        }
    }

    /// <summary>Finds the highest unlocked level without exceeding ten.</summary>
    /// <param name="total">Nonnegative cumulative experience.</param>
    /// <returns>The level from one through ten.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The experience total is negative.</exception>
    public int LevelFor(long total)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(total);

        return _thresholds.Count(threshold => threshold <= total);
    }

    /// <summary>Reads the cumulative threshold for entering a particular level.</summary>
    /// <param name="level">The level from one through ten.</param>
    /// <returns>The nonnegative total experience needed for that level.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside one through ten.</exception>
    public long TotalForLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 10);

        return _thresholds[level - 1];
    }

    /// <summary>Reads progress toward the next level, retaining administrative level overrides.</summary>
    /// <param name="total">Nonnegative cumulative experience.</param>
    /// <param name="level">Current character level from one through ten.</param>
    /// <returns>Current and required experience within the level; both zero at the level cap.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The total is negative or the level is outside one through ten.</exception>
    public (long Current, long Required) Progress(long total, int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 10);

        if (level == 10)
        {
            return (0, 0);
        }

        var required = _thresholds[level] - _thresholds[level - 1];

        return (Math.Clamp(total - _thresholds[level - 1], 0, required), required);
    }
}
