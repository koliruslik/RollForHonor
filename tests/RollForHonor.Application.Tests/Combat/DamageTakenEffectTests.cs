using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Configuration;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Damage.Services;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Resolution.Services;
using RollForHonor.Domain.Combat.Resolution.Services.Steps;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Dice.Services;
using RollForHonor.Domain.Resources.Services;
using RollForHonor.Domain.Tests.Diagnostics;
using RollForHonor.Infrastructure.Combat;
using Xunit.Abstractions;

namespace RollForHonor.Application.Tests.Combat;

/// <summary>Verifies exposed-target application, replacement, amplification and state-only expiry through actual transactions.</summary>
/// <param name="output">Opt-in combat diagnostic output.</param>
public sealed class DamageTakenEffectTests(ITestOutputHelper output) : CombatDiagnosticTestBase(output)
{
    /// <summary>The exposing hit does not amplify itself; reapplication replaces one instance and affects subsequent damage.</summary>
    [Fact]
    public void ExposureAffectsSubsequentDamageAndDoesNotStack()
    {
        var rig = new Rig();
        var first = Hit(rig);
        Assert.True(first.IsCommitted);
        Assert.Equal(190, rig.Target.Health);
        var original = Assert.Single(rig.Target.Effects);
        var second = Hit(rig);
        Assert.True(second.IsCommitted);
        Assert.Equal(178, rig.Target.Health);
        Assert.NotEqual(original.Id, Assert.Single(rig.Target.Effects).Id);
        Assert.Equal(1.2m, Assert.Single(((ResolvedCombat)second.Outcome).Resolution.Result.Target.DamageResolution!.AfterDefenses.Breakdown.Steps
            .Where(step => step.Type == DamageStepType.TargetModifier)).Multiplier);
    }

    /// <summary>A mandatory natural-one miss applies no exposure.</summary>
    [Fact]
    public void MissDoesNotApplyExposure()
    {
        var rig = new Rig(1);
        var result = Hit(rig);
        Assert.True(result.IsCommitted);
        Assert.Empty(rig.Target.Effects);
        Assert.Equal(200, rig.Target.Health);
    }

    /// <summary>Replacement restarts the five-second expiry without introducing damage ticks, even after source defeat.</summary>
    [Fact]
    public void ExposureRefreshesAndExpiresWithoutTicksOrDamage()
    {
        var rig = new Rig();
        var scheduler = rig.Scheduler();
        var first = Hit(rig);
        scheduler.Observe(((ResolvedCombat)first.Outcome).Resolution, TimeSpan.Zero);
        Assert.Empty(scheduler.Advance(TimeSpan.FromSeconds(2)));
        var second = Hit(rig);
        scheduler.Observe(((ResolvedCombat)second.Outcome).Resolution, TimeSpan.FromSeconds(2));
        var hp = rig.Target.Health;
        rig.State.UpdateCombatant(new(rig.Source.Id, 0, 200, 0, 0, [], []));
        Assert.Empty(scheduler.Advance(TimeSpan.FromSeconds(5)));
        Assert.Single(rig.Target.Effects);
        Assert.Empty(scheduler.Advance(TimeSpan.FromSeconds(7)));
        Assert.Empty(rig.Target.Effects);
        Assert.Equal(hp, rig.Target.Health);
    }

    /// <summary>All periodic damage types, including pure, receive the target penalty with upward integer rounding.</summary>
    /// <param name="type">The periodic damage classification.</param>
    [Theory]
    [InlineData(DamageType.Fire)]
    [InlineData(DamageType.Slashing)]
    [InlineData(DamageType.Pure)]
    public void PeriodicDamageUsesFreshExposure(DamageType type)
    {
        var rig = new Rig();
        var exposure = new CombatEffectSnapshot(new(Guid.NewGuid()), Rig.Exposed(), rig.Source);
        var periodic = new CombatEffectSnapshot(new(Guid.NewGuid()),
            new PeriodicDamageEffectDefinition(new(Guid.NewGuid()), [new(new(1, 2), 9, type)]), rig.Source);
        rig.State.UpdateCombatant(new(rig.Target.Id, 200, 200, 0, 0, [], [exposure, periodic]));
        var tick = rig.Ticks().Tick(rig.Target.Id, periodic.Id);
        LogOutcome(tick.Outcome);
        Assert.True(tick.IsCommitted);
        Assert.Equal(188, rig.Target.Health);
        Assert.Single(((ResolvedCombat)tick.Outcome).Resolution.DiceTrace.Rolls);
    }

