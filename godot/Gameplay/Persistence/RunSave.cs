#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json;
using RollForHonor.Application.Combat.Models;
using RollForHonor.Application.Rewards;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Inventory.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Gameplay.Combat;
using RollForHonor.Godot.Gameplay.Runs;

namespace RollForHonor.Godot.Gameplay.Persistence;

internal sealed record RunSave(DateTimeOffset SavedAt, TimeSpan GameTime, JsonElement Combat,
    PeriodicSchedulerSnapshot Scheduler, JourneySave Journey, SavedActor Player, SavedEnemy[] Enemies,
    KeyValuePair<string, CombatantId>[] TargetIds, CombatantId Opponent, CombatantId? RetiredOpponent,
    int Wave, int Round, bool RoundComplete, bool RunComplete, bool PendingRound, int PendingMapChoice,
    TimeSpan SpawnAt, CombatantId[] Defeated, CombatantId[] AdminDefeated, SavedItemDrop[] Items,
    SavedGoldDrop[] Gold, SavedPendingItem[] PendingItems, SavedPendingGold[] PendingGold,
    TimeSpan NextItemPlacement, TimeSpan NextGoldPlacement, TimeSpan LastRecovery, decimal HealthFraction,
    KeyValuePair<string, InventoryPosition>[] BagPositions, SavedDelivery[] Deliveries,
    SavedAdminSpawn[] AdminSpawns, bool PendingAdminMapSkip, bool AutoGoldPickup, SavedVector CameraPosition,
    float CameraSize, TimeSpan NextAutoPickup, SavedRunPresentation? Presentation = null);

internal sealed record SavedRunPresentation(int PlayerLevel, byte[]? PreviewPng);

internal sealed record SavedActor(CombatantId Id, SavedVector Position, SavedVector Rotation, SavedVector Velocity,
    SavedVector VisualRotation, JsonElement Motor, CombatantId? Target, bool ManualTarget, TimeSpan CombatUntil,
    WeaponSkills.ChargeSave? Charge, bool Visible, uint Layer, uint Mask, bool Physics, SavedCommand[] Commands,
    KeyValuePair<string, AttackInstanceSnapshot>[] LatestAttacks, Guid? LastAttack);

internal sealed record SavedEnemy(SavedActor Actor, string Name, string Monster, int Level, string Branch, bool Boss,
    bool RunEnemy, bool WaveMember, bool AdminMember, decimal Gold, decimal Experience, decimal Loot, decimal RarityMultiplier,
    ItemRarity? Rarity, decimal SecondaryDamage, JsonElement Ai, JsonElement? BossAi);

internal sealed record SavedItemDrop(ItemInstance Item, SavedVector Position, bool Visible);
internal sealed record SavedGoldDrop(GoldReward Reward, SavedVector Position, bool Visible);
internal sealed record SavedPendingItem(ItemInstance Item, SavedVector Origin);
internal sealed record SavedPendingGold(GoldReward Reward, SavedVector Origin);
internal sealed record SavedAdminSpawn(string Archetype, int Level, ItemRarity Rarity, string? Weapon, string? Helmet);
