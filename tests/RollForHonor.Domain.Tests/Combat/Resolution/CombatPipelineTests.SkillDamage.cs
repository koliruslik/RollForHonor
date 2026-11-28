using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Resolution.Services.Steps;
using RollForHonor.Domain.Combat.State.Models;

namespace RollForHonor.Domain.Tests.Combat.Resolution;

public sealed partial class CombatPipelineTests
{
    /// <summary>Skill scaling combines item and skill coefficients before one ceiling, without rerolling or amplifying separate additions.</summary>
    [Theory]
    [InlineData(0.5, 4)]
    [InlineData(2, 13)]
    [InlineData(1.75, 11)]
    [InlineData(2.5, 16)]
    [InlineData(3.5, 22)]
    public void SkillScalingPreservesCombinedRoundingAndSeparateAffixes(decimal coefficient, int expectedBase)
    {
        var source = new CombatantSnapshot(new(Guid.NewGuid()), 100, 100, 0, 0, [], [],
            new CombatOffense(addedDamage: [new(DamageType.Fire, 3)], addedDice: [new(new(1, 4), 0, DamageType.Cold)]));
        var request = CreateRequest(source: source, damage: [new(new(1, 4), 2, DamageType.Slashing, 1.025m)], skillMultiplier: coefficient);
        var dice = new CountingDice();
        var raw = RawDamage().Execute(new CombatContext(request), dice);
        var scaled = new SkillBaseDamageStep().Execute(raw, dice);
        var result = new SourceDamageStep().Execute(scaled, dice);

        Assert.Equal(7, raw.BeforeDefenses!.Damage.Components[0].Amount);
        Assert.Equal(expectedBase, result.BeforeDefenses!.Damage.Components[0].Amount);
        Assert.Equal(4, result.BeforeDefenses.Damage.Components[1].Amount);
        Assert.Equal(3, result.BeforeDefenses.Damage.Components[2].Amount);
        Assert.Equal(2, dice.Trace.Rolls.Count);
        var recorded = Assert.Single(result.BeforeDefenses.Breakdown.Steps.Where(step => step.Type == DamageStepType.SkillBaseMultiplier));
        Assert.Equal(coefficient, recorded.Multiplier);
        Assert.Same(raw.BeforeDefenses.Breakdown.Steps[0].ComponentRolls[0], Assert.Single(recorded.ComponentRolls));
        Assert.Throws<InvalidOperationException>(() => new SkillBaseDamageStep().Execute(scaled, dice));
        Assert.Throws<InvalidOperationException>(() => new SkillBaseDamageStep().Execute(new SourceDamageStep().Execute(raw, dice), dice));
        var modified = raw with
        {
            BeforeDefenses = new(new DamageBreakdown(raw.BeforeDefenses.Breakdown.Steps.Append(
                new DamageStep(DamageStepType.FlatBonus, raw.BeforeDefenses.Damage, raw.BeforeDefenses.Damage)).ToArray()), raw.BeforeDefenses.Damage)
        };
        Assert.Throws<InvalidOperationException>(() => new SkillBaseDamageStep().Execute(modified, dice));
    }

    /// <summary>Primary attacks retain their context and do not invent a scaling stage or consume dice.</summary>
    [Fact]
    public void UnitSkillMultiplierIsANoOp()
    {
        var dice = new CountingDice();
        var raw = RawDamage().Execute(new CombatContext(CreateRequest()), dice);
        Assert.Same(raw, new SkillBaseDamageStep().Execute(raw, dice));
        Assert.Single(dice.Trace.Rolls);
    }

    /// <summary>Nonpositive coefficients and scaling before raw rolls fail rather than losing skill damage silently.</summary>
    [Fact]
    public void SkillScalingRejectsInvalidPayloadAndMissingRolls()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateRequest(skillMultiplier: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateRequest(skillMultiplier: -1));
        Assert.Throws<InvalidOperationException>(() => new SkillBaseDamageStep().Execute(new CombatContext(CreateRequest(skillMultiplier: 2)), new CountingDice()));
    }
}
