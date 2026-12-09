using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.State.Services;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Combat.Effects.Services;

/// <summary>Proposes source healing from the opponent's final projected HP loss without additional dice or mutation.</summary>
/// <remarks>Schedule after defenses and all target health adjustments. Later steps must not change target HP/damage.
/// Does not heal from self-damage, ticks or zero HP loss. Finalization applies source healing and target damage atomically.</remarks>
public sealed class LifestealEffect : ICombatEffect
{
    private readonly decimal _fraction;
    private readonly IHealthStateProjector _projector;

    /// <summary>Creates behavior using the same health projection contract as result finalization.</summary>
    /// <param name="definition">The immutable healing rule.</param>
    /// <param name="projector">The deterministic health projector.</param>
    /// <exception cref="ArgumentNullException">A dependency is null.</exception>
    public LifestealEffect(LifestealDefinition definition, IHealthStateProjector projector)
    {
        _fraction = (definition ?? throw new ArgumentNullException(nameof(definition))).Fraction;
        _projector = projector ?? throw new ArgumentNullException(nameof(projector));
    }

    private LifestealEffect(decimal fraction, IHealthStateProjector projector)
    {
        _fraction = fraction;
        _projector = projector ?? throw new ArgumentNullException(nameof(projector));
    }

    /// <summary>Creates skill recovery which can exceed one hundred percent without changing equipment caps.</summary>
    /// <param name="definition">The validated skill coefficient.</param>
    /// <param name="projector">The deterministic health projector.</param>
    /// <returns>A stateless effect evaluated separately for every admitted victim.</returns>
    /// <exception cref="ArgumentNullException">A dependency is null.</exception>
    public static LifestealEffect FromSkill(SkillLifestealDefinition definition, IHealthStateProjector projector)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new(definition.Fraction, projector);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Context or dice is null.</exception>
    /// <exception cref="InvalidOperationException">An eligible attack has not completed defense calculation.</exception>
    public CombatContext Apply(CombatContext context, IDiceRoller dice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dice);
        var request = context.Request;
        if (request.TickEffect is not null || request.SourceId == request.TargetId || request.StateSnapshot.Source.IsDefeated || _fraction == 0)
        {
            return context;
        }

        var lost = LeechHealthLoss.Calculate(context, _projector);
        var healing = lost == 0 ? 0 : _fraction >= (decimal)int.MaxValue / lost
            ? int.MaxValue : (int)Math.Ceiling(lost * _fraction);
        return healing == 0 ? context : context with
        {
            HealthAdjustments = context.HealthAdjustments.Add(new(request.SourceId, healing))
        };
    }
}
