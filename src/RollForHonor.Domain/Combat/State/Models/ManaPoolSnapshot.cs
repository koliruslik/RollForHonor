namespace RollForHonor.Domain.Combat.State.Models;

/// <summary>Captures current mana and its resolved maximum at the same version as combat participants.</summary>
public sealed record ManaPoolSnapshot
{
    /// <summary>Gets the nonnegative current balance.</summary>
    public decimal Current { get; }

    /// <summary>Gets the nonnegative resolved capacity.</summary>
    public decimal Maximum { get; }

    /// <summary>Captures a bounded resource pool without rounding fractional mana.</summary>
    /// <param name="current">The balance from zero through maximum.</param>
    /// <param name="maximum">The resolved nonnegative capacity.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is negative or current exceeds capacity.</exception>
    public ManaPoolSnapshot(decimal current, decimal maximum)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(current);
        ArgumentOutOfRangeException.ThrowIfNegative(maximum);
        if (current > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(current));
        }

        Current = current;
        Maximum = maximum;
    }
}
