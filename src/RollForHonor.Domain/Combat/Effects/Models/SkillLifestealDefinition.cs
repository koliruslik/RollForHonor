namespace RollForHonor.Domain.Combat.Effects.Models;

/// <summary>Configures skill-specific recovery from actual opposing HP loss independently of capped equipment leech.</summary>
public sealed record SkillLifestealDefinition : AttackBehaviorDefinition
{
    /// <summary>Gets the nonnegative healing fraction; values above one recover more HP than the victim lost.</summary>
    public decimal Fraction { get; }

    /// <summary>Captures a skill's nonnegative recovery coefficient.</summary>
    /// <param name="fraction">Recovery per point of actual opposing HP loss.</param>
    /// <exception cref="ArgumentOutOfRangeException">The fraction is negative.</exception>
    public SkillLifestealDefinition(decimal fraction)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(fraction);
        Fraction = fraction;
    }
}
