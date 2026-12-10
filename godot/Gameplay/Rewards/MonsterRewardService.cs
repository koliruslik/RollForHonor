#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using RollForHonor.Application.Stats;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Dice.Services;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Rewards;
using RollForHonor.Domain.Stats;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Content.Progression;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Infrastructure.Combat;

namespace RollForHonor.Godot.Gameplay.Rewards;

/// <summary>Captures one defeated monster's reward inputs without retaining its scene node.</summary>
internal sealed record MonsterRewardProfile(CombatantId DefeatedId, bool IsBoss, int EnemyLevel, decimal GoldMultiplier,
    decimal ExperienceMultiplier, decimal LootMultiplier, ItemRarity? Rarity, decimal RarityChanceMultiplier);

/// <summary>Returns admitted experience and calculated world rewards; placement never rolls them again.</summary>
internal sealed record MonsterRewards(ExperienceAward? Experience, long Gold, LootGroupRoll? GoldRoll,
    IReadOnlyList<ItemInstance> Items);

/// <summary>Calculates defeat rewards using explicit session, randomness and run-rule dependencies.</summary>
internal sealed class MonsterRewardService(InMemoryCombatState state, IDiceRoller dice)
{
    /// <summary>Awards experience and calculates loot for a defeat already admitted once by the caller.</summary>
    internal MonsterRewards Award(CombatantId owner, MonsterRewardProfile monster, RunRules rules)
    {
        var content = GameLootCatalog.Monsters.Single(entry => entry.GetProperty("id").GetString() == "sentinel");
        var baseExperience = monster.IsBoss ? rules.Boss.Experience : content.GetProperty("experience").GetInt64();
        var experience = state.TryAwardExperience(owner, monster.DefeatedId,
            checked((long)decimal.Ceiling(baseExperience * monster.ExperienceMultiplier)), ExperienceContent.Curve);
        var luck = state.GetStats(owner).Get(new(StatType.Luck));
        var count = monster.IsBoss ? rules.Boss.EquipmentRolls : 1;
        var items = new List<ItemInstance>();
        long gold = 0;
        LootGroupRoll? goldRoll = null;

        for (var index = 0; index < count; index++)
        {
            var loot = GameLootCatalog.Roll("sentinel", monster.DefeatedId, dice, luck, monster.GoldMultiplier, monster.LootMultiplier,
                monster.Rarity, monster.RarityChanceMultiplier, monster.EnemyLevel, index);
            if (index == 0)
            {
                gold = monster.IsBoss ? checked((long)decimal.Ceiling(rules.Boss.Gold * monster.GoldMultiplier)) : loot.Gold.GoldAmount;
                goldRoll = monster.IsBoss ? null : loot.Gold;
            }

            if (loot.Item is not null)
            {
                items.Add(loot.Item);
            }
        }

        return new(experience, gold, goldRoll, items.AsReadOnly());
    }
}
