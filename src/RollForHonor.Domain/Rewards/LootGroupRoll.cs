using RollForHonor.Domain.Dice.Models;

namespace RollForHonor.Domain.Rewards;

/// <summary>Retains one group's actual rolls and selected outcome without generating equipment.</summary>
public sealed class LootGroupRoll
{
    /// <summary>Gets the stable rolled group identity.</summary>
    public string GroupId { get; }

    /// <summary>Gets the captured natural selection roll.</summary>
    public DiceRoll SelectionRoll { get; }

    /// <summary>Gets the already calculated nonnegative Luck bonus applied to selection only.</summary>
    public int LuckBonus { get; }

    /// <summary>Gets the selected table outcome, including an explicit empty result.</summary>
    public LootOutcome Outcome { get; }

    /// <summary>Gets the separate natural quantity d100, or null for equipment/no reward.</summary>
    public DiceRoll? QuantityRoll { get; }

    /// <summary>Gets captured generation Luck; selection may use an explicitly adjusted group and gold uses its amount policy.</summary>
    public GenerationLuck Luck { get; }

    /// <summary>Gets the capped Luck-adjusted d100, or null when the outcome is not gold.</summary>
    public decimal? EffectiveQuantityRoll => QuantityRoll is null ? null : Luck.BoostD100(QuantityRoll.Total);

    /// <summary>Gets the captured integer gold amount; zero for equipment/no reward.</summary>
    public long GoldAmount { get; }

    /// <summary>Restores the captured outcome and natural rolls without repeating reward selection.</summary>
    /// <param name="groupId">The nonblank group identity.</param>
    /// <param name="selectionRoll">The captured natural selection roll.</param>
    /// <param name="luckBonus">The nonnegative selection bonus.</param>
    /// <param name="outcome">The already selected outcome.</param>
    /// <param name="quantityRoll">The captured natural d100 for gold, otherwise null.</param>
    /// <param name="goldAmount">The captured gold quantity, otherwise zero.</param>
    /// <param name="luck">Captured generation Luck.</param>
    /// <exception cref="ArgumentException">Identity or captured amount/provenance is inconsistent.</exception>
    /// <exception cref="ArgumentNullException">A required value is null.</exception>
    public LootGroupRoll(string groupId, DiceRoll selectionRoll, int luckBonus,
        LootOutcome outcome, DiceRoll? quantityRoll, long goldAmount, GenerationLuck luck)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupId);
        ArgumentNullException.ThrowIfNull(selectionRoll);
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(luck);
        if (luckBonus < 0 || outcome.Gold is null && (quantityRoll is not null || goldAmount != 0)
            || outcome.Gold is not null && (quantityRoll is null || quantityRoll.Formula.Count != 1
                || quantityRoll.Formula.Sides != 100 || goldAmount != outcome.Gold.AmountAt(luck.BoostD100(quantityRoll.Total))))
        {
            throw new ArgumentException("Invalid captured reward provenance.");
        }

        GroupId = groupId;
        SelectionRoll = selectionRoll;
        LuckBonus = luckBonus;
        Outcome = outcome;
        QuantityRoll = quantityRoll;
        GoldAmount = goldAmount;
        Luck = luck;
    }
}
