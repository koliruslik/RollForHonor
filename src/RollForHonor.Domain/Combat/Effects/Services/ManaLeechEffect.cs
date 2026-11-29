using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.State.Services;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Combat.Effects.Services;

/// <summary>Proposes fractional mana recovery from actual opposing hit HP loss, excluding overkill and ticks.</summary>
public sealed class ManaLeechEffect : ICombatEffect
{
    private readonly ManaLeechDefinition _definition;
    private readonly IHealthStateProjector _projector;

    /// <summary>Uses immutable behavior and the same target-health projection as finalization.</summary>
    /// <param name="definition">The captured recovery fraction.</param>
    /// <param name="projector">The deterministic health projector.</param>
    /// <exception cref="ArgumentNullException">A dependency is null.</exception>
    public ManaLeechEffect(ManaLeechDefinition definition, IHealthStateProjector projector)
    {
        _definition = definition ?? throw new ArgumentNullException(nameof(definition));
        _projector = projector ?? throw new ArgumentNullException(nameof(projector));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Context or dice is null.</exception>
    /// <exception cref="InvalidOperationException">An eligible hit has not completed defense calculation.</exception>
    /// <exception cref="OverflowException">Proposed resource arithmetic overflows.</exception>
    public CombatContext Apply(CombatContext context, IDiceRoller dice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dice);
        var request = context.Request;
        if (request.TickEffect is not null || request.SourceId == request.TargetId
            || request.StateSnapshot.Source.IsDefeated || _definition.Fraction == 0)
        {
            return context;
        }

        var recovered = LeechHealthLoss.Calculate(context, _projector) * _definition.Fraction;
        return recovered == 0 ? context : context with { SourceManaRecovery = checked(context.SourceManaRecovery + recovered) };
    }
}
