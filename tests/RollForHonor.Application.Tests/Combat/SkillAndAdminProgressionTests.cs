using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;

namespace RollForHonor.Application.Tests.Combat;

/// <summary>Checks atomic skill spending and separate administrative gold, experience and level controls.</summary>
public sealed class SkillAndAdminProgressionTests
{
    private static readonly ExperienceCurve Curve = new([0, 100, 300, 600, 1000, 1500, 2100, 2800, 3600, 4500]);

    /// <summary>Skill ranks spend once per accepted version, cap at five and survive level edits without point refunds.</summary>
    [Fact]
    public void SkillSpendingRejectsStaleUnknownUnaffordableAndCappedChoices()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 10);
        var before = state.ReadSkillAdvancement(owner);
        Assert.False(state.TryUpgradeSkill(owner, before.Version, "unknown"));
        Assert.Equal(before, state.ReadSkillAdvancement(owner));
        Assert.True(state.TryUpgradeSkill(owner, before.Version, "bow"));
        Assert.False(state.TryUpgradeSkill(owner, before.Version, "bow"));
        for (var rank = 3; rank <= 5; rank++)
        {
            Assert.True(state.TryUpgradeSkill(owner, state.ReadSkillAdvancement(owner).Version, "bow"));
        }

        var capped = state.ReadSkillAdvancement(owner);
        Assert.Equal(5, capped.Budget.GetRank("bow"));
        Assert.Equal(5, capped.Budget.AvailablePoints);
        Assert.False(state.TryUpgradeSkill(owner, capped.Version, "bow"));
        Assert.Equal(capped, state.ReadSkillAdvancement(owner));
        for (var rank = 2; rank <= 5; rank++)
        {
            Assert.True(state.TryUpgradeSkill(owner, state.ReadSkillAdvancement(owner).Version, "sword"));
        }

        Assert.True(state.TryUpgradeSkill(owner, state.ReadSkillAdvancement(owner).Version, "wand"));
        var exhausted = state.ReadSkillAdvancement(owner);
        Assert.Equal(0, exhausted.Budget.AvailablePoints);
        Assert.False(state.TryUpgradeSkill(owner, exhausted.Version, "wand"));
        Assert.Equal(exhausted, state.ReadSkillAdvancement(owner));
        state.UpdateNonEquipmentStats(owner, Profile(1));
        state.UpdateNonEquipmentStats(owner, Profile(10));
        Assert.Equal(0, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(5, state.ReadSkillAdvancement(owner).Budget.GetRank("bow"));
        Assert.Equal(18, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
    }

    /// <summary>Administrative XP is exact, separate from gold and reward bonuses, while +1 level synchronizes thresholds and ordinary point awards.</summary>
    [Fact]
    public void AdministrativeActionsRemainSeparateAndDoNotHeal()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        state.UpdateCombatant(new(owner, 40, 100, 0, 0, [], []));
        var profile = Profile(1);
        state.UpdateNonEquipmentStats(owner, new(profile.BaseValues.With(new(StatType.ExperienceGain), 3)));
        state.AddAdminGold(owner, 250);
        state.AddAdminExperience(owner, 50, Curve);
        Assert.Equal(250, state.ReadGoldWallet(owner).Balance);
        Assert.Equal(50, state.ReadExperience(owner, Curve).Total);
        Assert.Equal(1, state.ReadExperience(owner, Curve).Level);
        Assert.Equal(2, state.RaiseAdminLevel(owner, Curve)!.Level);
        Assert.Equal(100, state.ReadExperience(owner, Curve).Total);
        Assert.Equal(2, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(1, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(40, state.Read(owner, owner).Source.Health);
        state.AddAdminExperience(owner, 1000, Curve);
        Assert.Equal(5, state.ReadExperience(owner, Curve).Level);
        Assert.Equal(8, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(4, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(250, state.ReadGoldWallet(owner).Balance);
    }

    /// <summary>Invalid administrative values, gold overflow and level-cap attempts preserve all published state.</summary>
    [Fact]
    public void AdministrativeFailuresAndLevelCapPublishNothing()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 10);
        var before = state.ReadExperience(owner, Curve);
        Assert.Null(state.RaiseAdminLevel(owner, Curve));
        Assert.Equal(before, state.ReadExperience(owner, Curve));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.AddAdminGold(owner, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => state.AddAdminExperience(owner, 0, Curve));
        Assert.Equal(before, state.ReadExperience(owner, Curve));
        state.AddAdminGold(owner, long.MaxValue);
        var wallet = state.ReadGoldWallet(owner);
        Assert.Throws<OverflowException>(() => state.AddAdminGold(owner, 1));
        Assert.Equal(wallet, state.ReadGoldWallet(owner));
        state.SetInfiniteGold(owner, true);
        Assert.True(state.ReadGoldWallet(owner).Infinite);
        state.SetInfiniteGold(owner, false);
        Assert.Equal(long.MaxValue, state.ReadGoldWallet(owner).Balance);
        Assert.False(state.ReadGoldWallet(owner).Infinite);
    }

    /// <summary>Refunds return exactly one paid rank, reject replay and cannot reclaim the free starting rank.</summary>
    [Fact]
    public void SkillRefundsReturnOnePointAndRejectStaleOrStartingRanks()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 10);
        var start = state.ReadSkillAdvancement(owner);
        Assert.False(state.TryRefundSkill(owner, start.Version, "wand"));
        Assert.False(state.TryRefundSkill(owner, start.Version, "unknown"));
        Assert.Equal(start, state.ReadSkillAdvancement(owner));
        Assert.True(state.TryUpgradeSkill(owner, start.Version, "wand"));
        Assert.True(state.TryUpgradeSkill(owner, state.ReadSkillAdvancement(owner).Version, "wand"));
        var paid = state.ReadSkillAdvancement(owner);
        Assert.True(state.TryRefundSkill(owner, paid.Version, "wand"));
        Assert.False(state.TryRefundSkill(owner, paid.Version, "wand"));
        var refunded = state.ReadSkillAdvancement(owner);
        Assert.Equal(2, refunded.Budget.GetRank("wand"));
        Assert.Equal(8, refunded.Budget.AvailablePoints);
        Assert.Equal(3, paid.Budget.GetRank("wand"));
        Assert.True(state.TryRefundSkill(owner, refunded.Version, "wand"));
        var empty = state.ReadSkillAdvancement(owner);
        Assert.Equal(1, empty.Budget.GetRank("wand"));
        Assert.Equal(9, empty.Budget.AvailablePoints);
        Assert.False(state.TryRefundSkill(owner, empty.Version, "wand"));
        Assert.Equal(empty, state.ReadSkillAdvancement(owner));
        Assert.Equal(18, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
    }

    private static InMemoryCombatState Create(CombatantId owner, int level = 1)
    {
        var state = new InMemoryCombatState();
        state.AddStatCombatant(owner, Profile(level));

        return state;
    }

    private static StatProfile Profile(int level) => new(new StatBlock().With(new(StatType.CharacterLevel), level).With(new(StatType.MaxHealth), 100));
}
