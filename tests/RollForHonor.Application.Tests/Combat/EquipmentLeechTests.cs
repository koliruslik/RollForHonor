using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Combat.Services;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Application.Items;
using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Configuration;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Effects.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.State.Changes;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Resources.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Domain.Tests.Diagnostics;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Dice;
using Xunit.Abstractions;

namespace RollForHonor.Application.Tests.Combat;

/// <summary>Exercises equipped leech through fresh stat snapshots and atomic production commits.</summary>
/// <param name="output">The opt-in combat diagnostic destination.</param>
public sealed class EquipmentLeechTests(ITestOutputHelper output) : CombatDiagnosticTestBase(output)
{
    /// <summary>One impact restores both resources from actual loss, excluding overkill and preserving fractional mana.</summary>
    /// <param name="targetHealth">Health available before the hit.</param>
    /// <param name="life">Expected integer healing at ten percent.</param>
    /// <param name="mana">Expected exact mana at ten percent.</param>
    [Theory]
    [InlineData(3, 1, 0.3)]
    [InlineData(100, 4, 3.1)]
    public void EquippedBonusesRestoreBothResourcesAtomically(int targetHealth, int life, decimal mana)
    {
        var rig = new Rig(targetHealth);
        rig.Equip("ring", EquipmentSlot.RingLeft, 0.1m);
        var before = rig.Read();
        var resolution = Resolve(rig);
        Assert.Equal(50 + life, rig.Read().Source.Health);
        Assert.Equal(50 + mana, rig.Read().SourceMana!.Current);
        Assert.Equal(Math.Max(0, targetHealth - 31), rig.Read().Target.Health);
        Assert.Equal(before.Version + 1, rig.Read().Version);
        Assert.Single(resolution.Changes.OfType<ManaChanged>());
        Assert.Equal(CombatCommitStatus.AlreadyApplied, rig.State.TryCommit(resolution));
        Assert.Equal(before.Version + 1, rig.Read().Version);
    }

    /// <summary>Defenses, misses and full pools cannot manufacture recovery.</summary>
    /// <param name="mode">Immunity, natural-one miss or full resource pools.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void NonDamagingHitsAndFullPoolsDoNotRecover(int mode)
    {
        var rig = new Rig(100, mode == 1);
        rig.Equip("ring", EquipmentSlot.RingLeft, 0.5m);
        var read = rig.Read();
        if (mode == 0)
        {
            rig.State.UpdateCombatant(new(rig.Target, 100, 100, 0, 0, [new(DamageType.Fire, 1)], []));
        }
        else if (mode == 2)
        {
            rig.State.UpdateCombatant(new(rig.Source, 100, 100, 0, 0, [], [], read.Source.Offense));
            rig.State.RestoreMana(rig.Source, 50);
        }

        var resolution = Resolve(rig);
        Assert.Empty(resolution.Changes.OfType<ManaChanged>());
        Assert.DoesNotContain(resolution.Changes.OfType<HealthChanged>(), change => change.CombatantId == rig.Source);
    }

    /// <summary>Stacked equipment adds, caps at one hundred percent and clamps both pools to their maxima.</summary>
    [Fact]
    public void MultipleItemsStackAndCapAtMaximumResources()
    {
        var rig = new Rig(100);
        rig.Equip("left", EquipmentSlot.RingLeft, 0.75m);
        rig.Equip("right", EquipmentSlot.RingRight, 0.75m);
        Assert.Equal(1, rig.Read().Source.Offense.LifeLeech);
        Assert.Equal(1, rig.Read().Source.Offense.ManaLeech);
        var source = rig.Read().Source;
        rig.State.UpdateCombatant(new(rig.Source, 99, 100, 0, 0, [], [], source.Offense));
        rig.State.RestoreMana(rig.Source, 49.9m);
        Resolve(rig);
        Assert.Equal(100, rig.Read().Source.Health);
        Assert.Equal(100, rig.Read().SourceMana!.Current);
    }

    /// <summary>Selling or unequipping after launch removes leech from the next impact of the same instance.</summary>
    /// <param name="sell">Whether to sell rather than unequip.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EquipmentRemovalIsObservedAtImpact(bool sell)
    {
        var rig = new Rig(100);
        rig.Equip("ring", EquipmentSlot.RingLeft, 0.5m);
        var attack = rig.Attack();
        if (sell)
        {
            Assert.True(new ItemSaleService(rig.State).SellOwned(rig.Source, "ring") > 0);
        }
        else
        {
            new EquipmentService(rig.State).UnequipItem(rig.Source, EquipmentSlot.RingLeft);
        }

        var result = attack.Resolve(rig.Target);
        LogOutcome(result.Outcome);
        Assert.True(result.IsCommitted);
        Assert.Equal(50, rig.Read().Source.Health);
        Assert.Equal(50, rig.Read().SourceMana!.Current);
    }

