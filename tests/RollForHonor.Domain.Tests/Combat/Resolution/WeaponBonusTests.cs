using RollForHonor.Domain.Combat.Attacks.Models;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.Damage.Services;
using RollForHonor.Domain.Combat.Resolution.Models;
using RollForHonor.Domain.Combat.Resolution.Services.Steps;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Dice.Models;
using RollForHonor.Domain.Dice.Services;
using RollForHonor.Domain.Stats;

namespace RollForHonor.Domain.Tests.Combat.Resolution;

/// <summary>Checks base-cadence flat normalization and weapon-sized bonus dice in actual calculation steps.</summary>
public sealed class WeaponBonusTests
{
    /// <summary>The same flat bonus supplies equal base-cadence DPS for all three weapon roles.</summary>
    /// <param name="speed">The base attacks per second.</param>
    [Theory]
    [InlineData(4)]
    [InlineData(3)]
    [InlineData(1)]
    public void FlatBonusHasEqualBaseCadenceDps(int speed)
    {
        var request = Request(speed, 6);
        var dice = new MaximumDice();
        var raw = new RawDamageStep(new RawDamageResolver()).Execute(new(request), dice);
        var result = new SourceDamageStep().Execute(raw, dice);
        var added = result.BeforeDefenses!.Damage.Sum() - raw.BeforeDefenses!.Damage.Sum();
        Assert.Equal(12, added * speed);
    }

    /// <summary>Generic and previously captured fixed dice follow the currently accepted weapon die.</summary>
    /// <param name="sides">The weapon die face count.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(12)]
    public void BonusDiceFollowTheWeapon(int sides)
    {
        var result = new RawDamageStep(new RawDamageResolver()).Execute(new(Request(1, sides)), new MaximumDice());
        var rolls = result.BeforeDefenses!.Breakdown.Steps.Single().ComponentRolls;
        Assert.Equal(2, rolls.Count);
        Assert.Equal(sides, rolls[1].Component.Dice.Sides);
        Assert.Equal(3, rolls[1].Component.Dice.Count);
        Assert.Equal(DamageType.Piercing, rolls[1].Component.Type);
    }

    /// <summary>Integer normalization has explicit rounding and rejects invalid weapon cadence.</summary>
    [Fact]
    public void RoundingAndIndependentAttacksRemainDefined()
    {
        Assert.Equal(3, WeaponDamageBonuses.FlatAmount(10, 4));
        Assert.Equal(10, WeaponDamageBonuses.FlatAmount(10, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => WeaponDamageBonuses.FlatAmount(10, 0));
    }

    private static CombatRequest Request(decimal speed, int sides)
    {
        var stats = new StatBlock().With(new(StatType.AddedWeaponDice), 2);
        var offense = new CombatOffense(addedDamage: [new(DamageType.Piercing, 12)],
            addedDice: [new(new(1, 4), 0, DamageType.Fire)], statusStats: stats);
        var source = new CombatantSnapshot(new(Guid.NewGuid()), 100, 100, 0, 0, [], [], offense);
        var target = new CombatantSnapshot(new(Guid.NewGuid()), 100, 100, 0, 0, [], []);
        return new(Guid.NewGuid(), source.Id, target.Id,
            new(new(1, 20), 0, NaturalOutcomeShiftRules.Standard, [new(new(1, sides), 0, DamageType.Piercing)], [],
                AttackTags.Ranged, weaponAttacksPerSecond: speed), new(1, source, target));
    }

    private sealed class MaximumDice : IDiceRoller
    {
        private readonly List<DiceRoll> _rolls = [];

        /// <inheritdoc />
        public DiceTrace Trace => new(_rolls);

        /// <inheritdoc />
        public DiceRoll Roll(DiceFormula formula)
        {
            var roll = new DiceRoll(formula, Enumerable.Repeat(formula.Sides, formula.Count).ToArray(), formula.Sides * formula.Count);
            _rolls.Add(roll);
            return roll;
        }
    }
}
