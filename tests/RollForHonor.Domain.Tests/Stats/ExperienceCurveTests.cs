using RollForHonor.Domain.Stats;

namespace RollForHonor.Domain.Tests.Stats;

/// <summary>Checks configured level thresholds and independent neutral reward/travel coefficients.</summary>
public sealed class ExperienceCurveTests
{
    /// <summary>Each threshold advances exactly once, and administrative levels retain zero progress until their floor is reached.</summary>
    [Fact]
    public void ThresholdsProduceCorrectLevelAndWithinLevelProgress()
    {
        var curve = new ExperienceCurve([0, 100, 300, 600, 1000, 1500, 2100, 2800, 3600, 4500]);
        Assert.Equal(1, curve.LevelFor(99));
        Assert.Equal(2, curve.LevelFor(100));
        Assert.Equal(10, curve.LevelFor(long.MaxValue));
        Assert.Equal((25L, 200L), curve.Progress(125, 2));
        Assert.Equal((0L, 300L), curve.Progress(0, 3));
        Assert.Equal((0L, 0L), curve.Progress(4500, 10));
        Assert.Throws<ArgumentException>(() => new ExperienceCurve([0, 100]));
        Assert.Throws<ArgumentException>(() => new ExperienceCurve([0, 1, 2, 3, 4, 4, 6, 7, 8, 9]));
    }

    /// <summary>Projectile speed and experience bonuses use ordinary additive Increased and independent More stacking.</summary>
    /// <param name="type">The independent coefficient being checked.</param>
    [Theory]
    [InlineData(StatType.ProjectileSpeed)]
    [InlineData(StatType.ExperienceGain)]
    public void NewCoefficientsHaveNeutralDefaultsAndNormalModifierStacking(StatType type)
    {
        var key = new StatKey(type);
        var other = new StatKey(type == StatType.ProjectileSpeed ? StatType.ExperienceGain : StatType.ProjectileSpeed);
        Assert.Equal(1, new StatBlock().Get(key));
        var stats = new StatCalculator().Calculate(new(new StatBlock(),
            [new(key, StatOperation.Increased, 0.2m, "one"), new(key, StatOperation.Increased, 0.3m, "two"), new(key, StatOperation.More, 0.2m, "three")]));
        Assert.Equal(1.8m, stats.Get(key));
        Assert.Equal(1, stats.Get(other));
        Assert.Equal(1, stats.Get(new(StatType.AttackSpeed)));
    }
}