    /// <summary>Self-hits cannot be used to recover either resource.</summary>
    [Fact]
    public void SelfDamageDoesNotRestoreResources()
    {
        var rig = new Rig(100);
        rig.Equip("ring", EquipmentSlot.RingLeft, 1);
        var impact = rig.Attack().Resolve(rig.Source);
        LogOutcome(impact.Outcome);
        Assert.True(impact.IsCommitted);
        Assert.Equal(19, rig.Read().Source.Health);
        Assert.Equal(50, rig.Read().SourceMana!.Current);
    }

    /// <summary>A bad mana proposal cannot publish preceding damage or consume the resolution identity.</summary>
    /// <param name="next">An invalid next balance.</param>
    [Theory]
    [InlineData(101)]
    [InlineData(49)]
    public void InvalidManaTransitionRollsBackHealth(decimal next)
    {
        var rig = new Rig(100);
        var before = rig.Read();
        var id = Guid.NewGuid();
        var result = new CombatResult(rig.Source, new(rig.Target, null, null, null, [], false));
        var bad = new CombatResolution(id, before.Version, result,
            [new HealthChanged(rig.Target, 100, 90), new ManaChanged(rig.Source, 50, next)], new([]));
        Assert.Throws<InvalidOperationException>(() => rig.State.TryCommit(bad));
        Assert.Equal(before.Version, rig.Read().Version);
        Assert.Equal(100, rig.Read().Target.Health);
        Assert.Equal(50, rig.Read().SourceMana!.Current);
        var good = new CombatResolution(id, before.Version, result,
            [new HealthChanged(rig.Target, 100, 90), new ManaChanged(rig.Source, 50, 51)], new([]));
        Assert.Equal(CombatCommitStatus.Applied, rig.State.TryCommit(good));
        Assert.Equal(51, rig.Read().SourceMana!.Current);
        Assert.Equal(CombatCommitStatus.AlreadyApplied, rig.State.TryCommit(good));
    }

    /// <summary>A resource change invalidates the whole pending combat resolution.</summary>
    [Fact]
    public void StaleManaSnapshotCannotPublishAnyCombatChange()
    {
        var rig = new Rig(100);
        var before = rig.Read();
        var resolution = new CombatResolution(Guid.NewGuid(), before.Version,
            new(rig.Source, new(rig.Target, null, null, null, [], false)),
            [new HealthChanged(rig.Target, 100, 90), new ManaChanged(rig.Source, 50, 51)], new([]));
        rig.State.RestoreMana(rig.Source, 1);
        Assert.Equal(CombatCommitStatus.VersionConflict, rig.State.TryCommit(resolution));
        Assert.Equal(100, rig.Read().Target.Health);
        Assert.Equal(51, rig.Read().SourceMana!.Current);
    }

    /// <summary>Skill recovery above one hundred percent applies once per victim and survives serialization.</summary>
    /// <param name="fraction">The skill's captured healing coefficient.</param>
    /// <param name="expected">Source HP after both victims lose their available HP.</param>
    [Theory]
    [InlineData(2, 64)]
    [InlineData(2.8, 71)]
    public void SkillLifeStealHealsEveryVictimWithoutOverkill(decimal fraction, int expected)
    {
        var rig = new Rig(3);
        var other = new CombatantId(Guid.NewGuid());
        rig.State.AddCombatant(new(other, 4, 100, 0, 0, [], []));
        var original = rig.Attack([new SkillLifestealDefinition(fraction)], true);
        var saved = RollForHonor.Infrastructure.Persistence.SnapshotJson.Capture(original.Attack);
        var payload = RollForHonor.Infrastructure.Persistence.SnapshotJson.Restore<AttackPayload>(saved);
        Assert.Equal(fraction, Assert.IsType<SkillLifestealDefinition>(Assert.Single(payload.Behaviors)).Fraction);
        var attack = rig.Attack(payload.Behaviors.ToArray(), true);
        var first = attack.Resolve(rig.Target);
        LogOutcome(first.Outcome);
        Assert.True(first.IsCommitted);
        var health = rig.Read().Source.Health;
        Assert.Null(attack.ResolveContact(rig.Target).Impact);
        Assert.Equal(health, rig.Read().Source.Health);
        var second = attack.Resolve(other);
        LogOutcome(second.Outcome);
        Assert.True(second.IsCommitted);
        Assert.Equal(expected, rig.Read().Source.Health);
    }

