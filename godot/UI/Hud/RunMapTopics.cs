using System;
using Godot;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Content.Items;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Common;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.UI.Hud;

internal static class RunMapTopics
{
    internal static InspectionTopic Resolve(string key, RunRules rules)
    {
        if (key.StartsWith("rarity:", StringComparison.Ordinal) && Enum.TryParse<ItemRarity>(key[7..], out var rarity)
            && Enum.IsDefined(rarity))
        {
            return Rarity(rarity, rules);
        }

        return Generation();
    }

    private static InspectionTopic Rarity(ItemRarity rarity, RunRules rules)
    {
        var capacity = ItemRuleContent.LoadRarityRules().GetCapacity(rarity);
        var color = ItemPresentation.RarityColor(rarity);
        return new(L.Format($"{rarity} equipment"),
            L.Text("Rarity sets affix capacity and base power. Enemy equipment and dropped items are generated separately; worn rarity does not guarantee a drop."), color,
        [
            new(L.Text("Affix slots"), color, () => Slots(rarity, capacity)),
            new(L.Text("Equipment and loot chances"), HonorTheme.Brass, () => Loot(rules)),
            new(L.Text("Item generation and level"), HonorTheme.Brass, Generation)
        ], [new(L.Format($"Maximum affix slots: {capacity}"), color)]);
    }

    private static InspectionTopic Slots(ItemRarity rarity, int capacity) => new(L.Text("Affix slots"),
        L.Text("Capacity is a limit, not a promise that every slot is occupied. Enemy starter equipment has no affixes. Dropped equipment rolls its own affixes."),
        ItemPresentation.RarityColor(rarity),
        [new(L.Text("Affix tiers"), HonorTheme.Brass, Tiers)],
        [new(L.Format($"{rarity}: up to {capacity} affixes"), ItemPresentation.RarityColor(rarity))]);

    private static InspectionTopic Tiers() => new(L.Text("Affix tiers"),
        L.Text("Each affix has its own tier and roll range. T1 is strongest and T7 weakest. Eligible tiers depend on item level; rarity determines capacity rather than guaranteeing a tier."),
        HonorTheme.Brass, [new(L.Text("Item generation and level"), HonorTheme.Brass, Generation)]);

    private static InspectionTopic Generation() => new(L.Text("Item generation and level"),
        L.Text("Live drops use first-generation bases. Item level is 10 × generation + 10 × rarity index + enhancement. Enemy level improves rewards without unlocking later base generations."),
        HonorTheme.Brass, [new(L.Text("Affix tiers"), HonorTheme.Brass, Tiers)]);

    private static InspectionTopic Loot(RunRules rules) => new(L.Text("Equipment and loot chances"),
        L.Text("The map shows absolute drop probabilities after enemy level, map factors and current Luck. Epic or Legendary worn equipment can boost the matching rarity; an item is still generated separately. Probabilities remain normalized."),
        HonorTheme.Brass, [new(L.Text("Relative chance bonus"), HonorTheme.Brass, () => Relative(rules.EquipmentRarityBonus))]);

    private static InspectionTopic Relative(decimal bonus) => new(L.Text("Relative chance bonus"),
        L.Text("A relative +100% doubles 0.1% to 0.2%; it does not add 100 percentage points. Bonus probability comes from the no-item outcome; if needed, equipment probabilities are capped proportionally."),
        HonorTheme.Brass, facts: [new(L.Format($"Configured matching rarity bonus: {bonus:0%}"), HonorTheme.Brass)]);
}
