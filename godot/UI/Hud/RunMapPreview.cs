using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Rewards;
using RollForHonor.Godot.Content.Combat;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.UI.Localization;
using RollForHonor.Godot.UI.Inventory;

namespace RollForHonor.Godot.UI.Hud;

internal static class RunMapPreview
{
    internal static string Describe(RunJourney journey, int nodeId, decimal luck, decimal experienceGain)
    {
        var node = journey.Nodes[nodeId];
        var map = node.Map;
        if (!journey.IsMapRevealed(nodeId))
        {
            return "";
        }

        var levels = journey.PreviewLevels(nodeId);
        var low = RunEncounterValues.Create(journey.Rules, map, levels.Minimum);
        var high = RunEncounterValues.Create(journey.Rules, map, levels.Maximum);
        var boss = map.Theme == "boss";
        var result = new StringBuilder();
        Heading(result, "Encounter");
        result.AppendLine(boss ? L.Text("One boss. No ordinary enemies.")
            : L.Format($"{journey.Rules.WavesPerMap} waves · {map.EnemiesPerWave} enemies per wave"));
        result.AppendLine(L.Format($"Health per enemy: {Colour(Range(low.Health, high.Health), map.Health > 1 ? "df927b" : "b5c9b0")}"));
        result.AppendLine(L.Format($"Outgoing damage: ×{Colour(Range(low.Damage, high.Damage, "0.##"), high.Damage > 1 ? "df927b" : "b5c9b0")}"));
        Heading(result, "Map modifiers");
        result.AppendLine(boss ? L.Text("Final confrontation") : Colour(L.Text(map.Effect),
            map.Health > 1 || map.Damage > 1 ? "df927b" : map.Health < 1 || map.Damage < 1 ? "b5c9b0" : "969791"));
        result.AppendLine(L.Format($"Enemy level: {Colour(Range(levels.Minimum, levels.Maximum), "d5b672")}"));
        if (!boss && low.RarityMultiplier > 1)
        {
            result.AppendLine(L.Format($"{RarityMarkup(Enum.Parse<ItemRarity>(map.EquipmentRarity))} chance bonus: {Colour($"+{(low.RarityMultiplier - 1).ToString("0%", CultureInfo.InvariantCulture)}", "b5c9b0")}"));
        }

        Heading(result, "Rewards per enemy");
        var monster = GameLootCatalog.Monsters.Single(entry => entry.GetProperty("id").GetString() == "sentinel");
        var gold = monster.GetProperty("gold");
        long Gold(decimal factor, bool maximum)
        {
            if (boss)
            {
                return checked((long)decimal.Ceiling(journey.Rules.Boss.Gold * factor));
            }

            var range = new GoldRange(Math.Max(1, checked((long)decimal.Ceiling(gold.GetProperty("minimum").GetInt64() * factor))),
                Math.Max(1, checked((long)decimal.Ceiling(gold.GetProperty("maximum").GetInt64() * factor))));
            return range.AmountAt(new GenerationLuck(luck).BoostD100(maximum ? 100 : 1));
        }

        result.AppendLine(L.Format($"Gold: {Colour(Range(Gold(low.Gold, false), Gold(high.Gold, true)), "d5b672")}"));
        var baseXp = boss ? journey.Rules.Boss.Experience : monster.GetProperty("experience").GetInt64();
        var lowXp = decimal.Ceiling(decimal.Ceiling(baseXp * low.Experience) * experienceGain);
        var highXp = decimal.Ceiling(decimal.Ceiling(baseXp * high.Experience) * experienceGain);
        result.AppendLine(L.Format($"Experience: {Colour(Range(lowXp, highXp), "b5c9b0")}"));
        Heading(result, "Equipment drop chance");
        if (boss)
        {
            result.AppendLine(L.Format($"Equipment rolls: {journey.Rules.Boss.EquipmentRolls}"));
            result.AppendLine(L.Text("Probabilities below are per equipment roll."));
        }

        var lower = Chances(low, luck);
        var upper = Chances(high, luck);
        foreach (var rarity in new ItemRarity?[] { null, ItemRarity.Common, ItemRarity.Uncommon, ItemRarity.Rare, ItemRarity.Epic, ItemRarity.Legendary })
        {
            var first = lower.GetValueOrDefault(rarity?.ToString() ?? "none");
            var second = upper.GetValueOrDefault(rarity?.ToString() ?? "none");
            result.AppendLine(L.Format($"{(rarity is { } value ? RarityMarkup(value) : L.Text("No equipment"))}: {Range(Math.Min(first, second), Math.Max(first, second), "0.####%")}"));
        }

        result.AppendLine();
        result.AppendLine(L.Format($"Based on current Luck: {luck:0.##}"));
        if (levels.Minimum != levels.Maximum)
        {
            result.AppendLine(L.Text("Future values depend on your chosen route."));
        }

        var rarities = Enum.GetValues<ItemRarity>()
            .Where(rarity => lower.GetValueOrDefault(rarity.ToString()) > 0 || upper.GetValueOrDefault(rarity.ToString()) > 0)
            .ToArray();
        if (rarities.Length > 0)
        {
            var slots = monster.GetProperty("slots")
                .EnumerateArray()
                .Where(slot => slot.GetProperty("weight").GetInt32() > 0)
                .Select(slot => slot.GetProperty("slot").GetString())
                .ToHashSet();
            var generation = GameLootCatalog.Bases
                .Where(entry => entry.GetProperty("loot_enabled").GetBoolean()
                    && entry.GetProperty("item_level").GetInt32() <= levels.Minimum
                    && slots.Contains(entry.GetProperty("slot").GetString()))
                .Min(entry => entry.TryGetProperty("generation", out var value) ? value.GetInt32() : 1);
            var minimumLevel = new ItemProgression().ItemLevel(generation, rarities.Min());
            result.AppendLine(L.Format($"Minimum dropped item level: {minimumLevel}"));
        }

        result.AppendLine(L.Text("Loot is generated separately from enemy equipment. Rarity is not guaranteed."));
        Heading(result, "Enemy roster");
        if (boss)
        {
            result.AppendLine(L.Text(journey.Rules.Boss.Name));
            result.AppendLine(L.Text("Ground slam · Rockfall · Charge"));
            result.AppendLine(L.Text("Unique moveset. No ordinary equipment."));
        }
        else
        {
            var branches = new[] { "sword", "bow", "wand" };
            var roster = Enumerable.Range(1, journey.Rules.WavesPerMap)
                .SelectMany(wave => Enumerable.Range(0, map.EnemiesPerWave).Select(index => branches[(index + wave - 1) % 3]))
                .GroupBy(branch => branch);
            foreach (var group in roster)
            {
                var skill = WeaponSkillCatalog.Get(group.Key);
                var name = group.Key == "sword" ? "Raider" : group.Key == "wand" ? "Invoker" : "Sentinel";
                result.AppendLine(L.Format($"{L.Text(name)} ×{group.Count()}"));
                result.AppendLine($"[color=#969791]{L.Text(skill.PrimaryName)} · {L.Text(skill.SecondaryName)}[/color]");
                if (group.Key == "wand")
                {
                    result.AppendLine(L.Format($"Lightning: ×{journey.Rules.CasterSecondaryDamageMultiplier:0.##} damage · {journey.Rules.CasterSecondaryWindupSeconds:0.##} s warning"));
                }
            }

            result.AppendLine(L.Format($"Enemy equipment: {RarityMarkup(Enum.Parse<ItemRarity>(map.EquipmentRarity))}"));
        }

        return result.ToString();
    }

    internal static Dictionary<string, decimal> Chances(RunEncounterValues values, decimal luck)
    {
        var group = GameLootCatalog.EquipmentGroup("sentinel", luck, values.Loot, values.Rarity, values.RarityMultiplier);
        return group.Bands
            .Select((band, index) => (Key: band.Outcome.Rarity?.ToString() ?? "none", Chance: (decimal)((index + 1 < group.Bands.Count
                ? group.Bands[index + 1].MinimumRoll : group.Dice.Sides + 1) - band.MinimumRoll) / group.Dice.Sides))
            .GroupBy(entry => entry.Key)
            .ToDictionary(entries => entries.Key, entries => entries.Sum(entry => entry.Chance));
    }

    internal static string RarityMarkup(ItemRarity rarity) =>
        $"[url=rarity:{rarity}][color=#{ItemPresentation.RarityColor(rarity).ToHtml(false)}]{L.Text(rarity.ToString())}[/color][/url]";

    private static string Colour(string text, string hex) => $"[color=#{hex}]{text}[/color]";

    private static string Range(decimal minimum, decimal maximum, string format = "0") => minimum == maximum
        ? minimum.ToString(format, CultureInfo.InvariantCulture)
        : $"{minimum.ToString(format, CultureInfo.InvariantCulture)}–{maximum.ToString(format, CultureInfo.InvariantCulture)}";

    private static void Heading(StringBuilder text, string title)
    {
        text.AppendLine();
        text.AppendLine($"[color=#af9977][b]{L.Text(title)}[/b][/color]");
    }
}
