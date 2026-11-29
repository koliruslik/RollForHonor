using System;
using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Godot.Gameplay.Runs;

internal sealed record RunEncounterValues(int Health, decimal Damage, decimal Gold, decimal Experience,
    decimal Loot, ItemRarity? Rarity, decimal RarityMultiplier)
{
    internal static RunEncounterValues Create(RunRules rules, RunMap map, int level)
    {
        var boss = map.Theme == "boss";
        var reward = 1 + (level - 1) * rules.RewardPerLevel;
        var health = boss ? rules.Boss.Health
            : checked((int)Math.Ceiling(40 * Math.Pow(1 + rules.HealthPerLevel, level - 1) * (double)map.Health));
        var damage = rules.EnemyDamageMultiplier * (decimal)Math.Pow(1 + rules.DamagePerLevel, level - 1)
            * (boss ? rules.Boss.Damage : map.Damage);
        ItemRarity? rarity = boss ? null : Enum.Parse<ItemRarity>(map.EquipmentRarity);
        return new(health, damage, reward * map.Gold, reward * map.Experience,
            reward * (boss ? rules.Boss.Loot : map.Loot), rarity,
            rarity is ItemRarity.Epic or ItemRarity.Legendary ? 1 + rules.EquipmentRarityBonus : 1);
    }
}
