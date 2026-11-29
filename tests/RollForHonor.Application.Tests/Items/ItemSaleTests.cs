using RollForHonor.Application.Equipment.Services;
using RollForHonor.Application.Items;
using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Configuration;
using RollForHonor.Domain.Items.Equipment.Models;
using RollForHonor.Domain.Items.Inventory.Models;
using RollForHonor.Domain.Items.Inventory.Services;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;
using RollForHonor.Domain.Stats;
using RollForHonor.Infrastructure.Combat;
using Xunit;

namespace RollForHonor.Application.Tests.Items;

/// <summary>Checks atomic sale, retirement, equipment returns and wallet failure semantics.</summary>
public sealed class ItemSaleTests
{
    /// <summary>One sale credits once, retires ownership and refuses stale world/pickup replays.</summary>
    [Fact]
    public void OwnedSaleCreditsOnceAndRetiresIdentity()
    {
        var (state, owner) = Session();
        var item = Item("sale");
        state.RegisterOwnedItem(owner, item);
        var before = state.ReadEquipment(owner).Version;
        var service = new ItemSaleService(state);
        Assert.Equal(5, service.SellOwned(owner, item.Id));
        Assert.Equal(before + 1, state.ReadEquipment(owner).Version);
        Assert.Empty(state.ReadEquipment(owner).OwnedItems);
        Assert.Equal(5, state.ReadGoldWallet(owner).Balance);
        Assert.Equal(0, service.SellOwned(owner, item.Id));
        Assert.Equal(0, service.SellGround(owner, item));
        Assert.Equal(ItemAcquisitionStatus.AlreadySold, state.TryGrantItem(owner, item, state.ReadEquipment(owner).Version));
        Assert.Throws<ArgumentException>(() => state.RegisterOwnedItem(owner, item));
        Assert.Equal(before + 1, state.ReadEquipment(owner).Version);
    }

    /// <summary>Ground sale bypasses a full bag and uses rarity, generation and enhancement for its value.</summary>
    [Fact]
    public void GroundSaleWorksWithAFullBagAndPricesProgression()
    {
        var (state, owner) = Session();
        var full = Factory().Create("full", new("full", "Full bag", footprint: new(12, 5)), ItemRarity.Common);
        state.RegisterOwnedItem(owner, full);
        new InventoryGridService().TryPlace(new(12, 5), full.Id, full.Base.Footprint, new(0, 0), out var layout);
        var item = Factory().Create("valuable", new("base", "Base", generation: 3), ItemRarity.Rare,
            progression: new ItemProgression(4));
        Assert.Equal(ItemAcquisitionStatus.InventoryFull, new ItemAcquisitionService(state).Acquire(owner, item, layout));
        Assert.Equal(84, new ItemSaleService(state).SellGround(owner, item));
        Assert.Equal(84, state.ReadGoldWallet(owner).Balance);
        Assert.Same(full, Assert.Single(state.ReadEquipment(owner).OwnedItems).Value);
    }