    /// <summary>Skill recovery respects the source cap, misses and additive equipped recovery.</summary>
    [Fact]
    public void SkillLifeStealPreservesCapsAndMisses()
    {
        var capped = new Rig(100);
        var hit = capped.Attack([new SkillLifestealDefinition(2)]).Resolve(capped.Target);
        LogOutcome(hit.Outcome);
        Assert.True(hit.IsCommitted);
        Assert.Equal(100, capped.Read().Source.Health);
        var miss = new Rig(100, true);
        var missed = miss.Attack([new SkillLifestealDefinition(2)]).Resolve(miss.Target);
        LogOutcome(missed.Outcome);
        Assert.Equal(50, miss.Read().Source.Health);
        var equipped = new Rig(3);
        equipped.Equip("ring", EquipmentSlot.RingLeft, 0.5m);
        var both = equipped.Attack([new SkillLifestealDefinition(2)]).Resolve(equipped.Target);
        LogOutcome(both.Outcome);
        Assert.Equal(58, equipped.Read().Source.Health);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SkillLifestealDefinition(-1));
    }

    private CombatResolution Resolve(Rig rig)
    {
        var impact = rig.Attack().Resolve(rig.Target);
        LogOutcome(impact.Outcome);
        Assert.True(impact.IsCommitted);
        return Assert.IsType<ResolvedCombat>(impact.Outcome).Resolution;
    }

    private sealed class Rig
    {
        internal InMemoryCombatState State { get; } = new();
        internal CombatantId Source { get; } = new(Guid.NewGuid());
        internal CombatantId Target { get; } = new(Guid.NewGuid());
        private readonly CombatImpactService _impacts;
        private readonly bool _miss;

        internal Rig(int targetHealth, bool miss = false)
        {
            _miss = miss;
            State.AddStatCombatant(Source, new(new StatBlock([new(new(StatType.MaxHealth), 100), new(new(StatType.MaxMana), 100)])));
            State.AddCombatant(new(Target, targetHealth, 100, 0, 0, [], []));
            State.UpdateCombatant(new(Source, 50, 100, 0, 0, [], [], Read().Source.Offense));
            State.TryStart(new(Guid.NewGuid(), Guid.NewGuid(), Source, "drain", Read().Version,
                new RollForHonor.Domain.Resources.Services.ResourceCostResolver(new RollForHonor.Domain.Resources.Services.AdditiveResourceCostPolicy()).Resolve([new(new("mana"), 50)], []), TimeSpan.Zero));
            _impacts = new(State, new CombatSnapshotBuilder(), new BasicAttackPipelineFactory(new DamageMultipliers(0, 1, 1, 1)),
                () => new RandomDiceRoller(new HitRandom(miss)));
        }

        internal CombatStateRead Read() => State.Read(Source, Target);
        internal AttackInstance Attack(AttackBehaviorDefinition[]? behaviors = null, bool once = false) => new(Source, new(new(1, 20), _miss ? -100 : 30, NaturalOutcomeShiftRules.Standard,
            [new(new(1, 2), 30, DamageType.Fire)], [], AttackTags.Melee, behaviors), _impacts,
            once ? new(AttackRepeatPolicy.OncePerTarget, AttackStopCondition.None, TimeSpan.FromSeconds(10)) : null, () => TimeSpan.Zero);

        internal void Equip(string id, EquipmentSlot slot, decimal fraction)
        {
            var item = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default).Create(id,
                new("ring", "Ring", ["ring"], [new(new(StatType.LifeLeech), StatOperation.Flat, fraction), new(new(StatType.ManaLeech), StatOperation.Flat, fraction)]), ItemRarity.Common);
            State.RegisterOwnedItem(Source, item);
            new EquipmentService(State).EquipItem(Source, id, slot);
        }
    }

    private sealed class HitRandom(bool miss) : Random
    {
        /// <inheritdoc />
        public override long NextInt64(long minValue, long maxValue) => maxValue == 21 && !miss ? 10 : minValue;
    }
}
