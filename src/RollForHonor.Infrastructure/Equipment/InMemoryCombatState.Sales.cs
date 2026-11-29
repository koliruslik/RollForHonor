using RollForHonor.Domain.Combat.State.Models;
using RollForHonor.Domain.Items.Equipment.Services;
using RollForHonor.Domain.Items.Models;
using RollForHonor.Domain.Items.Services;

namespace RollForHonor.Infrastructure.Combat;

public sealed partial class InMemoryCombatState
{
    /// <inheritdoc />
    public long TrySellOwnedItem(CombatantId owner, string itemId, long expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        lock (_gate)
        {
            var inventory = _data.Equipment[owner];
            if (_data.Version != expectedVersion || _data.Actors[owner].IsDefeated || _data.SoldItems.Contains(itemId)
                || !inventory.OwnedItems.TryGetValue(itemId, out var item))
            {
                return 0;
            }

            var price = ItemSalePrice.Calculate(item);
            var balance = checked(_data.GoldBalances.GetValueOrDefault(owner) + price);
            var slot = inventory.Loadout.Slots.FirstOrDefault(pair => pair.Value.Id == itemId);
            var next = slot.Value is null ? _data : ApplyEquipmentStats(_data, owner, inventory.NonEquipmentProfile,
                new EquipmentLoadoutService(_equipmentRules).Unequip(inventory.Loadout, slot.Key));
            _data = next with
            {
                Version = checked(_data.Version + 1),
                Equipment = next.Equipment.SetItem(owner, next.Equipment[owner] with { OwnedItems = inventory.OwnedItems.Remove(itemId) }),
                GoldBalances = next.GoldBalances.SetItem(owner, balance),
                SoldItems = next.SoldItems.Add(itemId)
            };

            return price;
        }
    }

    /// <inheritdoc />
    public long TrySellGroundItem(CombatantId owner, ItemInstance item, long expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(item);
        lock (_gate)
        {
            _ = _data.Equipment[owner];
            if (_data.Version != expectedVersion || _data.Actors[owner].IsDefeated || _data.SoldItems.Contains(item.Id)
                || _data.Equipment.Values.Any(inventory => inventory.OwnedItems.ContainsKey(item.Id)))
            {
                return 0;
            }

            var price = ItemSalePrice.Calculate(item);
            var balance = checked(_data.GoldBalances.GetValueOrDefault(owner) + price);
            _data = _data with
            {
                Version = checked(_data.Version + 1),
                GoldBalances = _data.GoldBalances.SetItem(owner, balance),
                SoldItems = _data.SoldItems.Add(item.Id)
            };

            return price;
        }
    }
}
