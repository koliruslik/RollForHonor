namespace RollForHonor.Domain.Combat.Effects.Models;

/// <summary>Selects restoration of source mana from final opposing hit HP loss.</summary>
public sealed record ManaLeechDefinition : AttackBehaviorDefinition
{
    /// <summary>Gets a fraction from zero through one.</summary>
    public decimal Fraction { get; }

    /// <summary>Captures the mana-leech fraction.</summary>
    /// <param name="fraction">The nonnegative fraction, at most one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The fraction lies outside zero through one.</exception>
    public ManaLeechDefinition(decimal fraction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fraction);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(fraction, 1);
        Fraction = fraction;
    }
}
