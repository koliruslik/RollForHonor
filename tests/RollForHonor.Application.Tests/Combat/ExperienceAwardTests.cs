using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;

namespace RollForHonor.Application.Tests.Combat;

/// <summary>Checks direct once-only experience rewards, captured bonuses and atomic level/point publication.</summary>
public sealed class ExperienceAwardTests
{
    private static readonly ExperienceCurve Curve = new([0, 100, 300, 600, 1000, 1500, 2100, 2800, 3600, 4500]);

    /// <summary>Bonuses are captured at the defeat award, upward rounding is deterministic and retries cannot duplicate experience.</summary>
    [Fact]
    public void DefeatAwardsExperienceImmediatelyOnceWithTheCurrentBonus()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var source = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        state.AddCombatant(new(source, 0, 10, 0, 0, [], []));
        var profile = state.ReadEquipment(owner).NonEquipmentProfile;
        state.UpdateNonEquipmentStats(owner, new(profile.BaseValues, [new(new(StatType.ExperienceGain), StatOperation.Increased, 0.25m, "ring")]));

        var award = state.TryAwardExperience(owner, source, 10, Curve);
        Assert.Equal(13, award!.Amount);
        Assert.Equal(13, state.ReadExperience(owner, Curve).Total);
        state.UpdateNonEquipmentStats(owner, profile);
        var beforeRetry = state.ReadExperience(owner, Curve);
        Assert.Null(state.TryAwardExperience(owner, source, 1000, Curve));
        Assert.Equal(beforeRetry, state.ReadExperience(owner, Curve));
    }

    /// <summary>A large reward crosses all intermediate levels, awards both budgets and preserves current HP/mana.</summary>
    [Fact]
    public void OneRewardCanCrossSeveralLevelsWithoutHealingOrDuplicatingPointAwards()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var source = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        state.AddCombatant(new(source, 0, 10, 0, 0, [], []));
        state.UpdateCombatant(new(owner, 40, 100, 0, 0, [], []));
        var mana = state.ReadForStart(owner, "test", Guid.NewGuid()).Resources.Single().Amount;

        var award = state.TryAwardExperience(owner, source, 1000, Curve);
        Assert.Equal(5, award!.Level);
        Assert.Equal(1, award.PreviousLevel);
        Assert.Equal(8, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(4, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(40, state.Read(owner, owner).Source.Health);
        Assert.Equal(mana, state.ReadForStart(owner, "test", Guid.NewGuid()).Resources.Single().Amount);
        var read = state.ReadExperience(owner, Curve);
        Assert.Equal(0, read.Current);
        Assert.Equal(500, read.Required);
        Assert.True(state.TryAllocateAttribute(owner, read.Version, StatType.Strength));
        Assert.Equal(1000, state.ReadExperience(owner, Curve).Total);
    }

    /// <summary>Alive sources and arithmetic failures preserve the session and do not consume the defeat receipt.</summary>
    [Fact]
    public void InvalidRewardsPublishNeitherExperienceNorReceipts()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var source = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        state.AddCombatant(new(source, 10, 10, 0, 0, [], []));
        var before = state.ReadExperience(owner, Curve);
        Assert.Throws<InvalidOperationException>(() => state.TryAwardExperience(owner, source, 10, Curve));
        Assert.Equal(before, state.ReadExperience(owner, Curve));
        state.UpdateCombatant(new(source, 0, 10, 0, 0, [], []));
        var profile = state.ReadEquipment(owner).NonEquipmentProfile;
        state.UpdateNonEquipmentStats(owner, new(profile.BaseValues.With(new(StatType.ExperienceGain), decimal.MaxValue)));
        before = state.ReadExperience(owner, Curve);
        Assert.Throws<OverflowException>(() => state.TryAwardExperience(owner, source, 10, Curve));
        Assert.Equal(before, state.ReadExperience(owner, Curve));
        state.UpdateNonEquipmentStats(owner, profile);
        Assert.Equal(10, state.TryAwardExperience(owner, source, 10, Curve)!.Amount);
    }

    /// <summary>Experience beyond the cap cannot create extra levels or advancement points.</summary>
    [Fact]
    public void LevelCapRetainsTheTotalWithoutAwardingExtraPoints()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        foreach (var reward in new[] { 5000L, 1000L })
        {
            var source = new CombatantId(Guid.NewGuid());
            state.AddCombatant(new(source, 0, 10, 0, 0, [], []));
            state.TryAwardExperience(owner, source, reward, Curve);
        }

        Assert.Equal(10, state.ReadExperience(owner, Curve).Level);
        Assert.Equal(6000, state.ReadExperience(owner, Curve).Total);
        Assert.Equal(0, state.ReadExperience(owner, Curve).Required);
        Assert.Equal(18, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(9, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
    }

    private static InMemoryCombatState Create(CombatantId owner)
    {
        var state = new InMemoryCombatState();
        state.AddStatCombatant(owner, new(new StatBlock().With(new(StatType.MaxHealth), 100).With(new(StatType.MaxMana), 50)));

        return state;
    }
}
