using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Application.Stats;

/// <summary>Owns atomic allocation of earned character points alongside equipment and combat stats.</summary>
public interface IAttributeAdvancementStateAdapter
{
    /// <summary>Reads the immutable point budget at a consistent session version.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <returns>The session version and its earned/spent attribute budget.</returns>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    (long Version, AttributeAdvancement Budget) ReadAttributeAdvancement(CombatantId owner);

    /// <summary>Spends one point and adds one base attribute, recomposing equipment without healing.</summary>
    /// <param name="owner">The registered stat-managed actor.</param>
    /// <param name="expectedVersion">The session version observed before choosing the allocation.</param>
    /// <param name="attribute">Strength, Dexterity, Intelligence or Luck.</param>
    /// <returns>True on publication; false for a stale read, invalid attribute or exhausted budget.</returns>
    /// <exception cref="KeyNotFoundException">The actor is not stat-managed.</exception>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="ArgumentException">Recomposition would invalidate equipped requirements.</exception>
    /// <exception cref="OverflowException">Stat arithmetic or the session version overflows; no state is published.</exception>
    bool TryAllocateAttribute(CombatantId owner, long expectedVersion, StatType attribute);
}
