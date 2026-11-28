using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Combat.Resolution.Services.Steps;

/// <summary>Applies the strongest active received-damage penalty after defenses, including periodic and pure damage.</summary>
public sealed class TargetDamageTakenStep : ICombatStep
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Defenses are absent or received-damage scaling already ran.</exception>
    /// <exception cref="OverflowException">A scaled damage amount exceeds supported bounds.</exception>
    public CombatContext Execute(CombatContext context, IDiceRoller dice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dice);
        var damage = context.AfterDefenses ?? throw new InvalidOperationException("Received damage requires completed defenses.");
        if (damage.Breakdown.Steps.Any(step => step.Type == DamageStepType.TargetModifier))
        {
            throw new InvalidOperationException("Received damage has already been scaled.");
        }

        var increase = context.Request.StateSnapshot.Target.Effects
            .Select(effect => effect.Definition)
            .OfType<DamageTakenEffectDefinition>()
            .Select(effect => effect.Increase)
            .DefaultIfEmpty(0)
            .Max();
        if (increase == 0)
        {
            return context;
        }

        var multiplier = 1 + increase;
        var packet = new DamagePacket(damage.Damage.Components
            .Select(component => new DamageAmount(component.Type, checked((int)decimal.Ceiling(component.Amount * multiplier))))
            .ToArray());
        var step = new DamageStep(DamageStepType.TargetModifier, damage.Damage, packet, multiplier, "Exposed:DamageTaken");
        return context with { AfterDefenses = new(new DamageBreakdown(damage.Breakdown.Steps.Append(step).ToArray()), packet) };
    }
}