    /// <summary>Expiry has no fictitious attack or tick payload and cannot be admitted to the damage resolver.</summary>
    [Fact]
    public void StateOnlyExpiryIsNotAnAttack()
    {
        var rig = new Rig();
        Hit(rig);
        var request = CombatRequest.ForEffectExpiry(Guid.NewGuid(), Assert.Single(rig.Target.Effects), rig.Target, 1);
        Assert.Null(request.Attack);
        Assert.Null(request.TickEffect);
        Assert.NotNull(new CombatRequestValidator().Validate(request));
    }

    /// <summary>Catch-up ticks after the exposure deadline use unamplified damage rather than the stale debuff.</summary>
    [Fact]
    public void CatchUpTicksExpireExposureInChronologicalOrder()
    {
        var rig = new Rig();
        var scheduler = rig.Scheduler();
        var periodic = new PeriodicDamageEffectDefinition(new(Guid.NewGuid()), [new(new(1, 2), 9, DamageType.Fire)],
            tickInterval: TimeSpan.FromSeconds(1), tickCount: 10);
        var applied = Hit(rig, [periodic]);
        scheduler.Observe(((ResolvedCombat)applied.Outcome).Resolution, TimeSpan.Zero);
        var ticks = scheduler.Advance(TimeSpan.FromSeconds(10));
        foreach (var tick in ticks)
        {
            LogOutcome(tick.Outcome);
            Assert.True(tick.IsCommitted);
        }

        Assert.Equal(10, ticks.Count);
        Assert.Equal(80, rig.Target.Health);
        Assert.Empty(rig.Target.Effects);
    }

    private CombatImpactResult Hit(Rig rig, IReadOnlyList<CombatEffectDefinition>? additional = null)
    {
        var instance = rig.Attacks.Start(Guid.NewGuid(), rig.Source.Id,
            new("expose", new(new(1, 20), 8, NaturalOutcomeShiftRules.Standard,
                [new(new(1, 2), 9, DamageType.Fire)], [Rig.Exposed(), .. additional ?? []], AttackTags.Projectile), TimeSpan.Zero, [])).Attack!;
        var result = instance.ResolveContact(rig.Target.Id).Impact!;
        LogOutcome(result.Outcome);
        return result;
    }

    private sealed class Rig
    {
        internal InMemoryCombatState State { get; } = new();
        internal CombatantSnapshot Source { get; } = new(new(Guid.NewGuid()), 200, 200, 0, 0, [], []);
        internal CombatantId TargetId { get; } = new(Guid.NewGuid());
        internal CombatantSnapshot Target => State.Read(Source.Id, TargetId).Target;
        internal AttackInitiationService Attacks { get; }

        internal Rig(int attackRoll = 10)
        {
            State.AddCombatant(Source);
            State.AddCombatant(new(TargetId, 200, 200, 0, 0, [], []));
            var impacts = new CombatImpactService(State, new CombatSnapshotBuilder(),
                new BasicAttackPipelineFactory(new DamageMultipliers(0, 1, 1, 1), ratingRules: true), () => new FixedDice(attackRoll));
            Attacks = new(State, new ResourceCostResolver(new AdditiveResourceCostPolicy()), new NoResourceCostModifiers(), impacts, () => TimeSpan.Zero);
        }

        internal static DamageTakenEffectDefinition Exposed() => new(DamageTakenEffectDefinition.ExposedId, 0.2m, TimeSpan.FromSeconds(5));

        internal PeriodicEffectService Ticks() => new(State,
            new CombatPipeline([new RawDamageStep(new RawDamageResolver()), new DefenseStep(new DefenseResolver(new HitMagnitudeArmorFormula())),
                new TargetDamageTakenStep()]), () => new FixedDice(10));

        internal PeriodicEffectScheduler Scheduler() => new(State, Ticks());
    }

    private sealed class FixedDice(int face) : IDiceRoller
    {
        private readonly List<DiceRoll> _rolls = [];

        /// <inheritdoc />
        public DiceTrace Trace => new(_rolls);

        /// <inheritdoc />
        public DiceRoll Roll(DiceFormula formula)
        {
            var values = Enumerable.Repeat(formula.Sides == 20 ? face : 1, formula.Count).ToArray();
            var roll = new DiceRoll(formula, values, values.Sum());
            _rolls.Add(roll);
            return roll;
        }
    }
}
