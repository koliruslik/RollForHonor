using System;
using System.Collections.Generic;
using System.Linq;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Dice.Services;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Content.Loot;

namespace RollForHonor.Godot.Content.Items;

internal static class EnemyEquipmentCatalog
{
    internal static IReadOnlyList<(EquipmentSlot Slot, ItemInstance Item)> Create(string branch, int level,
        CombatantId owner, ItemRarity rarity, IDiceRoller dice, string weapon = null, string helmet = null)
    {
        var attribute = branch switch { "sword" => "Strength", "wand" => "Intelligence", _ => "Dexterity" };
        EquipmentSlot[] slots = [EquipmentSlot.Weapon, EquipmentSlot.BodyArmor, EquipmentSlot.Helmet, EquipmentSlot.Boots,
            EquipmentSlot.Amulet, EquipmentSlot.RingLeft, EquipmentSlot.RingRight, EquipmentSlot.OffHand];
        var result = new List<(EquipmentSlot, ItemInstance)>();
        foreach (var slot in slots)
        {
            if (slot == EquipmentSlot.Helmet && helmet == "none")
            {
                continue;
            }

            var category = slot switch
            {
                EquipmentSlot.Weapon => "weapon",
                EquipmentSlot.BodyArmor => "body",
                EquipmentSlot.Helmet => "helmet",
                EquipmentSlot.Boots => "boots",
                EquipmentSlot.Amulet => "amulet",
                EquipmentSlot.OffHand => "offhand",
                _ => "ring"
            };
            var explicitBase = slot == EquipmentSlot.Weapon ? weapon : slot == EquipmentSlot.Helmet ? helmet : null;
            var basis = explicitBase ?? GameLootCatalog.Bases
                .Where(entry => entry.TryGetProperty("generation", out _) && entry.GetProperty("released").GetBoolean())
                .Where(entry => entry.GetProperty("branch").GetString() == attribute && entry.GetProperty("slot").GetString() == category)
                .Where(entry => entry.GetProperty("required_level").GetInt32() <= level)
                .OrderByDescending(entry => entry.GetProperty("generation").GetInt32())
                .First().GetProperty("id").GetString();
            var item = GameLootCatalog.CreateItem(basis, $"{owner.Value:N}:worn-{slot}", rarity, dice,
                occupancyPercent: 55, itemLevel: Math.Max(level, 1));
            result.Add((slot, item));
        }

        return result;
    }
}
