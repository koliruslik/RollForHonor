using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Domain.Items.Services;

/// <summary>Projects captured base progression without changing affixes, cadence or requirements.</summary>
public static class ItemBaseScaling
{
    /// <summary>Scales numeric base contributions while preserving fractional stat ratings.</summary>
    /// <param name="item">The captured item.</param>
    /// <returns>Base modifiers with eligible flat amounts scaled once.</returns>
    public static IEnumerable<ItemModifier> Modifiers(ItemInstance item) => item.Base.Modifiers
        .Select(modifier => modifier.Operation == StatOperation.Flat && modifier.Key.Type is
            StatType.MaxHealth or StatType.MaxMana or StatType.Armor or StatType.Evasion or StatType.AttackModifier
            or StatType.HealthRecovery or StatType.ManaRecovery or StatType.AddedDamage
            ? new ItemModifier(modifier.Key, modifier.Operation, modifier.Amount * item.Progression.Multiplier) : modifier);

    /// <summary>Projects progression into actual integer dice/flat formulas for opted-in bases, retaining captured multiplication for other weapons.</summary>
    /// <param name="item">The captured weapon item.</param>
    /// <returns>Actual rolled base components, or an empty list for nonweapons.</returns>
    /// <exception cref="OverflowException">Scaling or projected dice/flat amounts exceed supported numeric bounds.</exception>
    public static IReadOnlyList<DamageComponent> WeaponDamage(ItemInstance item) => item.Base.Weapon?.Damage
        .Select(part => ScaleDamage(item.Base.Tags.Contains("wand") && part.Dice.Sides == 10
            ? new DamageComponent(new(part.Dice.Count, 12), part.FlatDamage, part.Type, part.Multiplier) : part,
            item.Progression.Multiplier, item.Base.Weapon.UsesDiceProgression))
        .ToArray() ?? [];

    private static DamageComponent ScaleDamage(DamageComponent part, decimal progression, bool integerDice)
    {
        var multiplier = part.Multiplier * progression;
        if (!integerDice)
        {
            return new(part.Dice, part.FlatDamage, part.Type, multiplier);
        }

        var dieMean = (part.Dice.Sides + 1) / 2m;
        var budget = decimal.Round((part.Dice.Count * dieMean + part.FlatDamage) * multiplier, 6, MidpointRounding.AwayFromZero);
        var count = Math.Max(part.Dice.Count, checked((int)decimal.Floor((budget - part.FlatDamage) / dieMean)));
        var flat = checked((int)decimal.Round(budget - count * dieMean, 0, MidpointRounding.AwayFromZero));

        return new(new(count, part.Dice.Sides), flat, part.Type);
    }
}
