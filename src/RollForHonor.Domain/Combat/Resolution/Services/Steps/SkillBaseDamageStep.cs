using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Combat.Resolution.Services.Steps;

/// <summary>Applies captured skill scaling to weapon-base rolls, preserving combined item/skill rounding without rerolling or scaling affix additions.</summary>
public sealed class SkillBaseDamageStep : ICombatStep
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Raw rolls are missing, this step already ran, or another damage modification already ran.</exception>
    /// <exception cref="OverflowException">Combined coefficients or scaled amounts exceed supported bounds.</exception>
    public CombatContext Execute(CombatContext context, IDiceRoller dice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dice);
        var attack = context.Request.Attack;
        if (attack is null || attack.SkillBaseDamageMultiplier == 1 || attack.Damage.Count == 0)
        {
            return context;
        }

        var raw = context.BeforeDefenses ?? throw new InvalidOperationException("Skill scaling requires raw damage rolls.");
        if (context.SourceDamageResolved || context.AfterDefenses is not null || raw.Breakdown.Steps.Any(step => step.Type != DamageStepType.WeaponRoll))
        {
            throw new InvalidOperationException("Skill base scaling runs once directly after raw rolls, before any other damage modification.");
        }

        var rolls = raw.Breakdown.Steps.Single(step => step.Type == DamageStepType.WeaponRoll).ComponentRolls;
        if (rolls.Count < attack.Damage.Count || rolls.Count != raw.Damage.Components.Count)
        {
            throw new InvalidOperationException("Skill scaling requires the original ordered base and extra-dice rolls.");
        }

        var output = new DamagePacket(rolls
            .Select((roll, index) =>
            {
                var amount = roll.Amount;
                if (index < attack.Damage.Count)
                {
                    var component = roll.Component;
                    var combined = checked(component.Multiplier * attack.SkillBaseDamageMultiplier);
                    amount = checked((int)decimal.Ceiling(Math.Max(0, checked(roll.Roll.Total + component.FlatDamage)) * combined));
                }

                return new DamageAmount(roll.Component.Type, amount);
            })
            .ToArray());
        var step = new DamageStep(DamageStepType.SkillBaseMultiplier, raw.Damage, output,
            attack.SkillBaseDamageMultiplier, "Skill:WeaponBase", componentRolls: rolls.Take(attack.Damage.Count).ToArray());
        return context with { BeforeDefenses = new(new DamageBreakdown(raw.Breakdown.Steps.Append(step).ToArray()), output) };
    }
}
