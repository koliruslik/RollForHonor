using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Ports;
using RollForHonor.Domain.Combat.Attacks.Services;
using RollForHonor.Domain.Combat.Damage.Configuration;
using RollForHonor.Domain.Combat.Damage.Services;
using RollForHonor.Domain.Combat.Effects.Services;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Services;
using RollForHonor.Domain.Combat.Resolution.Services.Steps;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.State.Services;

namespace RollForHonor.Application.Combat.Services;

/// <summary>Composes basic attack rules, new statuses and additive equipped/explicit life and mana leech.</summary>
/// <remarks>Supports ordinary attack payloads; periodic tick scheduling and stat/equipment aggregation are separate consumers.</remarks>
public sealed class BasicAttackPipelineFactory : ICombatPipelineFactory
{
    private readonly CombatPipeline _pipeline;
    private readonly OnHitStatusRule[] _statusRules;

    /// <summary>Creates reusable stateless calculation steps with explicit hit-quality coefficients.</summary>
    /// <param name="multipliers">Nonnegative quality coefficients; the composition root chooses the balance values.</param>
    /// <param name="ratingRules">Whether to use rating armor, natural-one misses and independent criticals.</param>
    /// <param name="statusRules">Optional explicit production status content; omitted disables on-hit status generation.</param>
    /// <exception cref="ArgumentNullException">The coefficients are null.</exception>
    public BasicAttackPipelineFactory(DamageMultipliers multipliers, bool ratingRules = false, IEnumerable<OnHitStatusRule>? statusRules = null)
    {
        ArgumentNullException.ThrowIfNull(multipliers);
        _statusRules = statusRules?.ToArray() ?? [];
        _ = new ApplyOnHitStatusesStep(_statusRules, null);
        var steps = new List<ICombatStep>
        {
            new AttackRollStep(new AttackRollResolver()),
            new AttackOutcomeStep(ratingRules ? new RatingAttackOutcomePolicy() : new D20AttackOutcomePolicy()),
            new RawDamageStep(new RawDamageResolver()), new SkillBaseDamageStep(), new SourceDamageStep(),
            new AttackQualityStep(new AttackQualityDamageResolver(multipliers))
        };

        if (ratingRules)
        {
            steps.Add(new IndependentCriticalStep());
        }

        steps.Add(new DefenseStep(new DefenseResolver(ratingRules ? new RatingArmorFormula() : new HitMagnitudeArmorFormula())));
        steps.Add(new TargetDamageTakenStep());
        steps.Add(new ApplyNewEffectsStep(new CombatEffectResolver(new ResolutionEffectInstanceIdFactory())));
        _pipeline = new(steps);

    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">Attack or snapshot is null.</exception>
    /// <exception cref="InvalidOperationException">A behavior is unsupported or a leech behavior is specified more than once.</exception>
    public ICombatStep Create(AttackInstance attack, CombatStateSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(attack);
        ArgumentNullException.ThrowIfNull(snapshot);
        var pipeline = _statusRules.Length == 0 ? _pipeline : new CombatPipeline(
            [_pipeline, new ApplyOnHitStatusesStep(_statusRules, attack.AttacksPerSecond)]);
        var behaviors = attack.Attack.Behaviors;
        var selectedLife = behaviors
            .OfType<LifestealDefinition>()
            .ToArray();
        var selectedSkillLife = behaviors
            .OfType<SkillLifestealDefinition>()
            .ToArray();
        var selectedMana = behaviors
            .OfType<ManaLeechDefinition>()
            .ToArray();
        if (behaviors.Any(value => value is not (LifestealDefinition or SkillLifestealDefinition or ManaLeechDefinition))
            || selectedLife.Length + selectedSkillLife.Length > 1 || selectedMana.Length > 1)
        {
            throw new InvalidOperationException("The basic factory supports at most one explicit life and one explicit mana leech behavior.");
        }

        var life = Math.Clamp(snapshot.Source.Offense.LifeLeech + (selectedLife.SingleOrDefault()?.Fraction ?? 0), 0, 1);
        var mana = Math.Clamp(snapshot.Source.Offense.ManaLeech + (selectedMana.SingleOrDefault()?.Fraction ?? 0), 0, 1);
        var effects = new List<ICombatEffect>();
        var skillLife = selectedSkillLife.SingleOrDefault()?.Fraction ?? 0;
        if (skillLife > 0)
        {
            var combined = skillLife > decimal.MaxValue - life ? decimal.MaxValue : skillLife + life;
            effects.Add(LifestealEffect.FromSkill(new(combined), new HealthStateProjector()));
        }
        else if (life > 0)
        {
            effects.Add(new LifestealEffect(new(life), new HealthStateProjector()));
        }

        if (mana > 0)
        {
            effects.Add(new ManaLeechEffect(new(mana), new HealthStateProjector()));
        }

        return effects.Count == 0 ? pipeline : new CombatPipeline([pipeline,
            new ApplyEffectsStep(effects, "AfterTargetHealthEffects")]);
    }
}
