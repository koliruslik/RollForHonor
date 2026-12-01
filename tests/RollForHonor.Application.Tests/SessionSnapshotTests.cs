using RollForHonor.Application.Equipment.Services;
using RollForHonor.Domain.Combat.Damage.Models;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Affixes.Models;
using RollForHonor.Domain.Items.Affixes.Services;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;
using RollForHonor.Infrastructure.Dice;
using RollForHonor.Infrastructure.Persistence;

namespace RollForHonor.Application.Tests;

/// <summary>Verifies authoritative session round trips independently of engine reconstruction.</summary>
public sealed class SessionSnapshotTests
{
    /// <summary>Captured equipment, fractional modifiers, gold and current resources survive a fresh adapter.</summary>
    [Fact]
    public void CapturedItemsAndStateRoundTripWithoutCatalogs()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        state.AddStatCombatant(owner, new(new StatBlock().With(new(StatType.MaxHealth), 100).With(new(StatType.MaxMana), 200)));
        var affix = new AffixRoller().Roll("rolled-affix", new("mana", "mana", 1,
            [new("T1", 0, [new(new(StatType.MaxMana), StatOperation.Flat, 1.25m, 7.75m, 2)])]), "T1", new RandomDiceRoller(new Random(42)), 2.5m);
        var factory = new ItemFactory(new(Enum.GetValues<ItemRarity>().Select(rarity => KeyValuePair.Create(rarity, 2 * (int)rarity))), ItemStatRules.Default);
        var item = factory.Create("exact-weapon", new("captured-base", "Captured weapon", ["weapon", "sword"],
            weapon: new(1.375m, 0, [new(new(1, 6), 3, DamageType.Slashing)])), ItemRarity.Rare, [affix], 7, new(3, 1.2m));
        state.RegisterOwnedItem(owner, item);
        new EquipmentService(state).EquipItem(owner, item.Id, EquipmentSlot.Weapon);
        state.AddAdminGold(owner, 123);
        var actor = state.Read(owner, owner).Source;
        state.UpdateCombatant(new(owner, 37, actor.MaxHealth, actor.Armor, actor.Evasion, actor.Resistances, actor.Effects, actor.Offense));
        var captured = state.CaptureSnapshot();

        var restored = new InMemoryCombatState();
        restored.RestoreSnapshot(captured);
        var weapon = restored.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.Weapon)!;
        Assert.Equal(item.Id, weapon.Id);
        Assert.Equal(item.Progression, weapon.Progression);
        Assert.Equal(item.Affixes[0].Modifiers, weapon.Affixes[0].Modifiers);
        Assert.Equal(item.Affixes[0].RollContext.Luck, weapon.Affixes[0].RollContext.Luck);
        Assert.Equal(37, restored.Read(owner, owner).Source.Health);
        Assert.Equal(captured.GetRawText(), restored.CaptureSnapshot().GetRawText());
    }

    /// <summary>Invalid sessions cannot partially replace live ownership or actors.</summary>
    [Fact]
    public void InvalidSnapshotLeavesExistingStateIntact()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        state.AddStatCombatant(owner, new(new StatBlock().With(new(StatType.MaxHealth), 100)));
        var before = state.CaptureSnapshot().GetRawText();
        var malformed = System.Text.Json.JsonDocument.Parse(before.Replace("\"Gold\":0", "\"Gold\":-1")).RootElement;

        Assert.Throws<ArgumentException>(() => state.RestoreSnapshot(malformed));
        Assert.Equal(before, state.CaptureSnapshot().GetRawText());
    }
}
