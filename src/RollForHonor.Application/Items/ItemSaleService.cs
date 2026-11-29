using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Inventory.Models;
using RollForHonor.Domain.Items.Models;

namespace RollForHonor.Application.Items;

/// <summary>Coordinates ownership/capacity checks before atomic item retirement and gold credit.</summary>
public sealed class ItemSaleService
{
    private readonly IItemSaleStateAdapter _state;

    /// <summary>Uses the current session's sale port.</summary>
    /// <param name="state">The atomic sale adapter.</param>
    /// <exception cref="ArgumentNullException">The adapter is null.</exception>
    public ItemSaleService(IItemSaleStateAdapter state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
    }

    /// <summary>Sells an owned item while preserving room for dependent equipment that must return to the bag.</summary>
    /// <param name="owner">The registered seller.</param>
    /// <param name="itemId">The bag or equipped instance.</param>
    /// <param name="layout">Current bag layout, required when dependent equipment returns.</param>
    /// <returns>The credited gold, or zero when refused without mutation.</returns>
    /// <exception cref="ArgumentNullException">The owner is null.</exception>
    /// <exception cref="ArgumentException">The identity is blank.</exception>
    /// <exception cref="KeyNotFoundException">The owner is not registered.</exception>
    /// <exception cref="InvalidOperationException">A supplied layout misrepresents current bag ownership.</exception>
    /// <exception cref="OverflowException">Wallet or version arithmetic overflows.</exception>
    public long SellOwned(CombatantId owner, string itemId, InventoryGridLayout? layout = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        var read = _state.ReadEquipment(owner);
        return ItemReleaseService.CanRelease(read, itemId, layout) ? _state.TrySellOwnedItem(owner, itemId, read.Version) : 0;
    }

    /// <summary>Sells a nearby scene-authorized ground item without first acquiring it.</summary>
    /// <param name="owner">The registered seller.</param>
    /// <param name="item">The captured world snapshot.</param>
    /// <returns>The credited gold, or zero when refused without mutation.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="KeyNotFoundException">The owner is not registered.</exception>
    /// <exception cref="OverflowException">Wallet or version arithmetic overflows.</exception>
    public long SellGround(CombatantId owner, ItemInstance item)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(item);
        return _state.TrySellGroundItem(owner, item, _state.ReadEquipment(owner).Version);
    }
}
