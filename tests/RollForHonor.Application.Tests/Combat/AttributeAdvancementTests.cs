using RollForHonor.Application.Equipment.Models;
using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;

namespace RollForHonor.Application.Tests.Combat;

/// <summary>Checks once-only level awards, atomic spending and equipment gates through the real session adapter.</summary>
public sealed class AttributeAdvancementTests
{
    /// <summary>Crossing several levels awards every intervening level once, even after administrative level changes.</summary>
    [Fact]
    public void AwardsAccumulateOnceWithoutHealingOrChangingCombatStats()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        Assert.Equal(0, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        var actor = state.Read(owner, owner).Source;
        state.UpdateCombatant(new(owner, 40, actor.MaxHealth, actor.Armor, actor.Evasion, [], []));
        var mana = state.ReadForStart(owner, "test", Guid.NewGuid()).Resources;
        state.UpdateNonEquipmentStats(owner, Profile(5));
        Assert.Equal(8, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        state.UpdateNonEquipmentStats(owner, Profile(2));
        state.UpdateNonEquipmentStats(owner, Profile(5));
        Assert.Equal(8, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        state.UpdateNonEquipmentStats(owner, Profile(10));
        Assert.Equal(18, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(40, state.Read(owner, owner).Source.Health);
        Assert.Equal(100, state.Read(owner, owner).Source.MaxHealth);
        Assert.Equal(mana, state.ReadForStart(owner, "test", Guid.NewGuid()).Resources);
    }

    /// <summary>All four attributes can consume the shared attribute budget, while invalid and repeated requests publish nothing.</summary>
    [Fact]
    public void AllocationRejectsStaleReadsAndExhaustedOrInvalidSpending()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 3);
        var before = state.ReadAttributeAdvancement(owner);
        Assert.False(state.TryAllocateAttribute(owner, before.Version, StatType.MaxHealth));
        Assert.Equal(before, state.ReadAttributeAdvancement(owner));

        foreach (var type in new[] { StatType.Strength, StatType.Dexterity, StatType.Intelligence, StatType.Luck })
        {
            var read = state.ReadAttributeAdvancement(owner);
            Assert.True(state.TryAllocateAttribute(owner, read.Version, type));
            Assert.False(state.TryAllocateAttribute(owner, read.Version, type));
            Assert.Equal(1, state.GetStats(owner).Get(new(type)));
        }

        var spent = state.ReadAttributeAdvancement(owner);
        Assert.Equal(0, spent.Budget.AvailablePoints);
        Assert.False(state.TryAllocateAttribute(owner, spent.Version, StatType.Strength));
        Assert.Equal(spent, state.ReadAttributeAdvancement(owner));
    }

    /// <summary>Spending unlocks a real equipment gate without letting an item's own bonus satisfy that gate.</summary>
    [Fact]
    public void AllocatedAttributesUnlockEquipmentAndPreserveItsContributions()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 3);
        var item = new ItemFactory(ItemRarityRules.Default, ItemStatRules.Default).Create("required",
            new("armor", "Armor", ["body-armor"], [new(new(StatType.Strength), StatOperation.Flat, 50)],
                requirements: new(3, StatType.Strength, 3)), ItemRarity.Common);
        state.RegisterOwnedItem(owner, item);
        var equipment = new EquipmentService(state);
        Assert.Equal(EquipmentChangeStatus.RequirementsNotMet, equipment.EquipItem(owner, item.Id, EquipmentSlot.BodyArmor));

        for (var point = 0; point < 3; point++)
        {
            Assert.True(state.TryAllocateAttribute(owner, state.ReadAttributeAdvancement(owner).Version, StatType.Strength));
        }

        Assert.Equal(EquipmentChangeStatus.Applied, equipment.EquipItem(owner, item.Id, EquipmentSlot.BodyArmor));
        Assert.Equal(53, state.GetStats(owner).Get(new(StatType.Strength)));
        Assert.True(state.TryAllocateAttribute(owner, state.ReadAttributeAdvancement(owner).Version, StatType.Luck));
        Assert.Same(item, state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.BodyArmor));
        Assert.Equal(53, state.GetStats(owner).Get(new(StatType.Strength)));
    }

    /// <summary>A failed stat recomposition cannot spend points or publish partial stat changes.</summary>
    [Fact]
    public void OverflowDuringAllocationPreservesTheEntireSession()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner, 2);
        var profile = Profile(2);
        state.UpdateNonEquipmentStats(owner, new(profile.BaseValues.With(new(StatType.Strength), decimal.MaxValue)));
        var before = state.ReadAttributeAdvancement(owner);
        var stats = state.GetStats(owner);
        Assert.Throws<OverflowException>(() => state.TryAllocateAttribute(owner, before.Version, StatType.Strength));
        Assert.Equal(before, state.ReadAttributeAdvancement(owner));
        Assert.Same(stats, state.GetStats(owner));
    }

    /// <summary>Skill awards survive attribute spending and repeated level edits without sharing the attribute budget.</summary>
    [Fact]
    public void SkillPointsAreAwardedOnceAndRemainIndependentOfAttributeSpending()
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        Assert.Equal(0, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        state.UpdateNonEquipmentStats(owner, Profile(3));
        Assert.Equal(2, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.True(state.TryAllocateAttribute(owner, state.ReadAttributeAdvancement(owner).Version, StatType.Strength));
        Assert.Equal(2, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(3, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        state.UpdateNonEquipmentStats(owner, Profile(2));
        state.UpdateNonEquipmentStats(owner, Profile(3));
        Assert.Equal(2, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        state.UpdateNonEquipmentStats(owner, Profile(10));
        Assert.Equal(9, state.ReadSkillAdvancement(owner).Budget.AvailablePoints);
        Assert.Equal(17, state.ReadAttributeAdvancement(owner).Budget.AvailablePoints);
        var skillBudget = state.ReadSkillAdvancement(owner);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.UpdateNonEquipmentStats(owner, Profile(11)));
        Assert.Equal(skillBudget, state.ReadSkillAdvancement(owner));
        var cappedOwner = new CombatantId(Guid.NewGuid());
        var initializedAtCap = Create(cappedOwner, 10);
        Assert.Equal(9, initializedAtCap.ReadSkillAdvancement(cappedOwner).Budget.AvailablePoints);
    }

    /// <summary>Invalid levels leave both the awarded budget and published stats unchanged.</summary>
    /// <param name="level">The invalid requested character level.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void InvalidLevelPublishesNothing(int level)
    {
        var owner = new CombatantId(Guid.NewGuid());
        var state = Create(owner);
        var before = state.ReadAttributeAdvancement(owner);
        Assert.Throws<ArgumentOutOfRangeException>(() => state.UpdateNonEquipmentStats(owner, Profile(level)));
        Assert.Equal(before, state.ReadAttributeAdvancement(owner));
    }

    private static InMemoryCombatState Create(CombatantId owner, int level = 1)
    {
        var state = new InMemoryCombatState();
        state.AddStatCombatant(owner, Profile(level));

        return state;
    }

    private static StatProfile Profile(int level) => new(new StatBlock()
        .With(new(StatType.CharacterLevel), level)
        .With(new(StatType.MaxHealth), 100)
        .With(new(StatType.MaxMana), 50));
}