    /// <summary>Equipment bonuses, clamping, ownership removal and wallet credit publish under one version.</summary>
    [Fact]
    public void EquippedSaleRecomposesAndCreditsAtomically()
    {
        var (state, owner) = Session();
        var item = Factory().Create("ring", new("ring", "Ring", ["ring"],
            [new(new(StatType.MaxHealth), StatOperation.Flat, 50)]), ItemRarity.Common);
        state.RegisterOwnedItem(owner, item);
        new EquipmentService(state).EquipItem(owner, item.Id, EquipmentSlot.RingLeft);
        var actor = state.Read(owner, owner).Source;
        state.UpdateCombatant(new(owner, 140, 150, actor.Armor, actor.Evasion, actor.Resistances, actor.Effects, actor.Offense));
        var before = state.ReadEquipment(owner).Version;
        Assert.Equal(5, new ItemSaleService(state).SellOwned(owner, item.Id, new(12, 5)));
        Assert.Equal(before + 1, state.ReadEquipment(owner).Version);
        Assert.Equal(100, state.Read(owner, owner).Source.Health);
        Assert.Equal(100, state.Read(owner, owner).Source.MaxHealth);
        Assert.Null(state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.RingLeft));
        Assert.Equal(5, state.ReadGoldWallet(owner).Balance);
    }

    /// <summary>A full bag refuses selling a bow whose dependent quiver must return to inventory.</summary>
    [Fact]
    public void DependentEquipmentCannotBeLostForGold()
    {
        var (state, owner) = Session();
        var bow = Factory().Create("bow", new("bow", "Bow", ["weapon", "bow"]), ItemRarity.Common);
        var quiver = Factory().Create("quiver", new("quiver", "Quiver", ["offhand", "quiver"], footprint: new(1, 2)), ItemRarity.Common);
        state.RegisterOwnedItem(owner, bow);
        state.RegisterOwnedItem(owner, quiver);
        var equipment = new EquipmentService(state);
        equipment.EquipItem(owner, bow.Id, EquipmentSlot.Weapon);
        equipment.EquipItem(owner, quiver.Id, EquipmentSlot.OffHand);
        var full = Factory().Create("full", new("full", "Full", footprint: new(12, 5)), ItemRarity.Common);
        state.RegisterOwnedItem(owner, full);
        new InventoryGridService().TryPlace(new(12, 5), full.Id, full.Base.Footprint, new(0, 0), out var layout);
        var before = state.ReadEquipment(owner).Version;
        Assert.Equal(0, new ItemSaleService(state).SellOwned(owner, bow.Id, layout));
        Assert.Equal(before, state.ReadEquipment(owner).Version);
        Assert.Same(quiver, state.ReadEquipment(owner).Loadout.GetItem(EquipmentSlot.OffHand));
        Assert.Equal(0, state.ReadGoldWallet(owner).Balance);
    }

    /// <summary>Stale, foreign-owned and defeated-seller requests do not publish a wallet or ownership change.</summary>
    [Fact]
    public void InvalidRequestsLeaveTheSessionUnchanged()
    {
        var (state, owner) = Session();
        var other = new CombatantId(Guid.NewGuid());
        state.AddStatCombatant(other, new(new StatBlock([new(new(StatType.MaxHealth), 100)])));
        var item = Item("foreign");
        state.RegisterOwnedItem(other, item);
        var before = state.ReadEquipment(owner).Version;
        Assert.Equal(0, state.TrySellGroundItem(owner, Item("fresh"), before - 1));
        Assert.Equal(0, new ItemSaleService(state).SellGround(owner, item));
        Assert.Equal(0, new ItemSaleService(state).SellOwned(owner, item.Id));
        Assert.Equal(before, state.ReadEquipment(owner).Version);
        var actor = state.Read(owner, owner).Source;
        state.UpdateCombatant(new(owner, 0, 100, actor.Armor, actor.Evasion, actor.Resistances, actor.Effects, actor.Offense));
        before = state.ReadEquipment(owner).Version;
        Assert.Equal(0, new ItemSaleService(state).SellGround(owner, Item("fresh")));
        Assert.Equal(before, state.ReadEquipment(owner).Version);
    }

    /// <summary>Overflow leaves both owned and ground items intact and does not retire their identities.</summary>
    /// <param name="owned">Whether the item is in canonical ownership.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WalletOverflowIsAtomic(bool owned)
    {
        var (state, owner) = Session();
        var item = Item("overflow");
        if (owned)
        {
            state.RegisterOwnedItem(owner, item);
        }

        state.AddAdminGold(owner, long.MaxValue);
        var before = state.ReadEquipment(owner).Version;
        var service = new ItemSaleService(state);
        Assert.Throws<OverflowException>(() => owned ? service.SellOwned(owner, item.Id) : service.SellGround(owner, item));
        Assert.Equal(before, state.ReadEquipment(owner).Version);
        Assert.Equal(long.MaxValue, state.ReadGoldWallet(owner).Balance);
        Assert.Equal(owned, state.ReadEquipment(owner).OwnedItems.ContainsKey(item.Id));
        if (!owned)
        {
            Assert.Equal(ItemAcquisitionStatus.Acquired, state.TryGrantItem(owner, item, before));
        }
    }

    /// <summary>Concurrent requests for one ground identity can credit its value only once.</summary>
    /// <returns>Completes when both competing sale attempts finish.</returns>
    [Fact]
    public async Task ConcurrentGroundSaleCreditsOnlyOnce()
    {
        var (state, owner) = Session();
        var item = Item("race");
        var service = new ItemSaleService(state);
        var results = await Task.WhenAll(Task.Run(() => service.SellGround(owner, item)), Task.Run(() => service.SellGround(owner, item)));
        Assert.Equal(5, results.Sum());
        Assert.Equal(5, state.ReadGoldWallet(owner).Balance);
    }

    private static (InMemoryCombatState State, CombatantId Owner) Session()
    {
        var state = new InMemoryCombatState();
        var owner = new CombatantId(Guid.NewGuid());
        state.AddStatCombatant(owner, new(new StatBlock([new(new(StatType.MaxHealth), 100)])));
        return (state, owner);
    }

    private static ItemFactory Factory() => new(ItemRarityRules.Default, ItemStatRules.Default);

    private static ItemInstance Item(string id) => Factory().Create(id, new("base", "Base"), ItemRarity.Common);
}
