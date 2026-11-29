using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Domain.Combat.State.Changes;

/// <summary>Proposes an exact version-checked mana transition finalized by combat.</summary>
public sealed record ManaChanged : ICombatStateChange
{
    /// <summary>Gets the registered participant whose pool changes.</summary>
    public CombatantId CombatantId { get; }

    /// <summary>Gets the expected previous balance.</summary>
    public decimal PreviousMana { get; }

    /// <summary>Gets the proposed next balance.</summary>
    public decimal CurrentMana { get; }

    /// <summary>Captures a nonnegative mana transition; the owning adapter validates its resolved capacity.</summary>
    /// <param name="combatantId">The pool owner.</param>
    /// <param name="previousMana">The expected nonnegative balance.</param>
    /// <param name="currentMana">The proposed nonnegative balance.</param>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A balance is negative.</exception>
    public ManaChanged(CombatantId combatantId, decimal previousMana, decimal currentMana)
    {
        ArgumentNullException.ThrowIfNull(combatantId);
        ArgumentOutOfRangeException.ThrowIfNegative(previousMana);
        ArgumentOutOfRangeException.ThrowIfNegative(currentMana);
        CombatantId = combatantId;
        PreviousMana = previousMana;
        CurrentMana = currentMana;
    }
}
