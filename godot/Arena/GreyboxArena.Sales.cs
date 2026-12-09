using System;
using System.Linq;
using RollForHonor.Application.Items;
using RollForHonor.Godot.UI.Hud;
using RollForHonor.Godot.UI.Inventory;
using RollForHonor.Godot.UI.Localization;

namespace RollForHonor.Godot.Arena;

public partial class GreyboxArena
{
    /// <summary>Sells one reachable ground item without occupying inventory cells.</summary>
    /// <param name="itemId">The nearby captured item identity.</param>
    /// <returns>Gold credited once, or zero for unavailable, defeated, paused or overflowing requests.</returns>
    public long SellGroundItem(string itemId)
    {
        if (GetTree().Paused || !PlayerIsAlive())
        {
            return 0;
        }

        var drop = NearbyDrops().FirstOrDefault(value => value.Item.Id == itemId);
        if (drop is null)
        {
            return 0;
        }

        long amount = 0;
        try
        {
            if (!drop.TryCollect(item => (amount = new ItemSaleService(_runtime.CombatState).SellGround(Player.CombatantId, item)) > 0))
            {
                return 0;
            }
        }
        catch (OverflowException)
        {
            SaleLimitFeedback();
            return 0;
        }

        RecordSale(ItemPresentation.Name(drop.Item), amount);
        return amount;
    }

    /// <summary>Sells currently reachable ground equipment once each while leaving gold drops available for pickup.</summary>
    /// <returns>The number of items sold; no bag space is required.</returns>
    public int SellNearbyItems()
    {
        var sold = 0;
        foreach (var drop in NearbyDrops().ToArray())
        {
            if (SellGroundItem(drop.Item.Id) > 0)
            {
                sold++;
            }
        }

        return sold;
    }

    /// <summary>Sells a canonical bag or equipped item, preserving dependent equipment and owned-item layout rules.</summary>
    /// <param name="itemId">The owned instance identity.</param>
    /// <returns>Gold credited once, or zero when unavailable, blocked, paused or overflowing.</returns>
    public long SellOwnedItem(string itemId)
    {
        if (GetTree().Paused && GetNodeOrNull<ArenaHud>("Presentation")?.AllowsPausedInventory != true || !PlayerIsAlive())
        {
            return 0;
        }

        var read = _runtime.CombatState.ReadEquipment(Player.CombatantId);
        if (!read.OwnedItems.TryGetValue(itemId, out var item))
        {
            return 0;
        }

        try
        {
            var amount = new ItemSaleService(_runtime.CombatState).SellOwned(Player.CombatantId, itemId,
                GetNode<ArenaHud>("Presentation").ReadBagLayout());
            if (amount > 0)
            {
                RecordSale(ItemPresentation.Name(item), amount);
            }

            return amount;
        }
        catch (OverflowException)
        {
            SaleLimitFeedback();
            return 0;
        }
    }

    private void RecordSale(string name, long amount)
    {
        _pickupFeedback = L.Format($"Sold {name} for {amount} gold.");
        _feedbackUntil = _runtime.GameTime + TimeSpan.FromSeconds(3);
        GetNode<ArenaHud>("Presentation").RecordAction(_pickupFeedback);
    }

    private void SaleLimitFeedback()
    {
        _pickupFeedback = L.Text("Gold limit reached. The item was not sold.");
        _feedbackUntil = _runtime.GameTime + TimeSpan.FromSeconds(3);
    }
}
