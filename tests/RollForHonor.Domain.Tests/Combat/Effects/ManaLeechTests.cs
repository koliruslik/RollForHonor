using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Effects.Services;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Resolution.Services;
using RollForHonor.Domain.Combat.State.Changes;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Combat.State.Services;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Dice.Services;

namespace RollForHonor.Domain.Tests.Combat.Effects;

/// <summary>Checks fractional recovery proposals and mandatory mana finalization boundaries.</summary>
public sealed class ManaLeechTests
{
    /// <summary>Mana is fractional, excludes overkill and includes earlier target-health adjustments.</summary>
    /// <param name="adjustment">The preceding signed target health proposal.</param>
    /// <param name="expected">The exact recovery at ten percent of actual loss.</param>
    [Theory]
    [InlineData(0, 0.3)]
    [InlineData(100, 0)]
    [InlineData(-10, 0.3)]
    public void RecoveryUsesFinalActualHealthLoss(int adjustment, decimal expected)
    {
        var context = Context();
        context = context with { HealthAdjustments = adjustment == 0 ? [] : [new(context.Request.TargetId, adjustment)] };
        var applied = new ManaLeechEffect(new(0.1m), new HealthStateProjector()).Apply(context, new NoDice());
        Assert.Equal(expected, applied.SourceManaRecovery);
        var resolution = new CombatResolutionBuilder(new HealthStateProjector()).Build(applied, new([]));
        Assert.Equal(50 + expected, resolution.Changes.OfType<ManaChanged>().SingleOrDefault()?.CurrentMana ?? 50);
    }

    /// <summary>Neither leech behavior revives a defeated source.</summary>
    [Fact]
    public void DefeatedSourceCannotLeech()
    {
        var context = Context(dead: true);
        Assert.Empty(new LifestealEffect(new(1), new HealthStateProjector()).Apply(context, new NoDice()).HealthAdjustments);
        Assert.Equal(0, new ManaLeechEffect(new(1), new HealthStateProjector()).Apply(context, new NoDice()).SourceManaRecovery);
    }

    /// <summary>A captured periodic source cannot recover resources or inject a mana transition.</summary>
    [Fact]
    public void PeriodicTicksNeverLeechAndFinalizationRejectsRecovery()
    {
        var context = Context();
        var effect = new CombatEffectSnapshot(new(Guid.NewGuid()),
            new PeriodicDamageEffectDefinition(new(Guid.NewGuid()), [new(new(1, 2), 10, DamageType.Fire)]), context.Request.StateSnapshot.Source);
        var tick = new CombatContext(new CombatRequest(Guid.NewGuid(), effect, context.Request.StateSnapshot.Target, 1))
        {
            BeforeDefenses = context.BeforeDefenses,
            AfterDefenses = context.AfterDefenses
        };
        Assert.Equal(0, new ManaLeechEffect(new(1), new HealthStateProjector()).Apply(tick, new NoDice()).SourceManaRecovery);
        Assert.Empty(new LifestealEffect(new(1), new HealthStateProjector()).Apply(tick, new NoDice()).HealthAdjustments);
        Assert.Throws<InvalidOperationException>(() => new CombatResolutionBuilder(new HealthStateProjector()).Build(tick with { SourceManaRecovery = 1 }, new([])));
    }

    /// <summary>Only finalization can create a canonical mana transition.</summary>
    [Fact]
    public void PrebuiltManaChangeCannotBypassFinalization()
    {
        var context = Context();
        context = context with { StateChanges = [new ManaChanged(context.Request.SourceId, 50, 100)] };
        Assert.Throws<InvalidOperationException>(() => new CombatResolutionBuilder(new HealthStateProjector()).Build(context, new([])));
    }

    /// <summary>Resource-aware requests require captured mana and validate pool boundaries.</summary>
    [Fact]
    public void MissingSnapshotAndInvalidPoolValuesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ManaPoolSnapshot(-1, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ManaPoolSnapshot(101, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ManaLeechDefinition(-0.1m));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ManaLeechDefinition(1.1m));
        var context = Context();
        var request = context.Request;
        var withoutMana = new CombatRequest(Guid.NewGuid(), request.SourceId, request.TargetId, request.Attack!,
            new(1, request.StateSnapshot.Source, request.StateSnapshot.Target));
        context = new CombatContext(withoutMana) { SourceManaRecovery = 1 };
        Assert.Throws<InvalidOperationException>(() => new CombatResolutionBuilder(new HealthStateProjector()).Build(context, new([])));
    }

    private static CombatContext Context(bool dead = false)
    {
        var source = new CombatantSnapshot(new(Guid.NewGuid()), dead ? 0 : 50, 100, 0, 0, [], []);
        var target = new CombatantSnapshot(new(Guid.NewGuid()), 3, 100, 0, 0, [], []);
        var attack = new AttackPayload(new(1, 20), 30, NaturalOutcomeShiftRules.Standard, [new(new(1, 2), 9, DamageType.Fire)], [], AttackTags.Melee);
        var packet = new DamagePacket([new(DamageType.Fire, 10)]);
        var damage = new DamageCalculationResult(new([new(DamageStepType.WeaponRoll, packet, packet)]), packet);
        return new(new CombatRequest(Guid.NewGuid(), source.Id, target.Id, attack, new(1, source, target, new(50, 100))))
        {
            BeforeDefenses = damage,
            AfterDefenses = damage
        };
    }

    private sealed class NoDice : IDiceRoller
    {
        /// <inheritdoc />
        public DiceTrace Trace => new([]);

        /// <inheritdoc />
        public DiceRoll Roll(DiceFormula formula) => throw new InvalidOperationException("Leech must not roll dice.");
    }
}
