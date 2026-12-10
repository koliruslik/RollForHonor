using System;
using System.Linq;
using Chickensoft.GoDotTest;
using Godot;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Godot.Content.Loot;
using RollForHonor.Godot.Gameplay.Rewards;
using RollForHonor.Godot.Gameplay.Runs;
using RollForHonor.Godot.Gameplay.Stats;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Dice;
using RollForHonor.Infrastructure.Persistence;
using Shouldly;

namespace RollForHonor.Godot.Tests;

/// <summary>Checks reward calculations independently of world placement and inventory ownership.</summary>
/// <param name="testScene">The native test host providing authored loot content.</param>
public sealed class GodotMonsterRewardServiceTest(Node testScene) : TestClass(testScene)
{
    /// <summary>Ordinary rewards preserve seeded loot, experience scaling and deferred wallet credit.</summary>
    [Test]
    public void OrdinaryRewardsMatchSeededCatalogWithoutCollectingGold()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        var source = new CombatantId(Guid.NewGuid());
        using var stats = new ActorStatDefinition { MaxHealth = 100, MaxMana = 200, Luck = 7 };
        state.AddStatCombatant(owner, stats.CreateProfile());
        state.AddCombatant(new(source, 0, 1, 0, 0, [], []));
        var profile = new MonsterRewardProfile(source, false, 3, 1.25m, 1.5m, 100, ItemRarity.Rare, 1);
        var expected = GameLootCatalog.Roll("sentinel", source, new RandomDiceRoller(new Random(724)), 7,
            profile.GoldMultiplier, profile.LootMultiplier, profile.Rarity, profile.RarityChanceMultiplier, profile.EnemyLevel);
        var service = new MonsterRewardService(state, new RandomDiceRoller(new Random(724)));
        var rewards = service.Award(owner, profile, RunRules.Load());

        rewards.Gold.ShouldBe(expected.Gold.GoldAmount);
        rewards.GoldRoll.GoldAmount.ShouldBe(rewards.Gold);
        rewards.Items.Count.ShouldBe(1);
        SnapshotJson.Capture(rewards.Items.Single()).GetRawText().ShouldBe(SnapshotJson.Capture(expected.Item).GetRawText());
        var baseExperience = GameLootCatalog.Monsters.Single(entry => entry.GetProperty("id").GetString() == "sentinel")
            .GetProperty("experience").GetInt64();
        rewards.Experience.Amount.ShouldBe((long)decimal.Ceiling(baseExperience * profile.ExperienceMultiplier));
        state.ReadGoldWallet(owner).Balance.ShouldBe(0);
        state.ReadGoldReward(source).ShouldBeNull();
        service.Award(owner, profile, RunRules.Load()).Experience.ShouldBeNull();
    }

    /// <summary>Boss rewards use authored gold and independent equipment identities for every accepted roll.</summary>
    [Test]
    public void BossRewardsRetainAuthoredGoldAndDistinctEquipment()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        var source = new CombatantId(Guid.NewGuid());
        using var stats = new ActorStatDefinition { MaxHealth = 100, MaxMana = 200 };
        state.AddStatCombatant(owner, stats.CreateProfile());
        state.AddCombatant(new(source, 0, 1, 0, 0, [], []));
        var rules = RunRules.Load();
        var profile = new MonsterRewardProfile(source, true, 3, 1.5m, 1.25m, 100, ItemRarity.Epic, 1);
        var rewards = new MonsterRewardService(state, new RandomDiceRoller(new Random(946))).Award(owner, profile, rules);

        rewards.Gold.ShouldBe((long)decimal.Ceiling(rules.Boss.Gold * profile.GoldMultiplier));
        rewards.GoldRoll.ShouldBeNull();
        rewards.Experience.Amount.ShouldBe((long)decimal.Ceiling(rules.Boss.Experience * profile.ExperienceMultiplier));
        rewards.Items.Count.ShouldBe(rules.Boss.EquipmentRolls);
        rewards.Items
            .Select(item => item.Id)
            .Distinct()
            .Count()
            .ShouldBe(rules.Boss.EquipmentRolls);
        state.ReadGoldWallet(owner).Balance.ShouldBe(0);
    }
}
