namespace RollForHonor.Domain.Combat.Damage.Services;

/// <summary>Normalizes source-added flat damage to the captured base weapon cadence.</summary>
public static class WeaponDamageBonuses
{
    /// <summary>Calculates one integer per-hit bonus without changing the stored modifier.</summary>
    /// <param name="amount">The nonnegative flat damage bonus before cadence normalization.</param>
    /// <param name="attacksPerSecond">The positive base weapon cadence, or null for independent attacks.</param>
    /// <returns>The normalized bonus, rounded upward to the next integer damage point.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or cadence is nonpositive.</exception>
    /// <exception cref="OverflowException">The result exceeds the integer damage range.</exception>
    public static int FlatAmount(int amount, decimal? attacksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (attacksPerSecond is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(attacksPerSecond));
        }

        return checked((int)decimal.Ceiling(amount / (attacksPerSecond ?? 1)));
    }
}
