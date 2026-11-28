using RollForHonor.Domain.Combat.Damage.Models;

namespace RollForHonor.Domain.Items.Models;

/// <summary>Captures intrinsic weapon timing, mana cost and dice-based damage independently of affixes.</summary>
public sealed class WeaponProperties
{
    /// <summary>Gets attacks per second before character modifiers.</summary>
    public decimal AttacksPerSecond { get; }

    /// <summary>Gets the mana consumed by one attack; zero denotes no mana cost.</summary>
    public decimal ManaCost { get; }

    /// <summary>Gets immutable typed dice and flat damage components.</summary>
    public IReadOnlyList<DamageComponent> Damage { get; }

    /// <summary>Gets whether rarity and enhancement project the base budget into actual integer dice and flat bonuses.</summary>
    public bool UsesDiceProgression { get; }

    /// <summary>Creates the intrinsic properties of one weapon base.</summary>
    /// <param name="attacksPerSecond">A positive attack frequency.</param>
    /// <param name="manaCost">A nonnegative mana cost.</param>
    /// <param name="damage">A nonempty sequence of nonnull damage components.</param>
    /// <param name="usesDiceProgression">Whether to convert scaled positive base damage to integer dice/flat formulas; omitted preserves captured multiplication.</param>
    /// <exception cref="ArgumentOutOfRangeException">Timing or cost is invalid.</exception>
    /// <exception cref="ArgumentNullException">Damage is null.</exception>
    /// <exception cref="ArgumentException">Damage is empty/contains null, or dice progression has a negative flat bonus or nonpositive component multiplier.</exception>
    public WeaponProperties(decimal attacksPerSecond, decimal manaCost, IEnumerable<DamageComponent> damage, bool usesDiceProgression = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attacksPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegative(manaCost);
        ArgumentNullException.ThrowIfNull(damage);
        var values = damage.ToArray();

        if (values.Length == 0 || values.Any(value => value is null))
        {
            throw new ArgumentException("A weapon requires nonnull damage components.", nameof(damage));
        }

        if (usesDiceProgression && values.Any(value => value.FlatDamage < 0 || value.Multiplier <= 0))
        {
            throw new ArgumentException("Dice progression requires nonnegative base bonuses and positive component multipliers.", nameof(damage));
        }

        AttacksPerSecond = attacksPerSecond;
        ManaCost = manaCost;
        Damage = Array.AsReadOnly(values);
        UsesDiceProgression = usesDiceProgression;
    }
}
