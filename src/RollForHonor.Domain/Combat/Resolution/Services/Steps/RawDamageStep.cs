using RollForHonor.Domain.Combat.Damage.Services;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Combat.Resolution.Services.Steps;

/// <summary>Rolls damage once with captured item scaling, including source extra dice for attacks but not periodic ticks; skill and source scaling follow separately.</summary>
public sealed class RawDamageStep : ICombatStep
{
    private readonly IRawDamageResolver _resolver;

    /// <summary>Creates a raw component calculation step.</summary>
    /// <param name="resolver">The non-null component calculation policy.</param>
    /// <exception cref="ArgumentNullException">The resolver is null.</exception>
    public RawDamageStep(IRawDamageResolver resolver) =>
        _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Damage or defenses have already been calculated.</exception>
    public CombatContext Execute(CombatContext context, IDiceRoller dice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dice);
        if (context.BeforeDefenses is not null || context.AfterDefenses is not null)
        {
            throw new InvalidOperationException("Damage has already been resolved.");
        }
        var attack = context.Request.Attack;
        var offense = context.Request.StateSnapshot.Source.Offense;
        var additions = attack is null ? [] : offense.AddedDice;
        if (attack?.WeaponAttacksPerSecond is not null && attack.Damage.Count > 0)
        {
            var basis = attack.Damage[0];
            var count = checked(offense.AddedDice.Sum(part => part.Dice.Count)
                + (int)decimal.Floor(Math.Max(0, offense.StatusStats.Get(new(StatType.AddedWeaponDice)))));
            additions = count > 0 ? [new DamageComponent(new DiceFormula(count, basis.Dice.Sides), 0, basis.Type)] : [];
        }

        var damage = context.Request.Damage.Concat(additions).ToArray();

        return context with { BeforeDefenses = _resolver.Resolve(damage, dice) };
    }
}
