namespace RollForHonor.Domain.Combat.Effects.Models;

/// <summary>Captures a temporary increase to all damage received after defenses, without periodic damage.</summary>
public sealed record DamageTakenEffectDefinition : CombatEffectDefinition
{
    /// <summary>Gets the stable identity of the bow's exposed-target debuff.</summary>
    public static EffectDefinitionId ExposedId { get; } = new(Guid.Parse("d0500000-0000-0000-0000-000000000010"));

    /// <summary>Gets the additional received-damage fraction; 0.2 means twenty percent more damage.</summary>
    public decimal Increase { get; }

    /// <summary>Gets the captured positive lifetime in unpaused game time.</summary>
    public TimeSpan Duration { get; }

    /// <summary>Creates a target debuff whose reapplication replaces the same identity rather than stacking.</summary>
    /// <param name="id">Stable identity shared by replacement instances.</param>
    /// <param name="increase">A nonnegative additional received-damage fraction.</param>
    /// <param name="duration">Positive lifetime measured by the Application scheduler.</param>
    /// <exception cref="ArgumentNullException">The identity is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The increase is negative or duration is not positive.</exception>
    public DamageTakenEffectDefinition(EffectDefinitionId id, decimal increase, TimeSpan duration) : base(id)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(increase);
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration));
        }

        Increase = increase;
        Duration = duration;
    }
}
